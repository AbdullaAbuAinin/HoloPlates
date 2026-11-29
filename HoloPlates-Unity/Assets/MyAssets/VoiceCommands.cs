using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_WSA
using UnityEngine.Windows.Speech;
#endif

/// <summary>
/// Voice commands for discrete layer operations while the hands are busy holding plates.
///
///   "link these two" / "unlink these two"   links between matching nodes on the two plates closest to your head
///   "unlink all"                             remove every link between plates
///   "merge books four and five"              merge two layers without moving the plates (the lower book keeps the result)
///   "split books four and five"              undo a voice merge
///   "show only Hermione's edges"             on the current layer, hide every edge that does not touch that character
///   "show all edges"                         undo the edge filter on the current layer
///
/// The current layer is PoseReciever.onTop (the plate whose marker was tracked last); if that is not available,
/// the plate closest to where you look.
///
/// Book numbers and character names are read from Resources/book_blocks_json at startup, so the phrases follow the data.
/// With Holographic Remoting this runs on the PC and listens to the PC's default Windows microphone.
/// Phrases recognized somewhere else (for example on the HoloLens) can be passed in through HandlePhrase.
///
/// The component adds itself at startup if no scene object has it; add it to a GameObject yourself to change the settings.
/// </summary>
public class VoiceCommands : MonoBehaviour
{
    private const string LayerFolder = "book_blocks_json";

    [Tooltip("Only plates within this angle (degrees) of the view direction count as 'these two' or as the current layer.")]
    [SerializeField] private float maxGazeAngle = 30f;

    [Tooltip("When on, plates no longer link automatically when they come close; only voice creates links.")]
    [SerializeField] private bool voiceOnlyLinks = false;

    [SerializeField] private TMP_Text voiceText;
    [Tooltip("Extra spoken names, written as 'spoken name=Name in the data'.")]
    [SerializeField] private string[] extraAliases =
    {
        "Ron=Ronald Weasley",
        "Ginny=Ginevra Weasley",
        "Voldemort=Tom Riddle",
        "Barty Crouch=Bartemius Crouch Senior",
        "Crouch=Bartemius Crouch Senior",
        "Dumbledore=Albus Dumbledore",
        "Mad-Eye Moody=Alastor Moody",
    };

    private static readonly string[] NumberWords =
        { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };

    // lower-case phrase -> action
    private readonly Dictionary<string, Action> commands = new();

    private PoseReciever poseReciever;

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_WSA
    [SerializeField] private ConfidenceLevel minimumConfidence = ConfidenceLevel.Medium;
    private KeywordRecognizer recognizer;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<VoiceCommands>() != null) return;
        new GameObject(nameof(VoiceCommands)).AddComponent<VoiceCommands>();
    }

    private void Awake()
    {
        ArucoHandler.linkOnProximity = !voiceOnlyLinks;
    }

    private void Start()
    {
        if (voiceText == null)
        {
            var go = GameObject.Find("VoiceText");
            if (go != null) voiceText = go.GetComponent<TMP_Text>();
        }
        if (voiceText != null) voiceText.text = "";

        BuildCommands();
        StartRecognizer();

    }

    // ------------------------------------------------------------------
    // Vocabulary
    // ------------------------------------------------------------------

    private void BuildCommands()
    {
        commands.Clear();

        Add("link these two", () => WithGazedPair((a, b) =>
        {
            if (a.HasPairLines(b)) { Log($"books {Book(a)} and {Book(b)} are already linked."); return; }
            a.CreatePairLines(b);
            Log($"linked books {Book(a)} and {Book(b)}.");
        }));
        Add("unlink these two", () => WithGazedPair((a, b) =>
        {
            a.RemovePairLines(b);
            Log($"unlinked books {Book(a)} and {Book(b)}.");
        }));
        Add("unlink all", () =>
        {
            foreach (var plate in FindObjectsByType<ArucoHandler>(FindObjectsSortMode.None)) plate.RemoveAllPairLines();
            Log("removed all links between plates.");
        });

        // Layers and characters come from the JSON files the plates are built from
        var files = Resources.LoadAll<TextAsset>(LayerFolder);
        var characters = new HashSet<string>();
        var layers = new List<(int number, string layerName)>();
        foreach (var file in files)
        {
            var match = Regex.Match(file.name, @"(\d+)$");
            if (match.Success) layers.Add((int.Parse(match.Value), file.name));

            var source = JsonUtility.FromJson<DiagramDtos.ForceDiagramSource>(file.text);
            if (source?.nodes == null) continue;
            foreach (var node in source.nodes)
                if (!string.IsNullOrWhiteSpace(node.name)) characters.Add(node.name);
        }

        // "merge books four and five", "split books four and five" (both orders)
        foreach (var x in layers)
        foreach (var y in layers)
        {
            if (x.number == y.number || x.number >= NumberWords.Length || y.number >= NumberWords.Length) continue;
            var (xName, yName) = (x.layerName, y.layerName);
            string pair = $"books {NumberWords[x.number]} and {NumberWords[y.number]}";
            Add($"merge {pair}", () => Merge(xName, yName));
            Add($"split {pair}", () => Split(xName, yName));
        }

        // "show only Hermione's edges" / "show only Hermione edges"
        foreach (var (spoken, character) in BuildAliases(characters))
        {
            Add($"show only {spoken}'s edges", () => FilterCurrentLayer(character));
            Add($"show only {spoken} edges", () => FilterCurrentLayer(character));
        }
        Add("show all edges", ClearFilterOnCurrentLayer);
        Add("clear filter", ClearFilterOnCurrentLayer);

        Debug.Log($"VoiceCommands: {commands.Count} phrases for {layers.Count} layers and {characters.Count} characters.");
    }

    // Full names, plus first and last names when only one character has them, plus extraAliases.
    private IEnumerable<(string spoken, string character)> BuildAliases(HashSet<string> characters)
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string spoken, string character)
        {
            if (string.IsNullOrWhiteSpace(spoken) || ambiguous.Contains(spoken)) return;
            if (aliases.TryGetValue(spoken, out var existing) && existing != character)
            {
                aliases.Remove(spoken);
                ambiguous.Add(spoken);
                return;
            }
            aliases[spoken] = character;
        }

        foreach (var character in characters)
        {
            var parts = character.Split(' ').Where(p => p != "Senior" && p != "Junior").ToArray();
            TryAdd(parts.First(), character);
            if (parts.Length > 1) TryAdd(parts.Last(), character);
        }

        // Explicit aliases win over automatic ones, and full names always work
        foreach (var entry in extraAliases)
        {
            var split = entry.Split('=');
            if (split.Length == 2 && characters.Contains(split[1].Trim())) aliases[split[0].Trim()] = split[1].Trim();
        }
        foreach (var character in characters) aliases[character] = character;

        return aliases.Select(kv => (kv.Key, kv.Value));
    }

    private void Add(string phrase, Action action) => commands[phrase.ToLowerInvariant()] = action;

    // ------------------------------------------------------------------
    // Recognition
    // ------------------------------------------------------------------

    private void StartRecognizer()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_WSA
        if (!PhraseRecognitionSystem.isSupported)
        {
            Debug.LogWarning("VoiceCommands: speech recognition is not supported on this machine.");
            return;
        }

        try
        {
            recognizer = new KeywordRecognizer(commands.Keys.ToArray(), minimumConfidence);
            recognizer.OnPhraseRecognized += args =>
            {
                Debug.Log($"VoiceCommands: heard \"{args.text}\" ({args.confidence})");
                voiceText.text = "Heard: " + args.text;
                HandlePhrase(args.text);
            };
            recognizer.Start();
            Debug.Log("VoiceCommands: listening.");
        }
        catch (Exception e)
        {
            // Usually means no microphone, or microphone access is blocked in Windows privacy settings.
            Debug.LogWarning("VoiceCommands: could not start speech recognition: " + e.Message);
        }
#else
        Debug.Log("VoiceCommands: KeywordRecognizer is only available on Windows; use HandlePhrase instead.");
#endif
    }

    /// <summary>Runs a command phrase. Call this from other input sources too (network, UI buttons).</summary>
    public void HandlePhrase(string phrase)
    {
        var key = phrase?.Trim().ToLowerInvariant() ?? "";
        if (commands.TryGetValue(key, out var action)) action();
        else Log($"unknown phrase \"{phrase}\".");
    }

    // ------------------------------------------------------------------
    // Merge / split
    // ------------------------------------------------------------------

    private void Merge(string layerA, string layerB)
    {
        var a = FindLayer(layerA);
        var b = FindLayer(layerB);
        if (a == null || b == null) { Log($"could not find {layerA} or {layerB}."); return; }

        if (!a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy)
        {
            var hidden = !a.gameObject.activeInHierarchy ? a : b;
            Log($"book {Book(hidden)} is already merged into another layer.");
            return;
        }

        ArucoHandler.MergeWithoutMoving(a, b);
        var owner = a.id < b.id ? a : b;
        Log($"merged books {Book(a)} and {Book(b)} into the plate of book {Book(owner)}.");
    }

    private void Split(string layerA, string layerB)
    {
        var a = FindLayer(layerA);
        var b = FindLayer(layerB);
        if (a == null || b == null) { Log($"could not find {layerA} or {layerB}."); return; }

        var owner = a.id < b.id ? a : b;
        var other = owner == a ? b : a;
        if (other.gameObject.activeSelf || other.transform.parent != owner.transform)
        {
            Log($"books {Book(a)} and {Book(b)} are not merged.");
            return;
        }

        var receiver = GetPoseReciever();
        if (receiver == null) { Log("no PoseReciever in the scene."); return; }

        // Restoring brings back the owner's original layer, so bring back every plate merged into it
        var mergedIntoOwner = owner.GetComponentsInChildren<ArucoHandler>(true)
            .Where(h => h != owner && !h.gameObject.activeSelf && h.transform.parent == owner.transform)
            .ToList();
        foreach (var plate in mergedIntoOwner) receiver.RestoreMergedAruco(plate.gameObject);

        Log($"split book {Book(owner)} back into books {string.Join(", ", mergedIntoOwner.Select(Book).Prepend(Book(owner)))}.");
    }

    private static ArucoHandler FindLayer(string layerName) =>
        FindObjectsByType<ArucoHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(h => h.layerName == layerName);

    // ------------------------------------------------------------------
    // Edge filter
    // ------------------------------------------------------------------

    private void FilterCurrentLayer(string character)
    {
        var layer = CurrentLayer();
        if (layer == null || layer.forceDiagram == null) { Log("no current layer to filter."); return; }

        if (layer.forceDiagram.ShowOnlyEdgesOf(character))
            Log($"book {Book(layer)}: showing only {character}'s edges.");
        else
            Log($"book {Book(layer)} has no node for {character}.");
    }

    private void ClearFilterOnCurrentLayer()
    {
        var layer = CurrentLayer();
        if (layer == null || layer.forceDiagram == null) { Log("no current layer to clear."); return; }
        layer.forceDiagram.ShowAllEdges();
        Log($"book {Book(layer)}: showing all edges.");
    }

    // PoseReciever.onTop if it is an active plate, otherwise the plate closest to the centre of the view
    private ArucoHandler CurrentLayer()
    {
        var receiver = GetPoseReciever();
        if (receiver != null && receiver.onTop != null && receiver.onTop.activeInHierarchy)
        {
            var onTop = receiver.onTop.GetComponent<ArucoHandler>();
            if (onTop != null) return onTop;
        }
        return PlatesByGaze().FirstOrDefault();
    }

    private PoseReciever GetPoseReciever()
    {
        if (poseReciever == null) poseReciever = FindFirstObjectByType<PoseReciever>();
        return poseReciever;
    }

    // ------------------------------------------------------------------
    // Gaze helpers
    // ------------------------------------------------------------------

    // Active plates within maxGazeAngle of the view direction, closest to the centre first
    private IEnumerable<ArucoHandler> PlatesByGaze()
    {
        var cam = Camera.main;
        if (cam == null) return Enumerable.Empty<ArucoHandler>();

        var view = cam.transform;
        return FindObjectsByType<ArucoHandler>(FindObjectsSortMode.None)
            .Select(plate => (plate, angle: Vector3.Angle(view.forward, plate.transform.position - view.position)))
            .Where(x => x.angle <= maxGazeAngle)
            .OrderBy(x => x.angle)
            .Select(x => x.plate);
    }

    // Passes the two active plates closest in distance to the head, lowest id first,
    // because the plate with the lower id owns the lines for a pair (see ArucoHandler.IsOwnerForPair).
    private void WithGazedPair(Action<ArucoHandler, ArucoHandler> action)
    {
        var cam = Camera.main;
        if (cam == null) { Log("no main camera."); return; }

        var head = cam.transform.position;
        var pair = FindObjectsByType<ArucoHandler>(FindObjectsSortMode.None)
            .OrderBy(plate => Vector3.Distance(head, plate.transform.position))
            .Take(2)
            .OrderBy(plate => plate.id)
            .ToArray();

        if (pair.Length < 2)
        {
            Log($"need two active plates, found {pair.Length}.");
            return;
        }

        Log($"closest plates: book {Book(pair[0])} ({Vector3.Distance(head, pair[0].transform.position):F2} m), " +
            $"book {Book(pair[1])} ({Vector3.Distance(head, pair[1].transform.position):F2} m).");
        action(pair[0], pair[1]);
    }

    private static string Book(ArucoHandler plate)
    {
        var match = Regex.Match(plate.layerName ?? "", @"(\d+)$");
        return match.Success ? match.Value : (plate.id + 1).ToString();
    }

    private static void Log(string message) => Debug.Log("VoiceCommands: " + message);

    private void OnDestroy()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_WSA
        if (recognizer == null) return;
        if (recognizer.IsRunning) recognizer.Stop();
        recognizer.Dispose();
        recognizer = null;
#endif
    }
}

using System.Collections.Generic;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;

public class ArucoHandler : MonoBehaviour
{
    public int id = 0;

    public DiagramHandler forceDiagram;
    public MatrixHandler matrix;
    public PoseReciever poseReciever;

    public Transform linesParent;
    public GameObject linePrefab;
    public GameObject forceprefab;

    public TextMeshProUGUI Text;
    public TextMeshProUGUI SwitchButton;
    public TextMeshProUGUI axisButton;
    public TextMeshProUGUI detachButton;
    public TextMeshProUGUI filteringButton;
    public TextMeshProUGUI density;

    public Image CanvasDiagram;

    // When false, plates only get links between them through voice commands (see VoiceCommands)
    public static bool linkOnProximity = true;

    // Proximity links (centre-to-centre distance, metres). Two plates get linked when closer than linkDistance and
    // stay linked until they are further apart than unlinkDistance, so tracking jitter does not make links flicker.
    public static float linkDistance = 0.12f;
    public static float unlinkDistance = 0.15f;

    // Only adjacent plates are linked: a pair A-C is skipped when some plate B sits between them, i.e. B is closer
    // to both A and C than they are to each other. An existing link is only dropped once B is clearly between them
    // (by this factor), so three plates at nearly equal distances do not flicker.
    private const float keepLinkBetweenFactor = 0.9f;

    // Active plates, and the last frame the proximity links were updated (done once per frame for all plates)
    private static readonly List<ArucoHandler> activePlates = new();
    private static int lastLinkUpdateFrame = -1;

    // Name of the JSON file this plate was loaded from, e.g. "book4" (set by DiagramManager)
    public string layerName;

    // Set on a plate that was merged away by voice: PoseReciever then keeps it merged even while its marker
    // is still visible, until a "split" voice command restores it
    public bool keepMerged;

    // Current nearby books
    private readonly HashSet<ArucoHandler> nearby = new();

    // Lines created for each neighbor pair
    private readonly Dictionary<ArucoHandler, List<GameObject>> pairLines = new();

    // The two diagrams each pair's lines were built between
    private readonly Dictionary<ArucoHandler, (DiagramHandler mine, DiagramHandler theirs)> pairDiagrams = new();

    // Current merge candidate
    private ArucoHandler mergeCandidate = null;
    private bool merging = false;

    private bool IsValidOther(Collider other)
    {
        if (other == null) return false;
        if (!other.name.Contains("Aruco")) return false;

        var otherHandler = other.GetComponent<ArucoHandler>();
        if (otherHandler == null) return false;
        if (otherHandler == this) return false;

        return true;
    }

    private bool IsOwnerForPair(ArucoHandler other)
    {
        // deterministic owner: smaller id creates/removes pair lines
        return id < other.id;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsValidOther(other)) return;

        var otherHandler = other.GetComponent<ArucoHandler>();
        if (nearby.Contains(otherHandler)) return;

        // Links are made in UpdateProximityLinks; the trigger only tracks merge candidates
        nearby.Add(otherHandler);

        UpdateMergeCandidate();
    }

    private void OnEnable()
    {
        if (!activePlates.Contains(this)) activePlates.Add(this);
    }

    private void OnDisable()
    {
        activePlates.Remove(this);

        // Clean up all pair lines we own
        var keys = new List<ArucoHandler>(pairLines.Keys);
        foreach (var other in keys)
        {
            RemovePairLines(other);
        }

        // Tell neighbors who own pairs with us to clean up their side
        foreach (var other in nearby)
        {
            if (other != null && !IsOwnerForPair(other))
            {
                other.RemovePairLines(this);
            }
            // Also remove us from their nearby set so they get a fresh OnTriggerEnter
            if (other != null)
            {
                other.nearby.Remove(this);
                other.UpdateMergeCandidate();
            }
        }

        // Voice-made links are not tracked in 'nearby', so also ask every other plate to drop lines to us
        foreach (var other in FindObjectsByType<ArucoHandler>(FindObjectsSortMode.None))
        {
            if (other != this) other.RemovePairLines(this);
        }

        nearby.Clear();
        mergeCandidate = null;
        merging = false;
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsValidOther(other)) return;

        var otherHandler = other.GetComponent<ArucoHandler>();
        if (!nearby.Remove(otherHandler)) return;

        if (mergeCandidate == otherHandler)
        {
            mergeCandidate = null;
            merging = false;
        }

        UpdateMergeCandidate();
    }

    private void Update()
    {
        CleanupInvalidNeighbors();
        UpdateMergeCandidate();

        UpdateBlendEffect(mergeCandidate);
        if (mergeCandidate == null) return;
        if (!merging) return;

        float distance = Vector3.Distance(transform.position, mergeCandidate.transform.position);

        if (distance < 0.030f)
        {
            TryMergeWith(mergeCandidate);
        }
    }

    private void UpdateBlendEffect(ArucoHandler other)
    {
        if (other == null) return;

        float distance = Vector3.Distance(transform.position, other.transform.position);

        Transform nodes = forceDiagram.transform.GetChild(0);

        if (distance < 0.06f)
        {
            float maxDist = 0.06f;
            float t = Mathf.InverseLerp(maxDist, 0f, distance);

            float minStrength = 0.0f;
            float maxStrength = 0.1f;
            float strength = Mathf.Lerp(minStrength, maxStrength, t);

            for (int i = 0; i < nodes.childCount; i++)
            {
                var shape = nodes.GetChild(i).GetComponent<RayMarchingShape>();
                if (shape != null)
                    shape.setBlendStrength(strength);
            }
        }
        else
        {
            // reset when not close enough
            for (int i = 0; i < nodes.childCount; i++)
            {
                var shape = nodes.GetChild(i).GetComponent<RayMarchingShape>();
                if (shape != null)
                    shape.setBlendStrength(0f);
            }
        }
    }

    private void CleanupInvalidNeighbors()
    {
        var toRemove = new List<ArucoHandler>();

        foreach (var other in nearby)
        {
            if (other == null || !other.gameObject.activeInHierarchy)
            {
                toRemove.Add(other);
                continue;
            }

            float d = Vector3.Distance(transform.position, other.transform.position);

            // safety cleanup if trigger exit was missed
            if (d > 0.15f)
            {
                toRemove.Add(other);
            }
        }

        foreach (var other in toRemove)
        {
            nearby.Remove(other);

            if (other == null) continue;

            if (mergeCandidate == other)
            {
                mergeCandidate = null;
                merging = false;
            }
        }
    }

    public void UpdateMergeCandidate()
    {
        mergeCandidate = null;
        float closest = float.MaxValue;

        foreach (var other in nearby)
        {
            if (other == null) continue;

            float d = Vector3.Distance(transform.position, other.transform.position);
            if (d < closest)
            {
                closest = d;
                mergeCandidate = other;
            }
        }

        merging = mergeCandidate != null;
    }

    private void OnTriggerStay(Collider other)
    {
        if (!IsValidOther(other)) return;

        var otherHandler = other.GetComponent<ArucoHandler>();
        if (nearby.Contains(otherHandler)) return;

        // Re-add neighbor that was removed by cleanup but never left the trigger
        nearby.Add(otherHandler);

        UpdateMergeCandidate();
    }

    private void LateUpdate()
    {
        // Runs after PoseReciever has moved the plates; the first plate to get here does it for all of them
        if (lastLinkUpdateFrame == Time.frameCount) return;
        lastLinkUpdateFrame = Time.frameCount;
        UpdateProximityLinks();
    }

    // A plate takes part in proximity links while it is shown as a force diagram (switchView disables the
    // collider in matrix view, which used to end its links through OnTriggerExit)
    private bool CanLink()
    {
        if (!isActiveAndEnabled || forceDiagram == null) return false;
        var box = GetComponent<BoxCollider>();
        return box == null || box.enabled;
    }

    /// <summary>
    /// Links each pair of plates that are close together and adjacent (no other plate between them), and removes
    /// links between pairs that are not any more. Distances are computed directly, not from trigger events, which
    /// were missed or fired for plates further down a stack.
    /// </summary>
    private static void UpdateProximityLinks()
    {
        if (!linkOnProximity) return; // voice-only mode: VoiceCommands owns the links

        var plates = new List<ArucoHandler>();
        foreach (var p in activePlates)
        {
            if (p != null && p.CanLink()) plates.Add(p);
        }

        // Owners also drop links to plates that cannot link any more (matrix view, hidden, destroyed)
        foreach (var owner in activePlates)
        {
            if (owner == null) continue;
            foreach (var other in new List<ArucoHandler>(owner.pairLines.Keys))
            {
                if (other == null || !plates.Contains(other) || !plates.Contains(owner))
                    owner.RemovePairLines(other);
            }
        }

        int n = plates.Count;
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                var owner = plates[i].id < plates[j].id ? plates[i] : plates[j];
                var other = owner == plates[i] ? plates[j] : plates[i];
                if (owner.id == other.id) continue;

                bool linked = owner.HasPairLines(other);
                float d = Vector3.Distance(owner.transform.position, other.transform.position);

                bool shouldLink = d < (linked ? unlinkDistance : linkDistance);
                if (shouldLink)
                {
                    float between = linked ? d * keepLinkBetweenFactor : d;
                    for (int k = 0; k < n; k++)
                    {
                        var mid = plates[k];
                        if (mid == owner || mid == other) continue;
                        float dA = Vector3.Distance(owner.transform.position, mid.transform.position);
                        float dB = Vector3.Distance(other.transform.position, mid.transform.position);
                        if (Mathf.Max(dA, dB) < between)
                        {
                            shouldLink = false;
                            break;
                        }
                    }
                }

                if (shouldLink && linked && owner.PairLinesStale(other))
                {
                    owner.RemovePairLines(other);
                    linked = false;
                }

                if (shouldLink && !linked) owner.CreatePairLines(other);
                else if (!shouldLink && linked) owner.RemovePairLines(other);
            }
        }
    }

    public bool HasPairLines(ArucoHandler other) => other != null && pairLines.ContainsKey(other);

    // Lines that need rebuilding: none were made (the diagrams had no nodes yet), one was destroyed,
    // or either plate switched diagram since (a merge or split replaces forceDiagram)
    private bool PairLinesStale(ArucoHandler other)
    {
        if (!pairLines.TryGetValue(other, out var lines)) return false;
        if (!pairDiagrams.TryGetValue(other, out var diagrams)) return true;
        if (diagrams.mine != forceDiagram || diagrams.theirs != other.forceDiagram) return true;
        if (lines.Count == 0) return true;
        foreach (var line in lines)
        {
            if (line == null) return true;
        }
        return false;
    }

    public void RemoveAllPairLines()
    {
        foreach (var other in new List<ArucoHandler>(pairLines.Keys))
        {
            RemovePairLines(other);
        }
    }

    public void CreatePairLines(ArucoHandler other)
    {
        if (other == null) return;
        if (pairLines.ContainsKey(other)) return;

        var created = new List<GameObject>();

        var myNodes = forceDiagram.transform.GetChild(0).GetComponentsInChildren<NodeView>();
        var otherNodes = other.forceDiagram.transform.GetChild(0).GetComponentsInChildren<NodeView>();

        foreach (var myNode in myNodes)
        {
            foreach (var otherNode in otherNodes)
            {
                if (myNode.name != otherNode.name) continue;

                GameObject go = Instantiate(linePrefab, linesParent);
                var link = go.GetComponent<LinkView>();
                link.sourceNode = myNode;
                link.targetNode = otherNode;

                created.Add(go);
            }
        }

        pairLines[other] = created;
        pairDiagrams[other] = (forceDiagram, other.forceDiagram);
    }

    public void RemovePairLines(ArucoHandler other)
    {
        if (other == null) return;
        if (!pairLines.TryGetValue(other, out var created)) return;

        foreach (var line in created)
        {
            if (line != null) Destroy(line);
        }

        pairLines.Remove(other);
        pairDiagrams.Remove(other);
    }

    /// <summary>
    /// Merges two plates without moving them (used by voice). The plate with the lower id keeps the merged layer;
    /// the other one is hidden and stays merged until it is restored with PoseReciever.RestoreMergedAruco.
    /// </summary>
    public static void MergeWithoutMoving(ArucoHandler a, ArucoHandler b)
    {
        var owner = a.id < b.id ? a : b;
        var other = owner == a ? b : a;
        other.keepMerged = true;
        owner.TryMergeWith(other);
    }

    private void TryMergeWith(ArucoHandler other)
    {
        if (other == null) return;

        // only one object handles merge for the pair
        if (!IsOwnerForPair(other)) return;

        GameObject go = Instantiate(forceprefab, transform, false);
        var newDiagram = go.GetComponent<DiagramHandler>();

        newDiagram.setAruco(this.gameObject);
        newDiagram.transform.localScale = Vector3.one;
        newDiagram.matrix = matrix;
        newDiagram.damping = 0.99f;

        newDiagram.setSourceDiagram(forceDiagram.getSourceDiagram());
        newDiagram.mergeDiagram(other.forceDiagram.getSourceDiagram());
        density.SetText($"Density: {forceDiagram.density:F2}");
        RemovePairLines(other);
        other.RemovePairLines(this);

        other.transform.SetParent(transform);
        other.gameObject.SetActive(false);

        go.transform.GetChild(0).localScale = new Vector3(20, 20, 20);
        go.transform.GetChild(1).localScale = new Vector3(20, 20, 20);
        go.transform.GetChild(0).localPosition = Vector3.zero;
        go.transform.GetChild(1).localPosition = Vector3.zero;
        go.transform.GetChild(0).localRotation = Quaternion.identity;
        go.transform.GetChild(1).localRotation = Quaternion.identity;

        Text.SetText($"Books {id + 1}, {other.id + 1}");
        forceDiagram.gameObject.SetActive(false);
        forceDiagram = newDiagram;


        nearby.Remove(other);
        mergeCandidate = null;
        merging = false;
    }

    public void resetText()
    {
        Text.SetText($"Book {id + 1}");
    }

    public void showSide()
    {
        if (matrix.gameObject.activeSelf == true && matrix.transform.localPosition == Vector3.zero)
        {
            if (forceDiagram.gameObject.activeSelf == true) forceDiagram.gameObject.SetActive(false);

            else
            {
                forceDiagram.transform.localPosition = new Vector3(-5, 0, 0);
                forceDiagram.gameObject.SetActive(true);
            }
        }

        else if (forceDiagram.gameObject.activeSelf == true && forceDiagram.transform.localPosition == Vector3.zero)
        {
            if (matrix.gameObject.activeSelf == true) matrix.gameObject.SetActive(false);

            else
            {
                matrix.transform.GetComponent<RectTransform>().anchoredPosition3D = new Vector3(-5, 0, 0);
                matrix.gameObject.SetActive(true);
            }

        }
    }

    public void switchView()
    {
        if (forceDiagram.gameObject.activeSelf == true && forceDiagram.transform.localPosition == Vector3.zero)
        {
            forceDiagram.gameObject.SetActive(false);
            matrix.gameObject.SetActive(true);
            CanvasDiagram.color = new UnityEngine.Color(1, 1, 1, 0.0f);
            matrix.transform.localPosition = Vector3.zero;
            SwitchButton.text = "Diagram";

            density.gameObject.SetActive(false);
            this.GetComponent<BoxCollider>().enabled = false;
            linesParent.gameObject.SetActive(false);
            //Text.transform.localPosition = new Vector3(0, 0, 2);
        }
        else
        {
            matrix.gameObject.SetActive(false);
            forceDiagram.gameObject.SetActive(true);
            CanvasDiagram.color = new UnityEngine.Color(1, 1, 1, 0.06f);
            forceDiagram.transform.localPosition = Vector3.zero;
            SwitchButton.text = "Matrix";

            density.gameObject.SetActive(true);
            this.GetComponent<BoxCollider>().enabled = true;
            linesParent.gameObject.SetActive(true);
            //Text.transform.localPosition = new Vector3(11, -2.72f, 0);
        }
    }

    public void detach()
    {
        if (detachButton.text == "Detach")
        {
            if (forceDiagram.gameObject.activeSelf == true && forceDiagram.transform.localPosition == Vector3.zero) // detach Diagram
            {
                matrix.gameObject.SetActive(true);
                matrix.transform.localPosition = Vector3.zero;
                CanvasDiagram.color = new UnityEngine.Color(1, 1, 1, 0.0f);
                forceDiagram.transform.localPosition = new Vector3(1, 1, 1);
                forceDiagram.transform.SetParent(null);
                forceDiagram.GetComponent<BoxCollider>().enabled = true;
            }
            else // detach matrix
            {
                forceDiagram.gameObject.SetActive(true);
                forceDiagram.transform.localPosition = Vector3.zero;
                CanvasDiagram.color = new UnityEngine.Color(1, 1, 1, 0.06f);
                matrix.transform.localPosition = new Vector3(1, 1, 1);
                //matrix.transform.GetComponent<RectTransform>().anchoredPosition3D = Vector3.up;
                matrix.transform.SetParent(null);
                matrix.transform.position = this.transform.position + new Vector3(0, 0, 0.5f);
                matrix.GetComponent<BoxCollider>().enabled = true;
            }
            detachButton.SetText("Reset");
        }
        else if (detachButton.text == "Reset")
        {
            if (matrix.GetComponent<BoxCollider>().enabled) // reset matrix
            {
                matrix.GetComponent<BoxCollider>().enabled = false;
                matrix.transform.SetParent(this.transform);
                matrix.transform.localPosition = Vector3.zero;
                matrix.transform.localRotation = Quaternion.identity;
                matrix.transform.localScale = Vector3.one;
                CanvasDiagram.color = new UnityEngine.Color(1, 1, 1, 0.0f);
                forceDiagram.gameObject.SetActive(false);
                forceDiagram.transform.localPosition = new Vector3(-5, 0, 0);

            }
            else if (forceDiagram.GetComponent<BoxCollider>().enabled) // reset diagram
            {
                forceDiagram.GetComponent<BoxCollider>().enabled = false;
                forceDiagram.transform.SetParent(this.transform);
                forceDiagram.transform.localPosition = Vector3.zero;
                forceDiagram.transform.localRotation = Quaternion.identity;
                forceDiagram.transform.localScale = new Vector3(20, 20 ,20);
                CanvasDiagram.color = new UnityEngine.Color(1, 1, 1, 0.06f);
                matrix.gameObject.SetActive(false);
                matrix.transform.GetComponent<RectTransform>().anchoredPosition3D = new Vector3(-5, 0, 0);

            }
            detachButton.SetText("Detach");
        }
    }

    public void filtering()
    {
        if (filteringButton.text == "Filter")
        {
            forceDiagram.filtering(true);
            filteringButton.text = "Filter on";
        }
        else // reset
        {
            forceDiagram.filtering(false);
            filteringButton.text = "Filter";
        }
    }

    public void applyDiscardFilter(bool apply)
    {
        if (apply)
        {
            forceDiagram.applyDiscardFilter(true);
            filteringButton.SetText("Reset filter");
        }
        else
        {
            forceDiagram.applyDiscardFilter(false);
            filteringButton.SetText("Filter");
        }
    }

    public void switchAxis()
    {
        if (axisButton.text == "3D")
        {
            forceDiagram.switchAxis(true);
            axisButton.text = "2D";
        }
        else
        {
            forceDiagram.switchAxis(false);
            axisButton.text = "3D";
        }
    }
}
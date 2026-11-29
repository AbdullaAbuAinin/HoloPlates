using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System.Threading.Tasks;


public class DiagramHandler : MonoBehaviour // tobe diagram handler

{
    public bool initiated;

    [SerializeField]
    public GameObject Aruco;

    [Header("Import")]
    public string fileName;

    public float maxDegree, minDegree, maxNodeSize, minNodeSize;
    public float maxWeight, minWeight, maxWidthSize, minWidthSize;

    public GameObject nodePrefab;
    public GameObject linkPrefab;
    public MatrixHandler matrix;
    public bool filter = false; // whether to skip force simulation (for testing)
    [Header("Force-directed (GPU)")]
    public ComputeShader forceShader;
    public float springStrength = 2.0f;
    public float repulsionStrength = 1.0f;
    public float gravityStrength = 0.2f;
    public float timeStep = 0.02f;
    public float damping = 0.9f;
    public bool threeD = false; // option to switch axis

    public float minMass = 0.5f;
    public float maxMass = 3.0f;
    public float minStiffness = 0.25f;
    public float maxStiffness = 3.0f;

    public float minRestLength = 0.5f;
    public float maxRestLength = 4.0f;

    public int weightScale = 10;
    public float nodesMaxDistance = 2f;

    public float density;

    DiagramDtos.ForceDiagramSource diagramSource;

    Dictionary<string, NodeView> nameToNode = new();
    List<NodeView> nodeList = new();
    List<LinkView> linkList = new();

    Transform nodesContainer;
    Transform linksContainer;

    List<NodeHandler> filteredNodes = new();


    // ---- GPU structs must match HLSL layout ----
    struct GpuNode
    {
        public Vector3 position;
        public float mass;
    }

    struct GpuLink
    {
        public uint sourceIndex;
        public uint targetIndex;
        public float restLength;
        public float stiffness;
    }

    ComputeBuffer nodesBuffer;
    ComputeBuffer linksBuffer;
    ComputeBuffer forcesBuffer;

    Vector3[] velocities;
    int kernel = 0;

    public bool importJson()
    {
        TextAsset jsonAsset = Resources.Load<TextAsset>($"book_blocks_json/{fileName}");
        if (jsonAsset == null) return false;

        diagramSource = JsonUtility.FromJson<DiagramDtos.ForceDiagramSource>(jsonAsset.text);
        Debug.Log($"Loaded nodes: {diagramSource.nodes.Count}, links: {diagramSource.links.Count}");
        return true;
    }

    private void Start()
    {
        if (initiated) return;
        loadDiagram();
    }

    private void OnDestroy()
    {
        ReleaseBuffers();
    }

    public void setDiagram()
    {
        transform.SetParent(Aruco.transform);
        transform.localPosition = Vector3.zero;
        //transform.localScale = Vector3.one; // its 20 on start
        //transform.GetChild(0).localScale = Vector3.one;
        //transform.GetChild(1).localScale = Vector3.one;

        transform.GetChild(0).localPosition = Vector3.zero;
        transform.GetChild(1).localPosition = Vector3.zero;
    }

    public void resetPosition()
    {
        StartCoroutine(resetPositionCoroutine());
    }

    IEnumerator resetPositionCoroutine()
    {
        yield return new WaitForSeconds(0.2f); // temporarily, wait time untill diagrams initiated.
        transform.GetChild(0).transform.localRotation = Quaternion.identity;
        transform.GetChild(1).transform.localRotation = Quaternion.identity;
    }

    void getSizes(DiagramDtos.ForceDiagramSource diagram)
    {
        maxDegree = 0;
        minDegree = float.MaxValue;

        foreach (var n in diagram.nodes)
        {
            if (n.degree > maxDegree) maxDegree = n.degree;
            if (n.degree < minDegree) minDegree = n.degree;
        }

        maxWeight = 0;
        minWeight = float.MaxValue;
        foreach (var e in diagram.links)
        {
            if (e.weight < weightScale) continue;
            if (e.weight > maxWeight) maxWeight = e.weight;
            if (e.weight < minWeight) minWeight = e.weight;
        }
    }

    [ContextMenu("import diagram")]
    public IEnumerator LoadDiagramRoutine()
    {
        nodesContainer = transform.GetChild(0);
        linksContainer = transform.GetChild(1);

        if (diagramSource == null)
        {
            if (!importJson()) yield break;
        }

        getSizes(diagramSource);
        cleanContainers();
        createNodes();
        createEdges();
        setDiagram();
        matrix.setDiagram(diagramSource);
        matrix.generateMatrix();
        setDensity();
        yield return null;
        SetupGpuSimulation();
    }

    public void loadDiagram()
    {
        StartCoroutine(LoadDiagramRoutine());
    }



    void cleanContainers()
    {
        for (int i = 0; i < transform.GetChild(0).childCount; i++) Destroy(transform.GetChild(0).GetChild(i).gameObject);
        for (int i = 0; i < transform.GetChild(1).childCount; i++) Destroy(transform.GetChild(1).GetChild(i).gameObject);
        for (int i = 0; i < matrix.transform.childCount; i++) Destroy(matrix.transform.GetChild(i).gameObject);
    }
    void setDensity()
    {
        density = 2f * diagramSource.links.Count / (diagramSource.nodes.Count * (diagramSource.nodes.Count - 1));
        Aruco.GetComponent<ArucoHandler>().density.SetText($"Density: {density:F2}");
    }

    void createNodes()
    {
        nodeList.Clear();
        nameToNode.Clear();

        foreach (DiagramDtos.Node node in diagramSource.nodes)
        {
            GameObject go = Instantiate(nodePrefab, nodesContainer.transform);
            var nodeComponent = go.GetComponent<NodeView>();

            float size = MapLogRange(minDegree, maxDegree, node.degree, minNodeSize, maxNodeSize);
            nodeComponent.ApplyDto(node, size);

            // spread
            nodeComponent.transform.localPosition = UnityEngine.Random.insideUnitSphere * 2f;

            nameToNode.Add(node.name, nodeComponent);
            nodeList.Add(nodeComponent);
            nodeComponent.GetComponent<NodeHandler>().SetDiagramHandler(this);

            // push degree into shader
            SetNodeShaderDegree(nodeComponent, NormalizeLog(minDegree, maxDegree, node.degree));
        }
    }

    void createEdges() // running 2 for some reason
    {
        diagramSource.links.RemoveAll(link => link.weight < weightScale);
        linkList.Clear();
        foreach (DiagramDtos.Link link in diagramSource.links)
        {

            GameObject go = Instantiate(linkPrefab, linksContainer.transform);
            var linkComponent = go.GetComponent<LinkView>();

            nameToNode.TryGetValue(link.source, out var sourceNode);
            nameToNode.TryGetValue(link.target, out var targetNode);

            float width = MapLogRange(minWeight, maxWeight, link.weight, minWidthSize, maxWidthSize);

            if (!linkComponent.TryApplyDto(link, sourceNode, targetNode, weightScale, width))
            {
                DestroyImmediate(go);
                continue;
            }
            if (linkComponent.sourceNode != null && linkComponent.targetNode != null)
            {
                linkList.Add(linkComponent);
            }
        }
    }

    void SetupGpuSimulation()
    {
        if (forceShader == null || nodeList.Count == 0) return;
        forceShader = Instantiate(forceShader); // one shader per object

        velocities = new Vector3[nodeList.Count];

        // Build GPU node array (position + mass from degree)
        var gpuNodes = new GpuNode[nodeList.Count];
        for (int i = 0; i < nodeList.Count; i++)
        {
            float degree01 = NormalizeLog(minDegree, maxDegree, nodeList[i].degree);
            float mass = Mathf.Lerp(minMass, maxMass, degree01);

            gpuNodes[i] = new GpuNode
            {
                position = nodeList[i].transform.position,
                mass = mass
            };
        }

        // Build GPU links (index pairs + restLength + stiffness from weight)
        var gpuLinks = new List<GpuLink>(diagramSource.links.Count);
        var nameToIndex = new Dictionary<string, int>(nodeList.Count);
        for (int i = 0; i < nodeList.Count; i++) nameToIndex[nodeList[i].name] = i;

        foreach (var e in diagramSource.links)
        {
            if (e.weight < weightScale) continue;
            if (!nameToIndex.TryGetValue(e.source, out int s)) continue;
            if (!nameToIndex.TryGetValue(e.target, out int t)) continue;

            float w01 = NormalizeLog(minWeight, maxWeight, e.weight);
            float stiffness = Mathf.Lerp(minStiffness, maxStiffness, w01);

            // higher weight -> shorter rest length (common visual choice)
            float restLen = Mathf.Lerp(maxRestLength, minRestLength, w01);

            gpuLinks.Add(new GpuLink
            {
                sourceIndex = (uint)s,
                targetIndex = (uint)t,
                restLength = restLen,
                stiffness = stiffness
            });
        }

        ReleaseBuffers();

        nodesBuffer = new ComputeBuffer(gpuNodes.Length, sizeof(float) * 4);
        linksBuffer = new ComputeBuffer(gpuLinks.Count, sizeof(uint) * 2 + sizeof(float) * 2);
        forcesBuffer = new ComputeBuffer(gpuNodes.Length, sizeof(float) * 3);

        nodesBuffer.SetData(gpuNodes);
        linksBuffer.SetData(gpuLinks);
        forcesBuffer.SetData(new Vector3[gpuNodes.Length]);

        forceShader.SetBuffer(kernel, "nodes", nodesBuffer);
        forceShader.SetBuffer(kernel, "links", linksBuffer);
        forceShader.SetBuffer(kernel, "forces", forcesBuffer);

        forceShader.SetFloat("_springStrength", springStrength);
        forceShader.SetFloat("_repulsionStrength", repulsionStrength);
        forceShader.SetFloat("_gravityStrength", gravityStrength);

        forceShader.SetInt("_nodesLength", gpuNodes.Length);
        forceShader.SetInt("_linksLength", gpuLinks.Count);
    }

    void ReleaseBuffers()
    {
        nodesBuffer?.Release(); nodesBuffer = null;
        linksBuffer?.Release(); linksBuffer = null;
        forcesBuffer?.Release(); forcesBuffer = null;
    }

    void Update()
    {
        if (forceShader == null || nodesBuffer == null || filter) return;

        // Refresh node positions into GPU buffer (mass stays constant)
        var gpuNodes = new GpuNode[nodeList.Count];
        for (int i = 0; i < nodeList.Count; i++)
        {
            // read back mass from last sent data would be nicer, but this is fine:
            float degree01 = NormalizeLog(minDegree, maxDegree, nodeList[i].degree);
            float mass = Mathf.Lerp(minMass, maxMass, degree01);

            gpuNodes[i] = new GpuNode
            {
                position = nodeList[i].transform.localPosition,
                mass = mass
            };
        }
        nodesBuffer.SetData(gpuNodes);

        forceShader.SetFloat("_springStrength", springStrength);
        forceShader.SetFloat("_repulsionStrength", repulsionStrength);
        forceShader.SetFloat("_gravityStrength", gravityStrength);

        int groups = Mathf.CeilToInt(nodeList.Count / 64f);
        forceShader.Dispatch(kernel, groups, 1, 1);

        // Pull forces back and integrate on CPU
        var forces = new Vector3[nodeList.Count];
        forcesBuffer.GetData(forces);

        for (int i = 0; i < nodeList.Count; i++)
        {
            velocities[i] = velocities[i] * damping + forces[i] * timeStep;
            var newClampedPos = Vector3.ClampMagnitude(new Vector3(velocities[i].x, velocities[i].y, threeD ? velocities[i].z + nodesMaxDistance/2 : 0f), nodesMaxDistance);
            if (!nodeList[i].GetComponent<NodeHandler>().IsDragging)
                nodeList[i].transform.localPosition = newClampedPos;

        }
    }

    float NormalizeLog(float inMin, float inMax, float v)
    {
        const float eps = 1e-6f;
        inMin = Mathf.Max(inMin, eps);
        inMax = Mathf.Max(inMax, eps);
        v = Mathf.Max(v, eps);

        float t = Mathf.InverseLerp(Mathf.Log(inMin), Mathf.Log(inMax), Mathf.Log(v));
        return Mathf.Clamp01(t);
    }

    float MapLogRange(float inMin, float inMax, float v, float outMin, float outMax)
    {
        float t = NormalizeLog(inMin, inMax, v);
        return Mathf.Lerp(outMin, outMax, t);
    }

    static readonly int Degree01Id = Shader.PropertyToID("_Degree01");

    void SetNodeShaderDegree(NodeView node, float degree01)
    {
        // If your Node prefab uses RayMarchingShape, you can add a float param on its material.
        // This tries Renderer first; for UI RawImage you may need to set raw.material.
        var rend = node.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            var mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(mpb);
            mpb.SetFloat(Degree01Id, degree01);
            rend.SetPropertyBlock(mpb);
        }
    }

    public void mergeDiagram(DiagramDtos.ForceDiagramSource source)
    {
        var merged = diagramSource;

        // Merge nodes
        var nodeByName = merged.nodes.ToDictionary(n => n.name, n => n);

        int i = merged.nodes.Count;
        foreach (var n in source.nodes)
        {
            if (nodeByName.TryGetValue(n.name, out var existingNode))
            {
                // Node already exists -> add degree (and optionally other fields)
                existingNode.degree += n.degree;

            }
            else
            {
                // New node -> add it
                i++;
                n.id = i.ToString();
                merged.nodes.Add(n);
                nodeByName[n.name] = n;
            }
        }

        // Build lookup for existing links in merged diagram
        var linkByKey = new Dictionary<(string a, string b), DiagramDtos.Link>();
        foreach (var l in merged.links)
        {
            var key = MakeKey(l.source, l.target);
            linkByKey[key] = l;
        }

        // Merge links
        foreach (var l in source.links)
        {

            var key = MakeKey(l.source, l.target);

            if (linkByKey.TryGetValue(key, out var existing))
            {
                existing.weight += l.weight;
            }
            else
            {
                merged.links.Add(l);
                linkByKey[key] = l;
            }
        }

        diagramSource = merged;
        loadDiagram();
    }

    private static (string a, string b) MakeKey(string s, string t)
    {
        // canonicalize order so (A,B) and (B,A) are treated the same
        return string.CompareOrdinal(s, t) <= 0 ? (s, t) : (t, s);
    }

    public void setSourceDiagram(DiagramDtos.ForceDiagramSource source)
    {
        diagramSource = source.CreateCopy();
        loadDiagram();

    }
    public DiagramDtos.ForceDiagramSource getSourceDiagram()
    {
        return diagramSource;
    }

    public void switchAxis(bool state)
    {
        this.threeD = state;
        if (threeD)
        {
            // maybe change one node dragging to true then switch it?
        }
            nodeList[0].transform.localPosition = Vector3.zero; // update
    }

    public void setAruco(GameObject aruco)
    {
        this.Aruco = aruco;
    }

    public void changeNodesColor(bool id, bool innerCommunity)
    {
            for (int i = 0; i < transform.GetChild(0).childCount; i++)
            {
                var node = transform.GetChild(0).GetChild(i).GetComponent<NodeView>();
                if (id)
                {
                    node.changeColortoID();
                }
                else
                {
                    if (innerCommunity)
                    {
                        node.changeColortoCommunity(true);
                    }
                else
                    node.changeColortoCommunity(false);
                }
            }

    }

    public void changeNodesMat(int matnr)
    {
        for (int i = 0; i < transform.GetChild(0).childCount; i++)
        {
            var node = transform.GetChild(0).GetChild(i).GetComponent<NodeView>();
            node.changeMat(matnr);

        }

    }

    public void changeNodesSize(bool same)
    {
        for (int i = 0; i < transform.GetChild(0).childCount; i++)
        {
            var node = transform.GetChild(0).GetChild(i).GetComponent<NodeView>();
            node.resetSize(same);
        }
    }

    public void changeEdgesSize(bool same)
    {
        for (int i = 0; i < transform.GetChild(1).childCount; i++)
        {
            var edge = transform.GetChild(1).GetChild(i).GetComponent<LinkView>();
            edge.resetSize(same);
        }
    }

    public void filtering(bool state)
    {
        if (state)
            this.filter = true;
        else // reset
        {
            //foreach (var node in nodeList)
            //{
            //    node.GetComponent<NodeHandler>().filterSelectDeselect(false);
            //}
            applyDiscardFilter(false);
        }

    }

    public void applyDiscardFilter(bool apply)
    {
        if (apply)
        {
            foreach(var node in nodeList)
            {
                var handler = node.GetComponent<NodeHandler>();
                if (handler != null && handler.filter)
                {
                    node.GetComponent<MeshRenderer>().material.color = new Color(0f, 0f, 0f, 0.0f); // transparent

                    filteredNodes.Add(handler);
                }
            }

            foreach(var link in linkList)
            {
                                        if (filteredNodes.Contains(link.sourceNode.GetComponent<NodeHandler>()) || filteredNodes.Contains(link.targetNode.GetComponent<NodeHandler>()))
                {
                    link.GetComponent<LineRenderer>().material.color = new Color(0f, 0f, 0f, 0.0f); // transparent
                }

            }
        }
        else
        {
            foreach(var handler in filteredNodes)
            {
                if (handler != null && handler.gameObject != null)
                {
                    handler.GetComponent<MeshRenderer>().material.color = new Color(1f, 1f, 1f, 1.0f); // transparent
                    handler.GetComponent<MeshRenderer>().material = handler.GetComponent<NodeView>().materials[0];
                }
            }

            foreach (var link in linkList)
            {
                if (filteredNodes.Contains(link.sourceNode.GetComponent<NodeHandler>()) || filteredNodes.Contains(link.targetNode.GetComponent<NodeHandler>()))
                {
                    link.GetComponent<LineRenderer>().material.color = Color.gray;
                }

            }

            filteredNodes.Clear();
        }
            this.filter = false;
    }

    // ---- Edge filter by character (voice: "show only Hermione's edges") ----

    public bool HasNode(string nodeName) => nameToNode.ContainsKey(nodeName);

    /// <summary>Hides every link that does not touch the given node. Returns false if this layer has no such node.</summary>
    public bool ShowOnlyEdgesOf(string nodeName)
    {
        if (!nameToNode.ContainsKey(nodeName)) return false;

        foreach (var link in linkList)
        {
            if (link == null) continue;
            bool touches = link.sourceNode != null && link.sourceNode.name == nodeName
                        || link.targetNode != null && link.targetNode.name == nodeName;
            link.gameObject.SetActive(touches);
        }
        return true;
    }

    public void ShowAllEdges()
    {
        foreach (var link in linkList)
        {
            if (link != null) link.gameObject.SetActive(true);
        }
    }

}
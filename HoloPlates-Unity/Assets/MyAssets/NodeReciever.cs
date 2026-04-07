using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.WebSockets;
using UnityEngine;


public class NodeReciever : MonoBehaviour
{
    [System.Serializable]
    public class Node
    {
        public string id;
        public float x;
        public float y;
        public int community;
        public float betweeness;
        public float degree;
    }

    [System.Serializable]
    public class Edge
    {
        public string source;
        public string target;
        public string weight;
    }

    // making 2 different classes for edgeData and nodeData because JsonUtility does not support parsing 2 lists in one message
    [System.Serializable]
    public class NodesData
    {
        public string type;
        public List<Node> nodes;
    }

    [System.Serializable]
    public class EdgesData
    {
        public string type;
        public List<Edge> edges;
    }

    [System.Serializable]
    public class NodesInfoData
    {
        public List<NodesInfo> nodesData;
    }

    [System.Serializable]
    public class NodesInfo
    {
        public float degree;
        public float betweeness;
        public int community;
        public string id;
    }

    public delegate void ReceiveAction(string message);
    public event ReceiveAction OnReceived;
    NodeMaker nodeMaker;

    //

    private ClientWebSocket webSocket = null;

    [SerializeField]
    private string url = "localhost:8080";

    [SerializeField]
    NodesInfoData nodesInfoData;


    Color[] colors = new Color[14]; 
    void loadGraphData()
    {
        string path = Path.Combine(Application.streamingAssetsPath, "graphData.json");
        if (File.Exists(path))
        {
            string json = File.ReadAllText(path);
            nodesInfoData = JsonUtility.FromJson<NodesInfoData>(json);
            foreach (NodesInfo node in nodesInfoData.nodesData)
            Debug.Log("Degree: " + node.degree + ", Betweeness: " + node.betweeness);
        }
        else
        {
            Debug.LogError("File not found at " + path);
        }
    }

    void loadColors()
    {
        string[] colorsHex = {
          "#1F77B4",
          "#FF7F0E",
          "#2CA02C",
          "#D62728",
          "#9467BD",
          "#8C564B",
          "#E377C2",
          "#7F7F7F",
          "#BCBD22",
          "#17BECF",
          "#8DD3C7",
          "#FFFFB3",
          "#BEBADA",
          "#FB8072"
        };
        for (int i = 0; i < colorsHex.Length; i++)
        {
            Color color;
            ColorUtility.TryParseHtmlString(colorsHex[i], out color);
            colors[i] = color;
        }
    }

    void Start()
    {
        loadColors();
        loadGraphData();
        Task connect = Connect(url);
        nodeMaker = GetComponent<NodeMaker>();
    }

    void OnDestroy()
    {
        if (webSocket != null)
            webSocket.Dispose();

        Debug.Log("WebSocket closed.");
    }

    //

    public async Task Connect(string uri)
    {

        try
        {
            webSocket = new ClientWebSocket();
            await webSocket.ConnectAsync(new Uri(uri), CancellationToken.None);

            Debug.Log(webSocket.State);

            await Send("Im Unity");
            await Receive();

        }
        catch (Exception ex)
        {
            Debug.Log(ex);
        }

    }

    private async Task Send(string message)
    {
        var encoded = Encoding.UTF8.GetBytes(message);
        var buffer = new ArraySegment<Byte>(encoded, 0, encoded.Length);

        await webSocket.SendAsync(buffer, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private async Task Receive()
    {

        ArraySegment<Byte> buffer = new ArraySegment<byte>(new Byte[8192]);

        while (webSocket.State == WebSocketState.Open)
        {

            WebSocketReceiveResult result = null;

            using (var ms = new MemoryStream())
            {
                do
                {
                    result = await webSocket.ReceiveAsync(buffer, CancellationToken.None);
                    ms.Write(buffer.Array, buffer.Offset, result.Count);
                }
                while (!result.EndOfMessage);

                ms.Seek(0, SeekOrigin.Begin);

                using (var reader = new StreamReader(ms, Encoding.UTF8))
                {
                    string message = reader.ReadToEnd();

                    if (message.Contains("nodes"))
                    {
                        // clean canvas each time recieve nodes
                        foreach (Transform child in nodeMaker.canvas.transform)
                        {
                            Destroy(child.gameObject);
                        }
                        NodesData data = JsonUtility.FromJson<NodesData>(message);
                        foreach (var node in data.nodes)
                        {
                            Debug.Log($"ID: {node.id}, X: {node.x}, Y: {node.y}");
                            
                            nodeMaker.createNode(node, colors[node.community - 1]);
                        }

                    }
                    else if (message.Contains("edges"))
                    {
                        EdgesData data = JsonUtility.FromJson<EdgesData>(message);
                        foreach (var edge in data.edges)
                        {
                            Transform source = null;
                            Transform target = null;
                            foreach (Transform child in nodeMaker.canvas.transform)
                            {
                                if (child.name == edge.source)
                                {
                                    source = child;
                                }
                                else if (child.name == edge.target)
                                {
                                    target = child;
                                }
                            }
                            nodeMaker.createEdge(new Transform[] { source, target });
                            Debug.Log($"Source: {edge.source}, Target: {edge.target}, Weight: {edge.weight}");
                        }
                    }
                    // json stuff
                    // {"type":"nodes","nodes":[{ "id":"18","x":7.0710678118654755,"y":0},{ "id":"3","x":-9.03088751750192,"y":8.273032735715967}]}
                    // {"type":"edges","nodes":null,"edges":[{"source":"18","target":"3","weight":41}]}

                    if (OnReceived != null) OnReceived(message);
                }
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None);
                }
            }
        }

    }

}
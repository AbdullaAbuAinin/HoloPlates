using Microsoft.MixedReality.OpenXR;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Unity.XR.CoreUtils
{
    public class PoseReciever : MonoBehaviour
    {
        [Header("Camera intrinsics tuning")]
        public bool updateCY = false;
        [Range(300f, 500f)] public float cyAtMin = 367.6f;
        [Range(100f, 400f)] public float cyAtMax = 287f;
        [Range(100f, 650f)] public float cxAtMin = 633.781258f;
        [Range(650f, 999f)] public float cxAtMax = 633.781258f;

        [Header("Tracked objects")]
        public GameObject[] arucos;
        public GameObject cameraOffset;
        public GameObject streamingCamera;
        public GameObject onTop; // last applied marker on main thread

        [Header("Debug/UI")]
        public RawImage frame;
        public Camera recordingCamera;
        public Vector3 editingVec = Vector3.zero;

        [Header("Networking")]
        [SerializeField] private string url = "ws://localhost:8080";
        [SerializeField] private Camera recordingCam;

        [Header("Performance")]
        [Tooltip("Maximum number of pose messages applied to Unity objects each frame.")]
        [SerializeField] private int maxPoseUpdatesPerFrame = 12;

        [Tooltip("If multiple pose messages exist for the same marker in one frame, keep only the newest.")]
        [SerializeField] private bool coalesceSameMarkerWithinFrame = true;

        private ClientWebSocket webSocket;
        private CancellationTokenSource cancellationTokenSource;
        private Task receiveTask;

        private HoloLensCalibratedCamera cameraCalibratedCamera;
        public Matrix4x4 TransformUnityCamera { get; private set; }

        private bool alligned = true;

        [System.Serializable]
        public class PoseData
        {
            public string type;
            public int id;
            public List<float> tvec;
            public List<float> rvec;
            public float[] cameraMatrix;
        }

        public delegate void ReceiveAction(string message);
        public event ReceiveAction OnReceived;

        private struct PendingPoseMessage
        {
            public string rawMessage;
            public PoseData pose;
        }

        // Thread-safe queue. Background receive thread writes here, Unity main thread drains in Update().
        private readonly ConcurrentQueue<PendingPoseMessage> pendingMessages = new();

        public void startRecieving()
        {
            if (receiveTask != null && !receiveTask.IsCompleted)
            {
                Debug.LogWarning("PoseReciever is already running.");
                return;
            }

            cancellationTokenSource = new CancellationTokenSource();
            cameraCalibratedCamera = recordingCam != null
                ? recordingCam.GetComponent<HoloLensCalibratedCamera>()
                : null;

            receiveTask = Task.Run(() => ConnectOnBackground(url, cancellationTokenSource.Token));
        }

        // -------------------------------------------------------------------
        //  Networking � runs entirely on a background / thread-pool thread
        // -------------------------------------------------------------------

        private async Task ConnectOnBackground(string uri, CancellationToken token)
        {
            try
            {
                webSocket = new ClientWebSocket();
                await webSocket.ConnectAsync(new Uri(uri), token).ConfigureAwait(false);

                Debug.Log($"WebSocket connected: {webSocket.State}");

                await Send("Im Unity", token).ConfigureAwait(false);
                await Receive(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Debug.Log("PoseReciever connection cancelled.");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private async Task Send(string message, CancellationToken token)
        {
            if (webSocket == null || webSocket.State != WebSocketState.Open)
                return;

            byte[] encoded = Encoding.UTF8.GetBytes(message);
            var buffer = new ArraySegment<byte>(encoded, 0, encoded.Length);

            await webSocket.SendAsync(buffer, WebSocketMessageType.Text, true, token)
                .ConfigureAwait(false);
        }

        private async Task Receive(CancellationToken token)
        {
            ArraySegment<byte> buffer = new(new byte[8192]);

            while (webSocket != null &&
                   webSocket.State == WebSocketState.Open &&
                   !token.IsCancellationRequested)
            {
                WebSocketReceiveResult result = null;

                using (var ms = new MemoryStream())
                {
                    do
                    {
                        result = await webSocket.ReceiveAsync(buffer, token)
                            .ConfigureAwait(false);

                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            await webSocket.CloseAsync(
                                WebSocketCloseStatus.NormalClosure,
                                string.Empty,
                                token).ConfigureAwait(false);
                            return;
                        }

                        ms.Write(buffer.Array, buffer.Offset, result.Count);
                    }
                    while (!result.EndOfMessage && !token.IsCancellationRequested);

                    ms.Seek(0, SeekOrigin.Begin);

                    if (result.MessageType != WebSocketMessageType.Text)
                        continue;

                    using var reader = new StreamReader(ms, Encoding.UTF8);
                    string message = reader.ReadToEnd();

                    // Parse on background thread � thread-safe, no Unity API calls
                    PoseData data = null;
                    try
                    {
                        data = ParsePoseData(message);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"Failed to parse pose json: {ex.Message}");
                    }

                    if (data == null)
                        continue;

                    pendingMessages.Enqueue(new PendingPoseMessage
                    {
                        rawMessage = message,
                        pose = data
                    });
                }
            }
        }

        // -------------------------------------------------------------------
        //  Thread-safe JSON parser (replaces JsonUtility which is main-thread only)
        // -------------------------------------------------------------------

        private static PoseData ParsePoseData(string json)
        {
            if (string.IsNullOrEmpty(json))
                return null;

            var data = new PoseData();
            data.type = ExtractString(json, "type");
            data.id = ExtractInt(json, "id");
            data.tvec = ExtractFloatList(json, "tvec");
            data.rvec = ExtractFloatList(json, "rvec");

            var camList = ExtractFloatList(json, "cameraMatrix");
            data.cameraMatrix = camList?.ToArray();

            return data;
        }

        private static string ExtractString(string json, string key)
        {
            string pattern = $"\"{key}\"";
            int idx = json.IndexOf(pattern, StringComparison.Ordinal);
            if (idx < 0) return null;

            int colon = json.IndexOf(':', idx + pattern.Length);
            if (colon < 0) return null;

            int quote1 = json.IndexOf('"', colon + 1);
            if (quote1 < 0) return null;

            int quote2 = json.IndexOf('"', quote1 + 1);
            if (quote2 < 0) return null;

            return json.Substring(quote1 + 1, quote2 - quote1 - 1);
        }

        private static int ExtractInt(string json, string key)
        {
            string pattern = $"\"{key}\"";
            int idx = json.IndexOf(pattern, StringComparison.Ordinal);
            if (idx < 0) return -1;

            int colon = json.IndexOf(':', idx + pattern.Length);
            if (colon < 0) return -1;

            int start = colon + 1;
            while (start < json.Length && (json[start] == ' ' || json[start] == '\t'))
                start++;

            int end = start;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '-'))
                end++;

            if (end == start) return -1;

            return int.TryParse(json.Substring(start, end - start), out int val) ? val : -1;
        }

        private static List<float> ExtractFloatList(string json, string key)
        {
            string pattern = $"\"{key}\"";
            int idx = json.IndexOf(pattern, StringComparison.Ordinal);
            if (idx < 0) return null;

            int open = json.IndexOf('[', idx);
            if (open < 0) return null;

            int close = json.IndexOf(']', open);
            if (close < 0) return null;

            string inner = json.Substring(open + 1, close - open - 1);
            var parts = inner.Split(',');
            var result = new List<float>(parts.Length);

            foreach (var part in parts)
            {
                string trimmed = part.Trim();
                if (trimmed.Length > 0 &&
                    float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                {
                    result.Add(f);
                }
            }

            return result.Count > 0 ? result : null;
        }

        // -------------------------------------------------------------------
        //  Main-thread Update � drains the queue and applies poses
        // -------------------------------------------------------------------

        private void Update()
        {
            ApplyPendingMessagesOnMainThread();
        }

        private void ApplyPendingMessagesOnMainThread()
        {
            if (coalesceSameMarkerWithinFrame)
            {
                var newestPerMarker = new Dictionary<int, PendingPoseMessage>();
                int drained = 0;

                while (drained < maxPoseUpdatesPerFrame && pendingMessages.TryDequeue(out var msg))
                {
                    newestPerMarker[msg.pose.id] = msg;
                    drained++;
                }

                foreach (var kvp in newestPerMarker)
                {
                    ApplyPose(kvp.Value.pose, kvp.Value.rawMessage);
                }
            }
            else
            {
                int processed = 0;
                while (processed < maxPoseUpdatesPerFrame && pendingMessages.TryDequeue(out var msg))
                {
                    ApplyPose(msg.pose, msg.rawMessage);
                    processed++;
                }
            }
        }

        private void ApplyPose(PoseData data, string rawMessage)
        {
            if (data == null)
                return;

            if (!IsValidPose(data))
                return;

            // Keep your one-time alignment on the Unity thread.
            if (!alligned && Camera.main != null && cameraOffset != null)
            {
                Vector3 currentcameraPos = Camera.main.transform.localPosition;
                Vector3 currentcameraRot = Camera.main.transform.localEulerAngles;

                Quaternion qt = Quaternion.Euler(currentcameraRot * -1f);
                cameraOffset.transform.SetLocalPositionAndRotation(currentcameraPos * -1f, qt);

                var xrOrigin = cameraOffset.GetComponent<XROrigin>();
                if (xrOrigin != null)
                    xrOrigin.CameraYOffset = currentcameraPos.y * -1f;

                alligned = true;
            }

            // using recordingCam CameraToWorldMatrix with smoothing 
            var cameraToWorldUnity = recordingCam.cameraToWorldMatrix;

            TransformUnityCamera = ArUcoUtils.GetTransformInUnityCamera(
                new Vector3(data.tvec[0], data.tvec[1], data.tvec[2]),
                ArUcoUtils.RotationQuatFromRodrigues(
                    new Vector3(data.rvec[0], data.rvec[1], data.rvec[2]))
            );

            var transformUnityWorld = cameraToWorldUnity * TransformUnityCamera;

            Vector3 targetPos = ArUcoUtils.ExtractTranslationFromMatrix(ref transformUnityWorld);
            Quaternion targetRot = ArUcoUtils.ExtractRotationFromMatrix(ref transformUnityWorld);

            if (data.id == 10)
            {
                if (streamingCamera != null)
                {
                    streamingCamera.transform.position = targetPos;
                    streamingCamera.transform.rotation = targetRot;
                }

                if (OnReceived != null)
                    OnReceived(rawMessage);

                return;
            }

            if (data.id < 0 || arucos == null || data.id >= arucos.Length)
                return;

            if (updateCY && cameraCalibratedCamera != null)
                UpdateStreamingCameraPointFromZ(data.tvec[2]);

            GameObject aruco = arucos[data.id];
            if (aruco == null)
                return;

            // A plate merged by voice stays merged while its marker is still visible ("split" voice command restores it)
            if (!aruco.activeSelf)
            {
                var handler = aruco.GetComponent<ArucoHandler>();
                if (handler != null && handler.keepMerged)
                    return;
            }

            onTop = aruco;

            // If this object had previously been merged/disabled, restore it on main thread.
            if (!aruco.activeSelf)
            {
                RestoreMergedAruco(aruco);
            }

            var arGameObject = aruco.GetComponent<ARGameObject>();
            if (arGameObject != null)
            {
                arGameObject.SetMatrix4x4(transformUnityWorld);
            }

            if (OnReceived != null)
                OnReceived(rawMessage);
        }

        public void RestoreMergedAruco(GameObject aruco)
        {
            var restoredHandler = aruco.GetComponent<ArucoHandler>();
            if (restoredHandler != null)
                restoredHandler.keepMerged = false;

            Transform parent = aruco.transform.parent;
            if (parent == null)
            {
                aruco.SetActive(true);
                return;
            }

            var clones = parent.Cast<Transform>()
                .Where(child => child.GetComponent<DiagramHandler>() != null)
                .ToArray();

            var parentHandler = parent.GetComponent<ArucoHandler>();
            foreach (var clone in clones)
            {
                var diagram = clone.GetComponent<DiagramHandler>();
                if (diagram != null && string.IsNullOrEmpty(diagram.fileName))
                {
                    parentHandler.density.SetText($"Density: {diagram.density:F2}");
                    Destroy(clone.gameObject);
                }
            }

            if (parentHandler != null && parent.childCount > 4)
            {
                var fallbackDiagram = parent.GetChild(4).GetComponent<DiagramHandler>();
                if (fallbackDiagram != null)
                {
                    parentHandler.forceDiagram = fallbackDiagram;
                    fallbackDiagram.gameObject.SetActive(true);

                    if (fallbackDiagram.matrix != null)
                        fallbackDiagram.matrix.generateMatrix();

                    parentHandler.resetText();
                    fallbackDiagram.resetPosition();
                }
                Transform nodes = parentHandler.forceDiagram.transform.GetChild(0);
                for (int i = 0; i < nodes.childCount; i++)
                {
                    var shape = nodes.GetChild(i).GetComponent<RayMarchingShape>();
                    if (shape != null)
                        shape.setBlendStrength(0f);
                }
            }

            aruco.SetActive(true);
            aruco.transform.SetParent(null, true);
        }

        // -------------------------------------------------------------------
        //  Helpers
        // -------------------------------------------------------------------

        private bool IsValidPose(PoseData data)
        {
            if (data == null)
                return false;

            if (data.tvec == null || data.rvec == null)
                return false;

            if (data.tvec.Count < 3 || data.rvec.Count < 3)
                return false;

            return true;
        }

        private void UpdateStreamingCameraPointFromZ(float z)
        {
            float zMin = 0.25f;
            float zMax = 1.5f;

            float t = Mathf.InverseLerp(zMin, zMax, z);

            cameraCalibratedCamera.cx = Mathf.Lerp(cxAtMin, cxAtMax, t);
            cameraCalibratedCamera.cy = Mathf.Lerp(cyAtMin, cyAtMax, t);
            cameraCalibratedCamera.ApplyIntrinsics();
        }

        private static Matrix4x4 ToMatrix4x4(float[] a)
        {
            var m = new Matrix4x4();
            m.m00 = a[0]; m.m01 = a[1]; m.m02 = a[2]; m.m03 = a[3];
            m.m10 = a[4]; m.m11 = a[5]; m.m12 = a[6]; m.m13 = a[7];
            m.m20 = a[8]; m.m21 = a[9]; m.m22 = a[10]; m.m23 = a[11];
            m.m30 = a[12]; m.m31 = a[13]; m.m32 = a[14]; m.m33 = a[15];
            return m;
        }

        public Vector3 MarkerWorldPosition(Camera cam, Vector3 tvec)
        {
            Vector3 camSpacePos = new Vector3(
                tvec.x - editingVec.x,
                -tvec.y - editingVec.y,
                tvec.z - editingVec.z
            );

            return cam.transform.TransformPoint(camSpacePos);
        }

        public Vector3 MarkerWorldRotation(Camera cam, Vector3 axisCv)
        {
            return cam.transform.rotation.eulerAngles + axisCv;
        }

        private Matrix4x4 GetViewToUnityTransform(Matrix4x4 cameraToUnity)
        {
            var viewToCamera = Matrix4x4.identity;
            //var viewToCamera = Camera.main.worldToCameraMatrix;

            var viewToUnityWinRT = viewToCamera * cameraToUnity;
            var viewToUnity = Matrix4x4.Transpose(viewToUnityWinRT);
            viewToUnity.m20 *= -1.0f;
            viewToUnity.m21 *= -1.0f;
            viewToUnity.m22 *= -1.0f;
            viewToUnity.m23 *= -1.0f;

            return viewToUnity;
        }

        // -------------------------------------------------------------------
        //  Cleanup
        // -------------------------------------------------------------------

        private async void OnDestroy()
        {
            try
            {
                if (cancellationTokenSource != null && !cancellationTokenSource.IsCancellationRequested)
                    cancellationTokenSource.Cancel();

                if (webSocket != null)
                {
                    if (webSocket.State == WebSocketState.Open ||
                        webSocket.State == WebSocketState.CloseReceived)
                    {
                        await webSocket.CloseAsync(
                            WebSocketCloseStatus.NormalClosure,
                            "PoseReciever destroyed",
                            CancellationToken.None);
                    }

                    webSocket.Dispose();
                    webSocket = null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"PoseReciever OnDestroy cleanup issue: {ex.Message}");
            }

            Debug.Log("WebSocket closed.");
        }
    }
}
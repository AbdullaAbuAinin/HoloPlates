using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>
/// Works with HoloPlates-Core/calibrate_delay.py. Streams this camera's yaw while the delay is
/// measured, then applies the correction to the DelayedFollowPose on this object. The calibrated
/// value is saved between Play Mode sessions.
/// </summary>
[RequireComponent(typeof(DelayedFollowPose))]
public class DelayCalibrationReceiver : MonoBehaviour
{
    private const string SavedDelayKey = "HoloPlates.DelayedFollowPose.delaySeconds";

    // DelayedFollowPose only keeps one second of pose history.
    private const float MaxDelaySeconds = 0.95f;

    // Stops streaming if the calibration script closes without saying so.
    private const float MaxPoseStreamSeconds = 60f;

    [SerializeField] private int port = 50001;

    [Tooltip("Start from the last calibrated delay instead of the value set on DelayedFollowPose.")]
    [SerializeField] private bool restoreSavedDelay = true;

    [Serializable]
    private class Request
    {
        public string type = "";
        public float deltaSeconds = 0f;
    }

    [Serializable]
    private class Reply
    {
        public string type = "delay";
        public float delaySeconds;
        public bool clamped;
    }

    [Serializable]
    private class PoseSample
    {
        public string type = "pose";
        public float yaw;
    }

    private readonly ConcurrentQueue<(string json, IPEndPoint sender)> requests = new();

    private DelayedFollowPose follow;
    private UdpClient socket;
    private Thread receiveThread;
    private volatile bool running;

    private Coroutine poseStream;
    private IPEndPoint poseStreamTarget;
    private float poseStreamEndTime;

    private void Awake()
    {
        follow = GetComponent<DelayedFollowPose>();

        if (restoreSavedDelay && PlayerPrefs.HasKey(SavedDelayKey))
            follow.delaySeconds = Mathf.Clamp(PlayerPrefs.GetFloat(SavedDelayKey), 0f, MaxDelaySeconds);
    }

    private void OnEnable()
    {
        try
        {
            socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        }
        catch (SocketException ex)
        {
            Debug.LogError($"DelayCalibrationReceiver couldn't open port {port}: {ex.Message}");
            enabled = false;
            return;
        }

        running = true;
        receiveThread = new Thread(ReceiveLoop) { IsBackground = true };
        receiveThread.Start();
        poseStream = StartCoroutine(StreamPose());
    }

    private void OnDisable()
    {
        if (poseStream != null)
            StopCoroutine(poseStream);
        poseStream = null;
        poseStreamTarget = null;

        running = false;
        socket?.Close();
        socket = null;

        if (receiveThread != null && receiveThread.IsAlive)
            receiveThread.Join(200);
        receiveThread = null;
    }

    private void ReceiveLoop()
    {
        UdpClient client = socket;
        while (running)
        {
            try
            {
                var sender = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = client.Receive(ref sender);
                requests.Enqueue((Encoding.UTF8.GetString(data), sender));
            }
            catch (SocketException)
            {
                // Windows reports a closed calibration script here; keep listening.
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private void Update()
    {
        while (requests.TryDequeue(out var item))
            HandleRequest(item.json, item.sender);
    }

    // Sends after rendering so the timing matches when this camera's image is produced.
    private IEnumerator StreamPose()
    {
        var endOfFrame = new WaitForEndOfFrame();
        while (true)
        {
            yield return endOfFrame;

            if (poseStreamTarget == null)
                continue;

            if (Time.unscaledTime > poseStreamEndTime)
            {
                poseStreamTarget = null;
                continue;
            }

            Vector3 forward = transform.forward;
            Send(new PoseSample { yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg }, poseStreamTarget);
        }
    }

    private void HandleRequest(string json, IPEndPoint sender)
    {
        Request request;
        try
        {
            request = JsonUtility.FromJson<Request>(json);
        }
        catch (ArgumentException)
        {
            Debug.LogWarning($"DelayCalibrationReceiver ignored an invalid message: {json}");
            return;
        }

        if (request == null)
            return;

        bool clamped = false;
        switch (request.type)
        {
            case "delay_query":
                break;
            case "delay_adjust":
                clamped = ApplyCorrection(request.deltaSeconds);
                break;
            case "pose_stream_start":
                poseStreamTarget = sender;
                poseStreamEndTime = Time.unscaledTime + MaxPoseStreamSeconds;
                break;
            case "pose_stream_stop":
                poseStreamTarget = null;
                break;
            default:
                return;
        }

        Send(new Reply { delaySeconds = follow.delaySeconds, clamped = clamped }, sender);
    }

    private bool ApplyCorrection(float deltaSeconds)
    {
        float requested = follow.delaySeconds + deltaSeconds;
        follow.delaySeconds = Mathf.Clamp(requested, 0f, MaxDelaySeconds);

        PlayerPrefs.SetFloat(SavedDelayKey, follow.delaySeconds);
        PlayerPrefs.Save();

        Debug.Log($"DelayedFollowPose delaySeconds set to {follow.delaySeconds:F3}");
        return !Mathf.Approximately(requested, follow.delaySeconds);
    }

    private void Send(object message, IPEndPoint target)
    {
        byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(message));
        try
        {
            socket?.Send(data, data.Length, target);
        }
        catch (SocketException ex)
        {
            Debug.LogWarning($"DelayCalibrationReceiver couldn't send: {ex.Message}");
        }
    }
}

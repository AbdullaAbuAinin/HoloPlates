using UnityEngine;
using System;
using System.Net.Sockets;
using System.Threading;
using System.Collections.Concurrent;

public class HL2CamStreamer : MonoBehaviour
{
    public string host = "192.168.137.1";
    public int port = 9999;
    public int reqWidth = 640;
    public int reqHeight = 360;
    public int reqFps = 15; // start lower first

    WebCamTexture cam;
    Color32[] pixels;
    int camW, camH;

    TcpClient client;
    NetworkStream stream;
    Thread sendThread;
    volatile bool running;

    ConcurrentQueue<byte[]> queue = new ConcurrentQueue<byte[]>();
    float nextGrab;

    void Start()
    {
        cam = new WebCamTexture(reqWidth, reqHeight, reqFps);
        cam.Play();

        running = true;
        sendThread = new Thread(SenderLoop);
        sendThread.IsBackground = true;
        sendThread.Start();
    }

    void Update()
    {
        if (!cam.didUpdateThisFrame) return;
        if (cam.width < 16 || cam.height < 16) return;
        if (Time.time < nextGrab) return;
        nextGrab = Time.time + 1f / reqFps;

        if (camW != cam.width || camH != cam.height || pixels == null)
        {
            camW = cam.width;
            camH = cam.height;
            pixels = new Color32[camW * camH];
            Debug.Log($"Cam: {camW}x{camH}");
        }

        cam.GetPixels32(pixels);

        var tex = new Texture2D(camW, camH, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply(false);

        byte[] jpg = tex.EncodeToJPG(45);
        Destroy(tex);

        // keep only newest frame
        while (queue.Count > 1) queue.TryDequeue(out _);
        queue.Enqueue(jpg);
    }

    void SenderLoop()
    {
        try
        {
            client = new TcpClient();
            client.Connect(host, port);
            stream = client.GetStream();

            while (running)
            {
                if (!queue.TryDequeue(out var jpg))
                {
                    Thread.Sleep(1);
                    continue;
                }

                byte[] len = BitConverter.GetBytes(jpg.Length);
                stream.Write(len, 0, 4);
                stream.Write(jpg, 0, jpg.Length);
            }
        }
        catch (Exception e)
        {
            Debug.LogError("Streamer: " + e.Message);
        }
    }

    void OnApplicationQuit()
    {
        running = false;
        cam?.Stop();
        stream?.Close();
        client?.Close();
        if (sendThread != null && sendThread.IsAlive) sendThread.Join(200);
    }
}
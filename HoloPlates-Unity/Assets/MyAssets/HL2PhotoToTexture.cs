using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Windows.WebCam;

public class HL2PhotoToTexture : MonoBehaviour
{
    public Renderer targetRenderer; // e.g., a Quad in your scene
    private PhotoCapture photoCaptureObject;
    private Texture2D targetTexture;

    void Start()
    {
        Resolution cameraRes = PhotoCapture.SupportedResolutions
            .OrderByDescending(r => r.width * r.height).First();

        targetTexture = new Texture2D(cameraRes.width, cameraRes.height, TextureFormat.BGRA32, false);
        targetRenderer.material.mainTexture = targetTexture;

        PhotoCapture.CreateAsync(false, OnPhotoCaptureCreated);
    }

    void OnPhotoCaptureCreated(PhotoCapture captureObject)
    {
        photoCaptureObject = captureObject;

        CameraParameters c = new CameraParameters
        {
            hologramOpacity = 0.0f,          // 0 = pure PV camera
            cameraResolutionWidth = targetTexture.width,
            cameraResolutionHeight = targetTexture.height,
            pixelFormat = CapturePixelFormat.BGRA32
        };

        photoCaptureObject.StartPhotoModeAsync(c, OnPhotoModeStarted);
    }

    void OnPhotoModeStarted(PhotoCapture.PhotoCaptureResult result)
    {
        if (!result.success) { Debug.LogError("Photo mode start failed"); return; }
        // Take one photo to memory; call again whenever you want a new frame.
        photoCaptureObject.TakePhotoAsync(OnCapturedPhotoToMemory);
    }

    void OnCapturedPhotoToMemory(PhotoCapture.PhotoCaptureResult result, PhotoCaptureFrame frame)
    {
        if (!result.success) { Debug.LogError("Photo capture failed"); return; }

        // Upload to Texture2D
        frame.UploadImageDataToTexture(targetTexture);
        targetTexture.Apply();

        // (Optional) Save to PNG in app local folder
        byte[] png = targetTexture.EncodeToPNG();
        string path = Path.Combine(Application.persistentDataPath, $"hl2_{DateTime.UtcNow:yyyyMMdd_HHmmss}.png");
        File.WriteAllBytes(path, png);
        Debug.Log("Saved: " + path);

        // Stop if you only need one; or leave photo mode open and call TakePhotoAsync again later.
        photoCaptureObject.StopPhotoModeAsync(OnStoppedPhotoMode);
    }

    void OnStoppedPhotoMode(PhotoCapture.PhotoCaptureResult result)
    {
        photoCaptureObject.Dispose();
        photoCaptureObject = null;
    }
}

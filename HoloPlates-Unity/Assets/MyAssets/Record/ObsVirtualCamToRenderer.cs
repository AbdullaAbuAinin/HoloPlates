using UnityEngine;

public class ObsVirtualCamToRenderer : MonoBehaviour
{
    public Renderer targetRenderer;
    public string preferredDeviceNameContains = "OBS";
    public int requestedWidth = 1280;
    public int requestedHeight = 720;
    public int requestedFPS = 30;

    private WebCamTexture camTex;

    void Start()
    {
        foreach (var d in WebCamTexture.devices)
            Debug.Log("Webcam device: " + d.name);

        string chosen = null;
        foreach (var d in WebCamTexture.devices)
            if (d.name.ToLower().Contains(preferredDeviceNameContains.ToLower()))
                chosen = d.name;

        if (string.IsNullOrEmpty(chosen) && WebCamTexture.devices.Length > 0)
            chosen = WebCamTexture.devices[0].name;

        if (string.IsNullOrEmpty(chosen))
        {
            Debug.LogError("No webcam devices found / OBS Virtual Camera not running.");
            return;
        }

        camTex = new WebCamTexture(chosen, requestedWidth, requestedHeight, requestedFPS);
        targetRenderer.material.mainTexture = camTex;
        camTex.Play();
    }

    void OnDisable()
    {
        if (camTex != null && camTex.isPlaying) camTex.Stop();
    }
}

using UnityEngine;
using UnityEngine.UI;

public class ObsVirtualCamToUI : MonoBehaviour
{
    public RawImage target;
    public string preferredDeviceNameContains = "OBS"; // "OBS Virtual Camera" often works
    public int requestedWidth = 1280;
    public int requestedHeight = 720;
    public int requestedFPS = 30;

    private WebCamTexture camTex;
    

    void Start()
    {
        // List devices (helpful when debugging)
        foreach (var d in WebCamTexture.devices)
            Debug.Log("Webcam device: " + d.name);

        string chosen = ChooseDeviceName();
        if (string.IsNullOrEmpty(chosen))
        {
            Debug.LogError("No webcam devices found (or OBS Virtual Camera not running).");
            return;
        }

        camTex = new WebCamTexture(chosen, requestedWidth, requestedHeight, requestedFPS);
        target.texture = camTex;
        target.material = null; // ensures it displays plainly
        camTex.Play();
    }

    string ChooseDeviceName()
    {
        var devices = WebCamTexture.devices;
        if (devices == null || devices.Length == 0) return null;

        // Prefer OBS
        foreach (var d in devices)
            if (d.name.ToLower().Contains(preferredDeviceNameContains.ToLower()))
                return d.name;

        // Fallback: first device
        return devices[0].name;
    }

    void OnDisable()
    {
        if (camTex != null && camTex.isPlaying) camTex.Stop();
    }
}

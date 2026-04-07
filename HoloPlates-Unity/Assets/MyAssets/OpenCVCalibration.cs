using UnityEngine;

public class OpenCVCalibration : MonoBehaviour
{
    public string imagePath = "C:/images/test.jpg";

    void Start()
    {
        double avgBrightness = OpenCVInterop.GetImageAverageBrightness(imagePath);
        if (avgBrightness >= 0)
        {
            Debug.Log($"Average brightness: {avgBrightness}");
        }
        else
        {
            Debug.LogError("Failed to load image or compute brightness.");
        }
    }
}

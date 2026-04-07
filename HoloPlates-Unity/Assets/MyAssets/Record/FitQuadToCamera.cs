using UnityEngine;

[ExecuteAlways]
public class FitQuadToCamera : MonoBehaviour
{
    public Camera cam;
    public float distance = 1.0f;     // distance in front of the camera
    public float extraScale = 1.0f;   // >1 if you want a tiny overscan (e.g. 1.01)

    void LateUpdate()
    {
        if (!cam) cam = Camera.main;
        if (!cam) return;

        // Keep centered in front of camera
        // If this quad is a child of the camera, use localPosition; otherwise use world positioning.
        if (transform.parent == cam.transform)
            transform.localPosition = new Vector3(0, 0, distance);
        else
            transform.position = cam.transform.position + cam.transform.forward * distance;

        transform.rotation = cam.transform.rotation;

        float height, width;

        if (cam.orthographic)
        {
            height = 2f * cam.orthographicSize;
            width = height * cam.aspect;
        }
        else
        {
            height = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            width = height * cam.aspect;
        }

        // Unity's Quad mesh is 1x1 units, so scale directly to width/height
        transform.localScale = new Vector3(width * extraScale, height * extraScale, 1f);
    }
}

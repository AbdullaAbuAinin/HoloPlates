using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class HoloLensCalibratedCamera : MonoBehaviour
{
    private Camera cam;
    private Matrix4x4 defaultProjectionMatrix;
    private bool defaultStored = false;

    [Header("Image Size")]
    public float imageWidth = 1280f;
    public float imageHeight = 720f;

    [Header("Clip Planes")]
    [Range(0.001f, 1f)] public float nearClip = 0.01f;
    [Range(1f, 500f)] public float farClip = 100f;

    [Header("Camera Matrix")]
    [Range(800f, 1400f)] public float fx = 975.656390f;
    [Range(800f, 1400f)] public float fy = 976.054687f;
    [Range(500f, 700f)] public float cx = 633.781258f;
    [Range(250f, 400f)] public float cy = 337.468676f;

    [Header("Distortion Coefficients")]
    [Range(-0.05f, 0.05f)] public float k1 = -0.002602964f;
    [Range(-0.05f, 0.05f)] public float k2 = -0.008751171f;
    [Range(-0.01f, 0.01f)] public float p1 = -0.002239826f;
    [Range(-0.01f, 0.01f)] public float p2 = -0.00005941804f;
    [Range(-0.05f, 0.05f)] public float k3 = 0.0f;

    void OnEnable()
    {
        cam = GetComponent<Camera>();
        StoreDefaultProjectionMatrix();
        ApplyIntrinsics();
    }

    void OnValidate()
    {
        if (cam == null) cam = GetComponent<Camera>();

        imageWidth = Mathf.Max(1f, imageWidth);
        imageHeight = Mathf.Max(1f, imageHeight);
        nearClip = Mathf.Max(0.001f, nearClip);
        farClip = Mathf.Max(nearClip + 0.001f, farClip);

        StoreDefaultProjectionMatrix();
        ApplyIntrinsics();
    }

    [ContextMenu("Store Default Projection Matrix")]
    public void StoreDefaultProjectionMatrix()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) return;

        // Save current custom projection if any
        Matrix4x4 previous = cam.projectionMatrix;

        // Force Unity to restore the built-in projection
        cam.ResetProjectionMatrix();

        // Now read the actual default projection matrix
        defaultProjectionMatrix = cam.projectionMatrix;
        defaultStored = true;

        // Put back whatever matrix was there before
        cam.projectionMatrix = previous;
    }

    [ContextMenu("Apply Intrinsics")]
    public void ApplyIntrinsics()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) return;

        cam.nearClipPlane = nearClip;
        cam.farClipPlane = farClip;

        cam.projectionMatrix = BuildProjectionMatrix(
            fx, fy, cx, cy,
            imageWidth, imageHeight,
            nearClip, farClip
        );
    }

    [ContextMenu("Reset To Default Projection Matrix")]
    public void ResetToDefaultProjectionMatrix()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam == null) return;

        if (!defaultStored)
            StoreDefaultProjectionMatrix();

        cam.ResetProjectionMatrix();
        cam.projectionMatrix = defaultProjectionMatrix;
    }

    private Matrix4x4 BuildProjectionMatrix(
        float fx, float fy, float cx, float cy,
        float width, float height,
        float near, float far)
    {
        Matrix4x4 m = new Matrix4x4();

        m[0, 0] = 2.0f * fx / width;
        m[0, 1] = 0.0f;
        m[0, 2] = 1.0f - (2.0f * cx / width);
        m[0, 3] = 0.0f;

        m[1, 0] = 0.0f;
        m[1, 1] = 2.0f * fy / height;
        m[1, 2] = (2.0f * cy / height) - 1.0f;
        m[1, 3] = 0.0f;

        m[2, 0] = 0.0f;
        m[2, 1] = 0.0f;
        m[2, 2] = -(far + near) / (far - near);
        m[2, 3] = -(2.0f * far * near) / (far - near);

        m[3, 0] = 0.0f;
        m[3, 1] = 0.0f;
        m[3, 2] = -1.0f;
        m[3, 3] = 0.0f;

        return m;
    }

    public Matrix4x4 GetDefaultProjectionMatrix()
    {
        return defaultProjectionMatrix;
    }
}
using UnityEngine;

// Places a 1x1 Unity Quad so it exactly covers the camera's view at a given distance.
// The fit is computed from the camera's actual projection matrix, so it also works when
// a script (e.g. HoloLensCalibratedCamera) replaces the projection with an off-center,
// intrinsics-based one: fieldOfView/aspect don't reflect such a matrix, but projectionMatrix does.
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

        // The quad is clipped away outside the near/far range, so keep it inside.
        float d = Mathf.Clamp(distance, cam.nearClipPlane * 1.01f, cam.farClipPlane * 0.99f);

        Matrix4x4 invProj = cam.projectionMatrix.inverse;
        Matrix4x4 camToWorld = cam.cameraToWorldMatrix;

        // Screen corners in normalized device coordinates, projected onto the plane at distance d.
        Vector3 bl = camToWorld.MultiplyPoint(ViewPointAtDepth(invProj, -1f, -1f, d));
        Vector3 br = camToWorld.MultiplyPoint(ViewPointAtDepth(invProj,  1f, -1f, d));
        Vector3 tl = camToWorld.MultiplyPoint(ViewPointAtDepth(invProj, -1f,  1f, d));
        Vector3 tr = camToWorld.MultiplyPoint(ViewPointAtDepth(invProj,  1f,  1f, d));

        // An off-center projection shifts the view's center away from the camera's forward axis.
        transform.position = (bl + br + tl + tr) * 0.25f;

        // Face the camera: view space looks down -Z, so camera forward is -column 2 of cameraToWorld.
        Vector3 forward = -(Vector3)camToWorld.GetColumn(2);
        Vector3 up = camToWorld.GetColumn(1);
        transform.rotation = Quaternion.LookRotation(forward, up);

        // Unity's Quad mesh is 1x1 units; scale it to the world-space size of the view rectangle.
        float width = Vector3.Distance(bl, br) * extraScale;
        float height = Vector3.Distance(bl, tl) * extraScale;

        Vector3 parentScale = transform.parent ? transform.parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3(
            width / SafeScale(parentScale.x),
            height / SafeScale(parentScale.y),
            1f);
    }

    // Unprojects the NDC point (nx, ny) to camera view space, at view depth d (view space z = -d).
    // Works for any projection matrix, perspective or orthographic, centered or off-center.
    static Vector3 ViewPointAtDepth(Matrix4x4 invProj, float nx, float ny, float d)
    {
        // Unity's Camera.projectionMatrix uses OpenGL conventions: NDC z runs from -1 (near) to 1 (far).
        Vector3 onNear = invProj.MultiplyPoint(new Vector3(nx, ny, -1f));
        Vector3 onFar = invProj.MultiplyPoint(new Vector3(nx, ny, 1f));

        float t = (-d - onNear.z) / (onFar.z - onNear.z);
        return Vector3.LerpUnclamped(onNear, onFar, t);
    }

    static float SafeScale(float s)
    {
        return Mathf.Abs(s) < 1e-6f ? 1f : s;
    }
}

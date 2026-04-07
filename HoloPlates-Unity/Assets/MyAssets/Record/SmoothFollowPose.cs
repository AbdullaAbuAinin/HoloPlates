using UnityEngine;

public class SmoothFollowPose : MonoBehaviour
{
    public Transform target;              // XR camera transform
    [Range(0.01f, 1f)] public float posSmoothTime = 0.08f;
    [Range(0.01f, 1f)] public float rotSmoothTime = 0.06f;

    Vector3 parentPosition;
    Quaternion parentRotation;

    Vector3 posVel;

    private void Awake()
    {
    }
    void LateUpdate()
    {
        parentPosition = transform.parent.position;
        parentRotation = transform.parent.rotation;

        if (!target) return;

        // Position smoothing
        transform.position = Vector3.SmoothDamp(
            transform.position, target.position + parentPosition, ref posVel, posSmoothTime);

        // Rotation smoothing (exponential)
        float t = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.0001f, rotSmoothTime));
        transform.rotation = Quaternion.Slerp(transform.rotation, target.rotation * parentRotation, t);
    }
}

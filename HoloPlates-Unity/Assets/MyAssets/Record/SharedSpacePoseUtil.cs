using UnityEngine;

public static class SharedSpacePoseUtil
{
    public static Vector3 ToSharedPosition(Transform sceneRoot, Vector3 worldPosition)
    {
        return sceneRoot.InverseTransformPoint(worldPosition);
    }

    public static Quaternion ToSharedRotation(Transform sceneRoot, Quaternion worldRotation)
    {
        return Quaternion.Inverse(sceneRoot.rotation) * worldRotation;
    }

    public static Vector3 ToWorldPosition(Transform sceneRoot, Vector3 sharedPosition)
    {
        return sceneRoot.TransformPoint(sharedPosition);
    }

    public static Quaternion ToWorldRotation(Transform sceneRoot, Quaternion sharedRotation)
    {
        return sceneRoot.rotation * sharedRotation;
    }
}
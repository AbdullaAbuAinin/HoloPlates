using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEditor.XR.LegacyInputHelpers;
using UnityEngine;

public class CameraSettingsAction : MonoBehaviour
{
    [Header("Example setting")]
    public Vector3 Vector = Vector3.zero;

    // This is what the button will call
    public void streamSetting()
    {
        this.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        this.GetComponent<XROrigin>().CameraYOffset = 0f;

    }

    public void recordSetting()
    {
        this.transform.SetLocalPositionAndRotation(Vector, Quaternion.identity);
        this.GetComponent<XROrigin>().CameraYOffset = Vector.y;

    }

}

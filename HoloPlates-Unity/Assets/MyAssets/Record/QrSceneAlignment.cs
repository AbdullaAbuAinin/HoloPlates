using UnityEngine;
using UnityEngine.XR.ARSubsystems;
using Microsoft.MixedReality.OpenXR;

public class QrSceneAlignment : MonoBehaviour
{
    [Header("Scene alignment")]
    [SerializeField] private ARMarkerManager markerManager;
    [SerializeField] private Transform sceneRoot;

    [Header("Match this QR payload")]
    [SerializeField] private string expectedQrText = "room-a-anchor";

    [Header("Optional content offset from QR")]
    [SerializeField] private Vector3 contentOffsetPosition = Vector3.zero;
    [SerializeField] private Vector3 contentOffsetEuler = Vector3.zero;

    public bool IsAligned { get; private set; }
    public TrackableId ActiveMarkerId { get; private set; }

    private void Reset()
    {
        markerManager = GetComponent<ARMarkerManager>();
    }

    private void OnEnable()
    {
        if (markerManager != null)
            markerManager.markersChanged += OnMarkersChanged;
    }

    private void OnDisable()
    {
        if (markerManager != null)
            markerManager.markersChanged -= OnMarkersChanged;
    }

    private void OnMarkersChanged(ARMarkersChangedEventArgs args)
    {
        foreach (var marker in args.added)
            TryUseMarker(marker);

        foreach (var marker in args.updated)
            TryUseMarker(marker);
    }

    private void TryUseMarker(ARMarker marker)
    {
        if (IsAligned) return;

        if (markerManager == null || sceneRoot == null)
            return;

        if (marker.markerType != ARMarkerType.QRCode)
            return;

        string decoded = markerManager.GetDecodedString(marker.trackableId);
        if (decoded != expectedQrText)
            return;

        markerManager.SetTransformMode(marker.trackableId, TransformMode.Center);

        AlignSceneRoot(marker.transform);
        ActiveMarkerId = marker.trackableId;
        IsAligned = true;
    }

    private void AlignSceneRoot(Transform qrTransform)
    {
        // We want SceneRoot to coincide with QR pose, plus optional designer offset.
        Quaternion qrRot = qrTransform.rotation;
        Vector3 qrPos = qrTransform.position;

        Quaternion offsetRot = Quaternion.Euler(contentOffsetEuler);

        sceneRoot.rotation = qrTransform.rotation;
        sceneRoot.position = qrPos;
    }
}
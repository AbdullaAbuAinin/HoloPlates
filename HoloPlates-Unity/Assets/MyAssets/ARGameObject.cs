using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// AR Game Object with time-based smoothing and debouncing.
/// Inspired by https://github.com/qian256/HoloLensARToolKit/blob/master/HoloLensARToolKit/Assets/ARToolKitUWP/Scripts/ARUWPTarget.cs
/// </summary>
public class ARGameObject : MonoBehaviour
{
    [Header("Smoothing")]
    [Tooltip("Enable/disable pose smoothing and debouncing.")]
    public bool smoothing = true;

    [Tooltip("Time constant (seconds) for exponential smoothing. Smaller = snappier.")]
    public float smoothingTau = 0.12f; // ~120 ms

    [Header("Jump Detection (Debounce)")]
    [Tooltip("If the new pose differs from the last accepted pose by more than this, treat it as a potential jump (meters).")]
    public float positionJumpThreshold = 0.08f;

    [Tooltip("If the new pose differs from the last accepted pose by more than this, treat it as a potential jump (degrees).")]
    public float rotationJumpThreshold = 24f;

    [Tooltip("How long (seconds) a potential jump must persist before being accepted.")]
    public float confirmWindow = 0.20f; // 200 ms

    [Header("UI (optional)")]
    public Text StatusBlockSecondary;
    public GameObject diagram;
    public Slider mySlider;

    // --- Internals ---
    private Vector3 lastAcceptedPos;
    private Quaternion lastAcceptedRot;
    private bool hasAcceptedPose = false;

    // Jump state
    private float jumpStartTime = -1f;

    /// <summary>
    /// Apply a new pose from a 4x4 matrix (e.g., from ArUco).
    /// </summary>
    /// <param name="localToWorldMatrix">The localToWorldMatrix.</param>
    public void SetMatrix4x4(Matrix4x4 localToWorldMatrix)
    {
        // Extract incoming target pose
        Vector3 targetPos = ArUcoUtils.ExtractTranslationFromMatrix(ref localToWorldMatrix);
        Quaternion targetRot = ArUcoUtils.ExtractRotationFromMatrix(ref localToWorldMatrix);

        if (!smoothing)
        {
            // No smoothing: snap straight to target
            transform.localPosition = targetPos;
            transform.localRotation = targetRot;

            lastAcceptedPos = targetPos;
            lastAcceptedRot = targetRot;
            hasAcceptedPose = true;
            jumpStartTime = -1f;

            if (StatusBlockSecondary) StatusBlockSecondary.text = "Smoothing OFF: snapped";
            return;
        }

        // First pose we ever receive: initialize and snap (prevents big first-frame lag)
        if (!hasAcceptedPose)
        {
            lastAcceptedPos = targetPos;
            lastAcceptedRot = targetRot;
            transform.localPosition = targetPos;
            transform.localRotation = targetRot;
            hasAcceptedPose = true;
            jumpStartTime = -1f;
            if (StatusBlockSecondary) StatusBlockSecondary.text = "Initialized";
            return;
        }

        // Compare against last accepted (debounced) pose
        float posDiffFromAccepted = Vector3.Distance(targetPos, lastAcceptedPos);
        float rotDiffFromAccepted = Quaternion.Angle(targetRot, lastAcceptedRot);

        bool looksLikeJump = (posDiffFromAccepted > positionJumpThreshold) || (rotDiffFromAccepted > rotationJumpThreshold);

        if (looksLikeJump)
        {
            // Start or continue jump timing
            if (jumpStartTime < 0f) jumpStartTime = Time.time;

            // If the jump persists for long enough, accept it as the new baseline
            if (Time.time - jumpStartTime >= confirmWindow)
            {
                lastAcceptedPos = targetPos;
                lastAcceptedRot = targetRot;
                jumpStartTime = -1f;
                if (StatusBlockSecondary) StatusBlockSecondary.text = "Jump accepted";
            }
            else
            {
                // Still confirming: do not move baseline yet
                if (StatusBlockSecondary) StatusBlockSecondary.text = "Confirming jump...";
            }
        }
        else
        {
            // Normal tracking; reset jump and update baseline immediately
            jumpStartTime = -1f;
            lastAcceptedPos = targetPos;
            lastAcceptedRot = targetRot;
            if (StatusBlockSecondary) StatusBlockSecondary.text = "Tracking";
        }

        // --- Time-based smoothing toward the last accepted pose ---
        // Exponential smoothing factor derived from time constant:
        // t = 1 - exp(-dt / tau). This keeps feel consistent across FPS.
        float t = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.0001f, smoothingTau));

        // Smooth current transform toward the debounced target
        transform.localPosition = Vector3.Lerp(transform.localPosition, lastAcceptedPos, t);
        transform.localRotation = Quaternion.Slerp(transform.localRotation, lastAcceptedRot, t);
    }

    /// <summary>
    /// Optional scale control via UI slider
    /// </summary>
    public void setSize()
    {
        if (diagram == null || mySlider == null) return;
        float s = mySlider.value;
        diagram.transform.localScale = new Vector3(s, s, s);
    }

    // Optional: expose a quick way to snap to the last accepted pose (e.g., from UI)
    public void SnapToAccepted()
    {
        if (!hasAcceptedPose) return;
        transform.localPosition = lastAcceptedPos;
        transform.localRotation = lastAcceptedRot;
    }

    // Optional: helper to set parameters at runtime safely
    public void SetSmoothingParameters(float tauSeconds, float posJumpMeters, float rotJumpDegrees, float confirmSeconds)
    {
        smoothingTau = Mathf.Max(0.0001f, tauSeconds);
        positionJumpThreshold = Mathf.Max(0f, posJumpMeters);
        rotationJumpThreshold = Mathf.Max(0f, rotJumpDegrees);
        confirmWindow = Mathf.Max(0f, confirmSeconds);
    }
}

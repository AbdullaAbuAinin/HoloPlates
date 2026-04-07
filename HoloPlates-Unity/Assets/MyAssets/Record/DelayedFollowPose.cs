using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Follows an XR camera (e.g. HoloLens) with configurable delay,
/// jitter filtering via dead-zones, and strong exponential smoothing.
/// Attach to a secondary camera that mirrors the head pose without the shake.
/// </summary>
public class DelayedFollowPose : MonoBehaviour
{
    public Transform target;                 // XR camera (head) transform

    [Header("Delay Buffer")]
    [Tooltip("Seconds to delay the virtual camera pose to match video latency.")]
    [Range(0.00f, 0.50f)] public float delaySeconds = 0.15f;

    [Header("Offsets (applied in target space)")]
    public Vector3 positionOffset = Vector3.zero;
    public Vector3 rotationOffsetEuler = Vector3.zero;

    [Header("Jitter Dead-Zone")]
    [Tooltip("Position changes smaller than this (metres) are ignored entirely.")]
    [Range(0f, 0.02f)] public float posDeadZone = 0.004f;
    [Tooltip("Rotation changes smaller than this (degrees) are ignored entirely.")]
    [Range(0f, 2f)] public float rotDeadZone = 0.5f;

    [Header("Smoothing (exponential low-pass)")]
    [Tooltip("Position smoothing time constant in seconds. Higher = smoother but laggier. 0 = off.")]
    [Range(0.0f, 0.5f)] public float posSmoothTime = 0.08f;
    [Tooltip("Rotation smoothing time constant in seconds. Higher = smoother but laggier. 0 = off.")]
    [Range(0.0f, 0.5f)] public float rotSmoothTime = 0.06f;

    [Header("Velocity Gate (optional)")]
    [Tooltip("When head moves faster than this (m/s), reduce smoothing for responsiveness. 0 = disabled.")]
    [Range(0f, 2f)] public float fastMoveThreshold = 0.5f;
    [Tooltip("Smoothing multiplier applied during fast moves (lower = more responsive).")]
    [Range(0f, 1f)] public float fastMoveSmoothScale = 0.25f;

    // ?? internals ??????????????????????????????????????????????
    struct Sample
    {
        public float t;
        public Vector3 pos;
        public Quaternion rot;
    }

    readonly List<Sample> samples = new List<Sample>(256);

    // Dead-zone filtered target pose (before smoothing)
    Vector3 filteredPos;
    Quaternion filteredRot;
    bool initialized;

    void Update()
    {
        if (!target) return;

        // Record raw world pose each frame
        samples.Add(new Sample
        {
            t = Time.time,
            pos = target.position,
            rot = target.rotation
        });

        // Trim samples older than 1 second
        float cutoff = Time.time - 1.0f;
        int removeCount = 0;
        while (removeCount < samples.Count && samples[removeCount].t < cutoff)
            removeCount++;
        if (removeCount > 0)
            samples.RemoveRange(0, removeCount);
    }

    void LateUpdate()
    {
        if (!target || samples.Count < 2) return;

        // ?? 1. Look up delayed pose from ring buffer ??????????
        float targetTime = Time.time - delaySeconds;
        targetTime = Mathf.Clamp(targetTime, samples[0].t, samples[samples.Count - 1].t);

        int i = 0;
        while (i < samples.Count - 2 && samples[i + 1].t < targetTime)
            i++;

        Sample a = samples[i];
        Sample b = samples[i + 1];

        float span = Mathf.Max(0.0001f, b.t - a.t);
        float u = Mathf.Clamp01((targetTime - a.t) / span);

        Vector3 rawPos = Vector3.Lerp(a.pos, b.pos, u);
        Quaternion rawRot = Quaternion.Slerp(a.rot, b.rot, u);

        // ?? 2. Apply offsets in delayed-target space ??????????
        Quaternion rotOffset = Quaternion.Euler(rotationOffsetEuler);
        rawRot = rawRot * rotOffset;
        rawPos = rawPos + (rawRot * positionOffset);

        // ?? 3. First-time init ????????????????????????????????
        if (!initialized)
        {
            filteredPos = rawPos;
            filteredRot = rawRot;
            transform.position = rawPos;
            transform.rotation = rawRot;
            initialized = true;
            return;
        }

        // ?? 4. Dead-zone gate (reject micro-jitter) ??????????
        float posDelta = Vector3.Distance(rawPos, filteredPos);
        float rotDelta = Quaternion.Angle(rawRot, filteredRot);

        if (posDelta > posDeadZone)
            filteredPos = rawPos;

        if (rotDelta > rotDeadZone)
            filteredRot = rawRot;

        // ?? 5. Adaptive smoothing ?????????????????????????????
        //       Fast head moves get less smoothing so it stays responsive.
        float adaptedPosSmoothTime = posSmoothTime;
        float adaptedRotSmoothTime = rotSmoothTime;

        if (fastMoveThreshold > 0f)
        {
            float speed = posDelta / Mathf.Max(Time.deltaTime, 0.0001f);
            if (speed > fastMoveThreshold)
            {
                adaptedPosSmoothTime *= fastMoveSmoothScale;
                adaptedRotSmoothTime *= fastMoveSmoothScale;
            }
        }

        // ?? 6. Exponential low-pass filter ????????????????????
        if (adaptedPosSmoothTime > 0f)
        {
            float tPos = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.0001f, adaptedPosSmoothTime));
            transform.position = Vector3.Lerp(transform.position, filteredPos, tPos);
        }
        else
        {
            transform.position = filteredPos;
        }

        if (adaptedRotSmoothTime > 0f)
        {
            float tRot = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.0001f, adaptedRotSmoothTime));
            transform.rotation = Quaternion.Slerp(transform.rotation, filteredRot, tRot);
        }
        else
        {
            transform.rotation = filteredRot;
        }
    }
}
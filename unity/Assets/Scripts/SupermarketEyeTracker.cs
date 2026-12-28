using System;
using System.Collections.Generic;
using UnityEngine;

#if !PICO_OPENXR_SDK
using Unity.XR.PXR;
#endif

/// PICO gaze -> GlobalTranscript.scene4SupermarketData -> DataStorageManager -> JSON.
public class SupermarketEyeTracker : MonoBehaviour
{
    public static SupermarketEyeTracker Instance { get; private set; }

    [Header("XR / screen-fixed HUD")]
    [SerializeField] private Camera xrCamera;

    [Tooltip("Optional. Assign the shopping-list RectTransform when it is screen-space UI.")]
    [SerializeField] private RectTransform hudRect;

    [SerializeField] private Canvas hudCanvas;

    [Header("Sampling")]
    [Min(1f)]
    [SerializeField] private float sampleRateHz = 60f;

    [SerializeField] private bool recordRawSamples = true;

    [Header("3D gaze ray")]
    [SerializeField] private LayerMask physicsMask = ~0;

    [Min(0.1f)]
    [SerializeField] private float maxRayDistance = 100f;

    [Header("I-VT parameters")]
    [Tooltip("Engineering starting value. The uploaded paper's visible method text does not give its exact velocity threshold.")]
    [Min(1f)]
    [SerializeField] private float fixationVelocityThresholdDegPerSec = 100f;

    [Min(0.01f)]
    [SerializeField] private float minimumFixationDurationSec = 0.10f;

    private float nextSampleTime;
    private bool finalized;

    private bool hasPreviousValidSample;
    private float previousValidTime;
    private Vector3 previousWorldGazeDirection;
    private Vector3 previousHeadPosition;
    private Quaternion previousHeadRotation;

    private struct FixCandidateSample
    {
        public float timeSec;
        public string aoiType;
        public string aoiId;
        public string zoneId;
        public Vector3 headDirection;
        public Vector3 worldDirection;
    }

    private readonly List<FixCandidateSample> fixationCandidate =
        new List<FixCandidateSample>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Duplicate SupermarketEyeTracker detected.");
            enabled = false;
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        if (xrCamera == null)
            xrCamera = Camera.main;

        nextSampleTime = Time.unscaledTime;

#if PICO_OPENXR_SDK
        Debug.LogWarning(
            "PICO_OPENXR_SDK is enabled. The supplied acquisition adapter does not call " +
            "PXR_EyeTracking in this backend. Replace TryGetPicoCombinedGaze() with your " +
            "OpenXR eye-gaze provider; the AOI/fixation/JSON pipeline can remain unchanged.");
#endif
    }

    private void Update()
    {
        if (finalized || xrCamera == null)
            return;

        float now = Time.unscaledTime;
        if (now < nextSampleTime)
            return;

        // Never fabricate several samples in a single Unity frame.
        nextSampleTime = now + 1f / Mathf.Max(1f, sampleRateHz);
        SampleGaze();
    }

    private bool TryGetPicoCombinedGaze(
        out Vector3 localOrigin,
        out Vector3 localDirection)
    {
        localOrigin = Vector3.zero;
        localDirection = Vector3.forward;

#if PICO_OPENXR_SDK
        return false;
#else
        bool originOk =
            PXR_EyeTracking.GetCombineEyeGazePoint(out localOrigin);
        bool directionOk =
            PXR_EyeTracking.GetCombineEyeGazeVector(out localDirection);

        return originOk &&
               directionOk &&
               localDirection.sqrMagnitude > 1e-8f;
#endif
    }

    private void SampleGaze()
    {
        SupermarketSceneData scene =
            GlobalTranscript.scene4SupermarketData;

        if (scene == null)
            return;

        float timeSec = GlobalTranscript.Scene4ElapsedTime;
        scene.TotalGazeSamples++;

        Vector3 headPosition = xrCamera.transform.position;
        Quaternion headRotation = xrCamera.transform.rotation;

        bool gazeValid = TryGetPicoCombinedGaze(
            out Vector3 localOrigin,
            out Vector3 localDirection);

        if (!gazeValid)
        {
            scene.InvalidGazeSamples++;

            if (recordRawSamples)
            {
                scene.GazeSamples.Add(new SupermarketGazeSample
                {
                    TimeSec = timeSec,
                    TimeStampStr = DateTime.Now.ToString("HH:mm:ss.fff"),
                    Valid = false,
                    HeadPositionWorld = headPosition,
                    HeadRotationWorld = headRotation,
                    AOIType = SupermarketAOIType.Other.ToString(),
                    AOIId = "",
                    ZoneId = "",
                    HitObjectName = ""
                });
            }

            EndFixationCandidate();
            hasPreviousValidSample = false;
            return;
        }

        localDirection.Normalize();

        // PICO exposes combined gaze in Unity camera coordinates.
        Vector3 worldOrigin =
            xrCamera.transform.TransformPoint(localOrigin);
        Vector3 worldDirection =
            xrCamera.transform.TransformDirection(localDirection).normalized;

        float gazeAngularVelocity = 0f;
        float headLinearVelocity = 0f;
        float headAngularVelocity = 0f;

        if (hasPreviousValidSample)
        {
            float dt = Mathf.Max(
                0.0001f,
                timeSec - previousValidTime);

            gazeAngularVelocity =
                Vector3.Angle(
                    previousWorldGazeDirection,
                    worldDirection) / dt;

            headLinearVelocity =
                Vector3.Distance(
                    previousHeadPosition,
                    headPosition) / dt;

            headAngularVelocity =
                Quaternion.Angle(
                    previousHeadRotation,
                    headRotation) / dt;
        }

        Vector2 viewportPoint =
            CalculateViewportGazePoint(
                worldOrigin,
                worldDirection);

        ResolveAOI(
            worldOrigin,
            worldDirection,
            viewportPoint,
            out string aoiType,
            out string aoiId,
            out string zoneId,
            out string hitObjectName,
            out Vector3 hitPoint,
            out float hitDistance);

        if (recordRawSamples)
        {
            scene.GazeSamples.Add(new SupermarketGazeSample
            {
                TimeSec = timeSec,
                TimeStampStr = DateTime.Now.ToString("HH:mm:ss.fff"),
                Valid = true,
                GazeOriginWorld = worldOrigin,
                GazeDirectionWorld = worldDirection,
                GazeDirectionHead = localDirection,
                ViewportGazePoint = viewportPoint,
                HeadPositionWorld = headPosition,
                HeadRotationWorld = headRotation,
                HeadLinearVelocity = headLinearVelocity,
                HeadAngularVelocityDegPerSec = headAngularVelocity,
                GazeAngularVelocityDegPerSec = gazeAngularVelocity,
                AOIType = aoiType,
                AOIId = aoiId,
                ZoneId = zoneId,
                HitObjectName = hitObjectName,
                HitPointWorld = hitPoint,
                HitDistance = hitDistance
            });
        }

        ProcessFixationSample(
            timeSec,
            gazeAngularVelocity,
            aoiType,
            aoiId,
            zoneId,
            localDirection,
            worldDirection);

        previousValidTime = timeSec;
        previousWorldGazeDirection = worldDirection;
        previousHeadPosition = headPosition;
        previousHeadRotation = headRotation;
        hasPreviousValidSample = true;
    }

    private Vector2 CalculateViewportGazePoint(
        Vector3 worldOrigin,
        Vector3 worldDirection)
    {
        Vector3 p = xrCamera.WorldToViewportPoint(
            worldOrigin + worldDirection * 10f);

        return new Vector2(p.x, p.y);
    }

    private void ResolveAOI(
        Vector3 worldOrigin,
        Vector3 worldDirection,
        Vector2 viewportPoint,
        out string aoiType,
        out string aoiId,
        out string zoneId,
        out string hitObjectName,
        out Vector3 hitPoint,
        out float hitDistance)
    {
        aoiType = SupermarketAOIType.Other.ToString();
        aoiId = "";
        zoneId = "";
        hitObjectName = "";
        hitPoint = Vector3.zero;
        hitDistance = -1f;

        // Overlay/Screen Space UI does not participate in Physics.Raycast.
        if (IsGazeInsideHud(viewportPoint))
        {
            aoiType =
                SupermarketAOIType.HUDShoppingList.ToString();
            aoiId = "HUD_ShoppingList";
            return;
        }

        // Raycast ALL relevant occluding geometry, not only AOI layers.
        // Otherwise a shelf could be "seen through" and a landmark behind
        // it would be falsely counted.
        if (!Physics.Raycast(
                worldOrigin,
                worldDirection,
                out RaycastHit hit,
                maxRayDistance,
                physicsMask,
                QueryTriggerInteraction.Ignore))
        {
            return;
        }

        hitObjectName = hit.collider.gameObject.name;
        hitPoint = hit.point;
        hitDistance = hit.distance;

        GazeAOI aoi =
            hit.collider.GetComponentInParent<GazeAOI>();

        if (aoi == null)
            return;

        aoiType = aoi.aoiType.ToString();
        aoiId = aoi.aoiId;
        zoneId = aoi.zoneId;
    }

    private bool IsGazeInsideHud(Vector2 viewportPoint)
    {
        if (hudRect == null)
            return false;

        Vector2 screenPoint = new Vector2(
            viewportPoint.x * Screen.width,
            viewportPoint.y * Screen.height);

        Camera uiCamera = null;

        if (hudCanvas != null &&
            hudCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            uiCamera =
                hudCanvas.worldCamera != null
                    ? hudCanvas.worldCamera
                    : xrCamera;
        }

        return RectTransformUtility.RectangleContainsScreenPoint(
            hudRect,
            screenPoint,
            uiCamera);
    }

    private void ProcessFixationSample(
        float timeSec,
        float gazeAngularVelocity,
        string aoiType,
        string aoiId,
        string zoneId,
        Vector3 headDirection,
        Vector3 worldDirection)
    {
        if (!hasPreviousValidSample)
        {
            fixationCandidate.Clear();
            return;
        }

        bool fixationLike =
            gazeAngularVelocity <=
            fixationVelocityThresholdDegPerSec;

        if (!fixationLike)
        {
            EndFixationCandidate();
            return;
        }

        fixationCandidate.Add(new FixCandidateSample
        {
            timeSec = timeSec,
            aoiType = aoiType,
            aoiId = aoiId,
            zoneId = zoneId,
            headDirection = headDirection,
            worldDirection = worldDirection
        });
    }

    private void EndFixationCandidate()
    {
        if (fixationCandidate.Count < 2)
        {
            fixationCandidate.Clear();
            return;
        }

        float start =
            fixationCandidate[0].timeSec;

        float end =
            fixationCandidate[
                fixationCandidate.Count - 1].timeSec;

        float duration = end - start;

        if (duration >= minimumFixationDurationSec)
        {
            string key =
                GetMostFrequentAOIKey(
                    fixationCandidate);

            ParseAOIKey(
                key,
                out string aoiType,
                out string aoiId,
                out string zoneId);

            Vector3 meanHead = Vector3.zero;
            Vector3 meanWorld = Vector3.zero;

            for (int i = 0;
                 i < fixationCandidate.Count;
                 i++)
            {
                meanHead +=
                    fixationCandidate[i].headDirection;
                meanWorld +=
                    fixationCandidate[i].worldDirection;
            }

            meanHead =
                meanHead.sqrMagnitude > 1e-8f
                    ? meanHead.normalized
                    : Vector3.forward;

            meanWorld =
                meanWorld.sqrMagnitude > 1e-8f
                    ? meanWorld.normalized
                    : Vector3.forward;

            GlobalTranscript
                .scene4SupermarketData
                .Fixations
                .Add(new SupermarketFixationData
                {
                    StartTimeSec = start,
                    EndTimeSec = end,
                    DurationSec = duration,
                    AOIType = aoiType,
                    AOIId = aoiId,
                    ZoneId = zoneId,
                    MeanHeadLocalGazeDirection = meanHead,
                    MeanWorldGazeDirection = meanWorld
                });
        }

        fixationCandidate.Clear();
    }

    private static string GetMostFrequentAOIKey(
        List<FixCandidateSample> samples)
    {
        Dictionary<string, int> counts =
            new Dictionary<string, int>();

        string bestKey =
            MakeAOIKey(
                SupermarketAOIType.Other.ToString(),
                "",
                "");

        int bestCount = -1;

        for (int i = 0; i < samples.Count; i++)
        {
            string key =
                MakeAOIKey(
                    samples[i].aoiType,
                    samples[i].aoiId,
                    samples[i].zoneId);

            if (!counts.ContainsKey(key))
                counts[key] = 0;

            counts[key]++;

            if (counts[key] > bestCount)
            {
                bestCount = counts[key];
                bestKey = key;
            }
        }

        return bestKey;
    }

    private static string MakeAOIKey(
        string type,
        string id,
        string zone)
    {
        return (type ?? "") +
               "\u001F" +
               (id ?? "") +
               "\u001F" +
               (zone ?? "");
    }

    private static void ParseAOIKey(
        string key,
        out string type,
        out string id,
        out string zone)
    {
        string[] parts = key.Split('\u001F');

        type =
            parts.Length > 0
                ? parts[0]
                : SupermarketAOIType.Other.ToString();

        id =
            parts.Length > 1
                ? parts[1]
                : "";

        zone =
            parts.Length > 2
                ? parts[2]
                : "";
    }

    public void LogInteractionEvent(
        string eventType,
        string itemId,
        string itemName,
        string zoneId,
        float distanceToItem)
    {
        SupermarketSceneData scene =
            GlobalTranscript.scene4SupermarketData;

        if (scene == null)
            return;

        scene.InteractionEvents.Add(
            new SupermarketInteractionEvent
            {
                TimeSec =
                    GlobalTranscript.Scene4ElapsedTime,
                TimeStampStr =
                    DateTime.Now.ToString("HH:mm:ss.fff"),
                EventType = eventType,
                ItemId = itemId,
                ItemName = itemName,
                ZoneId = zoneId,
                DistanceToItem = distanceToItem
            });
    }

    public void FinalizeTracking()
    {
        if (finalized)
            return;

        EndFixationCandidate();
        BuildSummary();
        finalized = true;
    }

    private void BuildSummary()
    {
        SupermarketSceneData scene =
            GlobalTranscript.scene4SupermarketData;

        if (scene == null)
            return;

        scene.InvalidSampleRatio =
            scene.TotalGazeSamples > 0
                ? (float)scene.InvalidGazeSamples /
                  scene.TotalGazeSamples
                : 0f;

        scene.AOISummaries.Clear();

        float totalFixationDuration = 0f;

        for (int i = 0;
             i < scene.Fixations.Count;
             i++)
        {
            totalFixationDuration +=
                scene.Fixations[i].DurationSec;
        }

        Array types =
            Enum.GetValues(
                typeof(SupermarketAOIType));

        foreach (SupermarketAOIType type in types)
        {
            string typeName = type.ToString();
            int count = 0;
            float duration = 0f;
            float firstLatency = -1f;

            for (int i = 0;
                 i < scene.Fixations.Count;
                 i++)
            {
                SupermarketFixationData f =
                    scene.Fixations[i];

                if (f.AOIType != typeName)
                    continue;

                count++;
                duration += f.DurationSec;

                if (firstLatency < 0f ||
                    f.StartTimeSec < firstLatency)
                {
                    firstLatency =
                        f.StartTimeSec;
                }
            }

            scene.AOISummaries.Add(
                new SupermarketAOISummary
                {
                    AOIType = typeName,
                    FixationCount = count,
                    TotalFixationDurationSec =
                        duration,
                    RelativeVisualAttention =
                        totalFixationDuration > 0f
                            ? duration /
                              totalFixationDuration
                            : 0f,
                    MeanFixationDurationSec =
                        count > 0
                            ? duration / count
                            : 0f,
                    FirstFixationLatencySec =
                        firstLatency
                });
        }

        if (scene.Fixations.Count >= 2)
        {
            float sum = 0f;
            int n = 0;

            for (int i = 1;
                 i < scene.Fixations.Count;
                 i++)
            {
                sum += Vector3.Angle(
                    scene.Fixations[i - 1]
                        .MeanHeadLocalGazeDirection,
                    scene.Fixations[i]
                        .MeanHeadLocalGazeDirection);

                n++;
            }

            scene.MeanSaccadeAmplitudeDeg =
                n > 0 ? sum / n : 0f;
        }
        else
        {
            scene.MeanSaccadeAmplitudeDeg = 0f;
        }

        List<float> horizontal =
            new List<float>();
        List<float> vertical =
            new List<float>();

        for (int i = 0;
             i < scene.Fixations.Count;
             i++)
        {
            Vector3 d =
                scene.Fixations[i]
                    .MeanHeadLocalGazeDirection
                    .normalized;

            horizontal.Add(
                Mathf.Atan2(d.x, d.z) *
                Mathf.Rad2Deg);

            vertical.Add(
                Mathf.Atan2(d.y, d.z) *
                Mathf.Rad2Deg);
        }

        scene.HorizontalFixationDispersionIQRDeg =
            CalculateIQR(horizontal);

        scene.VerticalFixationDispersionIQRDeg =
            CalculateIQR(vertical);
    }

    private static float CalculateIQR(
        List<float> values)
    {
        if (values == null ||
            values.Count < 2)
        {
            return 0f;
        }

        values.Sort();

        return Percentile(values, 0.75f) -
               Percentile(values, 0.25f);
    }

    private static float Percentile(
        List<float> sorted,
        float p)
    {
        if (sorted.Count == 1)
            return sorted[0];

        float index =
            (sorted.Count - 1) *
            Mathf.Clamp01(p);

        int lower =
            Mathf.FloorToInt(index);

        int upper =
            Mathf.CeilToInt(index);

        if (lower == upper)
            return sorted[lower];

        return Mathf.Lerp(
            sorted[lower],
            sorted[upper],
            index - lower);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

public enum SupermarketAOIType
{
    Other = 0,
    HUDShoppingList = 1,
    GlobalLandmark = 2,
    RegionLandmark = 3,
    TargetItem = 4
}

[Serializable]
public class SupermarketGazeSample
{
    public float TimeSec;
    public string TimeStampStr;
    public bool Valid;

    public Vector3 GazeOriginWorld;
    public Vector3 GazeDirectionWorld;
    public Vector3 GazeDirectionHead;
    public Vector2 ViewportGazePoint;

    public Vector3 HeadPositionWorld;
    public Quaternion HeadRotationWorld;
    public float HeadLinearVelocity;
    public float HeadAngularVelocityDegPerSec;
    public float GazeAngularVelocityDegPerSec;

    public string AOIType;
    public string AOIId;
    public string ZoneId;
    public string HitObjectName;
    public Vector3 HitPointWorld;
    public float HitDistance;
}

[Serializable]
public class SupermarketFixationData
{
    public float StartTimeSec;
    public float EndTimeSec;
    public float DurationSec;

    public string AOIType;
    public string AOIId;
    public string ZoneId;

    public Vector3 MeanHeadLocalGazeDirection;
    public Vector3 MeanWorldGazeDirection;
}

[Serializable]
public class SupermarketInteractionEvent
{
    public float TimeSec;
    public string TimeStampStr;
    public string EventType;
    public string ItemId;
    public string ItemName;
    public string ZoneId;
    public float DistanceToItem;
}

[Serializable]
public class SupermarketAOISummary
{
    public string AOIType;
    public int FixationCount;
    public float TotalFixationDurationSec;
    public float RelativeVisualAttention;
    public float MeanFixationDurationSec;
    public float FirstFixationLatencySec = -1f;
}

[Serializable]
public class SupermarketSceneData
{
    public string SceneStartTimeStr;
    public string SceneEndTimeStr;
    public float TotalTimeSec;
    public bool Completed;

    public int ExpectedItemCount = 4;
    public int CollectedItemCount;

    public int TotalGazeSamples;
    public int InvalidGazeSamples;
    public float InvalidSampleRatio;

    public float MeanSaccadeAmplitudeDeg;
    public float HorizontalFixationDispersionIQRDeg;
    public float VerticalFixationDispersionIQRDeg;

    public List<SupermarketGazeSample> GazeSamples = new List<SupermarketGazeSample>();
    public List<SupermarketFixationData> Fixations = new List<SupermarketFixationData>();
    public List<SupermarketInteractionEvent> InteractionEvents = new List<SupermarketInteractionEvent>();
    public List<SupermarketAOISummary> AOISummaries = new List<SupermarketAOISummary>();
}

[Serializable]
public class Scene3TimestampEvent
{
    public int EventSequence;
    public string EventName;
    public int TrialIndex;
    public int StartNodeIndex = -1;
    public string StartNodeId;
    public string TargetId;
    public string ExpectedTargetId;
    public string Result;
    public float HideDurationSec = -1f;

    // UtcTimestamp is intended for human-readable cross-file matching.
    // RealtimeSinceStartupSec and SceneElapsedTimeSec use Unity's monotonic clock.
    public string UtcTimestamp;
    public double RealtimeSinceStartupSec;
    public double SceneElapsedTimeSec;
    public int UnityFrame;
}

[Serializable]
public class Scene3TimestampData
{
    public string SessionId;
    public string SceneId = "Scene3";
    public string SceneStartUtc;
    public string SceneEndUtc;
    public double SceneStartRealtimeSec;
    public double SceneEndRealtimeSec;
    public double TotalTimeSec;
    public bool Completed;
    public List<Scene3TimestampEvent> Events = new List<Scene3TimestampEvent>();
}



public static class GlobalTranscript
{

    public static float scene1TotalTime;      // Total time taken by the subject to cross the intersection
    // --- Scene 2 scores ---
    public static string scene2UserInput;     // The number entered by the subject using the dial pad (in string format)
    public static int scene2CorrectValue;     // The actual number of "white pigeon" recorded in the backend statistics.

    public static int scene3TotalQuestions;   // Total number of connections
    public static int scene3CorrectAnswers;   // Number of correct answers
    public static float scene3Accuracy;       // accuracy
    public static float scene3TotalTime;

    // Scene 3: detailed event timestamps for later alignment with the EEG timeline.
    public static Scene3TimestampData scene3TimestampData = new Scene3TimestampData();
    private static double scene3StartRealtimeSec;
    private static bool scene3TimestampRecording;

    // Scene 4: supermarket navigation + eye tracking
    public static SupermarketSceneData scene4SupermarketData = new SupermarketSceneData();

    // Scene 4 2D shelf-task data (replaces the original supermarket task): controller amplitude / gaze velocity + timestamps
    public static ShelfTaskManager.ShelfTrialData shelfTrialData;

    // Runtime-only relative clock. Static fields are not serialized by JsonUtility.
    public static float scene4StartUnscaledTime;

    public static void ResetScene4Supermarket()
    {
        scene4SupermarketData = new SupermarketSceneData();
        scene4StartUnscaledTime = Time.unscaledTime;
        scene4SupermarketData.SceneStartTimeStr =
            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
    }

    public static float Scene4ElapsedTime
    {
        get { return Mathf.Max(0f, Time.unscaledTime - scene4StartUnscaledTime); }
    }

    public static double Scene3ElapsedTime
    {
        get
        {
            if (!scene3TimestampRecording)
                return scene3TimestampData.TotalTimeSec;

            return Math.Max(0d, Time.realtimeSinceStartupAsDouble - scene3StartRealtimeSec);
        }
    }

    public static bool IsScene3TimestampRecording
    {
        get { return scene3TimestampRecording; }
    }

    public static void BeginScene3TimestampRecording()
    {
        scene3TimestampData = new Scene3TimestampData();
        scene3StartRealtimeSec = Time.realtimeSinceStartupAsDouble;
        scene3TimestampRecording = true;

        scene3TimestampData.SceneStartRealtimeSec = scene3StartRealtimeSec;
        scene3TimestampData.SceneStartUtc = GetUtcTimestamp();

        RecordScene3Event("SCENE3_START");
    }

    public static void RecordScene3Event(
        string eventName,
        int trialIndex = 0,
        int startNodeIndex = -1,
        string startNodeId = "",
        string targetId = "",
        string expectedTargetId = "",
        string result = "",
        float hideDurationSec = -1f)
    {
        if (!scene3TimestampRecording || string.IsNullOrEmpty(eventName))
            return;

        double realtimeNow = Time.realtimeSinceStartupAsDouble;
        var timestampEvent = new Scene3TimestampEvent
        {
            EventSequence = scene3TimestampData.Events.Count + 1,
            EventName = eventName,
            TrialIndex = trialIndex,
            StartNodeIndex = startNodeIndex,
            StartNodeId = startNodeId ?? "",
            TargetId = targetId ?? "",
            ExpectedTargetId = expectedTargetId ?? "",
            Result = result ?? "",
            HideDurationSec = hideDurationSec,
            UtcTimestamp = GetUtcTimestamp(),
            RealtimeSinceStartupSec = realtimeNow,
            SceneElapsedTimeSec = Math.Max(0d, realtimeNow - scene3StartRealtimeSec),
            UnityFrame = Time.frameCount
        };

        scene3TimestampData.Events.Add(timestampEvent);
    }

    public static void EndScene3TimestampRecording()
    {
        if (!scene3TimestampRecording)
            return;

        RecordScene3Event("SCENE3_END");

        scene3TimestampData.SceneEndRealtimeSec = Time.realtimeSinceStartupAsDouble;
        scene3TimestampData.SceneEndUtc = GetUtcTimestamp();
        scene3TimestampData.TotalTimeSec =
            Math.Max(0d, scene3TimestampData.SceneEndRealtimeSec - scene3StartRealtimeSec);
        scene3TimestampData.Completed = true;
        scene3TimestampRecording = false;
    }

    public static void SetScene3SessionId(string sessionId)
    {
        scene3TimestampData.SessionId = sessionId ?? "";
    }

    private static string GetUtcTimestamp()
    {
        return DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
    }
}
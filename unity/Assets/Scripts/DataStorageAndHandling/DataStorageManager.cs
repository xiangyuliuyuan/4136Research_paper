using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.Android;

public class DataStorageManager : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI storagePath;


    [Serializable]
    public struct EyeMovementDataPoint
    {
        public String TimeStampStr; // Local date-time string (kept for compatibility with older analysis scripts)
        public long UnixMs;         // Absolute timestamp (Unix milliseconds), aligned directly with trial event fields
        public Vector2 ScreenSpaceGazePoint;
        public RelativePosition RelativeArea;
        public float EyeSpeed;
        public String PhaseTag; // Phase this frame's eye-tracking data belongs to (updated by CoreTaskManager.SetPhase)
        public String AOIId;    // AOI containing the gaze point (book cell number rowR_colC for book search, entryN for scene five)
        public bool InAOI;      // Whether the gaze point falls inside the current scene's AOI (bool; for scene four, whether inside the text)
        public float GazeLocalX; // Gaze point's local Canvas x coordinate in the current scene (mm, origin at center), -9999 = unset
        public float GazeLocalY; // Same as above, y
    }

    [Serializable]
    public struct EyeStimulateEventDataPoint
    {
        public StimulateEvent EventType;
        public RelativePosition EventArea;
        public Vector2 RelativeScreenSpacePos;
        public String TimeStampStr;
    }

    [Serializable]
    public struct ReactionTimeCostDataPoint
    {
        public Vector2 ScreenSpaceGazePos;
        public RelativePosition RelativeArea;
        public float TimeCost;
    }

    // ===== New_DepthTrackingScene data (3D dynamic depth tracking + hand-eye coordination) =====

    [Serializable]
    public class HandRayDataPoint
    {
        public float timestamp;           // Unity monotonic clock (Time.unscaledTime, seconds)
        public Vector3 rayOrigin;         // Ray origin (world coordinates)
        public Vector3 rayDirection;      // Ray direction (world coordinates, unit vector)
        public float distanceToTarget;    // Perpendicular distance from the ray to the target ball center (meters)
    }

    [Serializable]
    public class CoreTrialData
    {
        public int trialIndex;                 // Trial number (1-based)
        public string trialType;               // "AntiSaccade" / "Memory"
        public float targetDepth;              // Target depth (centimeters: 30/38/46)
        public int targetBallID;               // Target ball ID
        public float captureReactionTime;      // Attentional capture reaction time (seconds, -1 on timeout)
        public float pureGazeTrackingErrorRMS; // Pure gaze-tracking error RMS (meters)
        public float handEyeTrackingErrorRMS;  // Hand-eye tracking error RMS (meters)
        public bool antiSaccadeCorrect;        // Valid only for anti-saccade trials
        public bool memoryCorrect;             // Valid only for memory trials
        public float memoryReactionTime;       // Memory test reaction time (seconds, -1 on timeout)
        public float[] phaseDurations;         // Actual duration of each phase (seconds), length 8,
                                               // order [Fixation, Capture, PureGaze, MemoryPrompt, HandEye, AntiSaccadeTest, MemoryTest, Rest]
    }

    [Serializable]
    public class PhaseEvent
    {
        public string eventName;
        public float timestamp;   // Unity monotonic clock (Time.unscaledTime, seconds)
    }

    // ===== SART (Sustained Attention to Response Task, standalone scene) data =====

    [Serializable]
    public class SARTTrialData
    {
        public int trialIndex;           // Trial number (1-45)
        public string participantID;     // Participant ID
        public int digit;                // Digit presented (1-9)
        public bool isNoGo;              // Whether this is a no-go trial (digit 3)
        public bool pressed;             // Whether the trigger was pressed
        public float reactionTime;       // Reaction time (milliseconds, -1 if no press)
        public bool correct;             // Whether correct
        public long stimulusOnsetUnixMs; // Absolute timestamp when the digit appeared (Unix milliseconds)
        public long responseUnixMs;      // Absolute timestamp of the button press (0 if no press)
    }

    [Serializable]
    public class SARTSummaryData
    {
        public string participantID;      // Participant ID
        public int totalTrials;           // Total trials
        public int noGoCount;             // Number of no-go trials
        public int goCount;               // Number of go trials
        public int noGoCorrectCount;      // Correct inhibitions (no press on 3)
        public int noGoCommissionCount;   // Commission errors (pressed on 3)
        public int goOmissionCount;       // Omission errors (no press on non-3)
        public float goReactionTimeMean;  // Mean reaction time for correct go presses (milliseconds)
        public float goReactionTimeCV;    // Coefficient of variation of go reaction times (SD / mean)
        public float scoreCorrectInhibition; // Score for no-go correct-inhibition rate (max 6)
        public float scoreCV;             // Score for RT CV stability (max 2)
        public float scoreOmission;       // Score for omission errors (max 2)
        public float totalScore;          // Total score (max 10)
    }

    // ===== Scene 2: virtual classroom visual-sequence monitoring (standalone scene) data =====

    [Serializable]
    public class ClassroomTrialData
    {
        public string word;          // Word presented (Chinese/math/.../PE)
        public bool isTarget;        // Whether this is the target word "PE"
        public bool pressed;         // Whether the A button was pressed
        public float reactionTime;   // Reaction time (seconds; valid when the target word was pressed, -1 otherwise)
        public bool correct;         // Whether correct
    }

    [Serializable]
    public class ClassroomSummaryData
    {
        public int totalWords;          // Total number of words
        public int targetCount;         // Number of "PE" target words
        public int nonTargetCount;      // Number of non-target words
        public int targetCorrect;       // Correct responses to target words
        public float targetCorrectRate; // Target-word hit rate (0–1)
        public int falseAlarmCount;     // Number of non-target false alarms
        public float medianRT;          // Median target-word reaction time (seconds, -1 if none)
        public float targetScore;       // Score for target-word hit rate (max 7)
        public float falseAlarmScore;   // Score for non-target false alarms (max 2)
        public float rtScore;           // Score for reaction-time performance (max 1)
        public float totalScore;        // Total score (max 10)
    }

    // ===== Scene 3: Stroop color-word interference test (standalone scene) data =====

    [Serializable]
    public class StroopTrialData
    {
        public int trialIndex;          // Trial number
        public string participantID;    // Participant ID
        public int word;                // Word meaning: 0=red 1=green 2=blue
        public int fontColor;           // Font color: 0=red 1=green 2=blue
        public bool isCongruent;        // Congruent (word meaning = font color)
        public int responseColor;       // Selected button color: 0/1/2, -1 = timeout
        public float reactionTime;      // Reaction time (milliseconds, -1 on timeout)
        public bool correct;            // Whether correct (selected color = font color)
        public long stimulusOnsetUnixMs;// Absolute timestamp when the color word appeared
        public long responseUnixMs;     // Absolute timestamp of the press (0 on timeout / no press)
    }

    [Serializable]
    public class StroopSummaryData
    {
        public string participantID;    // Participant ID
        public int totalTrials;         // Total trials
        public int correctCount;        // Number of correct trials
        public float accuracyRate;      // Overall accuracy (correctCount / totalTrials)
        public float congruentRTMean;   // Mean RT for congruent trials (correct trials only, ms)
        public float incongruentRTMean; // Mean RT for incongruent trials (correct trials only, ms)
        public float interferenceRT;    // ΔRT = incongruent - congruent (ms)
        public float interferenceRatio; // Ratio = incongruent / congruent
        public float scoreAccuracy;     // Accuracy score (max 6)
        public float scoreInterference; // Interference-effect score (max 4)
        public float totalScore;        // Total score (max 10)
    }

    // ===== Scene 4: personal reading task (pure reading, building the memory base) data =====

    [Serializable]
    public class ReadingTrialData
    {
        public int trialIndex;              // Reading document number (1-3)
        public string participantID;        // Participant ID
        public string documentID;           // Unique document identifier (DOC001)
        public string documentTitle;        // Document title
        public int wordCount;               // Total word count of this document (about 150)
        public float readingTime;           // Actual reading time (from body text appearance to completion press or timeout, seconds)
        public bool timeout;                // Whether timed out (reached 90 seconds)
        public bool completion;             // Whether completed by a manual press (not timeout)
        public long textDisplayStartUnixMs; // Absolute timestamp when the body text appeared
        public long readingEndUnixMs;       // Absolute timestamp when reading ended (press or timeout)
        public long nextTrialReadyUnixMs;   // Absolute timestamp when the next ready screen appeared
    }

    [Serializable]
    public class ReadingSummaryData
    {
        public string participantID;    // Participant ID
        public int totalDocuments;      // Total documents (3)
        public float totalReadingTime;  // Sum of reading times (seconds)
        public float averageReadingTime;// Average reading time (seconds)
        public int timeoutCount;        // Number of timed-out documents
        public int completedCount;      // Number of manually completed documents
    }

    [Serializable]
    public class ReadingAOIData
    {
        public string documentID;   // Document identifier (M1/M2/M3)
        public string documentTitle;// Document title
        public int paragraphIndex;  // Paragraph index (0-2, i.e. the 1st/2nd/3rd paragraph of each document)
        public string culture;      // Paragraph country label (CN/UK/MY/ID/General)
        public float minX;          // Local Canvas coordinates (mm, origin at center), bounding box of this paragraph
        public float maxX;
        public float minY;
        public float maxY;
    }

    // ===== Scene 4: book search task (find the keyword target book on a shelf, standalone scene) data =====

    [Serializable]
    public class BookSearchTrialData
    {
        public int trialIndex;             // Trial number (0 = practice, 1-3 = formal)
        public string keyword;             // Target keyword (e.g. "Memory")
        public string participantID;       // Participant ID (from DataStorageManager.UserName)
        public bool isPractice;            // Whether this is a practice trial
        public string targetBookID;        // Unique identifier of the target book
        public string targetGridPosition;  // Target book's cell position (e.g. "row2_col3")
        public bool targetFound;           // Whether the target book was found
        public float timeToFind;           // Time from target-description disappearance to correct grab (seconds)
        public bool timeout;               // Whether timed out
        public int errorGrabs;             // Number of wrong grabs (cumulative)
        public List<float> grabTimestamps; // Timestamp of each grab (seconds, measured from trial start)
        public List<string> grabbedBookIDs;// Book ID grabbed each time (in order)
        public float totalTrialTime;       // Actual trial duration (seconds; = timeToFind on success, = search limit on timeout)

        // —— Absolute timestamps (Unix ms, for alignment with the raw eye-tracking TimeStampStr) ——
        public long trialStartUnixMs;      // Absolute timestamp of trial start (target description appears)
        public long searchStartUnixMs;     // Absolute timestamp when the target description disappears and timing starts
        public long trialEndUnixMs;        // Absolute timestamp of trial end (success or timeout)
        public List<long> grabUnixTimestamps; // Absolute timestamp of each grab

        // —— System log and layout data (per trial) ——
        public int randomSeed;             // Random seed for this trial's book shuffle
        public string bookLayout;          // JSON: mapping from book cell position to book ID
        public string bookMetadata;        // JSON: title, author and color of each book
        public int keywordPosition;        // Character index of the keyword in the target book's title (used to confirm visibility)
    }

    [Serializable]
    public class BookSearchSummaryData
    {
        public string participantID;   // Participant ID (from DataStorageManager.UserName)
        public int totalTrials;        // Total formal trials (3)
        public int foundCount;         // Number of times the target book was found
        public int timeoutCount;       // Number of timeouts
        public int totalErrorGrabs;    // Total wrong grabs (formal trials)
        public float foundScore;       // Find score (3 per find, max 9)
        public float errorPenalty;     // Wrong-grab penalty (-0.5 each, clamped to 0 per trial)
        public float bonus;            // Bonus (3 for 3 found with total errors ≤ 1 adds 1 point)
        public float totalScore;       // Total score (max 10)
    }

    // ===== Scene 5: search relevance-judgment task data =====

    [Serializable]
    public class SearchQueryData
    {
        public string participantID;   // Participant ID
        public string queryId;         // QA/QB/QC/QD
        public string queryText;       // Query text
        public long queryStartUnixMs;  // Absolute timestamp of query start
        public long queryEndUnixMs;    // Absolute timestamp of query end (submit or timeout)
        public float queryDuration;    // Query duration (seconds)
        public bool timeout;           // Whether timed out (> 120 seconds)
    }

    [Serializable]
    public class SearchResultJudgmentData
    {
        public string participantID;   // Participant ID
        public string queryId;         // Owning query QA/QB/QC/QD
        public int rank;               // Result position (1-10)
        public string docId;           // Document ID
        public bool fromPersonalMemory;// Whether from the personal memory base read in scene four
        public float bm25Score;        // BM25 score of this document
        public int participantJudgment;// 1=relevant 0=irrelevant -1=not judged (timeout)
        public float judgmentTime;     // Time from query start to labeling this result (seconds)
        public long judgmentTimestampUnixMs; // Absolute timestamp of the label
        public int standardRelevance;  // Standard relevance (1=relevant 0=irrelevant, preset and not shown)
        public bool judgmentCorrect;   // Whether the judgment is correct (participantJudgment == standardRelevance; not judged = -1 counts as wrong)
    }

    [Serializable]
    public class SearchResultAOIData
    {
        public string queryId;         // Owning query QA/QB/QC/QD
        public int rank;               // Result position (1-10)
        public string docId;           // Document ID
        public float minX;             // Normalized screen coordinates (0–1)
        public float maxX;
        public float minY;
        public float maxY;
    }

    [Serializable]
    public struct SingleTestDataCollection
    {
        // User data
        public string UserName;
        public int UserAge;
        public int Gender; // 0: male, 1: female

        // Participant info (entered via the doctor console before the experiment, injected through ParticipantManager)
        public string participantID;      // Unique participant identifier (e.g. P001)
        public string cultureGroup;       // Culture group code: CHN/MYS/ID/GBR (ID = Indonesia)
        public string educationLevel;     // Undergraduate/Postgraduate/PhD
        public string vrExperience;       // Yes/No
        public string englishProficiency; // Low/Medium/High

        public String TestStartTimeStr;
        public String TestEndTimeStr;
        public int TestId;
        public string SessionId;

        // Overall data
        // Time-series based eye movement speed variance list  
        public List<EyeMovementDataPoint> EyeMovementDataPointList;

        // Time-series based Stimulate Event list;
        public List<EyeStimulateEventDataPoint> EyeStimulateEventDataPointList;

        public List<Vector2> EyeMovementPathOnDynamicGazeList;
        public List<Vector2> ObjectMovementPathOnDynamicGazeList;

        // Static object gaze test data
        // 2D CalibrationTest + FixedGazeTest
        public int StaticGazeOffsetCount; // calculate in final stage; 
        public float StaticGazeOffsetTimeDuration; // calculate in final stage;
        public float StaticGazeTotalTimeDuration; // calculate in final stage;
        public float StaticGazeAccuracy; // calculate in final stage

        public int TwoDCalibrationGazeOffsetCount; // done
        public float TwoDCalibrationGazeOffsetTimeDuration; // done
        public float TwoDCalibrationGazeTotalTimeDuration; // done
        public float TwoDCalibrationGazeAccuracy; // calculate in final stage

        public int FixedGazeOffsetCount; // done
        public float FixedGazeOffsetTimeDuration; // done
        public float FixedGazeTotalTimeDuration; // done
        public float FixedGazeAccuracy; // calculate in final stage
        
        public AreaIntDictionary AreaBasedStaticGazeOffsetCount;
        public AreaFloatDictionary AreaBasedStaticGazeOffsetTimeDuration;
        public AreaFloatDictionary AreaBasedStaticGazeTotalTimeDuration;
        public AreaFloatDictionary AreaBasedStaticGazeAccuracy; // calculate in final stage

        // Dynamic object gaze test data
        // 3D Moving Calibration Test
        public int DynamicGazeOffsetCount; // done
        public float DynamicGazeOffsetTimeDuration; // done
        public float DynamicGazeTotalDuration; // done
        public float DynamicGazeAccuracy; // calculate in final stage

        public AreaIntDictionary AreaBasedDynamicGazeOffsetCount;
        public AreaFloatDictionary AreaBasedDynamicGazeOffsetTimeDuration;
        public AreaFloatDictionary AreaBasedDynamicGazeTotalTimeDuration;
        public AreaFloatDictionary AreaBasedDynamicGazeAccuracy; // calculate in final stage

        // Saccadic test data
        // 2D Calibration Test & 3D Moving Calibration Test & Responsive Test
        public List<ReactionTimeCostDataPoint> AreaBasedSaccadicReactionTimeCostList;
        public float AvgSaccadicReactionTimeCost; // calculate in final stage
        public AreaFloatDictionary AreaBasedAvgSaccadicReactionTimeCost; // calculate in final stage

        // Overall Score
        public int ReactionSpeed;
        public int MotionGazeAbility;
        public int EyeMovementSuppressionAbility;
        public int StaticGazeAbility;
        public int EyeMovementRange;

        public float Scene1_TotalTime;
        public string Scene2_UserInput;
        public int Scene2_CorrectValue;
        public int Scene3_TotalQuestions;
        public int Scene3_CorrectAnswers;
        public float Scene3_Accuracy;
        public float Scene3_TotalTime;
        public SupermarketSceneData Scene4_Supermarket;
        public ShelfTaskManager.ShelfTrialData ShelfTrial;

        // New_DepthTrackingScene data
        public List<HandRayDataPoint> handRayDataPointList;
        public List<CoreTrialData> coreTrialDataList;
        public List<PhaseEvent> phaseEventList;

        // SART (Sustained Attention to Response Task) data
        public List<SARTTrialData> SARTTrialList;
        public SARTSummaryData SARTSummary;

        // Scene 2: virtual classroom visual-sequence monitoring data
        public List<ClassroomTrialData> ClassroomTrialList;
        public ClassroomSummaryData ClassroomSummary;

        // Scene 3: Stroop color-word interference test data
        public List<StroopTrialData> StroopTrialList;
        public StroopSummaryData StroopSummary;

        // Scene 4: reading comprehension task data
        public List<ReadingTrialData> ReadingTrialList;
        public ReadingSummaryData ReadingSummary;
        public List<ReadingAOIData> ReadingAOIList;

        // Scene 4: book search task data
        public List<BookSearchTrialData> BookSearchTrialList;
        public BookSearchSummaryData BookSearchSummary;

        // Scene 5: search relevance-judgment task data
        public List<SearchQueryData> SearchQueryList;
        public List<SearchResultJudgmentData> SearchResultJudgmentList;
        public List<SearchResultAOIData> SearchResultAOIList;

        public SingleTestDataCollection(string userName)
        {
            UserName = userName;
            UserAge = 0;
            Gender = 0;
            participantID = "";
            cultureGroup = "";
            educationLevel = "";
            vrExperience = "";
            englishProficiency = "";
            TestStartTimeStr = Utility.GetFormattedCurrentDateTime();
            TestEndTimeStr = "";
            TestId = 0;
            SessionId = "";

            EyeMovementDataPointList = new List<EyeMovementDataPoint>();
            EyeStimulateEventDataPointList = new List<EyeStimulateEventDataPoint>();

            ObjectMovementPathOnDynamicGazeList = new List<Vector2>();
            EyeMovementPathOnDynamicGazeList = new List<Vector2>();

            //======================================
            StaticGazeOffsetCount = 0;
            StaticGazeOffsetTimeDuration = 0;
            StaticGazeTotalTimeDuration = 0;
            StaticGazeAccuracy = 0;

            TwoDCalibrationGazeOffsetCount = 0;
            TwoDCalibrationGazeOffsetTimeDuration = 0;
            TwoDCalibrationGazeTotalTimeDuration = 0;
            TwoDCalibrationGazeAccuracy = 0;
            FixedGazeOffsetCount = 0;
            FixedGazeOffsetTimeDuration = 0;
            FixedGazeTotalTimeDuration = 0;
            FixedGazeAccuracy = 0;

            AreaBasedStaticGazeOffsetCount = new AreaIntDictionary();
            InitializeDictInt(AreaBasedStaticGazeOffsetCount);
            AreaBasedStaticGazeOffsetTimeDuration = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedStaticGazeOffsetTimeDuration);
            AreaBasedStaticGazeTotalTimeDuration = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedStaticGazeTotalTimeDuration);
            AreaBasedStaticGazeAccuracy = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedStaticGazeAccuracy);
            //======================================
            DynamicGazeOffsetCount = 0;
            DynamicGazeOffsetTimeDuration = 0;
            DynamicGazeTotalDuration = 0;
            DynamicGazeAccuracy = 0;

            AreaBasedDynamicGazeOffsetCount = new AreaIntDictionary();
            InitializeDictInt(AreaBasedDynamicGazeOffsetCount);
            AreaBasedDynamicGazeOffsetTimeDuration = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedDynamicGazeOffsetTimeDuration);
            AreaBasedDynamicGazeTotalTimeDuration = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedDynamicGazeTotalTimeDuration);
            AreaBasedDynamicGazeAccuracy = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedDynamicGazeAccuracy);

            //======================================
            AreaBasedSaccadicReactionTimeCostList = new List<ReactionTimeCostDataPoint>();
            AvgSaccadicReactionTimeCost = 0;
            AreaBasedAvgSaccadicReactionTimeCost = new AreaFloatDictionary();
            InitializeDictFloat(AreaBasedAvgSaccadicReactionTimeCost);
            
            ReactionSpeed = 0;
            MotionGazeAbility = 0;
            EyeMovementSuppressionAbility = 0;
            StaticGazeAbility = 0;
            EyeMovementRange = 0;

            Scene1_TotalTime = 0f;
            Scene2_UserInput = "";
            Scene2_CorrectValue = 0;
            Scene3_TotalQuestions = 0;
            Scene3_CorrectAnswers = 0;
            Scene3_Accuracy = 0f;
            Scene3_TotalTime = 0f;
            Scene4_Supermarket = new SupermarketSceneData();
            ShelfTrial = null;
            handRayDataPointList = new List<HandRayDataPoint>();
            coreTrialDataList = new List<CoreTrialData>();
            phaseEventList = new List<PhaseEvent>();
            SARTTrialList = new List<SARTTrialData>();
            SARTSummary = null;
            ClassroomTrialList = new List<ClassroomTrialData>();
            ClassroomSummary = null;
            StroopTrialList = new List<StroopTrialData>();
            StroopSummary = null;
            ReadingTrialList = new List<ReadingTrialData>();
            ReadingSummary = null;
            ReadingAOIList = new List<ReadingAOIData>();
            BookSearchTrialList = new List<BookSearchTrialData>();
            BookSearchSummary = null;
            SearchQueryList = new List<SearchQueryData>();
            SearchResultJudgmentList = new List<SearchResultJudgmentData>();
            SearchResultAOIList = new List<SearchResultAOIData>();
        }


        public static void InitializeDictFloat(AreaFloatDictionary dict)
        {
            for (int i = 0; i < (int)(RelativePosition.Count); i++)
            {
                var area = (RelativePosition)i;
                dict[area] = 0f;
            }
        }

        public static void InitializeDictInt(AreaIntDictionary dict)
        {
            for (int i = 0; i < (int)(RelativePosition.Count); i++)
            {
                var area = (RelativePosition)i;
                dict[area] = 0;
            }
        }

        private static float SafeAccuracy(float totalTime, float offsetTime)
        {
            if (totalTime <= Mathf.Epsilon)
                return 0f;

            return Mathf.Clamp01(1f - offsetTime / totalTime);
        }

        public void CalculateData()
        {
            TestEndTimeStr = Utility.GetFormattedCurrentDateTime();
            // Static Object Gaze Test;
            StaticGazeOffsetCount = TwoDCalibrationGazeOffsetCount + FixedGazeOffsetCount;
            StaticGazeOffsetTimeDuration = TwoDCalibrationGazeOffsetTimeDuration + FixedGazeOffsetTimeDuration;
            StaticGazeTotalTimeDuration = TwoDCalibrationGazeTotalTimeDuration + FixedGazeTotalTimeDuration;
            StaticGazeAccuracy = SafeAccuracy(StaticGazeTotalTimeDuration, StaticGazeOffsetTimeDuration);

            TwoDCalibrationGazeAccuracy = SafeAccuracy(TwoDCalibrationGazeTotalTimeDuration, TwoDCalibrationGazeOffsetTimeDuration);
            FixedGazeAccuracy = SafeAccuracy(FixedGazeTotalTimeDuration, FixedGazeOffsetTimeDuration);


            // Dynamic Object Gaze Test
            DynamicGazeAccuracy = SafeAccuracy(DynamicGazeTotalDuration, DynamicGazeOffsetTimeDuration);

            // Static and Dynamic Area Based Data
            for (int i = 0; i < (int)RelativePosition.Count; i++)
            {
                var relativeArea = (RelativePosition)i;
                AreaBasedStaticGazeAccuracy[relativeArea] =
                    SafeAccuracy(
                        AreaBasedStaticGazeTotalTimeDuration[relativeArea],
                        AreaBasedStaticGazeOffsetTimeDuration[relativeArea]);

                AreaBasedDynamicGazeAccuracy[relativeArea] =
                    SafeAccuracy(
                        AreaBasedDynamicGazeTotalTimeDuration[relativeArea],
                        AreaBasedDynamicGazeOffsetTimeDuration[relativeArea]);
            }

            // saccadic test data
            int totalCount = AreaBasedSaccadicReactionTimeCostList.Count;
            float totalSum = 0;
            var areaBasedCount = new AreaIntDictionary();
            InitializeDictInt(areaBasedCount);
            var areaBasedSum = new AreaFloatDictionary();
            InitializeDictFloat(areaBasedSum);
            
            foreach (var dataPoint in AreaBasedSaccadicReactionTimeCostList)
            {
                var area = dataPoint.RelativeArea;
                areaBasedCount[area]++;
                areaBasedSum[area] += dataPoint.TimeCost;
                totalSum += dataPoint.TimeCost;
            }

            for (int i = 0; i < (int)RelativePosition.Count; i++)
            {
                var relativeArea = (RelativePosition)i;
                AreaBasedAvgSaccadicReactionTimeCost[relativeArea] =
                    areaBasedCount[relativeArea] > 0
                        ? areaBasedSum[relativeArea] / areaBasedCount[relativeArea]
                        : 0f;
            }
            AvgSaccadicReactionTimeCost = totalCount > 0 ? totalSum / totalCount : 0f;
            
            //overall score
            ReactionSpeed = (int)(100 - 50* (AvgSaccadicReactionTimeCost - 700f) / 700f);
            MotionGazeAbility = (int)(DynamicGazeAccuracy * 100);
            StaticGazeAbility = (int)(StaticGazeAccuracy * 100);
            EyeMovementSuppressionAbility = (int)(FixedGazeAccuracy * 100);

            if (EyeMovementDataPointList != null && EyeMovementDataPointList.Count > 0)
            {
                var minVector2 = new Vector2(1, 1);
                var maxVector2 = new Vector2(-1, -1);

                foreach (var dp in EyeMovementDataPointList)
                {
                    minVector2 = Vector2.Min(minVector2, dp.ScreenSpaceGazePoint);
                    maxVector2 = Vector2.Max(maxVector2, dp.ScreenSpaceGazePoint);
                }

                var size =
                    (maxVector2.x - minVector2.x) *
                    (maxVector2.y - minVector2.y) /
                    (0.65f * 0.65f);

                EyeMovementRange =
                    Mathf.Clamp((int)(size * 100f), 0, 100);
            }
            else
            {
                EyeMovementRange = 0;
            }

            ReactionSpeed = Mathf.Clamp(ReactionSpeed, 0, 100);
            MotionGazeAbility = Mathf.Clamp(MotionGazeAbility, 0, 100);
            StaticGazeAbility = Mathf.Clamp(StaticGazeAbility, 0, 100);
            EyeMovementSuppressionAbility =
                Mathf.Clamp(EyeMovementSuppressionAbility, 0, 100);

            Scene1_TotalTime = GlobalTranscript.scene1TotalTime;
            Scene2_UserInput = GlobalTranscript.scene2UserInput;
            Scene2_CorrectValue = GlobalTranscript.scene2CorrectValue;
            Scene3_TotalQuestions = GlobalTranscript.scene3TotalQuestions;
            Scene3_CorrectAnswers = GlobalTranscript.scene3CorrectAnswers;
            Scene3_Accuracy = GlobalTranscript.scene3Accuracy;
            Scene3_TotalTime = GlobalTranscript.scene3TotalTime;
            Scene4_Supermarket = GlobalTranscript.scene4SupermarketData;
            ShelfTrial = GlobalTranscript.shelfTrialData;
        }
    }

    public static DataStorageManager Instance { get; private set; }

    /// <summary>Current task phase name (updated by CoreTaskManager.SetPhase, read by EyeTrackingManager when recording eye-tracking data).</summary>
    public static string ActivePhaseTag = "Idle";

    /// <summary>Current gaze AOI (updated each frame to the book cell number rowR_colC during the book search scene, read by EyeTrackingManager when recording eye-tracking data).</summary>
    public static string ActiveAOI = "";

    /// <summary>Current gaze local Canvas coordinates (mm, origin at center), updated each frame by the scene task manager, -9999 = unset.</summary>
    public static float ActiveGazeLocalX = -9999f;
    public static float ActiveGazeLocalY = -9999f;

    /// <summary>Whether the current gaze point is inside a scene AOI (bool), updated each frame by the scene task manager.</summary>
    public static bool ActiveInAOI = false;

    public SingleTestDataCollection TestDataCollection;

    private bool finalized = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        TestDataCollection = new SingleTestDataCollection("Subject_001");
        DontDestroyOnLoad(this.gameObject);
    }

    void Start()
    {
        DontDestroyOnLoad(this);
#if UNITY_ANDROID
        bool hasPermission = Permission.HasUserAuthorizedPermission(Permission.ExternalStorageRead) &&
                             Permission.HasUserAuthorizedPermission(Permission.ExternalStorageWrite);

        if (!hasPermission)
        {
            Permission.RequestUserPermissions(new string[]
                { Permission.ExternalStorageRead, Permission.ExternalStorageWrite });
        }
#endif
    }

    public void ReportSingleFrameEyeMovementDataPoint(EyeMovementDataPoint data)
    {
        TestDataCollection.EyeMovementDataPointList.Add(data);
    }

    public void RecordHandRayDataPoint(HandRayDataPoint data)
    {
        TestDataCollection.handRayDataPointList.Add(data);
    }

    public void RecordCoreTrialData(CoreTrialData data)
    {
        TestDataCollection.coreTrialDataList.Add(data);
    }

    public void RecordPhaseEvent(string eventName, float timestamp)
    {
        TestDataCollection.phaseEventList.Add(new PhaseEvent { eventName = eventName, timestamp = timestamp });
    }

    /// <summary>Records a single SART trial result.</summary>
    public void RecordSARTTrial(SARTTrialData data)
    {
        TestDataCollection.SARTTrialList.Add(data);
    }

    /// <summary>Records the SART summary and score.</summary>
    public void RecordSARTSummary(SARTSummaryData data)
    {
        TestDataCollection.SARTSummary = data;
    }

    /// <summary>Records a single virtual-classroom word-trial result.</summary>
    public void RecordClassroomTrial(ClassroomTrialData data)
    {
        TestDataCollection.ClassroomTrialList.Add(data);
    }

    /// <summary>Records the virtual-classroom summary and score.</summary>
    public void RecordClassroomSummary(ClassroomSummaryData data)
    {
        TestDataCollection.ClassroomSummary = data;
    }

    /// <summary>Records a single Stroop trial result.</summary>
    public void RecordStroopTrial(StroopTrialData data)
    {
        TestDataCollection.StroopTrialList.Add(data);
    }

    /// <summary>Records the Stroop summary and score.</summary>
    public void RecordStroopSummary(StroopSummaryData data)
    {
        TestDataCollection.StroopSummary = data;
    }

    /// <summary>Records a single reading-comprehension text-trial result.</summary>
    public void RecordReadingTrial(ReadingTrialData data)
    {
        TestDataCollection.ReadingTrialList.Add(data);
    }

    /// <summary>Records the reading-comprehension summary and score.</summary>
    public void RecordReadingSummary(ReadingSummaryData data)
    {
        TestDataCollection.ReadingSummary = data;
    }

    /// <summary>Records the on-screen AOI bounds of a reading text (normalized screen coordinates).</summary>
    public void RecordReadingAOI(ReadingAOIData data)
    {
        TestDataCollection.ReadingAOIList.Add(data);
    }

    /// <summary>Records a single book-search trial result.</summary>
    public void RecordBookSearchTrial(BookSearchTrialData data)
    {
        TestDataCollection.BookSearchTrialList.Add(data);
    }

    /// <summary>Records the book-search summary and score.</summary>
    public void RecordBookSearchSummary(BookSearchSummaryData data)
    {
        TestDataCollection.BookSearchSummary = data;
    }

    /// <summary>Records a single query result of the search judgment.</summary>
    public void RecordSearchQuery(SearchQueryData data)
    {
        TestDataCollection.SearchQueryList.Add(data);
    }

    /// <summary>Records a single result label of the search judgment.</summary>
    public void RecordSearchResultJudgment(SearchResultJudgmentData data)
    {
        TestDataCollection.SearchResultJudgmentList.Add(data);
    }

    /// <summary>Records the on-screen AOI bounds of a result entry (normalized screen coordinates).</summary>
    public void RecordSearchResultAOI(SearchResultAOIData data)
    {
        TestDataCollection.SearchResultAOIList.Add(data);
    }

    void Update()
    {
    }

    /// <summary>Injects participant info from ParticipantManager into the top-level data (age reuses UserAge).</summary>
    private void PopulateParticipantInfo()
    {
        var pm = ParticipantManager.Instance;
        if (pm == null) return;

        TestDataCollection.participantID = pm.participantID;
        TestDataCollection.cultureGroup = pm.cultureGroup;
        TestDataCollection.UserAge = pm.age;
        TestDataCollection.educationLevel = pm.educationLevel;
        TestDataCollection.vrExperience = pm.vrExperience;
        TestDataCollection.englishProficiency = pm.englishProficiency;
        if (!string.IsNullOrEmpty(pm.participantID))
            TestDataCollection.UserName = pm.participantID; // Backward compatibility: also write participantID into UserName
    }

    public void OnDataFinalized()
    {
        if (finalized) return;
        finalized = true;

        // Inject participant info (from ParticipantManager, entered via the doctor console before the experiment)
        PopulateParticipantInfo();

        // Generate the identifier once so both output files use exactly the
        // same yyyyMMdd_HHmmss value.
        string sessionId = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
        TestDataCollection.SessionId = sessionId;
        GlobalTranscript.SetScene3SessionId(sessionId);

        TestDataCollection.CalculateData();

        try
        {
            string exportDir = GetExportDirectory();
            Directory.CreateDirectory(exportDir);

            string json = JsonUtility.ToJson(TestDataCollection, true);
            string scene3TimestampJson =
                JsonUtility.ToJson(GlobalTranscript.scene3TimestampData, true);

            string fileName = $"test_result_{sessionId}.json";
            string scene3FileName = $"scene3_events_{sessionId}.json";
            string filePath = Path.Combine(exportDir, fileName);
            string scene3FilePath = Path.Combine(exportDir, scene3FileName);

            File.WriteAllText(filePath, json);
            File.WriteAllText(scene3FilePath, scene3TimestampJson);

            // New_DepthTrackingScene: export the LSL marker buffer (for EEG alignment)
            if (LSLMarkerManager.Instance != null && LSLMarkerManager.Instance.HasMarkers())
            {
                string lslFileName = $"lsl_markers_{sessionId}.json";
                string lslFilePath = Path.Combine(exportDir, lslFileName);
                LSLMarkerManager.Instance.SaveMarkersToFile(lslFilePath);
                Debug.Log($"LSL markers saved to: {lslFilePath}");
            }

            if (storagePath != null)
                storagePath.text =
                    $"Test result: {filePath}\nScene 3 events: {scene3FilePath}";

            Debug.Log($"Test data saved to: {filePath}");
            Debug.Log($"Scene 3 event timestamps saved to: {scene3FilePath}");

#if UNITY_ANDROID
            if (StatusUpdateManager.GetInstance() != null)
                StatusUpdateManager.GetInstance().SaveCurrentState("Finished");
#endif
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to save test data: {ex}");
        }
    }

    /// <summary>Export directory: the TestResults folder under the project root in the editor, and the app-private directory on device.</summary>
    private static string GetExportDirectory()
    {
#if UNITY_EDITOR
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        return Path.Combine(projectRoot, "TestResults");
#else
        return Application.persistentDataPath;
#endif
    }

    private void OnApplicationQuit()
    {
        // Fallback export of collected data when quitting midway (without a normal finalization)
        if (!finalized)
            OnDataFinalized();
    }


    /// <summary>
    /// Clears the data accumulated for the given scene (called when the doctor stops/skips the scene, discarding partial data).
    /// </summary>
    public void ClearSceneData(TimelineManager.TestState state)
    {
        switch (state)
        {
            case TimelineManager.TestState.TwoDCali:
                TestDataCollection.TwoDCalibrationGazeOffsetCount = 0;
                TestDataCollection.TwoDCalibrationGazeOffsetTimeDuration = 0;
                TestDataCollection.TwoDCalibrationGazeTotalTimeDuration = 0;
                TestDataCollection.TwoDCalibrationGazeAccuracy = 0;
                break;
            case TimelineManager.TestState.ThreeDCali:
                TestDataCollection.DynamicGazeOffsetCount = 0;
                TestDataCollection.DynamicGazeOffsetTimeDuration = 0;
                TestDataCollection.DynamicGazeTotalDuration = 0;
                TestDataCollection.DynamicGazeAccuracy = 0;
                TestDataCollection.EyeMovementPathOnDynamicGazeList?.Clear();
                TestDataCollection.ObjectMovementPathOnDynamicGazeList?.Clear();
                break;
            case TimelineManager.TestState.FixedGazedTest:
                TestDataCollection.FixedGazeOffsetCount = 0;
                TestDataCollection.FixedGazeOffsetTimeDuration = 0;
                TestDataCollection.FixedGazeTotalTimeDuration = 0;
                TestDataCollection.FixedGazeAccuracy = 0;
                break;
            case TimelineManager.TestState.UserTrafficTask:
                TestDataCollection.Scene1_TotalTime = 0f;
                break;
            case TimelineManager.TestState.UserFruitConnectionTask:
                TestDataCollection.Scene3_TotalQuestions = 0;
                TestDataCollection.Scene3_CorrectAnswers = 0;
                TestDataCollection.Scene3_Accuracy = 0f;
                TestDataCollection.Scene3_TotalTime = 0f;
                break;
            case TimelineManager.TestState.UserSupermarketTask:
                TestDataCollection.ShelfTrial = null;
                break;
            case TimelineManager.TestState.UserBookSearchTask:
                TestDataCollection.BookSearchTrialList?.Clear();
                TestDataCollection.BookSearchSummary = null;
                break;
            case TimelineManager.TestState.UserSARTTask:
                TestDataCollection.SARTTrialList?.Clear();
                TestDataCollection.SARTSummary = null;
                break;
            case TimelineManager.TestState.UserStroopTask:
                TestDataCollection.StroopTrialList?.Clear();
                TestDataCollection.StroopSummary = null;
                break;
            case TimelineManager.TestState.UserReadingTask:
                TestDataCollection.ReadingTrialList?.Clear();
                TestDataCollection.ReadingSummary = null;
                TestDataCollection.ReadingAOIList?.Clear();
                break;
            case TimelineManager.TestState.UserSearchJudgmentTask:
                TestDataCollection.SearchQueryList?.Clear();
                TestDataCollection.SearchResultJudgmentList?.Clear();
                TestDataCollection.SearchResultAOIList?.Clear();
                break;
            // Note: UserDepthTrackingTask is deliberately not cleared — data from completed trials is kept even when stopped midway
            case TimelineManager.TestState.UserDepthTrackingTask:
                break;
        }
    }

    public static void AddValueIntoAreaDict(Dictionary<RelativePosition, float> dict,
        RelativePosition area, float value)
    {
        if (dict.ContainsKey(area))
        {
            dict[area] += value;
        }
        else
        {
            dict[area] = value;
        }
    }
}

[Serializable]
public class AreaFloatDictionary : SerializableDictionary<RelativePosition, float>
{
    
}

[Serializable]
public class AreaIntDictionary : SerializableDictionary<RelativePosition, int>
{
    
}

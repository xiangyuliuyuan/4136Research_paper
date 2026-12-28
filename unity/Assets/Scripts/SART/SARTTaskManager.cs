using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// SART (Sustained Attention to Response Task, digit sustained attention response task) manager.
/// Standalone scene: digits 1-9 shown in white on a black background, each digit 250 ms followed by 900 ms of ring masking;
/// press the trigger for non-'3' digits (go), and do not press for '3' (no-go). After finishing, score on a 10-point scale.
/// The scene is generated and mounted in one click by the editor script SARTSceneBuilder.
/// </summary>
public class SARTTaskManager : MonoBehaviour
{
    public static SARTTaskManager Instance { get; private set; }

    [Header("显示组件")]
    [SerializeField] private TextMeshProUGUI digitText;     // Digit display (large white text)
    [SerializeField] private GameObject maskObject;          // Ring/pattern mask (classic SART)
    [SerializeField] private TextMeshProUGUI instructionText; // Task instruction shown before starting

    [Header("任务参数")]
    [SerializeField] private float digitDuration = 0.25f;    // Digit presentation duration (seconds)
    [SerializeField] private float maskDuration = 0.90f;     // Mask duration (seconds)
    [SerializeField] private float instructionDuration = 4f; // Instruction display duration (seconds)
    [SerializeField] private int totalTrials = 45;           // Total trials
    [SerializeField] private int noGoCount = 5;              // Number of no-go '3' trials
    [SerializeField] private int noGoDigit = 3;              // No-go digit

    public bool IsStarted { get; private set; }
    public bool IsFinished { get; private set; }

    // Trials for the current task (local cache, used for scoring)
    private readonly List<DataStorageManager.SARTTrialData> trials = new List<DataStorageManager.SARTTrialData>();

    // Current trial state
    private bool responseWindowActive = false;
    private bool pressedThisTrial = false;
    private float rtThisTrial = -1f;
    private float trialOnsetTime = 0f;
    private long responseUnixMsThisTrial = 0L;

    private void Awake()
    {
        Instance = this;
    }

    /// <summary>Start the SART task (called after TimelineManager jumps to this scene).</summary>
    public void StartSART()
    {
        if (IsStarted) return;
        IsStarted = true;
        IsFinished = false;
        trials.Clear();
        StartCoroutine(RunTask());
    }

    /// <summary>Cleanup when the doctor stops/skips: stop coroutines, hide digit and mask, reset state.</summary>
    public void StopSART()
    {
        StopAllCoroutines();
        HideStimuli();
        responseWindowActive = false;
        IsStarted = false;
        IsFinished = false;
        if (instructionText != null) instructionText.gameObject.SetActive(false);
        if (VoicePromptManager.Instance != null) VoicePromptManager.Instance.StopSpeaking();
    }

    private void Update()
    {
        // Detect the trigger inside the response window (first press edge) and record the reaction time.
        if (!responseWindowActive || pressedThisTrial) return;
        if (TryReadTrigger(out bool trig) && trig)
        {
            pressedThisTrial = true;
            rtThisTrial = Time.unscaledTime - trialOnsetTime;
            responseUnixMsThisTrial = Utility.GetCurrentUnixMs();
        }
    }

    private IEnumerator RunTask()
    {
        // Instruction + voice
        if (instructionText != null)
        {
            instructionText.text = LanguageManager.Pick("看到除数字3外的数字按A键", "Press the A button for each digit except 3");
            instructionText.gameObject.SetActive(true);
        }
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak(LanguageManager.Pick("看到除数字3外的数字按A键", "Press the A button for each digit except 3"));
        yield return new WaitForSecondsRealtime(instructionDuration);
        if (instructionText != null) instructionText.gameObject.SetActive(false);

        List<int> sequence = GenerateSequence();
        for (int i = 0; i < sequence.Count; i++)
        {
            int digit = sequence[i];
            yield return RunTrial(digit, digit == noGoDigit, i + 1);
        }

        FinishTask();
    }

    private IEnumerator RunTrial(int digit, bool isNoGo, int trialIndex)
    {
        // 1) Show the digit
        if (digitText != null)
        {
            digitText.text = digit.ToString();
            digitText.gameObject.SetActive(true);
        }
        if (maskObject != null) maskObject.SetActive(false);

        pressedThisTrial = false;
        rtThisTrial = -1f;
        responseUnixMsThisTrial = 0L;
        trialOnsetTime = Time.unscaledTime;
        long stimulusOnsetUnixMs = Utility.GetCurrentUnixMs(); // absolute time the digit appeared
        responseWindowActive = true;

        yield return new WaitForSecondsRealtime(digitDuration);

        // 2) Show the mask
        if (digitText != null) digitText.gameObject.SetActive(false);
        if (maskObject != null) maskObject.SetActive(true);

        yield return new WaitForSecondsRealtime(maskDuration);

        // 3) End this trial
        if (maskObject != null) maskObject.SetActive(false);
        responseWindowActive = false;

        bool correct = isNoGo ? !pressedThisTrial : pressedThisTrial;
        var td = new DataStorageManager.SARTTrialData
        {
            trialIndex = trialIndex,
            participantID = GetParticipantID(),
            digit = digit,
            isNoGo = isNoGo,
            pressed = pressedThisTrial,
            reactionTime = pressedThisTrial ? rtThisTrial * 1000f : -1f, // milliseconds
            correct = correct,
            stimulusOnsetUnixMs = stimulusOnsetUnixMs,
            responseUnixMs = pressedThisTrial ? responseUnixMsThisTrial : 0L,
        };
        trials.Add(td);
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordSARTTrial(td);
    }

    private void FinishTask()
    {
        HideStimuli();
        DataStorageManager.SARTSummaryData summary = ComputeScore();
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordSARTSummary(summary);

        IsFinished = true;

        if (instructionText != null)
        {
            instructionText.text = "测试结束，请稍候";
            instructionText.gameObject.SetActive(true);
        }
        Debug.Log($"[SART] 完成。总分={summary.totalScore:F1}/10（抑制 {summary.scoreCorrectInhibition:F1} + 稳定性 {summary.scoreCV:F1} + 遗漏 {summary.scoreOmission:F1}）");
    }

    private void HideStimuli()
    {
        if (digitText != null) digitText.gameObject.SetActive(false);
        if (maskObject != null) maskObject.SetActive(false);
    }

    /// <summary>Generate the trial sequence: noGoCount '3's + the remaining non-3 digits, randomly shuffled.</summary>
    private List<int> GenerateSequence()
    {
        var seq = new List<int>(totalTrials);
        for (int i = 0; i < noGoCount; i++) seq.Add(noGoDigit);
        while (seq.Count < totalTrials)
        {
            int d = Random.Range(1, 10); // 1–9
            if (d == noGoDigit) continue;
            seq.Add(d);
        }
        // Fisher-Yates shuffle
        for (int i = seq.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            int tmp = seq[i];
            seq[i] = seq[j];
            seq[j] = tmp;
        }
        return seq;
    }

    /// <summary>Summarize the score on a 10-point scale: no-go accuracy (6) + reaction-time stability (2) + omission errors (2).</summary>
    private DataStorageManager.SARTSummaryData ComputeScore()
    {
        int noGoCorrect = 0, falseAlarm = 0, omission = 0;
        var goRTs = new List<float>();

        foreach (var t in trials)
        {
            if (t.isNoGo)
            {
                if (t.correct) noGoCorrect++;
                else falseAlarm++;
            }
            else
            {
                if (t.correct) goRTs.Add(t.reactionTime);
                else omission++;
            }
        }

        int goCount = totalTrials - noGoCount;
        float noGoRate = noGoCount > 0 ? (float)noGoCorrect / noGoCount : 0f;

        // go reaction-time mean + coefficient of variation CV = standard deviation / mean
        float meanRT = 0f, cv = float.MaxValue;
        if (goRTs.Count > 0)
        {
            float sum = 0f;
            foreach (var r in goRTs) sum += r;
            meanRT = sum / goRTs.Count;

            if (goRTs.Count >= 2 && meanRT > 1e-6f)
            {
                float varSum = 0f;
                foreach (var r in goRTs) varSum += (r - meanRT) * (r - meanRT);
                float sd = Mathf.Sqrt(varSum / goRTs.Count);
                cv = sd / meanRT;
            }
        }

        // Scoring
        float noGoScore = noGoRate * 6f;
        float rtScore = cv <= 0.25f ? 2f : (cv <= 0.35f ? 1f : 0f);
        // Omission error score (2 points) = 2 × (correct go responses / total go trials)
        float omissionScore = goCount > 0 ? 2f * goRTs.Count / (float)goCount : 0f;
        float totalScore = noGoScore + rtScore + omissionScore;

        return new DataStorageManager.SARTSummaryData
        {
            participantID = GetParticipantID(),
            totalTrials = totalTrials,
            noGoCount = noGoCount,
            goCount = goCount,
            noGoCorrectCount = noGoCorrect,
            noGoCommissionCount = falseAlarm,
            goOmissionCount = omission,
            goReactionTimeMean = meanRT,
            goReactionTimeCV = cv,
            scoreCorrectInhibition = noGoScore,
            scoreCV = rtScore,
            scoreOmission = omissionScore,
            totalScore = totalScore,
        };
    }

    private string GetParticipantID()
    {
        return ParticipantManager.Instance != null ? ParticipantManager.Instance.GetParticipantID() : "unknown";
    }

    private static bool TryReadTrigger(out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }
}

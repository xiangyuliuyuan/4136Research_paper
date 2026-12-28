using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Scene 2: virtual classroom visual-sequence monitoring task manager.
/// A large screen at the front of the classroom continuously shows words (1.2 s each); press the A button when the target word "PE" appears,
/// and do not press for non-target words. About 50 words (5 target words), scored on a 10-point scale.
/// The scene is generated and wired up in one click by the editor script ClassroomSceneBuilder.
/// </summary>
public class ClassroomMonitorTaskManager : MonoBehaviour
{
    public static ClassroomMonitorTaskManager Instance { get; private set; }

    [Header("显示组件")]
    [SerializeField] private TextMeshProUGUI wordText;         // Word shown on the big screen
    [SerializeField] private TextMeshProUGUI instructionText;  // Instructions shown before the task starts
    [SerializeField] private TextMeshProUGUI maskText;         // Mask shown after the word disappears

    [Header("任务参数")]
    [SerializeField] private string targetWord = "体育";
    [SerializeField] private float wordDuration = 0.5f;        // Per-word display duration (seconds)
    [SerializeField] private float maskDuration = 0.7f;        // Mask duration (seconds)
    [SerializeField] private float instructionDuration = 4f;   // Instruction display duration (seconds)
    [SerializeField] private int totalWords = 50;              // Total number of words
    [SerializeField] private int targetCount = 5;              // Number of "PE" target words

    private static readonly string[] NonTargetWords =
    {
        "语文", "数学", "英语", "物理", "化学", "生物",
        "历史", "地理", "政治", "音乐", "美术",
    };

    public bool IsStarted { get; private set; }
    public bool IsFinished { get; private set; }

    private readonly List<DataStorageManager.ClassroomTrialData> trials =
        new List<DataStorageManager.ClassroomTrialData>();

    private bool responseWindowActive = false;
    private bool pressedThisTrial = false;
    private float rtThisTrial = -1f;
    private float trialOnsetTime = 0f;

    private void Awake()
    {
        Instance = this;
    }

    /// <summary>Starts the task (called after TimelineManager jumps to this scene).</summary>
    public void StartTask()
    {
        if (IsStarted) return;
        IsStarted = true;
        IsFinished = false;
        trials.Clear();
        StartCoroutine(RunTask());
    }

    /// <summary>Cleanup when the doctor stops/skips.</summary>
    public void StopTask()
    {
        StopAllCoroutines();
        HideWord();
        responseWindowActive = false;
        IsStarted = false;
        IsFinished = false;
        if (instructionText != null) instructionText.gameObject.SetActive(false);
        if (VoicePromptManager.Instance != null) VoicePromptManager.Instance.StopSpeaking();
    }

    private void Update()
    {
        if (!responseWindowActive || pressedThisTrial) return;
        if (TryReadConfirm(out bool pressed) && pressed)
        {
            pressedThisTrial = true;
            rtThisTrial = Time.unscaledTime - trialOnsetTime;
        }
    }

    private IEnumerator RunTask()
    {
        if (instructionText != null)
        {
            instructionText.text = "看到体育时立即按 A 键，其它词语不要按";
            instructionText.gameObject.SetActive(true);
        }
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak("看到体育时立即按 A 键，其它词语不要按");
        yield return new WaitForSecondsRealtime(instructionDuration);
        if (instructionText != null) instructionText.gameObject.SetActive(false);

        List<string> sequence = GenerateSequence();
        for (int i = 0; i < sequence.Count; i++)
        {
            string word = sequence[i];
            yield return RunTrial(word, word == targetWord);
        }

        FinishTask();
    }

    private IEnumerator RunTrial(string word, bool isTarget)
    {
        if (wordText != null)
        {
            wordText.text = word;
            wordText.gameObject.SetActive(true);
        }
        if (maskText != null) maskText.gameObject.SetActive(false);

        pressedThisTrial = false;
        rtThisTrial = -1f;
        trialOnsetTime = Time.unscaledTime;
        responseWindowActive = true;

        yield return new WaitForSecondsRealtime(wordDuration);

        // Word disappears and the mask is shown
        if (wordText != null) wordText.gameObject.SetActive(false);
        if (maskText != null) maskText.gameObject.SetActive(true);

        yield return new WaitForSecondsRealtime(maskDuration);

        if (maskText != null) maskText.gameObject.SetActive(false);
        responseWindowActive = false;

        bool correct = isTarget ? pressedThisTrial : !pressedThisTrial;
        var td = new DataStorageManager.ClassroomTrialData
        {
            word = word,
            isTarget = isTarget,
            pressed = pressedThisTrial,
            reactionTime = (isTarget && pressedThisTrial) ? rtThisTrial : -1f,
            correct = correct,
        };
        trials.Add(td);
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordClassroomTrial(td);
    }

    private void FinishTask()
    {
        HideWord();
        DataStorageManager.ClassroomSummaryData summary = ComputeScore();
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordClassroomSummary(summary);

        IsFinished = true;

        if (instructionText != null)
        {
            instructionText.text = "测试结束，请稍候";
            instructionText.gameObject.SetActive(true);
        }
        Debug.Log($"[Classroom] 完成。总分={summary.totalScore:F1}/10（目标 {summary.targetScore:F1} + 误报 {summary.falseAlarmScore:F1} + 反应时 {summary.rtScore:F1}）");
    }

    private void HideWord()
    {
        if (wordText != null) wordText.gameObject.SetActive(false);
        if (maskText != null) maskText.gameObject.SetActive(false);
    }

    /// <summary>Generates the word sequence: targetCount occurrences of "PE" plus the rest as non-target words, randomly shuffled.</summary>
    private List<string> GenerateSequence()
    {
        var seq = new List<string>(totalWords);
        for (int i = 0; i < targetCount; i++) seq.Add(targetWord);
        while (seq.Count < totalWords)
        {
            seq.Add(NonTargetWords[Random.Range(0, NonTargetWords.Length)]);
        }
        for (int i = seq.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            string tmp = seq[i];
            seq[i] = seq[j];
            seq[j] = tmp;
        }
        return seq;
    }

    /// <summary>Scores on a 10-point scale: target hit rate (7) + non-target false alarms (2) + reaction-time performance (1).</summary>
    private DataStorageManager.ClassroomSummaryData ComputeScore()
    {
        int targetCorrect = 0, falseAlarm = 0;
        var targetRTs = new List<float>();

        foreach (var t in trials)
        {
            if (t.isTarget)
            {
                if (t.pressed)
                {
                    targetCorrect++;
                    targetRTs.Add(t.reactionTime);
                }
            }
            else
            {
                if (t.pressed) falseAlarm++;
            }
        }

        int nonTargetCount = totalWords - targetCount;
        float targetCorrectRate = targetCount > 0 ? (float)targetCorrect / targetCount : 0f;

        float targetScore = targetCorrectRate * 7f;
        // Non-target false alarms (2 points): one point off per error (floor 0)
        float falseAlarmScore = Mathf.Max(0f, 2f - falseAlarm);

        float medianRT = Median(targetRTs);
        // Median RT of 400–800 ms earns 1 point; other ranges earn 0.5 points
        float rtScore = (medianRT >= 0.4f && medianRT <= 0.8f) ? 1f : 0.5f;

        return new DataStorageManager.ClassroomSummaryData
        {
            totalWords = totalWords,
            targetCount = targetCount,
            nonTargetCount = nonTargetCount,
            targetCorrect = targetCorrect,
            targetCorrectRate = targetCorrectRate,
            falseAlarmCount = falseAlarm,
            medianRT = medianRT,
            targetScore = targetScore,
            falseAlarmScore = falseAlarmScore,
            rtScore = rtScore,
            totalScore = targetScore + falseAlarmScore + rtScore,
        };
    }

    private static float Median(List<float> values)
    {
        if (values == null || values.Count == 0) return -1f;
        values.Sort();
        int n = values.Count;
        if (n % 2 == 1) return values[n / 2];
        return (values[n / 2 - 1] + values[n / 2]) / 2f;
    }

    private static bool TryReadConfirm(out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }
}

using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Scene 3: Stroop color-word interference test task manager.
/// Timing: fixate on "+" 300 ms → blank 100 ms → color word (until response or 1200 ms) → ITI 300-500 ms random.
/// Response: point the controller ray at the red/green/blue button + confirm with the trigger.
/// Score 10 points = accuracy 6 points + interference effect 4 points.
/// </summary>
public class StroopTaskManager : MonoBehaviour
{
    public static StroopTaskManager Instance { get; private set; }

    [Header("显示组件")]
    [SerializeField] private TextMeshProUGUI fixationText;   // "+"
    [SerializeField] private TextMeshProUGUI wordText;        // Color word
    [SerializeField] private TextMeshProUGUI instructionText; // Instruction

    [Header("按钮（红/绿/蓝）")]
    [SerializeField] private Transform redButton;
    [SerializeField] private Transform greenButton;
    [SerializeField] private Transform blueButton;

    [Header("手柄射线")]
    [SerializeField] private LineRenderer rayVisual; // Right-hand controller pointing ray

    [Header("任务参数")]
    [SerializeField] private float fixationDuration = 0.3f;   // Fixation "+" duration
    [SerializeField] private float blankDuration = 0.1f;      // Blank duration
    [SerializeField] private float wordTimeout = 1.2f;        // Maximum color-word presentation duration
    [SerializeField] private float itiMin = 0.3f;             // ITI lower bound
    [SerializeField] private float itiMax = 0.5f;             // ITI upper bound
    [SerializeField] private float instructionDuration = 5f;  // Instruction display duration
    [SerializeField] private int totalTrials = 45;            // Total trials

    public bool IsStarted { get; private set; }
    public bool IsFinished { get; private set; }

    private static readonly Color[] FontColors =
    {
        new Color(1f, 0f, 0f),       // 0 red (255,0,0)
        new Color(0f, 0.784f, 0f),   // 1 green (0,200,0)
        new Color(0f, 0f, 1f),       // 2 blue (0,0,255)
    };
    private static string[] Words => LanguageManager.UseEnglish
        ? new string[] { "RED", "GREEN", "BLUE" }
        : new string[] { "红", "绿", "蓝" };

    private readonly List<DataStorageManager.StroopTrialData> trials =
        new List<DataStorageManager.StroopTrialData>();

    private bool responseWindowActive = false;
    private float trialOnsetTime = 0f;
    private int currentFontColor = 0; // current correct answer (font color)
    private int currentResponse = -1; // currently selected color, -1 = none
    private float currentRT = -1f;    // reaction time of the current trial (seconds)
    private int hoveredButton = -1;    // button currently hovered by the ray (0/1/2)
    private long responseUnixMsThisTrial = 0L;

    private void Awake()
    {
        Instance = this;
    }

    public void StartTask()
    {
        if (IsStarted) return;
        IsStarted = true;
        IsFinished = false;
        trials.Clear();
        StartCoroutine(RunTask());
    }

    public void StopTask()
    {
        StopAllCoroutines();
        HideAll();
        responseWindowActive = false;
        IsStarted = false;
        IsFinished = false;
        if (instructionText != null) instructionText.gameObject.SetActive(false);
        if (VoicePromptManager.Instance != null) VoicePromptManager.Instance.StopSpeaking();
    }

    private void Update()
    {
        UpdateRayAndHover();

        if (!responseWindowActive || currentResponse >= 0) return;

        if (TryReadTrigger(out bool trig) && trig && hoveredButton >= 0)
        {
            currentResponse = hoveredButton;
            currentRT = Time.unscaledTime - trialOnsetTime; // record the true reaction time
            responseUnixMsThisTrial = Utility.GetCurrentUnixMs();
            responseWindowActive = false;
        }
    }

    /// <summary>Update the right-hand controller ray + button hover highlight; when the ray hits a button it stops at the button surface without passing through.</summary>
    private void UpdateRayAndHover()
    {
        if (rayVisual == null) return;
        if (!TryGetControllerRay(out Ray ray)) return;

        float len = 3f;
        int hitBtn = -1;
        if (Physics.Raycast(ray, out RaycastHit hit, len))
        {
            len = hit.distance; // ray stops at the hit point
            hitBtn = GetButtonIndex(hit.transform);
        }

        rayVisual.SetPosition(0, ray.origin);
        rayVisual.SetPosition(1, ray.origin + ray.direction * len);

        hoveredButton = hitBtn;
        HighlightButton(hitBtn);
    }

    private int GetButtonIndex(Transform t)
    {
        if (redButton != null && (t == redButton || t.IsChildOf(redButton))) return 0;
        if (greenButton != null && (t == greenButton || t.IsChildOf(greenButton))) return 1;
        if (blueButton != null && (t == blueButton || t.IsChildOf(blueButton))) return 2;
        return -1;
    }

    private void HighlightButton(int index)
    {
        SetHighlight(redButton, index == 0, 0);
        SetHighlight(greenButton, index == 1, 1);
        SetHighlight(blueButton, index == 2, 2);
    }

    private void SetHighlight(Transform btn, bool hovered, int colorIndex)
    {
        if (btn == null) return;
        var r = btn.GetComponent<Renderer>();
        if (r != null)
        {
            btn.localScale = hovered ? new Vector3(0.3f, 0.3f, 0.06f) : new Vector3(0.25f, 0.25f, 0.05f);
            r.material.color = hovered ? Color.Lerp(FontColors[colorIndex], Color.white, 0.5f) : FontColors[colorIndex];
        }
    }

    private IEnumerator RunTask()
    {
        if (instructionText != null)
        {
            instructionText.text = LanguageManager.Pick("看字的颜色，用射线选红/绿/蓝按钮，A键确认", "Check the color of the word, and select the corresponding color button.");
            instructionText.gameObject.SetActive(true);
        }
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak(LanguageManager.Pick("看字的颜色，用射线选择对应颜色按钮，按A键确认", "Check the color of the word, and select the corresponding color button."));
        yield return new WaitForSecondsRealtime(instructionDuration);
        if (instructionText != null) instructionText.gameObject.SetActive(false);

        List<(int word, int color)> seq = GenerateSequence();
        for (int i = 0; i < seq.Count; i++)
        {
            yield return RunTrial(seq[i].word, seq[i].color, i + 1);
        }

        FinishTask();
    }

    private IEnumerator RunTrial(int word, int color, int trialIndex)
    {
        // Fixation "+" 300 ms
        if (fixationText != null) fixationText.gameObject.SetActive(true);
        if (wordText != null) wordText.gameObject.SetActive(false);
        yield return new WaitForSecondsRealtime(fixationDuration);

        // Blank 100 ms
        if (fixationText != null) fixationText.gameObject.SetActive(false);
        yield return new WaitForSecondsRealtime(blankDuration);

        // Color word
        if (wordText != null)
        {
            wordText.text = Words[word];
            wordText.color = FontColors[color];
            wordText.gameObject.SetActive(true);
        }

        currentFontColor = color;
        currentResponse = -1;
        currentRT = -1f;
        responseUnixMsThisTrial = 0L;
        trialOnsetTime = Time.unscaledTime;
        long stimulusOnsetUnixMs = Utility.GetCurrentUnixMs(); // absolute time the color word appeared
        responseWindowActive = true;

        // Wait for response or timeout: once a response occurs (currentResponse >= 0), end early without waiting the full 1.2 s.
        while (Time.unscaledTime - trialOnsetTime < wordTimeout && currentResponse < 0)
        {
            yield return null;
        }

        responseWindowActive = false;
        if (wordText != null) wordText.gameObject.SetActive(false);

        // Judge
        bool correct = (currentResponse == currentFontColor);
        float rt = currentRT; // the true reaction time was already recorded in Update
        var td = new DataStorageManager.StroopTrialData
        {
            trialIndex = trialIndex,
            participantID = GetParticipantID(),
            word = word,
            fontColor = color,
            isCongruent = (word == color),
            responseColor = currentResponse,
            reactionTime = currentResponse >= 0 ? rt * 1000f : -1f, // milliseconds
            correct = correct,
            stimulusOnsetUnixMs = stimulusOnsetUnixMs,
            responseUnixMs = currentResponse >= 0 ? responseUnixMsThisTrial : 0L,
        };
        trials.Add(td);
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordStroopTrial(td);

        // ITI 300-500 ms random
        yield return new WaitForSecondsRealtime(Random.Range(itiMin, itiMax));
    }

    private void FinishTask()
    {
        HideAll();
        DataStorageManager.StroopSummaryData summary = ComputeScore();
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordStroopSummary(summary);

        IsFinished = true;

        if (instructionText != null)
        {
            instructionText.text = "测试结束，请稍候";
            instructionText.gameObject.SetActive(true);
        }
        Debug.Log($"[Stroop] 完成。总分={summary.totalScore:F1}/10（正确率 {summary.scoreAccuracy:F1} + 干扰 {summary.scoreInterference:F1}）");
    }

    private void HideAll()
    {
        if (fixationText != null) fixationText.gameObject.SetActive(false);
        if (wordText != null) wordText.gameObject.SetActive(false);
    }

    /// <summary>Generate a pseudo-random trial sequence: half congruent / half incongruent, balanced font colors, avoid 3 consecutive trials of the same condition or 2 consecutive trials of the same font color.</summary>
    private List<(int, int)> GenerateSequence()
    {
        var list = new List<(int, int)>();
        // Exact totalTrials: 45 → 8 congruent + 7 incongruent per color; 60 → 10 + 10 per color.
        int congruentPerColor = (totalTrials + 3) / 6;
        int incongruentPerColor = totalTrials / 6;

        // Congruent: word == color
        for (int c = 0; c < 3; c++)
            for (int i = 0; i < congruentPerColor; i++)
                list.Add((c, c));

        // Incongruent: word != color, alternate between the two non-color words (as balanced as possible).
        for (int c = 0; c < 3; c++)
        {
            int w = (c + 1) % 3;
            for (int i = 0; i < incongruentPerColor; i++)
            {
                list.Add((w, c));
                w = (w + 1) % 3;
                if (w == c) w = (w + 1) % 3; // skip the congruent word
            }
        }

        // Shuffle and try to satisfy the constraints (retry a few times).
        for (int attempt = 0; attempt < 50; attempt++)
        {
            Shuffle(list);
            if (MeetsConstraints(list)) break;
        }
        return list;
    }

    private static void Shuffle(List<(int, int)> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private static bool MeetsConstraints(List<(int, int)> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            // 3 consecutive trials of the same condition (congruent/incongruent)
            if (i >= 2)
            {
                bool a = list[i - 2].Item1 == list[i - 2].Item2;
                bool b = list[i - 1].Item1 == list[i - 1].Item2;
                bool c = list[i].Item1 == list[i].Item2;
                if (a == b && b == c) return false;
            }
            // 2 consecutive trials of the same font color
            if (i >= 1 && list[i].Item2 == list[i - 1].Item2) return false;
        }
        return true;
    }

    /// <summary>Summarize the score on a 10-point scale: accuracy (6) + interference effect (4).</summary>
    private DataStorageManager.StroopSummaryData ComputeScore()
    {
        int correctCount = 0;
        var congruentRTs = new List<float>();
        var incongruentRTs = new List<float>();

        foreach (var t in trials)
        {
            if (t.correct)
            {
                correctCount++;
                if (t.isCongruent) congruentRTs.Add(t.reactionTime);
                else incongruentRTs.Add(t.reactionTime);
            }
        }

        float accuracy = trials.Count > 0 ? (float)correctCount / trials.Count : 0f;
        float congruentMean = Mean(congruentRTs);
        float incongruentMean = Mean(incongruentRTs);
        float interferenceRT = incongruentMean - congruentMean; // milliseconds
        float interferenceRatio = congruentMean > 0f ? incongruentMean / congruentMean : float.MaxValue;

        // Accuracy score (6-point scale)
        float accuracyScore;
        float acc = accuracy * 100f;
        if (acc >= 95f) accuracyScore = 6f;
        else if (acc >= 90f) accuracyScore = 5f;
        else if (acc >= 85f) accuracyScore = 4f;
        else if (acc >= 80f) accuracyScore = 3f;
        else if (acc >= 70f) accuracyScore = 2f;
        else if (acc >= 60f) accuracyScore = 1f;
        else accuracyScore = 0f;

        // Interference effect score (4-point scale)
        float rtMs = interferenceRT; // already in milliseconds
        float interferenceScore;
        if (rtMs <= 50f || interferenceRatio <= 1.10f) interferenceScore = 4f;
        else if (rtMs <= 100f || interferenceRatio <= 1.20f) interferenceScore = 3f;
        else if (rtMs <= 150f || interferenceRatio <= 1.30f) interferenceScore = 2f;
        else if (rtMs <= 200f || interferenceRatio <= 1.40f) interferenceScore = 1f;
        else interferenceScore = 0f;

        return new DataStorageManager.StroopSummaryData
        {
            participantID = GetParticipantID(),
            totalTrials = trials.Count,
            correctCount = correctCount,
            accuracyRate = accuracy,
            congruentRTMean = congruentMean,
            incongruentRTMean = incongruentMean,
            interferenceRT = interferenceRT,
            interferenceRatio = interferenceRatio,
            scoreAccuracy = accuracyScore,
            scoreInterference = interferenceScore,
            totalScore = accuracyScore + interferenceScore,
        };
    }

    private static float Mean(List<float> values)
    {
        if (values == null || values.Count == 0) return 0f;
        float sum = 0f;
        foreach (var v in values) sum += v;
        return sum / values.Count;
    }

    private int GetHitButton()
    {
        if (!TryGetControllerRay(out Ray ray)) return -1;
        if (Physics.Raycast(ray, out RaycastHit hit, 100f))
        {
            Transform t = hit.transform;
            if (redButton != null && (t == redButton || t.IsChildOf(redButton))) return 0;
            if (greenButton != null && (t == greenButton || t.IsChildOf(greenButton))) return 1;
            if (blueButton != null && (t == blueButton || t.IsChildOf(blueButton))) return 2;
        }
        return -1;
    }

    private static bool TryGetControllerRay(out Ray ray)
    {
        ray = default;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (!device.isValid) return false;
        if (!device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos)) return false;
        if (!device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot)) return false;
        ray = new Ray(pos, rot * Vector3.forward);
        return true;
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

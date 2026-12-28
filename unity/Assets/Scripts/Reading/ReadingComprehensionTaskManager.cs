using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Scene 4: personal reading task manager (pure reading, builds the personal memory base, no questions).
/// Three-section cross-cultural version: 3 documents (M1/M2/M3) × 3 sections = 9 sections, each bound to a single country label (CN/UK/MY/ID/General).
/// Each document: title at top, 3 body sections shown simultaneously (each section has its own AOI). Free reading (max 90 s), press A to finish.
/// Eye tracking: intersect the gaze ray with the reading Canvas, determine which section it falls on → write ActiveAOI = that section's country label.
/// Offline, the four-country fixation points are aggregated from this to compute the boost.
/// </summary>
public class ReadingComprehensionTaskManager : MonoBehaviour
{
    public static ReadingComprehensionTaskManager Instance { get; private set; }

    [Header("显示组件")]
    [SerializeField] private TextMeshProUGUI titleText;        // Title (top, centered)
    [SerializeField] private TextMeshProUGUI bodyText;         // Body template: 3 sections are cloned from it at runtime (keep the original BodyText reference).
    [SerializeField] private TextMeshProUGUI[] paragraphTexts = new TextMeshProUGUI[3]; // 3 body sections (one AOI each; if not wired manually, Awake clones them from bodyText)
    [SerializeField] private TextMeshProUGUI promptText;       // Ready screen / status prompt
    [SerializeField] private TextMeshProUGUI debugText;        // Debug display (AOI alignment verification)

    [Header("任务参数")]
    [SerializeField] private float titleDuration = 1f;         // Title display duration (not counted in reading time)
    [SerializeField] private float maxReadingTime = 90f;       // Maximum reading time per document (seconds)
    [SerializeField] private float interTrialBlank = 2f;       // Blank between two documents (seconds)

    public bool IsStarted { get; private set; }
    public bool IsFinished { get; private set; }

    // 3 documents × 3 sections, each section bound to a single country label
    private static readonly string[] DocumentIDs = { "M1", "M2", "M3" };
    private static readonly string[] Titles = { "Social Harmony", "Festival Traditions", "Cultural Views on Education" };

    // 3 sections per document (each section is an independent AOI)
    private static readonly string[][] Paragraphs =
    {
        // M1 Social Harmony: P1=CN, P2=UK, P3=MY
        new[]
        {
            "Chinese social interaction is shaped by the long-standing value of interpersonal harmony and the concept of face. People tend to avoid direct confrontation and prefer tactful, indirect expressions to protect the dignity of all parties. These unwritten social norms still guide daily communication in both urban and rural communities.",
            "In the United Kingdom, social harmony relies heavily on implicit politeness and respect for personal privacy. Widely accepted behaviours such as orderly queuing reflect the expectation that individuals should maintain comfortable boundaries. This quiet restraint helps strangers coexist without unnecessary conflict in public spaces.",
            "Malaysia's multi-ethnic society builds social harmony through mutual respect across diverse ethnic and religious groups. Local people are mindful of different customs and beliefs, choosing careful wording to avoid causing offence. This shared awareness helps sustain peaceful daily interaction in mixed neighbourhoods.",
        },
        // M2 Festival Traditions: P1=ID, P2=CN, P3=UK
        new[]
        {
            "Festive customs across Indonesia vary widely from island to island, yet most celebrations prioritise community involvement. Rituals may blend ancestral beliefs with Islamic, Hindu or local folk traditions. Communal dances and shared feasts often bring large groups of residents together for collective celebration.",
            "For many Chinese families, the Lunar New Year remains the most meaningful festival. Its core is family reunion: relatives travel long distances to gather, share meals and exchange good wishes. Red decorations and festive couplets carry traditional symbolic hopes for health and prosperity.",
            "British traditional festivals are usually low-key and flexible, without rigid formal ceremonies. Events including Bonfire Night and local village fairs combine inherited folk customs with casual leisure. Many people separate public community activities from quiet private family time.",
        },
        // M3 Cultural Views on Education: P1=MY, P2=ID, P3=General
        new[]
        {
            "Malaysian school education places strong emphasis on racial and religious harmony. Teachers encourage students to respect peers from different cultural backgrounds and learn to cooperate thoughtfully. This multicultural awareness is embedded in regular classroom activities.",
            "Indonesian education balances respect for instructors, group collaboration and cultural diversity. School curricula introduce students to local languages and regional traditions. Peer assistance is promoted as an essential social skill alongside academic knowledge.",
            "Across many modern societies, education serves not only to transfer knowledge but also to pass on shared social values. While specific rules and customs differ, most systems aim to prepare young people to communicate politely and cooperate well within their communities.",
        },
    };

    // Country label of each section in each document (one-to-one with Paragraphs)
    private static readonly string[][] ParagraphCultures =
    {
        new[] { "CN", "UK", "MY" },
        new[] { "ID", "CN", "UK" },
        new[] { "MY", "ID", "General" },
    };

    private readonly List<DataStorageManager.ReadingTrialData> trials =
        new List<DataStorageManager.ReadingTrialData>();

    private DataStorageManager.ReadingTrialData lastTrial; // previous trial, used to backfill nextTrialReadyUnixMs

    // ==================== Reading AOI metadata ====================
    private bool aoiRecorded = false;
    private int currentDocIndex = -1;                       // index of the currently displayed document (0-2)
    private Vector2 lastGazeLocal = new Vector2(-9999f, -9999f);
    private bool lastInText = false;

    private void Awake()
    {
        Instance = this;
        SetupParagraphTexts();
    }

    // If the 3 sections are not wired manually in the Inspector, clone them from the bodyText template (vertically splitting the original body area) and hide the template.
    private void SetupParagraphTexts()
    {
        bool allWired = paragraphTexts != null && paragraphTexts.Length >= 3
            && paragraphTexts[0] != null && paragraphTexts[1] != null && paragraphTexts[2] != null;
        if (allWired) return;
        if (bodyText == null) return;

        Transform parent = bodyText.transform.parent;
        RectTransform baseRt = bodyText.rectTransform;
        float totalHeight = baseRt.sizeDelta.y;
        float bandHeight = totalHeight / 3f;
        // First section (top) center Y = original center + total height/2 - band height/2, then each subsequent section moves down by bandHeight.
        float startY = baseRt.anchoredPosition.y + totalHeight * 0.5f - bandHeight * 0.5f;

        paragraphTexts = new TextMeshProUGUI[3];
        for (int i = 0; i < 3; i++)
        {
            GameObject clone = Instantiate(bodyText.gameObject, parent);
            clone.name = $"ParagraphText{i + 1}";
            TextMeshProUGUI tmp = clone.GetComponent<TextMeshProUGUI>();
            RectTransform rt = clone.GetComponent<RectTransform>();
            rt.anchorMin = baseRt.anchorMin;
            rt.anchorMax = baseRt.anchorMax;
            rt.pivot = baseRt.pivot;
            rt.anchoredPosition = new Vector2(baseRt.anchoredPosition.x, startY - i * bandHeight);
            rt.sizeDelta = new Vector2(baseRt.sizeDelta.x, bandHeight);
            if (tmp != null) tmp.text = "";
            clone.SetActive(false);
            paragraphTexts[i] = tmp;
        }
        bodyText.gameObject.SetActive(false); // hide template
    }

    private void Update()
    {
        UpdateDebugText();
        UpdateGazeAOI();
    }

    private void UpdateDebugText()
    {
        if (debugText == null) return;
        string para = "外";
        if (lastInText && currentDocIndex >= 0 && currentDocIndex < DocumentIDs.Length)
        {
            int p = ParagraphFromLocal(lastGazeLocal);
            if (p >= 0 && p < 3) para = ParagraphCultures[currentDocIndex][p];
        }
        debugText.text = $"视线{(lastInText ? "段内" : "段外")}\n段落标签={para}\n注视({lastGazeLocal.x:F0},{lastGazeLocal.y:F0})";
    }

    // Intersect the gaze ray with the reading Canvas, determine which section it falls on → write ActiveAOI = that section's country label.
    private void UpdateGazeAOI()
    {
        if (IsStarted && !IsFinished && currentDocIndex >= 0)
        {
            bool ok = ComputeGazeLocalPoint(out Vector2 local);
            int para = ok ? ParagraphFromLocal(local) : -1;
            lastGazeLocal = ok ? local : new Vector2(-9999f, -9999f);
            lastInText = para >= 0;
            DataStorageManager.ActiveAOI = para >= 0 ? ParagraphCultures[currentDocIndex][para] : "";
            DataStorageManager.ActiveInAOI = para >= 0;
            DataStorageManager.ActiveGazeLocalX = ok ? local.x : -9999f;
            DataStorageManager.ActiveGazeLocalY = ok ? local.y : -9999f;
        }
        else
        {
            lastGazeLocal = new Vector2(-9999f, -9999f);
            lastInText = false;
            DataStorageManager.ActiveAOI = "";
            DataStorageManager.ActiveInAOI = false;
            DataStorageManager.ActiveGazeLocalX = -9999f;
            DataStorageManager.ActiveGazeLocalY = -9999f;
        }
    }

    // Intersect the gaze ray with the Canvas plane to get Canvas local coordinates (mm, origin at center).
    private bool ComputeGazeLocalPoint(out Vector2 local)
    {
        local = new Vector2(-9999f, -9999f);
        if (EyeTrackingManager.Instance == null) return false;
        Ray ray = EyeTrackingManager.Instance.GetGazeRay();
        if (paragraphTexts == null || paragraphTexts.Length == 0 || paragraphTexts[0] == null) return false;
        Transform canvasT = paragraphTexts[0].transform.parent; // Canvas
        if (canvasT == null) return false;

        Vector3 normal = canvasT.forward;
        float denom = Vector3.Dot(ray.direction, normal);
        if (Mathf.Abs(denom) < 1e-6f) return false;
        float t = Vector3.Dot(canvasT.position - ray.origin, normal) / denom;
        if (t < 0f) return false;
        Vector3 hit = ray.origin + ray.direction * t;
        Vector3 l = canvasT.InverseTransformPoint(hit);
        local = new Vector2(l.x, l.y);
        return true;
    }

    // Determine which section (0-2) the Canvas local coordinate falls on.
    private int ParagraphFromLocal(Vector2 local)
    {
        for (int i = 0; i < 3; i++)
        {
            Vector4 b = ParagraphBounds(i);
            if (local.x >= b.x && local.x <= b.y && local.y >= b.z && local.y <= b.w)
                return i;
        }
        return -1;
    }

    // Return the bounding box of section i as (minX, maxX, minY, maxY), Canvas local coordinates (mm, origin at center).
    private Vector4 ParagraphBounds(int i)
    {
        if (paragraphTexts == null || i < 0 || i >= paragraphTexts.Length || paragraphTexts[i] == null)
            return Vector4.zero;
        RectTransform r = paragraphTexts[i].rectTransform;
        float leftX = r.anchoredPosition.x - r.sizeDelta.x * 0.5f;
        float rightX = r.anchoredPosition.x + r.sizeDelta.x * 0.5f;
        float bottomY = r.anchoredPosition.y - r.sizeDelta.y * 0.5f;
        float topY = r.anchoredPosition.y + r.sizeDelta.y * 0.5f;
        return new Vector4(leftX, rightX, bottomY, topY);
    }

    public void StartTask()
    {
        if (IsStarted) return;
        IsStarted = true;
        IsFinished = false;
        trials.Clear();
        lastTrial = null;
        currentDocIndex = -1;
        DataStorageManager.ActivePhaseTag = "Reading";
        StartCoroutine(RunTask());
    }

    public void StopTask()
    {
        StopAllCoroutines();
        HideAll();
        IsStarted = false;
        IsFinished = false;
        currentDocIndex = -1;
        if (VoicePromptManager.Instance != null) VoicePromptManager.Instance.StopSpeaking();
    }

    private IEnumerator RunTask()
    {
        // Voice prompt (switched by language)
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak(LanguageManager.Pick("请注视文本完整阅读", "Please gaze at the text and read it completely."));

        // Ready screen
        if (promptText != null)
        {
            promptText.text = "Press A to start reading";
            promptText.gameObject.SetActive(true);
        }
        yield return WaitForConfirm();
        if (promptText != null) promptText.gameObject.SetActive(false);

        for (int i = 0; i < DocumentIDs.Length; i++)
        {
            yield return RunTrial(i);

            if (i < DocumentIDs.Length - 1)
            {
                if (promptText != null)
                {
                    promptText.text = "Get ready…";
                    promptText.gameObject.SetActive(true);
                }
                yield return new WaitForSecondsRealtime(interTrialBlank);
                if (promptText != null) promptText.gameObject.SetActive(false);
            }
        }

        FinishTask();
    }

    private IEnumerator RunTrial(int index)
    {
        currentDocIndex = index;

        // Title + 3 body sections shown simultaneously (each section an independent AOI).
        if (titleText != null)
        {
            titleText.text = Titles[index];
            titleText.gameObject.SetActive(true);
        }
        for (int p = 0; p < 3; p++)
        {
            if (paragraphTexts[p] != null)
            {
                paragraphTexts[p].text = Paragraphs[index][p];
                paragraphTexts[p].gameObject.SetActive(true);
            }
        }
        if (index == 0) RecordReadingAOIs();
        long textDisplayStartUnixMs = Utility.GetCurrentUnixMs();
        if (lastTrial != null)
            lastTrial.nextTrialReadyUnixMs = textDisplayStartUnixMs; // backfill the previous trial

        // Reading phase: max 90 s, press A to finish
        float readingStart = Time.unscaledTime;
        bool readDone = false;
        while ((Time.unscaledTime - readingStart) < maxReadingTime && !readDone)
        {
            if (TryReadConfirm(out bool p) && p)
                readDone = true;
            yield return null;
        }
        bool timeout = !readDone;
        float readingTime = Time.unscaledTime - readingStart;
        long readingEndUnixMs = Utility.GetCurrentUnixMs();

        yield return WaitForRelease(); // wait for A to be released

        if (titleText != null) titleText.gameObject.SetActive(false);
        for (int p = 0; p < 3; p++)
            if (paragraphTexts[p] != null) paragraphTexts[p].gameObject.SetActive(false);

        int wordCount = 0;
        for (int p = 0; p < 3; p++)
            wordCount += CountWords(Paragraphs[index][p]);

        var td = new DataStorageManager.ReadingTrialData
        {
            trialIndex = index + 1,
            participantID = GetParticipantID(),
            documentID = DocumentIDs[index],
            documentTitle = Titles[index],
            wordCount = wordCount,
            readingTime = readingTime,
            timeout = timeout,
            completion = !timeout,
            textDisplayStartUnixMs = textDisplayStartUnixMs,
            readingEndUnixMs = readingEndUnixMs,
            nextTrialReadyUnixMs = 0L,
        };
        trials.Add(td);
        lastTrial = td;
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordReadingTrial(td);

        currentDocIndex = -1;
    }

    private void FinishTask()
    {
        HideAll();
        DataStorageManager.ReadingSummaryData summary = ComputeSummary();
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordReadingSummary(summary);

        IsFinished = true;

        if (promptText != null)
        {
            promptText.text = "测试结束，请稍候";
            promptText.gameObject.SetActive(true);
        }
        Debug.Log($"[Reading] 完成。共 {summary.totalDocuments} 篇，完成 {summary.completedCount}，超时 {summary.timeoutCount}，平均阅读 {summary.averageReadingTime:F1}s");
    }

    private DataStorageManager.ReadingSummaryData ComputeSummary()
    {
        int timeoutCount = 0, completedCount = 0;
        float totalReadingTime = 0f;

        foreach (var t in trials)
        {
            totalReadingTime += t.readingTime;
            if (t.timeout) timeoutCount++;
            else completedCount++;
        }

        float avg = trials.Count > 0 ? totalReadingTime / trials.Count : 0f;

        return new DataStorageManager.ReadingSummaryData
        {
            participantID = GetParticipantID(),
            totalDocuments = trials.Count,
            totalReadingTime = totalReadingTime,
            averageReadingTime = avg,
            timeoutCount = timeoutCount,
            completedCount = completedCount,
        };
    }

    private void HideAll()
    {
        if (titleText != null) titleText.gameObject.SetActive(false);
        if (paragraphTexts != null)
            for (int p = 0; p < paragraphTexts.Length; p++)
                if (paragraphTexts[p] != null) paragraphTexts[p].gameObject.SetActive(false);
        if (promptText != null) promptText.gameObject.SetActive(false);
    }

    // ==================== Reading AOI metadata ====================
    // Record the AOI bounding box + country label for the 9 sections (3 documents × 3 sections); section text object positions are fixed, and all documents share the same set of bounding boxes.
    private void RecordReadingAOIs()
    {
        if (aoiRecorded) return;
        aoiRecorded = true;

        for (int d = 0; d < DocumentIDs.Length; d++)
        {
            for (int p = 0; p < 3; p++)
            {
                Vector4 b = ParagraphBounds(p);
                if (DataStorageManager.Instance != null)
                    DataStorageManager.Instance.RecordReadingAOI(new DataStorageManager.ReadingAOIData
                    {
                        documentID = DocumentIDs[d],
                        documentTitle = Titles[d],
                        paragraphIndex = p,
                        culture = ParagraphCultures[d][p],
                        minX = b.x, maxX = b.y, minY = b.z, maxY = b.w,
                    });
            }
        }
    }

    private IEnumerator WaitForConfirm()
    {
        while (true)
        {
            if (TryReadConfirm(out bool p) && p)
            {
                yield return WaitForRelease();
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator WaitForRelease()
    {
        while (true)
        {
            if (!(TryReadConfirm(out bool p) && p)) yield break;
            yield return null;
        }
    }

    private string GetParticipantID()
    {
        return ParticipantManager.Instance != null ? ParticipantManager.Instance.GetParticipantID() : "unknown";
    }

    private static int CountWords(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return text.Split(new[] { ' ', '\n', '\t' }, System.StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static bool TryReadConfirm(out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }
}

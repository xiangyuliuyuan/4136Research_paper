using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Scene 4: book search task manager (standalone scene).
/// A shelf with 3 rows x 4 columns = 12 cells, 3 books per cell, 36 books total. Each trial shuffles all book positions,
/// picks one keyword from the keyword list, and the target book is the only one that contains that keyword.
/// The participant points the controller ray at a spine (highlight), then pulls the trigger to grab; a correct grab advances to the next trial, a wrong one keeps the search going, with a 30 s timeout.
/// Flow: instructions -> 1 practice trial (not scored) -> 3 formal trials -> final scoring (10-point scale).
/// The scene is generated and wired up in one click by the editor script BookSearchSceneBuilder.
/// </summary>
public class BookSearchTaskManager : MonoBehaviour
{
    public static BookSearchTaskManager Instance { get; private set; }

    [Header("显示组件")]
    [SerializeField] private TextMeshProUGUI instructionText; // Pre-task instructions / end notice
    [SerializeField] private TextMeshProUGUI promptText;      // Target description / rest screen
    [SerializeField] private TextMeshProUGUI feedbackText;    // Found it / Not the target / Time out
    [SerializeField] private LineRenderer rayVisual;          // Right-controller ray
    [SerializeField] private TextMeshProUGUI debugText;       // Debug display (which book cell AOI the gaze is in)

    [Header("交互")]
    [SerializeField] private Transform rightController;       // Right controller
    [SerializeField] private Transform booksRoot;             // Root node holding all book bodies (direct children, in slot order)
    [Tooltip("书脊标题文字根节点（世界空间 Canvas 下，直接子物体按槽位顺序与书体一一对应）")]
    [SerializeField] private Transform titleTextsRoot;
    [SerializeField] private LayerMask bookLayer = 1 << 8;    // Layer for books (raycasts only user layer 8, so the floor/capsule does not steal the hit)
    [SerializeField] private float maxRayDistance = 30f;
    [Tooltip("手柄射线本地方向，默认 forward")]
    [SerializeField] private Vector3 rayLocalDirection = Vector3.forward;

    [Header("任务参数")]
    [SerializeField] private int rows = 3;
    [SerializeField] private int cols = 4;
    [SerializeField] private int booksPerCell = 3;
    [SerializeField] private float targetDescriptionDuration = 2f; // Duration the target description stays visible
    [SerializeField] private float searchTimeout = 30f;            // Per-trial search time limit
    [SerializeField] private float itiDuration = 5f;               // Inter-trial interval ("Get ready…")
    [SerializeField] private float instructionDuration = 6f;       // Instruction display duration

    // Book catalog data (non-serialized fields: editing the script takes effect without regenerating the scene; each keyword appears as a "whole word" only once, in the target title)
    private string[] trialKeywords = { "Habit", "Memory", "Focus", "Recall" };
    private string[] targetTitles =
    {
        "The Power of Habit",
        "Memory in Action",
        "Focus and Drive",
        "Recall in Depth",
    };
    private string[] fillerTitles =
    {
        // Distractor titles (5 with "Memory" + 4 each for Focus/Recall/Habit, 17 books total)
        "A Lost Memoir", "The Memento Box", "The New Member", "A Short Memo", "Sweet Memories", // Memory: look-alikes (mem*; "Memories" relaxed to 8 letters)
        "A Focused Mind", "Refocus the Lens", "Focuses on Art", "Defocus the Eye", // Focus: contains the "focus" substring
        "Recalls the Past", "Recoil and Reel", "The Record Set", "Reckon the Sum", // Recall: "Recalls" contains the substring + look-alikes
        "The Lost Habitat", "Inhabit the Cave", "Cohabit in Peace", "Old Habits Die", // Habit: contains the "habit" substring

        // Neutral fillers (each word ≤7 letters, contains no keyword)
        "The Visual Brain", "Neural Nets", "Social Mind", "The Reading Mind",
        "Sleep and Mind", "Motor Control", "Problem Solving", "Brain Plastic",
        "Number Sense", "The Social Animal", "Think Fast", "Top Brain",
        "Brain Aging", "Color and Vision", "Dreams and Signs",
    };
    private string[] authors =
    {
        "A. Turing", "B. Skinner", "C. Darwin", "D. Kahneman", "E. Loftus", "F. Crick",
        "G. Miller", "H. Ebbinghaus", "J. Piaget", "K. Lashley", "L. Vygotsky", "M. Wertheimer",
    };
    private Color[] bookColors =
    {
        new Color(0.78f, 0.62f, 0.55f), new Color(0.62f, 0.74f, 0.62f),
        new Color(0.60f, 0.68f, 0.80f), new Color(0.82f, 0.72f, 0.55f),
        new Color(0.72f, 0.66f, 0.78f), new Color(0.68f, 0.80f, 0.80f),
        new Color(0.80f, 0.70f, 0.65f), new Color(0.70f, 0.70f, 0.72f),
    };

    public bool IsStarted { get; private set; }
    public bool IsFinished { get; private set; }

    // Logical book (stable ID + title + color); shuffled and assigned to physical slots each trial
    private class LogicalBook
    {
        public string id;
        public string title;
        public Color color;
        public string author;
    }

    private readonly List<LogicalBook> logicalBooks = new List<LogicalBook>();
    private readonly List<BookItem> slots = new List<BookItem>();
    private readonly List<TextMeshProUGUI> titleTexts = new List<TextMeshProUGUI>();
    private readonly List<DataStorageManager.BookSearchTrialData> trials =
        new List<DataStorageManager.BookSearchTrialData>();

    private BookItem hoveredBook;
    private string previousTargetCell = ""; // Book cell of the previous target (avoids the same position in adjacent trials)

    private void Awake()
    {
        Instance = this;
    }

    /// <summary>Starts the book search task (called after TimelineManager jumps to this scene).</summary>
    public void StartTask()
    {
        if (IsStarted) return;
        IsStarted = true;
        IsFinished = false;
        trials.Clear();
        previousTargetCell = "";
        DataStorageManager.ActivePhaseTag = "BookSearch";
        CollectSlots();
        BuildLogicalBooks();
        StartCoroutine(RunTask());
    }

    /// <summary>Cleanup when the doctor stops/skips: stop coroutines, hide all prompts, reset state.</summary>
    public void StopTask()
    {
        StopAllCoroutines();
        HideAllText();
        DataStorageManager.ActiveAOI = ""; // Reset AOI
        if (VoicePromptManager.Instance != null) VoicePromptManager.Instance.StopSpeaking();
        IsStarted = false;
        IsFinished = false;
    }

    private void CollectSlots()
    {
        slots.Clear();
        titleTexts.Clear();
        if (booksRoot != null)
        {
            // Direct children follow creation order, guaranteeing a one-to-one match with the title text
            for (int i = 0; i < booksRoot.childCount; i++)
            {
                var b = booksRoot.GetChild(i) != null ? booksRoot.GetChild(i).GetComponent<BookItem>() : null;
                if (b != null) slots.Add(b);
            }
        }
        if (titleTextsRoot != null)
        {
            for (int i = 0; i < titleTextsRoot.childCount; i++)
            {
                var t = titleTextsRoot.GetChild(i) != null ? titleTextsRoot.GetChild(i).GetComponent<TextMeshProUGUI>() : null;
                if (t != null) titleTexts.Add(t);
            }
        }
    }

    private void BuildLogicalBooks()
    {
        logicalBooks.Clear();
        int id = 1;
        for (int k = 0; k < targetTitles.Length && k < trialKeywords.Length; k++)
        {
            logicalBooks.Add(new LogicalBook
            {
                id = $"B{id:D2}",
                title = targetTitles[k],
                color = bookColors.Length > 0 ? bookColors[id % bookColors.Length] : Color.gray,
                author = authors.Length > 0 ? authors[(id - 1) % authors.Length] : "Unknown",
            });
            id++;
        }
        foreach (var t in fillerTitles)
        {
            logicalBooks.Add(new LogicalBook
            {
                id = $"B{id:D2}",
                title = t,
                color = bookColors.Length > 0 ? bookColors[id % bookColors.Length] : Color.gray,
                author = authors.Length > 0 ? authors[(id - 1) % authors.Length] : "Unknown",
            });
            id++;
        }
    }

    private IEnumerator RunTask()
    {
        // Instruction prompt removed (no text, no voice)
        if (instructionText != null) instructionText.gameObject.SetActive(false);
        yield return new WaitForSecondsRealtime(1f);

        // 1 practice trial (recorded in data with isPractice=true, not scored)
        yield return RunTrial(0, 0, true);

        // 3 formal trials
        for (int k = 1; k < trialKeywords.Length; k++)
        {
            yield return RunTrial(k, k, false);
            if (k < trialKeywords.Length - 1)
                yield return ShowInterTrialRest();
        }

        FinishTask();
    }

    /// <summary>Inter-trial rest screen.</summary>
    private IEnumerator ShowInterTrialRest()
    {
        if (promptText != null)
        {
            promptText.text = "Get ready…";
            promptText.gameObject.SetActive(true);
        }
        yield return new WaitForSecondsRealtime(itiDuration);
        if (promptText != null) promptText.gameObject.SetActive(false);
    }

    private IEnumerator RunTrial(int keywordIdx, int trialIndex, bool isPractice)
    {
        string keyword = trialKeywords[keywordIdx];
        string targetTitle = targetTitles[keywordIdx];

        // 1. Shuffle the layout randomly and locate the target book
        int randomSeed = UnityEngine.Random.Range(1, int.MaxValue);
        LogicalBook targetBook = ShuffleLayout(targetTitle, randomSeed, out string layoutJson, out string metadataJson);

        // 2. Target description
        if (promptText != null)
        {
            promptText.text = $"Find the book with the exact word “{keyword}” in the title.";
            promptText.gameObject.SetActive(true);
        }
        long trialStartUnixMs = Utility.GetCurrentUnixMs(); // Moment the target description appears
        RecordPhaseEvent(!isPractice ? $"Trial{trialIndex}_Start" : "Practice_Start");

        yield return new WaitForSecondsRealtime(targetDescriptionDuration);

        // The target description stays visible throughout the search phase (no longer hidden after 2 s)
        long searchStartUnixMs = Utility.GetCurrentUnixMs(); // Moment timing starts
        RecordPhaseEvent(!isPractice ? $"Trial{trialIndex}_SearchStart" : "Practice_SearchStart");

        // 3. Search phase
        float searchStartTime = Time.unscaledTime;
        float deadline = searchStartTime + searchTimeout;
        bool found = false;
        bool timeout = false;
        int errorGrabs = 0;
        float foundTime = -1f;
        long trialEndUnixMs = 0;
        var grabTimes = new List<float>();
        var grabbedIDs = new List<string>();
        var grabUnixTimes = new List<long>();
        bool wasTriggerDown = false;

        while (Time.unscaledTime < deadline && !found)
        {
            bool down = TryReadTrigger(out bool trig) && trig;
            if (down && !wasTriggerDown && hoveredBook != null) // Trigger rising edge
            {
                float t = Time.unscaledTime - searchStartTime;
                grabTimes.Add(t);
                grabbedIDs.Add(hoveredBook.bookID);
                grabUnixTimes.Add(Utility.GetCurrentUnixMs());
                RecordPhaseEvent(!isPractice ? $"Trial{trialIndex}_Grab" : "Practice_Grab");

                if (hoveredBook.bookID == targetBook.id)
                {
                    found = true;
                    foundTime = t;
                    trialEndUnixMs = Utility.GetCurrentUnixMs(); // End = the moment of a correct grab
                    if (feedbackText != null)
                    {
                        feedbackText.text = "Found it!";
                        feedbackText.gameObject.SetActive(true);
                    }
                    yield return new WaitForSecondsRealtime(1f); // Let the participant see the feedback
                    if (feedbackText != null) feedbackText.gameObject.SetActive(false);
                }
                else
                {
                    errorGrabs++;
                    if (feedbackText != null)
                    {
                        feedbackText.text = "Not the target";
                        feedbackText.gameObject.SetActive(true);
                    }
                    yield return new WaitForSecondsRealtime(1f);
                    if (feedbackText != null) feedbackText.gameObject.SetActive(false);
                }
            }
            wasTriggerDown = down;
            yield return null;
        }

        if (!found)
        {
            timeout = true;
            trialEndUnixMs = Utility.GetCurrentUnixMs(); // End = the moment of timeout
            if (feedbackText != null)
            {
                feedbackText.text = "Time out";
                feedbackText.gameObject.SetActive(true);
            }
            yield return new WaitForSecondsRealtime(1f);
            if (feedbackText != null) feedbackText.gameObject.SetActive(false);
        }

        RecordPhaseEvent(!isPractice ? $"Trial{trialIndex}_End" : "Practice_End");

        // 4. Record (both practice and formal trials are recorded, distinguished by isPractice)
        {
            var td = new DataStorageManager.BookSearchTrialData
            {
                trialIndex = trialIndex,
                keyword = keyword,
                participantID = GetParticipantID(),
                isPractice = isPractice,
                targetBookID = targetBook.id,
                targetGridPosition = FindGridPosition(targetBook.id),
                targetFound = found,
                timeToFind = found ? foundTime : -1f,
                timeout = timeout,
                errorGrabs = errorGrabs,
                grabTimestamps = grabTimes,
                grabbedBookIDs = grabbedIDs,
                totalTrialTime = found ? foundTime : searchTimeout,
                trialStartUnixMs = trialStartUnixMs,
                searchStartUnixMs = searchStartUnixMs,
                trialEndUnixMs = trialEndUnixMs,
                grabUnixTimestamps = grabUnixTimes,
                randomSeed = randomSeed,
                bookLayout = layoutJson,
                bookMetadata = metadataJson,
                keywordPosition = targetTitle.IndexOf(keyword, StringComparison.OrdinalIgnoreCase),
            };
            trials.Add(td);
            if (DataStorageManager.Instance != null)
                DataStorageManager.Instance.RecordBookSearchTrial(td);
        }
    }

    private string GetParticipantID()
    {
        return ParticipantManager.Instance != null
            ? ParticipantManager.Instance.GetParticipantID()
            : "unknown";
    }

    private void FinishTask()
    {
        HideAllText();
        DataStorageManager.ActiveAOI = ""; // Reset AOI so it does not leak into the next scene
        DataStorageManager.BookSearchSummaryData summary = ComputeScore();
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordBookSearchSummary(summary);

        IsFinished = true;

        if (instructionText != null)
        {
            instructionText.text = "测试结束，请稍候";
            instructionText.gameObject.SetActive(true);
        }
        Debug.Log($"[BookSearch] 完成。总分={summary.totalScore:F1}/10（找到 {summary.foundCount}/3，错误抓取 {summary.totalErrorGrabs}，超时 {summary.timeoutCount}）");
    }

    private void HideAllText()
    {
        if (instructionText != null) instructionText.gameObject.SetActive(false);
        if (promptText != null) promptText.gameObject.SetActive(false);
        if (feedbackText != null) feedbackText.gameObject.SetActive(false);
    }

    /// <summary>Shuffles the logical books and assigns them to physical slots; returns the target book (matched by title). The target must not share a cell with the previous trial's target.</summary>
    private LogicalBook ShuffleLayout(string targetTitle, int seed, out string layoutJson, out string metadataJson)
    {
        var order = new List<LogicalBook>(logicalBooks);
        var rng = new System.Random(seed);
        // Fisher-Yates
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        LogicalBook target = null;
        // Keep the target book out of the previous trial's cell if possible: reshuffle up to 20 times
        for (int attempt = 0; attempt < 20; attempt++)
        {
            string targetCell = FindGridPositionOf(order, targetTitle);
            if (targetCell != previousTargetCell) break;
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
        }

        // Assign to physical slots + update spine title text
        for (int i = 0; i < slots.Count && i < order.Count; i++)
        {
            var lb = order[i];
            slots[i].SetBook(lb.id, lb.title, lb.color);
            if (i < titleTexts.Count && titleTexts[i] != null)
                titleTexts[i].text = lb.title;
            if (lb.title == targetTitle) target = lb;
        }

        previousTargetCell = FindGridPositionOf(order, targetTitle);

        layoutJson = BuildLayoutJson(order);
        metadataJson = BuildMetadataJson(order);
        return target;
    }

    /// <summary>Finds the target book's cell ("rowR_colC") in the given order by title.</summary>
    private string FindGridPositionOf(List<LogicalBook> order, string targetTitle)
    {
        for (int i = 0; i < order.Count && i < slots.Count; i++)
        {
            if (order[i].title == targetTitle)
                return $"row{slots[i].gridRow}_col{slots[i].gridCol}";
        }
        return "";
    }

    /// <summary>The target book's cell under the current assignment.</summary>
    private string FindGridPosition(string bookID)
    {
        foreach (var s in slots)
            if (s != null && s.bookID == bookID)
                return $"row{s.gridRow}_col{s.gridCol}";
        return "";
    }

    private string BuildLayoutJson(List<LogicalBook> order)
    {
        // E.g. {"row1_col1":["B01","B02","B03"], ...}
        var sb = new StringBuilder();
        sb.Append('{');
        bool firstCell = true;
        for (int r = 1; r <= rows; r++)
        {
            for (int c = 1; c <= cols; c++)
            {
                if (!firstCell) sb.Append(',');
                firstCell = false;
                sb.Append($"\"row{r}_col{c}\":[");
                bool firstBook = true;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i] == null) continue;
                    if (slots[i].gridRow != r || slots[i].gridCol != c) continue;
                    if (!firstBook) sb.Append(',');
                    firstBook = false;
                    sb.Append('"').Append(slots[i].bookID).Append('"');
                }
                sb.Append(']');
            }
        }
        sb.Append('}');
        return sb.ToString();
    }

    private string BuildMetadataJson(List<LogicalBook> order)
    {
        // E.g. {"B01":{"title":"...","author":"...","color":"#RRGGBB"}, ...}
        var sb = new StringBuilder();
        sb.Append('{');
        for (int i = 0; i < order.Count; i++)
        {
            if (i > 0) sb.Append(',');
            var b = order[i];
            sb.Append('"').Append(b.id).Append("\":{\"title\":\"")
              .Append(b.title).Append("\",\"author\":\"")
              .Append(b.author).Append("\",\"color\":\"")
              .Append(ColorUtility.ToHtmlStringRGB(b.color)).Append("\"}");
        }
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>Scores on a 10-point scale: +3 per find, -0.5 per wrong grab (clamped to 0 per trial), 0 on timeout; +1 bonus if all 3 are found with at most 1 total error. Practice trials are excluded.</summary>
    private DataStorageManager.BookSearchSummaryData ComputeScore()
    {
        int foundCount = 0, timeoutCount = 0, totalErrorGrabs = 0, formalCount = 0;
        float foundScore = 0f, errorPenalty = 0f;

        foreach (var t in trials)
        {
            if (t.isPractice) continue; // Practice trials are not scored and are excluded from formal statistics
            formalCount++;
            if (t.targetFound)
            {
                foundCount++;
                foundScore += 3f;
                // Per-trial penalty capped at 3 (i.e. the trial's minimum score is 0)
                errorPenalty += Mathf.Min(3f, 0.5f * t.errorGrabs);
            }
            else if (t.timeout)
            {
                timeoutCount++;
            }
            totalErrorGrabs += t.errorGrabs;
        }

        float bonus = (foundCount == 3 && totalErrorGrabs <= 1) ? 1f : 0f;
        float totalScore = foundScore - errorPenalty + bonus;

        return new DataStorageManager.BookSearchSummaryData
        {
            participantID = GetParticipantID(),
            totalTrials = formalCount,
            foundCount = foundCount,
            timeoutCount = timeoutCount,
            totalErrorGrabs = totalErrorGrabs,
            foundScore = foundScore,
            errorPenalty = errorPenalty,
            bonus = bonus,
            totalScore = totalScore,
        };
    }

    private void Update()
    {
        // Refresh the ray and hover highlight every frame so the ray does not get stuck while coroutines wait during "found / timeout / interval".
        UpdateRayAndHover();
        // Refresh the gaze's book cell (AOI) every frame and write it into the eye-tracking data stream (during formal/practice trials)
        if (IsStarted && !IsFinished)
            UpdateEyeAOI();
        else
            DataStorageManager.ActiveAOI = "";
        UpdateDebugText();
    }

    // Real-time display of the gaze's book cell AOI (display removed)
    private void UpdateDebugText()
    {
        if (debugText == null) return;
        if (debugText.gameObject.activeSelf) debugText.gameObject.SetActive(false);
    }

    private void UpdateRayAndHover()
    {
        BookItem hitBook = null;
        if (rightController != null && TryGetControllerRay(out Ray ray))
        {
            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, bookLayer))
            {
                hitBook = hit.collider.GetComponentInParent<BookItem>();
                if (rayVisual != null)
                {
                    rayVisual.enabled = true;
                    rayVisual.SetPosition(0, ray.origin);
                    rayVisual.SetPosition(1, ray.origin + ray.direction * hit.distance); // The ray stops at the hit surface without passing through
                }
            }
            else if (rayVisual != null)
            {
                rayVisual.enabled = true;
                rayVisual.SetPosition(0, ray.origin);
                rayVisual.SetPosition(1, ray.origin + ray.direction * maxRayDistance);
            }
        }
        else if (rayVisual != null)
        {
            rayVisual.enabled = false; // Hide when there is no valid controller ray
        }

        if (hoveredBook != hitBook)
        {
            if (hoveredBook != null) hoveredBook.SetHover(false);
            hoveredBook = hitBook;
            if (hoveredBook != null) hoveredBook.SetHover(true);
        }
    }

    /// <summary>Determines which book the eye-tracking gaze ray hits (the same ray used to draw the red crosshair dot), infers the gaze's book cell (AOI), and writes it into DataStorageManager.ActiveAOI.</summary>
    private void UpdateEyeAOI()
    {
        string aoi = "";
        var etm = EyeTrackingManager.Instance;
        if (etm != null)
        {
            Ray ray = etm.GetGazeRay();
            if (Physics.Raycast(ray, out RaycastHit hit, 50f, bookLayer))
            {
                var book = hit.collider.GetComponentInParent<BookItem>();
                if (book != null)
                    aoi = $"row{book.gridRow}_col{book.gridCol}";
            }
        }
        DataStorageManager.ActiveAOI = aoi;
        DataStorageManager.ActiveInAOI = !string.IsNullOrEmpty(aoi);
    }

    private void RecordPhaseEvent(string eventName)
    {
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordPhaseEvent(eventName, Time.unscaledTime);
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

    private static bool TryReadTrigger(out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }
}

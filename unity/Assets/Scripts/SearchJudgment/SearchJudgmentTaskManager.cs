using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Scene 5: search relevance judgment task manager (standalone scene).
/// Flow: ready screen → 4 queries; each query shows the query text at top + 10 BM25 result entries (title + summary + Relevant/Not Relevant buttons).
/// The participant points at a button with the controller ray and presses the trigger to mark it (relevant→green, not relevant→red, locked); after marking all, click Submit to proceed to the next query.
/// Each query allows at most 120 seconds; unmarked results are skipped on timeout. Data is written to DataStorageManager.
/// </summary>
public class SearchJudgmentTaskManager : MonoBehaviour
{
    public static SearchJudgmentTaskManager Instance { get; private set; }

    [Header("显示组件")]
    [SerializeField] private TextMeshProUGUI promptText;                        // Ready screen
    [SerializeField] private TextMeshProUGUI queryText;                         // Query text
    [SerializeField] private TextMeshProUGUI debugText;                         // Debug display (bottom-left of screen)
    [SerializeField] private TextMeshProUGUI[] entryTitleTexts = new TextMeshProUGUI[10];   // Result titles
    [SerializeField] private TextMeshProUGUI[] entrySummaryTexts = new TextMeshProUGUI[10]; // Result summaries
    [SerializeField] private SearchButton[] relevantButtons = new SearchButton[10];
    [SerializeField] private SearchButton[] notRelevantButtons = new SearchButton[10];
    [SerializeField] private SearchButton submitButton;

    [Header("交互")]
    [SerializeField] private Transform rightController;
    [SerializeField] private LineRenderer rayVisual;
    [SerializeField] private LayerMask buttonLayer = ~0;
    [SerializeField] private float maxRayDistance = 30f;
    [SerializeField] private Vector3 rayLocalDirection = Vector3.forward;

    [Header("任务参数")]
    [SerializeField] private float queryTimeout = 120f;

    public bool IsStarted { get; private set; }
    public bool IsFinished { get; private set; }

    private readonly int[] judgments = new int[10];          // -1 not judged, 0 not relevant, 1 relevant
    private readonly float[] judgmentTimes = new float[10];
    private readonly long[] judgmentTimestamps = new long[10];

    private SearchButton hoveredButton;

    private void Awake()
    {
        Instance = this;
    }

    private void Update()
    {
        // Refresh the ray visualization every frame (including ready screen / query gaps); hit-test results are read by the RunQuery loop.
        UpdateRayAndHover();
        DebugLogRayInfo();
        UpdateDebugText();
        UpdateGazeAOI();
    }

    // Eye-tracking AOI + fixation Canvas local coordinates: intersect the 3D gaze ray (the same one used for the crosshair red dot) with the Canvas.
    private void UpdateGazeAOI()
    {
        if (IsStarted && !IsFinished)
        {
            bool ok = ComputeGazeLocalPoint(out Vector2 local);
            int e = ok ? EntryFromLocal(local) : -1;
            DataStorageManager.ActiveAOI = e >= 0 ? $"entry{e + 1}" : "";
            DataStorageManager.ActiveInAOI = e >= 0;
            DataStorageManager.ActiveGazeLocalX = ok ? local.x : -9999f;
            DataStorageManager.ActiveGazeLocalY = ok ? local.y : -9999f;
        }
        else
        {
            DataStorageManager.ActiveAOI = "";
            DataStorageManager.ActiveInAOI = false;
            DataStorageManager.ActiveGazeLocalX = -9999f;
            DataStorageManager.ActiveGazeLocalY = -9999f;
        }
    }

    private void UpdateDebugText()
    {
        if (debugText == null) return;
        string status;
        if (rightController == null)
        {
            status = "RC=NULL";
        }
        else
        {
            Ray ray = new Ray(rightController.position, rightController.rotation * rayLocalDirection);
            bool hit = Physics.Raycast(ray, out RaycastHit hi, maxRayDistance, buttonLayer);
            status = $"RC={rightController.name}\nHIT={(hit ? hi.collider.name : "无")}\nHOV={(hoveredButton != null ? hoveredButton.name : "null")}";
        }
        int rayEntry = RaycastGazeToEntry();
        status += $"\n射线条目{(rayEntry >= 0 ? (rayEntry + 1).ToString() : "外")}";
        debugText.text = status;
    }

    // Intersect the gaze ray with the Canvas plane to get Canvas local coordinates (mm, origin at center).
    private bool ComputeGazeLocalPoint(out Vector2 local)
    {
        local = new Vector2(-9999f, -9999f);
        if (EyeTrackingManager.Instance == null) return false;
        Ray ray = EyeTrackingManager.Instance.GetGazeRay();
        if (entryTitleTexts.Length == 0 || entryTitleTexts[0] == null) return false;
        Transform canvasT = entryTitleTexts[0].transform.parent; // Canvas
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

    // Determine which result entry the Canvas local coordinate falls on.
    private int EntryFromLocal(Vector2 local)
    {
        for (int i = 0; i < 10; i++)
        {
            float y = 1250f - i * 255f;
            // local uses the Canvas center as origin (mm). Title/summary left-anchored x=120, width 1500 → center coordinates -1180~+320.
            if (local.x >= -1180f && local.x <= 320f && local.y >= y - 127.5f && local.y <= y + 112f)
                return i;
        }
        return -1;
    }

    private int RaycastGazeToEntry()
    {
        if (!ComputeGazeLocalPoint(out Vector2 local)) return -1;
        return EntryFromLocal(local);
    }

    public void StartTask()
    {
        if (IsStarted) return;
        IsStarted = true;
        IsFinished = false;
        DataStorageManager.ActivePhaseTag = "SearchJudgment";
        DebugLogSetup();
        StartCoroutine(RunTask());
    }

    public void StopTask()
    {
        StopAllCoroutines();
        HideAll();
        IsStarted = false;
        IsFinished = false;
        if (VoicePromptManager.Instance != null) VoicePromptManager.Instance.StopSpeaking();
    }

    private IEnumerator RunTask()
    {
        // Ready screen
        if (promptText != null)
        {
            promptText.text = "You will see 4 queries.\nFor each result, mark it as Relevant or Not Relevant.";
            promptText.gameObject.SetActive(true);
        }
        yield return WaitForConfirm();
        if (promptText != null) promptText.gameObject.SetActive(false);

        for (int q = 0; q < SearchJudgmentData.QueryIds.Length; q++)
        {
            yield return RunQuery(q);
        }

        FinishTask();
    }

    private IEnumerator RunQuery(int qIndex)
    {
        // Show the query text
        if (queryText != null)
        {
            queryText.text = SearchJudgmentData.QueryTexts[qIndex];
            queryText.gameObject.SetActive(true);
        }

        // Set up the 10 result entries
        for (int i = 0; i < 10; i++)
        {
            string docId = SearchJudgmentData.ResultDocIds[qIndex][i];
            if (entryTitleTexts[i] != null)
                entryTitleTexts[i].text = $"{i + 1}. {SearchJudgmentData.DocumentTitles[docId]}";
            if (entrySummaryTexts[i] != null)
                entrySummaryTexts[i].text = SearchJudgmentData.DocumentSummaries[docId];
            entryTitleTexts[i].gameObject.SetActive(true);
            entrySummaryTexts[i].gameObject.SetActive(true);
            relevantButtons[i].gameObject.SetActive(true);
            notRelevantButtons[i].gameObject.SetActive(true);
            relevantButtons[i].Reset();
            notRelevantButtons[i].Reset();
            judgments[i] = -1;
            judgmentTimes[i] = -1f;
            judgmentTimestamps[i] = 0L;
        }
        if (submitButton != null) submitButton.gameObject.SetActive(true);

        DebugLogQueryUI(qIndex);
        RecordAoiMetadata();

        long queryStartUnixMs = Utility.GetCurrentUnixMs();
        float queryStartTime = Time.unscaledTime;
        int markedCount = 0;
        bool submitted = false;
        bool timeout = false;
        bool wasTriggerDown = false;

        while (!submitted && !timeout)
        {
            if (Time.unscaledTime - queryStartTime > queryTimeout)
            {
                timeout = true;
                break;
            }

            bool down = TryReadTrigger(out bool trig) && trig;
            if (down && !wasTriggerDown && hoveredButton != null)
            {
                ProcessClick(hoveredButton, qIndex, queryStartTime, ref markedCount, ref submitted);
            }
            wasTriggerDown = down;
            yield return null;
        }

        long queryEndUnixMs = Utility.GetCurrentUnixMs();
        float queryDuration = Time.unscaledTime - queryStartTime;

        // Query-level data
        if (DataStorageManager.Instance != null)
        {
            DataStorageManager.Instance.RecordSearchQuery(new DataStorageManager.SearchQueryData
            {
                participantID = GetParticipantID(),
                queryId = SearchJudgmentData.QueryIds[qIndex],
                queryText = SearchJudgmentData.QueryTexts[qIndex],
                queryStartUnixMs = queryStartUnixMs,
                queryEndUnixMs = queryEndUnixMs,
                queryDuration = queryDuration,
                timeout = timeout,
            });
        }

        // Result-level data
        for (int i = 0; i < 10; i++)
        {
            string docId = SearchJudgmentData.ResultDocIds[qIndex][i];
            if (DataStorageManager.Instance != null)
            {
                DataStorageManager.Instance.RecordSearchResultJudgment(new DataStorageManager.SearchResultJudgmentData
                {
                    participantID = GetParticipantID(),
                    queryId = SearchJudgmentData.QueryIds[qIndex],
                    rank = i + 1,
                    docId = docId,
                    fromPersonalMemory = SearchJudgmentData.IsFromPersonalMemory(docId),
                    bm25Score = SearchJudgmentData.ResultBm25Scores[qIndex][i],
                    participantJudgment = judgments[i],
                    judgmentTime = judgmentTimes[i],
                    judgmentTimestampUnixMs = judgmentTimestamps[i],
                    standardRelevance = SearchJudgmentData.ResultStandardRelevance[qIndex][i],
                    judgmentCorrect = judgments[i] == SearchJudgmentData.ResultStandardRelevance[qIndex][i],
                });
            }
        }

        // Hide this query's UI
        HideQueryUI();
    }

    private void ProcessClick(SearchButton btn, int qIndex, float queryStartTime, ref int markedCount, ref bool submitted)
    {
        if (btn.isSubmit)
        {
            if (markedCount >= 10)
                submitted = true;
            return;
        }

        int idx = btn.entryIndex;
        if (idx < 0 || idx >= 10) return;
        if (judgments[idx] >= 0) return; // already judged, ignore

        judgments[idx] = btn.isRelevant ? 1 : 0;
        judgmentTimes[idx] = Time.unscaledTime - queryStartTime;
        judgmentTimestamps[idx] = Utility.GetCurrentUnixMs();
        markedCount++;

        // Change color (clicked button turns green/red and locks against further response).
        if (btn.isRelevant) relevantButtons[idx].SetJudgedColor(true);
        else notRelevantButtons[idx].SetJudgedColor(false);
    }

    private void FinishTask()
    {
        HideAll();
        IsFinished = true;

        if (promptText != null)
        {
            promptText.text = "测试结束，请稍候";
            promptText.gameObject.SetActive(true);
        }
        Debug.Log("[SearchJudgment] 完成。共 " + SearchJudgmentData.QueryIds.Length + " 个查询。");
    }

    private void UpdateRayAndHover()
    {
        SearchButton hitBtn = null;
        if (rightController != null && TryGetControllerRay(out Ray ray))
        {
            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, buttonLayer))
            {
                hitBtn = hit.collider.GetComponentInParent<SearchButton>();
                if (rayVisual != null)
                {
                    rayVisual.enabled = true;
                    rayVisual.SetPosition(0, ray.origin);
                    rayVisual.SetPosition(1, ray.origin + ray.direction * hit.distance); // ray stops at the hit surface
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
            rayVisual.enabled = false; // hide when there is no valid controller ray
        }

        // Hover highlight feedback
        if (hoveredButton != hitBtn)
        {
            if (hoveredButton != null) hoveredButton.SetHover(false);
            hoveredButton = hitBtn;
            if (hoveredButton != null) hoveredButton.SetHover(true);
        }
    }

    // ==================== Debug output ====================

    private void DebugLogSetup()
    {
        Debug.Log("===== [SearchJudgment] 调试：设置检查 =====");
        Debug.Log($"  rightController = {(rightController != null ? rightController.name : "NULL")}");
        if (rightController != null)
        {
            Debug.Log($"    pos={rightController.position}");
            Debug.Log($"    fwd={rightController.forward}  euler={rightController.eulerAngles}");
        }
        Debug.Log($"  rayVisual = {(rayVisual != null ? "已连" : "NULL")}");
        Debug.Log($"  buttonLayer={buttonLayer.value}  maxRayDistance={maxRayDistance}  rayLocalDirection={rayLocalDirection}");
        int rel = 0, not = 0;
        for (int i = 0; i < 10; i++)
        {
            if (relevantButtons[i] != null) rel++;
            if (notRelevantButtons[i] != null) not++;
        }
        Debug.Log($"  按钮连线：relevant={rel}/10  notRelevant={not}/10  submit={(submitButton != null ? "已连" : "NULL")}");
    }

    private void DebugLogQueryUI(int qIndex)
    {
        Debug.Log($"===== [SearchJudgment] 调试：查询 {SearchJudgmentData.QueryIds[qIndex]} UI 状态 =====");
        if (queryText != null)
            Debug.Log($"  queryText active={queryText.gameObject.activeInHierarchy} pos={queryText.transform.position}");
        for (int i = 0; i < 10; i++)
        {
            if (relevantButtons[i] == null) continue;
            var col = relevantButtons[i].GetComponent<Collider>();
            string colInfo = col != null
                ? $"colCenter={col.bounds.center}  colSize={col.bounds.size}"
                : "无Collider!";
            Debug.Log($"  按钮[{i}] active={relevantButtons[i].gameObject.activeInHierarchy}  pos={relevantButtons[i].transform.position}  {colInfo}");
        }
        if (submitButton != null)
        {
            var col = submitButton.GetComponent<Collider>();
            string colInfo = col != null ? $"colCenter={col.bounds.center}" : "无Collider!";
            Debug.Log($"  submit active={submitButton.gameObject.activeInHierarchy} pos={submitButton.transform.position} {colInfo}");
        }
    }

    private float lastDebugRayTime;

    private void DebugLogRayInfo()
    {
        if (Time.unscaledTime - lastDebugRayTime < 1f) return;
        lastDebugRayTime = Time.unscaledTime;
        if (rightController == null)
        {
            Debug.Log("[SearchJudgment] 调试射线：rightController NULL");
            return;
        }
        Ray ray = new Ray(rightController.position, rightController.rotation * rayLocalDirection);
        bool hit = Physics.Raycast(ray, out RaycastHit hi, maxRayDistance, buttonLayer);
        Debug.Log($"[SearchJudgment] 调试射线：origin={ray.origin}  dir={ray.direction}  hit={hit}  collider={(hit ? hi.collider.name : "无")}  dist={(hit ? hi.distance.ToString("F2") : "-1")}  hovered={(hoveredButton != null ? hoveredButton.name : "null")}");
    }

    // ==================== AOI metadata ====================

    private bool aoiRecorded = false;
    private readonly Vector4[] entryAois = new Vector4[10]; // AOIs of the 10 results (Canvas local mm, for verification)

    private void RecordAoiMetadata()
    {
        if (aoiRecorded) return;
        aoiRecorded = true;

        for (int q = 0; q < SearchJudgmentData.QueryIds.Length; q++)
        {
            for (int i = 0; i < 10; i++)
            {
                string docId = SearchJudgmentData.ResultDocIds[q][i];
                Vector4 b = ComputeEntryLocalBounds(
                    entryTitleTexts[i] != null ? entryTitleTexts[i].rectTransform : null,
                    entrySummaryTexts[i] != null ? entrySummaryTexts[i].rectTransform : null);
                if (q == 0) entryAois[i] = b;
                if (DataStorageManager.Instance != null)
                    DataStorageManager.Instance.RecordSearchResultAOI(new DataStorageManager.SearchResultAOIData
                    {
                        queryId = SearchJudgmentData.QueryIds[q],
                        rank = i + 1,
                        docId = docId,
                        minX = b.x, maxX = b.y, minY = b.z, maxY = b.w,
                    });
            }
        }
        Debug.Log("[SearchJudgment] 已写入 40 条结果 AOI 边界元数据（Canvas 局部 mm）");
        for (int i = 0; i < 10; i++)
            Debug.Log($"[SearchJudgment AOI] 条目{i + 1}: x={entryAois[i].x:F1}~{entryAois[i].y:F1}, y={entryAois[i].z:F1}~{entryAois[i].w:F1}");
    }

    // Return (minX, maxX, minY, maxY), Canvas local coordinates (mm, center as origin). Computed directly from rectTransform layout without camera projection.
    private Vector4 ComputeEntryLocalBounds(RectTransform a, RectTransform b)
    {
        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        RectTransform[] rects = { a, b };
        foreach (var rt in rects)
        {
            if (rt == null) continue;
            // Left anchor (anchor 0,0.5): x measured from the Canvas left edge, y from the vertical center; Canvas width 2600 → left edge at -1300.
            float leftX = -1300f + rt.anchoredPosition.x;
            float rightX = leftX + rt.sizeDelta.x;
            float topY = rt.anchoredPosition.y + rt.sizeDelta.y * 0.5f;
            float bottomY = rt.anchoredPosition.y - rt.sizeDelta.y * 0.5f;
            minX = Mathf.Min(minX, leftX); maxX = Mathf.Max(maxX, rightX);
            minY = Mathf.Min(minY, bottomY); maxY = Mathf.Max(maxY, topY);
        }
        return new Vector4(minX, maxX, minY, maxY);
    }

    private void HideQueryUI()
    {
        if (queryText != null) queryText.gameObject.SetActive(false);
        for (int i = 0; i < 10; i++)
        {
            if (entryTitleTexts[i] != null) entryTitleTexts[i].gameObject.SetActive(false);
            if (entrySummaryTexts[i] != null) entrySummaryTexts[i].gameObject.SetActive(false);
            if (relevantButtons[i] != null) relevantButtons[i].gameObject.SetActive(false);
            if (notRelevantButtons[i] != null) notRelevantButtons[i].gameObject.SetActive(false);
        }
        if (submitButton != null) submitButton.gameObject.SetActive(false);
    }

    private void HideAll()
    {
        HideQueryUI();
        if (promptText != null) promptText.gameObject.SetActive(false);
    }

    private IEnumerator WaitForConfirm()
    {
        while (true)
        {
            if (TryReadTrigger(out bool p) && p)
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
            if (!(TryReadTrigger(out bool p) && p)) yield break;
            yield return null;
        }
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

    private bool TryGetControllerRay(out Ray ray)
    {
        ray = default;
        if (rightController == null) return false;
        // Start from the position and local direction of the virtual controller (Right Controller object).
        ray = new Ray(rightController.position, rightController.rotation * rayLocalDirection);
        return true;
    }
}

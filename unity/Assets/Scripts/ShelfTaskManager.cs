using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 2D shelf selection task manager (replaces the original 3D supermarket task, for Scene4).
/// Task flow: randomly shuffle 15 items -> mark 3 fixed target positions -> show the prompt ->
/// the participant points the controller ray pointer at a target icon and dwells for dwellDuration seconds -> record eye speed / controller amplitude and timestamps.
/// </summary>
public class ShelfTaskManager : MonoBehaviour
{
    public static ShelfTaskManager Instance { get; private set; }

    [Header("货架")]
    [SerializeField] private List<ShelfItem> items = new List<ShelfItem>(); // 15 icons
    [SerializeField] private Transform rightController;                     // Right controller
    [SerializeField] private Transform shelfTransform;                      // Shelf Canvas (auto-positioned directly in front of the player)
    [SerializeField] private float shelfDistance = 3.5f;                     // Distance of the shelf from the player (meters)
    [SerializeField] private float shelfScale = 1.5f;                        // Overall shelf scale factor (1.5 = enlarged 1.5x)

    [Header("配置")]
    [SerializeField] private float dwellDuration = 3f;     // Dwell duration in seconds
    [SerializeField] private float maxRayDistance = 30f;   // Maximum controller ray distance
    [SerializeField] private LayerMask shelfLayer = ~0;    // Layer the shelf items belong to
    [Tooltip("手柄射线的本地方向。默认 forward，若指向没反应就改成 (0,-1,0) 或 (0,0,-1)")]
    [SerializeField] private Vector3 rayLocalDirection = Vector3.forward;

    [Header("UI")]
    [SerializeField] private TextMeshProUGUI promptText;   // Prompt text

    [Header("15 个物品名（顺序任意，会被随机打乱）")]
    [SerializeField] private string[] allItemNames = new string[15];

    [Header("15 个物品图标（可选，和物品名一一对应，会一起打乱）")]
    [SerializeField] private Sprite[] allItemIcons = new Sprite[15];

    [Header("3 个固定目标位置（gridIndex 0~14，按 行*5+列）")]
    [SerializeField] private int[] fixedTargetPositions = { 2, 7, 12 };

    public bool IsFinished { get; private set; }

    // Full data for the current trial (for DataStorageManager to write JSON)
    public static ShelfTrialData LatestTrialData { get; private set; }

    private int selectedCount = 0;
    private readonly List<ShelfItem> currentTargets = new List<ShelfItem>();

    // Controller movement amplitude (accumulated travel distance)
    private Vector3 lastControllerPos;
    private float handlePathLength = 0f;

    // Eye speed (accumulated angular velocity, used for averaging)
    private float eyeSpeedSum = 0f;
    private int eyeSpeedFrameCount = 0;

    // Eye amplitude (accumulated view-angle change, in degrees)
    private float eyePathAngle = 0f;

    private ShelfTrialData trialData;
    private bool hasRecordedControllerStart = false;
    private ShelfItem lastHoveredItem;  // For diagnostics: the last icon hit
    private string lastHitName;         // For diagnostics: the name of the last object the ray hit

    // Detection of eye-tracking freeze during runtime
    private float lastEyeSpeed = float.NaN;
    private int frozenFrames = 0;

    [Serializable]
    public class ShelfTrialData
    {
        public int TrialIndex;
        public string[] TargetNames;
        public int[] TargetPositions;
        public float HandlePathLength;   // Controller movement amplitude
        public float EyeSpeed;           // Eye speed (average angular velocity, deg/s)
        public float EyePathAngle;       // Eye amplitude (accumulated view-angle change, in degrees)
        public double TrialStartTimeSec; // Trial start (shopping list shown) time (monotonic clock seconds)
        public List<ShelfGazeSample> GazeSamples = new List<ShelfGazeSample>(); // Per-sample eye speed
        public List<ShelfSelectEvent> SelectEvents = new List<ShelfSelectEvent>();
    }

    [Serializable]
    public class ShelfGazeSample
    {
        public double TimeSec;                      // Monotonic clock within the shelf task (seconds)
        public float GazeAngularVelocityDegPerSec;  // Eye speed (deg/s)
        public bool Valid;                          // Whether the sample is valid
        public Vector2 ViewportGazePoint;           // Gaze point viewport coordinates
    }

    [Serializable]
    public class ShelfSelectEvent
    {
        public string ItemName;
        public int GridIndex;
        public double PointerEnterTime; // Moment the pointer entered the target (Unity monotonic clock, seconds)
        public double SelectTime;       // Selection completion time
    }

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        StartCoroutine(InitRoutine());
    }

    // Wait until the XR camera is ready before positioning (otherwise the camera is still at its default placeholder position in Start, and the shelf would face the wrong direction)
    private IEnumerator InitRoutine()
    {
        yield return new WaitForSeconds(0.5f);
        PositionShelf();
        LogControllerInfo();

        // Re-enable eye tracking: PICO may turn it off when jumping across scenes, so enable it again here,
        // and wait until PICO actually enters tracking state before starting the trial; otherwise the eye speed freezes at the start of Scene4.
        if (EyeTrackingManager.Instance != null)
        {
            EyeTrackingManager.Instance.EnableEyeTracking();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline && !EyeTrackingManager.Instance.IsTrackingActive())
                yield return null;
            Debug.Log($"[ShelfTask] 眼动追踪就绪: {EyeTrackingManager.Instance.IsTrackingActive()}");
        }

        StartTrial();
    }

    private void LogControllerInfo()
    {
        if (rightController == null)
        {
            Debug.LogError("[ShelfTask] rightController 未赋值！");
            return;
        }
        Debug.Log($"[ShelfTask] 手柄位置={rightController.position}");
        Debug.Log($"[ShelfTask] 手柄朝向 forward={rightController.forward}, up={rightController.up}, right={rightController.right}");
        if (Camera.main != null)
            Debug.Log($"[ShelfTask] 主相机位置={Camera.main.transform.position}, 相机朝向 forward={Camera.main.transform.forward}");
        if (shelfTransform != null)
            Debug.Log($"[ShelfTask] 货架位置={shelfTransform.position}, 货架朝向 forward={shelfTransform.forward}");
    }

    // Automatically position the shelf directly in front of the player and keep it facing the player, avoiding "too close / not facing / filling the field of view"
    private void PositionShelf()
    {
        if (shelfTransform == null) return;

        // Robustly find the main camera: prefer tag=MainCamera, otherwise take the first enabled camera
        Camera cam = Camera.main;
        if (cam == null)
        {
            foreach (var c in Camera.allCameras)
            {
                if (c != null && c.enabled) { cam = c; break; }
            }
        }
        if (cam == null) return;

        Vector3 camPos = cam.transform.position;
        Vector3 camForward = cam.transform.forward;
        camForward.y = 0f;                                   // Ignore vertical tilt, keep horizontal
        if (camForward.sqrMagnitude < 0.001f) camForward = Vector3.forward;
        camForward.Normalize();

        Vector3 shelfPos = camPos + camForward * shelfDistance;
        shelfPos.y = camPos.y;                                // Shelf center at eye height

        shelfTransform.position = shelfPos;
        shelfTransform.rotation = Quaternion.LookRotation(shelfPos - camPos); // Face toward the player
        shelfTransform.localScale = Vector3.one * shelfScale;                // Enlarge the whole shelf
    }

    private void StartTrial()
    {
        // 1. Randomly shuffle the 15 item names (icons are shuffled along with the names to keep the one-to-one correspondence)
        string[] shuffled = (string[])allItemNames.Clone();
        Sprite[] shuffledIcons = (allItemIcons != null && allItemIcons.Length == allItemNames.Length)
            ? (Sprite[])allItemIcons.Clone()
            : null;
        for (int i = shuffled.Length - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
            if (shuffledIcons != null)
                (shuffledIcons[i], shuffledIcons[j]) = (shuffledIcons[j], shuffledIcons[i]);
        }

        // 2. Assign to the 15 icons and mark the 3 fixed targets
        currentTargets.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] == null) continue;
            items[i].gridIndex = i;
            string name = i < shuffled.Length ? shuffled[i] : "物品" + (i + 1);
            Sprite icon = shuffledIcons != null && i < shuffledIcons.Length ? shuffledIcons[i] : null;
            items[i].SetItem(name, icon);
            items[i].SetAsTarget(false);
        }

        foreach (int pos in fixedTargetPositions)
        {
            if (pos < 0 || pos >= items.Count || items[pos] == null) continue;
            items[pos].SetAsTarget(true);
            currentTargets.Add(items[pos]);
        }

        // 3. Show the prompt
        if (promptText != null)
        {
            promptText.text = "请从货架中取出：" + string.Join("、", GetTargetNames()) + "（需指针在对应物品上停留3秒钟）";
        }

        // Live voice prompt: read the prefix + the 3 target item names
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakItemList(GetTargetNames());

        // 4. Initialize data
        selectedCount = 0;
        IsFinished = false;
        handlePathLength = 0f;
        eyeSpeedSum = 0f;
        eyeSpeedFrameCount = 0;
        eyePathAngle = 0f;
        hasRecordedControllerStart = false;

        trialData = new ShelfTrialData
        {
            TargetNames = GetTargetNames(),
            TargetPositions = (int[])fixedTargetPositions.Clone(),
            TrialStartTimeSec = Time.realtimeSinceStartupAsDouble,
        };

        // Subscribe to events
        foreach (var item in items)
        {
            if (item == null) continue;
            item.OnPointerEnter = OnPointerEnterItem;
            item.OnSelected = OnItemSelected;
        }

        if (rightController != null) lastControllerPos = rightController.position;
    }

    private string[] GetTargetNames()
    {
        var names = new List<string>();
        foreach (int pos in fixedTargetPositions)
        {
            if (pos >= 0 && pos < items.Count && items[pos] != null)
                names.Add(items[pos].itemName);
        }
        return names.ToArray();
    }

    private void Update()
    {
        if (IsFinished) return;

        UpdatePointer();
        UpdateDwell();
        RecordMovement();
    }

    // Controller ray pointer
    private void UpdatePointer()
    {
        ShelfItem hovered = null;
        if (rightController != null)
        {
            Vector3 rayDir = rightController.TransformDirection(rayLocalDirection.normalized);
            Ray ray = new Ray(rightController.position, rayDir);
            Debug.DrawRay(rightController.position, rayDir * maxRayDistance, Color.red, 0.05f);
            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, shelfLayer))
            {
                hovered = hit.collider.GetComponentInParent<ShelfItem>();
                if (hit.collider.name != lastHitName)
                {
                    lastHitName = hit.collider.name;
                    Debug.Log($"[ShelfTask] 射线命中物体: {hit.collider.name}");
                }
            }
            else if (lastHitName != null)
            {
                lastHitName = null;
                Debug.Log("[ShelfTask] 射线没命中任何物体");
            }
        }

        // Diagnostics: log when the hit target changes
        if (hovered != lastHoveredItem)
        {
            lastHoveredItem = hovered;
            if (hovered != null)
                Debug.Log($"[ShelfTask] 射线命中: {hovered.itemName} (gridIndex={hovered.gridIndex}, 是目标={hovered.IsTarget})");
            else
                Debug.Log("[ShelfTask] 射线未命中任何图标");
        }

        foreach (var item in items)
        {
            if (item != null)
                item.SetPointerHover(item == hovered);
        }
    }

    private void UpdateDwell()
    {
        foreach (var item in items)
        {
            if (item != null)
                item.TickDwell(Time.deltaTime, dwellDuration);
        }
    }

    // Record controller movement amplitude and eye speed
    private void RecordMovement()
    {
        if (rightController != null)
        {
            if (!hasRecordedControllerStart)
            {
                lastControllerPos = rightController.position;
                hasRecordedControllerStart = true;
            }
            handlePathLength += Vector3.Distance(lastControllerPos, rightController.position);
            lastControllerPos = rightController.position;
        }

        if (EyeTrackingManager.Instance != null)
        {
            float eyeSpeed = EyeTrackingManager.Instance.EyeAngularSpeed;
            eyeSpeedSum += eyeSpeed;
            eyeSpeedFrameCount++;
            eyePathAngle += eyeSpeed * Time.deltaTime; // Accumulate eye amplitude (degrees)

            // Record eye speed per sample (for the PC side to plot the "eye speed vs stimulus point" curve)
            if (trialData != null)
            {
                trialData.GazeSamples.Add(new ShelfGazeSample
                {
                    TimeSec = Time.realtimeSinceStartupAsDouble,
                    GazeAngularVelocityDegPerSec = eyeSpeed,
                    Valid = EyeTrackingManager.Instance.DeviceSupportState,
                    ViewportGazePoint = EyeTrackingManager.Instance.ScreenSpaceEyePos,
                });
            }

            // Runtime fallback: auto-restart eye tracking if it drops out mid-Scene4 (speed constant across many frames and no longer tracking)
            if (Mathf.Abs(eyeSpeed - lastEyeSpeed) < 0.01f)
                frozenFrames++;
            else
                frozenFrames = 0;
            lastEyeSpeed = eyeSpeed;

            if (frozenFrames >= 90 && !EyeTrackingManager.Instance.IsTrackingActive())
            {
                Debug.Log("[ShelfTask] 检测到眼动追踪冻结，自动重启眼动追踪");
                frozenFrames = 0;
                lastEyeSpeed = float.NaN;
                EyeTrackingManager.Instance.EnableEyeTracking();
            }
        }
    }

    // Moment the pointer enters an icon (timestamp)
    private void OnPointerEnterItem(ShelfItem item)
    {
        // Record timestamps only for target items
        if (item == null || !item.IsTarget || item.IsSelected) return;

        trialData.SelectEvents.Add(new ShelfSelectEvent
        {
            ItemName = item.itemName,
            GridIndex = item.gridIndex,
            PointerEnterTime = Time.realtimeSinceStartupAsDouble,
        });
    }

    // Dwell threshold reached, select the item
    private void OnItemSelected(ShelfItem item)
    {
        selectedCount++;

        // Update the selection completion time for this event
        var evt = trialData.SelectEvents.Find(e => e.GridIndex == item.gridIndex);
        if (evt != null)
        {
            evt.SelectTime = Time.realtimeSinceStartupAsDouble;
        }
        else
        {
            trialData.SelectEvents.Add(new ShelfSelectEvent
            {
                ItemName = item.itemName,
                GridIndex = item.gridIndex,
                PointerEnterTime = Time.realtimeSinceStartupAsDouble,
                SelectTime = Time.realtimeSinceStartupAsDouble,
            });
        }

        // Item disappears (only visuals hidden, other icon positions unaffected) + remove the selected item from the prompt text
        item.HideVisual();
        UpdatePrompt();

        if (selectedCount >= currentTargets.Count)
        {
            FinishTrial();
        }
    }

    // Update the prompt: show only the target item names that have not been selected yet
    private void UpdatePrompt()
    {
        if (promptText == null) return;
        var remaining = currentTargets
            .Where(t => t != null && !t.IsSelected)
            .Select(t => t.itemName)
            .ToList();
        if (remaining.Count > 0)
        {
            promptText.text = "请从货架中取出：" + string.Join("、", remaining) + "（需指针在对应物品上停留3秒钟）";
            // Live voice prompt of the remaining targets (stop reading after the last one is collected)
            if (VoicePromptManager.Instance != null)
                VoicePromptManager.Instance.SpeakItemList(remaining);
        }
        else
        {
            promptText.text = "";
        }
    }

    private void FinishTrial()
    {
        IsFinished = true;
        trialData.HandlePathLength = handlePathLength;
        trialData.EyeSpeed = eyeSpeedFrameCount > 0 ? eyeSpeedSum / eyeSpeedFrameCount : 0f;
        trialData.EyePathAngle = eyePathAngle;
        LatestTrialData = trialData;
        GlobalTranscript.shelfTrialData = trialData;

        if (promptText != null)
            promptText.text = "选择完成！";

        int nonZeroSpeedCount = 0;
        foreach (var g in trialData.GazeSamples)
            if (g != null && g.GazeAngularVelocityDegPerSec > 0.01f) nonZeroSpeedCount++;

        bool eyeSupported = EyeTrackingManager.Instance != null && EyeTrackingManager.Instance.DeviceSupportState;
        float curAngularSpeed = EyeTrackingManager.Instance != null ? EyeTrackingManager.Instance.EyeAngularSpeed : 0f;
        Debug.Log($"[ShelfTask] 完成。手柄幅度={handlePathLength:F3}，眼动速度均值={trialData.EyeSpeed:F3}度/秒，选中 {selectedCount} 个，" +
            $"GazeSamples={trialData.GazeSamples.Count}，非零速度采样={nonZeroSpeedCount}，" +
            $"眼动支持={eyeSupported}，当前角速度={curAngularSpeed:F2}");
    }
}

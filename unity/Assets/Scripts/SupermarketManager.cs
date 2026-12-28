using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

[DefaultExecutionOrder(-100)]
public class SupermarketManager : MonoBehaviour
{
    public static SupermarketManager Instance { get; private set; }

    [Header("Shopping list")]
    public TextMeshProUGUI itemTextA;
    public TextMeshProUGUI itemTextB;
    public TextMeshProUGUI itemTextC;
    public TextMeshProUGUI itemTextD;

    public SupermarketEyeTracker eyeTracker;

    [Header("Instructions")]
    public GameObject instructionPanel;
    public TextMeshProUGUI instructionText;

    [TextArea(3, 6)]
    public string taskInstruction =
        "您的目标是根据左下角的购物清单进入相应的区域，并找到清单所描述的物品。\n" +
        "Follow the shopping list in the lower-left corner to enter the corresponding areas and find the items described.";

    [TextArea(3, 6)]
    public string joystickInstruction =
        "请推动右摇杆。\n" +
        "Please move the Joystick on the right controller.";

    [TextArea(3, 6)]
    public string aButtonInstruction =
        "请按一下右手柄的 A 键。\n" +
        "Please press the A button on the right controller.";

    [Min(0f)]
    public float instructionDuration = 10f;

    [Min(1)]
    public int countdownSeconds = 3;

    [Header("Controller input")]
    public ControllerHand movementHand = ControllerHand.Right;

    [Range(0.1f, 1f)]
    public float joystickThreshold = 0.25f;

    [Header("Movement during preparation")]
    [Tooltip("Assign the scripts that move or turn the player with the thumbstick.")]
    public Behaviour[] movementComponents = new Behaviour[0];

    public enum ControllerHand
    {
        Left,
        Right
    }

    private enum TaskPhase
    {
        Instructions,
        JoystickPractice,
        ButtonPractice,
        Countdown,
        Running,
        Completed
    }

    public bool IsTaskRunning => phase == TaskPhase.Running;
    public bool IsFinished => phase == TaskPhase.Completed;

    public float ElapsedTime
    {
        get
        {
            if (IsTaskRunning)
                return GlobalTranscript.Scene4ElapsedTime;

            return IsFinished
                ? GlobalTranscript.scene4SupermarketData.TotalTimeSec
                : 0f;
        }
    }

    private readonly HashSet<string> collectedItemNames = new HashSet<string>();
    private readonly List<InteractableItem> pausedItems = new List<InteractableItem>();
    private readonly List<Behaviour> pausedMovementComponents = new List<Behaviour>();

    private TaskPhase phase = TaskPhase.Instructions;
    private float phaseEndTime;
    private int lastCountdownNumber = -1;
    private int collectedCount;
    private bool joystickReady;
    private bool aButtonReady;
    private bool collectionReady;
    private bool resumeEyeTracker;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Duplicate SupermarketManager detected.");
            Destroy(gameObject);
            return;
        }

        Instance = this;
        PauseMovement();

        GlobalTranscript.ResetScene4Supermarket();
        GlobalTranscript.scene4SupermarketData.SceneStartTimeStr = "";
        GlobalTranscript.scene4SupermarketData.ExpectedItemCount = 4;

        // Pause sampling before the first frame of instructions.
        if (eyeTracker == null)
            eyeTracker = FindObjectOfType<SupermarketEyeTracker>();

        if (eyeTracker != null)
        {
            resumeEyeTracker = eyeTracker.enabled;
            eyeTracker.enabled = false;
        }

        foreach (InteractableItem item in FindObjectsOfType<InteractableItem>())
        {
            if (!item.enabled)
                continue;

            pausedItems.Add(item);
            item.enabled = false;

            if (item.highlightOutline != null)
                item.highlightOutline.SetActive(false);

            if (item.promptUI != null)
                item.promptUI.SetActive(false);
        }
    }

    private void PauseMovement()
    {
        if (movementComponents == null || movementComponents.Length == 0)
        {
            Debug.LogWarning("Assign joystick movement scripts to Movement Components to pause player movement.");
            return;
        }

        // Stop locomotion while keeping controller input available for practice.
        foreach (Behaviour component in movementComponents)
        {
            if (component == null || component == this || !component.enabled)
                continue;

            pausedMovementComponents.Add(component);
            component.enabled = false;
        }
    }

    private void RestoreMovement()
    {
        // Restore only the components that were enabled before preparation.
        foreach (Behaviour component in pausedMovementComponents)
        {
            if (component != null)
                component.enabled = true;
        }

        pausedMovementComponents.Clear();
    }

    private void Start()
    {
        if (Instance != this)
            return;

        if (instructionText == null)
        {
            Debug.LogError("Assign Instruction Text before starting the supermarket task.");
            enabled = false;
            return;
        }

        if (transform.IsChildOf(instructionText.transform) ||
            (instructionPanel != null && transform.IsChildOf(instructionPanel.transform)))
        {
            Debug.LogError("Keep SupermarketManager outside the instruction panel and text objects.");
            enabled = false;
            return;
        }

        if (instructionPanel != null)
            instructionPanel.SetActive(true);

        instructionText.gameObject.SetActive(true);
        instructionText.enabled = true;
        instructionText.text = taskInstruction;
        phaseEndTime = Time.unscaledTime + Mathf.Max(0f, instructionDuration);
    }

    private void Update()
    {
        if (Instance != this)
            return;

        switch (phase)
        {
            case TaskPhase.Instructions:
                if (Time.unscaledTime >= phaseEndTime)
                {
                    phase = TaskPhase.JoystickPractice;
                    joystickReady = false;
                    instructionText.text = joystickInstruction;
                }
                break;

            case TaskPhase.JoystickPractice:
                UpdateJoystickPractice();
                break;

            case TaskPhase.ButtonPractice:
                UpdateButtonPractice();
                break;

            case TaskPhase.Countdown:
                UpdateCountdown();
                break;

            case TaskPhase.Running:
                // The practice press must be released before collecting an item.
                if (!collectionReady && TryReadAButton(out bool pressed) && !pressed)
                    collectionReady = true;
                break;
        }
    }

    private void UpdateJoystickPractice()
    {
        XRNode node = movementHand == ControllerHand.Left
            ? XRNode.LeftHand
            : XRNode.RightHand;

        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid ||
            !device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 axis))
        {
            joystickReady = false;
            return;
        }

        float threshold = Mathf.Clamp(joystickThreshold, 0.1f, 1f);

        // Ignore drift and a stick held over from the previous screen.
        if (!joystickReady)
        {
            joystickReady = axis.magnitude <= threshold * 0.5f;
            return;
        }

        if (axis.magnitude < threshold)
            return;

        phase = TaskPhase.ButtonPractice;
        aButtonReady = false;
        instructionText.text = aButtonInstruction;
    }

    private void UpdateButtonPractice()
    {
        if (!TryReadAButton(out bool pressed))
        {
            aButtonReady = false;
            return;
        }

        if (!pressed)
        {
            aButtonReady = true;
            return;
        }

        if (!aButtonReady)
            return;

        phase = TaskPhase.Countdown;
        phaseEndTime = Time.unscaledTime + Mathf.Max(1, countdownSeconds);
        lastCountdownNumber = -1;
        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        float remaining = phaseEndTime - Time.unscaledTime;
        if (remaining <= 0f)
        {
            BeginTask();
            return;
        }

        int number = Mathf.CeilToInt(remaining);
        if (number == lastCountdownNumber)
            return;

        lastCountdownNumber = number;
        instructionText.text = $"准备开始\nGet ready\n\n{number}";
    }

    private static bool TryReadAButton(out bool pressed)
    {
        pressed = false;
        InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return rightHand.isValid &&
            rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }

    private void BeginTask()
    {
        // Reset the shared clock and data together at the end of the countdown.
        GlobalTranscript.ResetScene4Supermarket();
        GlobalTranscript.scene4SupermarketData.ExpectedItemCount = 4;
        collectedItemNames.Clear();
        collectedCount = 0;
        collectionReady = false;
        phase = TaskPhase.Running;

        instructionText.gameObject.SetActive(false);
        if (instructionPanel != null)
            instructionPanel.SetActive(false);

        if (eyeTracker != null)
            eyeTracker.enabled = resumeEyeTracker;

        foreach (InteractableItem item in pausedItems)
        {
            if (item != null)
                item.enabled = true;
        }
        pausedItems.Clear();
        RestoreMovement();

        eyeTracker?.LogInteractionEvent("TaskStarted", "", "", "", -1f);
        Debug.Log("Supermarket task started.");
    }

    public bool TryCollectItem(InteractableItem item, float distanceToItem)
    {
        if (!IsTaskRunning || !collectionReady || item == null)
            return false;

        TextMeshProUGUI row = GetHudRow(item.itemName);
        if (row == null)
        {
            Debug.LogError(
                $"Unknown shopping item or missing HUD row: {item.itemName}. " +
                "Item was not counted.");
            return false;
        }

        if (!collectedItemNames.Add(item.itemName))
        {
            Debug.LogWarning($"Duplicate collection ignored: {item.itemName}");
            return false;
        }

        // Remove the collected item from the shopping list.
        row.text = "";
        collectedCount++;
        GlobalTranscript.scene4SupermarketData.CollectedItemCount = collectedCount;

        eyeTracker?.LogInteractionEvent(
            "Collected", item.itemId, item.itemName, item.zoneId, distanceToItem);

        if (collectedCount >= GlobalTranscript.scene4SupermarketData.ExpectedItemCount)
            CompleteTask();

        return true;
    }

    private TextMeshProUGUI GetHudRow(string itemName)
    {
        if (itemName == "红色苹果")
            return itemTextA;

        if (itemName == "绿色方块")
            return itemTextB;

        if (itemName == "黄色香蕉")
            return itemTextC;

        if (itemName == "紫色茄子")
            return itemTextD;

        return null;
    }

    private void CompleteTask()
    {
        if (!IsTaskRunning)
            return;

        SupermarketSceneData scene = GlobalTranscript.scene4SupermarketData;
        scene.TotalTimeSec = GlobalTranscript.Scene4ElapsedTime;
        scene.SceneEndTimeStr = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        phase = TaskPhase.Completed;

        eyeTracker?.LogInteractionEvent("TaskCompleted", "", "", "", -1f);
        eyeTracker?.FinalizeTracking();

        // Let TimelineManager advance after the eye-tracking summary is ready.
        scene.Completed = true;
        Debug.Log($"Supermarket task completed. Total time: {scene.TotalTimeSec:F2}s");
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            RestoreMovement();
            Instance = null;
        }
    }
}
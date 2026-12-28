using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using System.IO;
using System.Text;
using TMPro;

public class DrawConnectionManager : MonoBehaviour
{
    public static DrawConnectionManager Instance { get; private set; }
    public bool isFinished = false;

    private void Awake()
    {
        Instance = this;
    }
    public enum GameState
    {
        SelectingNode,
        DrawingLine,
        Finished
    }

    [Header("状态与配置")]
    public GameState currentState = GameState.SelectingNode;
    public float drawSpeed = 1.0f; // Drawing speed
    public float pointSpacing = 0.01f; // Spacing between consecutive line points

    [Header("UI 提示词设置 (新增)")]
    public TextMeshProUGUI instructionText; 
    public float instructionDuration = 8.0f; // Start a few seconds after the prompt is shown

    [Header("UI 画板关联")]
    public Transform canvasTransform;
    public float zOffset = -0.01f;

    [Header("难度配置：各起点的隐藏时间")]
    [Tooltip("按顺序对应起点: 第1个9秒, 第2个4秒, 第3、4个7秒")]
    public float[] hideDurations = { 9f, 4f, 7f, 7f };

    [Header("场景引用")]
    public Transform[] startNodes;       // Pixel sprite
    public GameObject selectorHighlight; // Highlight selection box
    public PenTipCollider penTip;        
    public GameObject linePrefab;   

    [Header("各起点对应终点")]
    [Tooltip("请按 startNodes 的顺序，填入对应的正确颜色目标区域")]
    public GameObject[] correctTargets;  
    private int correctCount = 0; // Number of correct answers so far

    // Internal state
    private int currentSelectedIndex = 0;
    private int currentTrialIndex = 0;
    private bool[] isNodeUsed;
    private bool lastAButtonState = false;
    private float lastAClickTime = -1f;            // Double-click detection: time of the last A-button press
    private const float DoubleClickWindow = 0.4f;  // Double-click detection window (seconds)
    private float joystickCooldown = 0f;
    private bool hasRecordedMovementOnset = false;

    private LineRenderer currentLineRenderer;
    private List<Vector3> currentLinePoints = new List<Vector3>();

    private Coroutine blinkCoroutine;

    // Time recording and control state
    [Header("流程控制与计时 (新增)")]
    private bool hasInitialPromptFinished = false;
    private float totalSceneTime = 0f;
    private bool isTestActive = false; // Whether the test has officially started (starts after the prompt ends)

    void Start()
    {
        isNodeUsed = new bool[startNodes.Length];
        penTip.gameObject.SetActive(false);
        selectorHighlight.SetActive(false); // Hide the highlight box at the start

        // Start the prompt sequence
        if (instructionText != null)
        {
            instructionText.gameObject.SetActive(true);
            instructionText.text = "请根据水果的颜色将它们与对应的颜色方块连线\nPlease connect the fruits with their corresponding color squares based on their color";
        }

        // Voice: read the opening goal explanation once
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak("请根据水果的颜色将它们与对应的颜色方块连线");

        StartCoroutine(InteractiveStartSequence());
    }

    //detect controller's A button
    private bool CheckAButtonPressed()
    {
        bool pressed = false;
        // Detect the right-hand A button (Primary Button)
        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool aBtn))
        {
            if (aBtn) pressed = true;
        }
        return pressed;
    }

    // ==========================================
    // Detect joystick's movement
    // ==========================================
    private bool CheckJoystickMoved()
    {
        bool moved = false;
        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 rightAxis))
        {
            if (rightAxis.magnitude > 0.2f) moved = true;
        }
        return moved;
    }

    // ==========================================
    // instructrion
    // ==========================================
    IEnumerator InteractiveStartSequence()
    {
        // waiting for instruction over
        yield return new WaitForSecondsRealtime(instructionDuration);

        // 2. First-step prompt: double-click A to confirm the connection start node (repeated every 10 seconds until a fruit is selected)
        if (instructionText != null)
        {
            instructionText.gameObject.SetActive(true);
            instructionText.text = "手柄对准水果图标双击A键以确认连线起点";
        }
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakAndRepeatUntil("手柄对准水果图标双击A键以确认连线起点", () => currentState == GameState.DrawingLine, 10f);

        // 3. Start the test: allow selection (joystick moves the highlight + double-click A to confirm)
        isTestActive = true;
        UpdateSelectorPosition();
        selectorHighlight.SetActive(true);

        // Sync the A-button edge state so a leftover press at startup doesn't immediately trigger a double-click
        InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out lastAButtonState);
        lastAClickTime = -1f;

        GlobalTranscript.BeginScene3TimestampRecording();
        RecordTrialSelectionStart();

        // 4. Wait until a fruit is selected (enters DrawingLine)
        while (currentState != GameState.DrawingLine) yield return null;

        // 5. Second-step prompt: move the joystick to draw (repeated every 10 seconds until the joystick moves)
        if (instructionText != null)
            instructionText.text = "请移动摇杆进行连线";
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakAndRepeatUntil("请移动摇杆进行连线", () => hasRecordedMovementOnset, 10f);

        // 6. Wait until the joystick moves (drawing starts)
        while (!hasRecordedMovementOnset) yield return null;

        // 7. After the joystick moves, hide the prompt
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.StopRepeating();
        if (instructionText != null)
        {
            instructionText.text = "";
            instructionText.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        if (!isTestActive) return;

        if (!isFinished)
        {
            totalSceneTime = (float)GlobalTranscript.Scene3ElapsedTime;
        }

        InputDevice rightHand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        rightHand.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 joystickInput);
        rightHand.TryGetFeatureValue(CommonUsages.primaryButton, out bool isAButtonPressed);

        bool aButtonDown = isAButtonPressed && !lastAButtonState;
        lastAButtonState = isAButtonPressed;

        // Double-click detection: two A-button presses within the window count as a double-click (used to confirm the connection start node)
        bool isDoubleClick = false;
        if (aButtonDown)
        {
            if (lastAClickTime >= 0f && (Time.unscaledTime - lastAClickTime) <= DoubleClickWindow)
                isDoubleClick = true;
            lastAClickTime = Time.unscaledTime;
        }

        if (currentState == GameState.SelectingNode)
        {
            HandleSelection(joystickInput, isDoubleClick);
        }
        else if (currentState == GameState.DrawingLine)
        {
            HandleDrawing(joystickInput, aButtonDown);
        }
    }

    private void HandleSelection(Vector2 joystick, bool doubleClick)
    {
        joystickCooldown -= Time.deltaTime;

        if (joystick.x < -0.5f && joystickCooldown <= 0f)
        {
            MoveSelection(-1);
            joystickCooldown = 0.3f;
        }
        else if (joystick.x > 0.5f && joystickCooldown <= 0f)
        {
            MoveSelection(1);
            joystickCooldown = 0.3f;
        }

        if (doubleClick && !isNodeUsed[currentSelectedIndex])
        {
            StartDrawingFromCurrentNode();
        }
    }

    private void MoveSelection(int direction)
    {
        int maxAttempts = startNodes.Length;
        do
        {
            currentSelectedIndex += direction;
            if (currentSelectedIndex < 0) currentSelectedIndex = startNodes.Length - 1;
            if (currentSelectedIndex >= startNodes.Length) currentSelectedIndex = 0;
            maxAttempts--;
        } 
        while (isNodeUsed[currentSelectedIndex] && maxAttempts > 0);

        UpdateSelectorPosition();

        if (isTestActive && currentState == GameState.SelectingNode)
        {
            GlobalTranscript.RecordScene3Event(
                "START_NODE_HIGHLIGHT_CHANGED",
                CurrentTrialNumber,
                currentSelectedIndex,
                GetStartNodeId(currentSelectedIndex),
                expectedTargetId: GetExpectedTargetId(currentSelectedIndex),
                hideDurationSec: GetHideDuration(currentSelectedIndex));
        }
    }

    private void UpdateSelectorPosition()
    {
        if (selectorHighlight != null && startNodes.Length > 0)
        {
            // Align with the UI element
            selectorHighlight.transform.position = startNodes[currentSelectedIndex].position;
        }
    }

    private void StartDrawingFromCurrentNode()
    {
        int selectedIndex = currentSelectedIndex;
        float currentHideDuration = GetHideDuration(selectedIndex);

        GlobalTranscript.RecordScene3Event(
            "START_NODE_CONFIRMED",
            CurrentTrialNumber,
            selectedIndex,
            GetStartNodeId(selectedIndex),
            expectedTargetId: GetExpectedTargetId(selectedIndex),
            hideDurationSec: currentHideDuration);

        currentState = GameState.DrawingLine;
        selectorHighlight.SetActive(false);
        penTip.gameObject.SetActive(true);
        hasRecordedMovementOnset = false;

        Vector3 startPos = startNodes[selectedIndex].position;
        startPos.z = canvasTransform.position.z + zOffset;
        penTip.transform.position = startPos;

        GameObject newLineObj = Instantiate(linePrefab);
        currentLineRenderer = newLineObj.GetComponent<LineRenderer>();
        currentLinePoints.Clear();

        AddPointToLine(penTip.transform.position);

        // Start blinking the start pixel sprite and pass the duration to the coroutine
        GameObject currentFruitObj = startNodes[selectedIndex].gameObject;
        if (blinkCoroutine != null) StopCoroutine(blinkCoroutine);
        blinkCoroutine = StartCoroutine(
            BlinkFruitRoutine(
                currentFruitObj,
                currentHideDuration,
                selectedIndex,
                CurrentTrialNumber));
    }

    private IEnumerator BlinkFruitRoutine(
        GameObject fruitObj,
        float hideDuration,
        int selectedIndex,
        int trialNumber)
    {
        while (true)
        {
            // Hide the fruit pixel sprite immediately
            fruitObj.SetActive(false);

            GlobalTranscript.RecordScene3Event(
                "FRUIT_CUE_OFF",
                trialNumber,
                selectedIndex,
                GetStartNodeId(selectedIndex),
                expectedTargetId: GetExpectedTargetId(selectedIndex),
                hideDurationSec: hideDuration);
            
            // Wait for this trial's dedicated hide duration (9s, 4s, or 7s)
            yield return new WaitForSecondsRealtime(hideDuration);
            
            // Show the fruit pixel sprite again (cue the participant)
            fruitObj.SetActive(true);

            GlobalTranscript.RecordScene3Event(
                "FRUIT_CUE_ON",
                trialNumber,
                selectedIndex,
                GetStartNodeId(selectedIndex),
                expectedTargetId: GetExpectedTargetId(selectedIndex),
                hideDurationSec: hideDuration);
            
            // Flash for 1 second
            yield return new WaitForSecondsRealtime(1f);
        }
    }

    private void HandleDrawing(Vector2 joystick, bool aButtonDown)
    {
        if (joystick.magnitude > 0.1f)
        {
            if (!hasRecordedMovementOnset)
            {
                hasRecordedMovementOnset = true;
                GlobalTranscript.RecordScene3Event(
                    "PEN_MOVEMENT_START",
                    CurrentTrialNumber,
                    currentSelectedIndex,
                    GetStartNodeId(currentSelectedIndex),
                    expectedTargetId: GetExpectedTargetId(currentSelectedIndex),
                    hideDurationSec: GetHideDuration(currentSelectedIndex));
            }

            // Move the pen tip
            Vector3 moveDirection = new Vector3(joystick.x, joystick.y, 0).normalized;
            penTip.transform.Translate(moveDirection * drawSpeed * Time.deltaTime, Space.World);

            Vector3 lockedPos = penTip.transform.position;
            lockedPos.z = canvasTransform.position.z + zOffset;
            penTip.transform.position = lockedPos;

            // Record the trajectory point
            float distanceToLastPoint = Vector3.Distance(penTip.transform.position, currentLinePoints[currentLinePoints.Count - 1]);
            if (distanceToLastPoint > pointSpacing)
            {
                AddPointToLine(penTip.transform.position);
            }
        }

        if (aButtonDown && penTip.currentHoveredTarget != null)
        {
            TryFinishDrawing();
        }
    }

    public void NotifyTargetEntered(GameObject target)
    {
        if (!isTestActive || currentState != GameState.DrawingLine || target == null)
            return;

        GlobalTranscript.RecordScene3Event(
            "TARGET_ENTER",
            CurrentTrialNumber,
            currentSelectedIndex,
            GetStartNodeId(currentSelectedIndex),
            target.name,
            GetExpectedTargetId(currentSelectedIndex),
            hideDurationSec: GetHideDuration(currentSelectedIndex));
    }

    public void NotifyTargetExited(GameObject target)
    {
        if (!isTestActive || currentState != GameState.DrawingLine || target == null)
            return;

        GlobalTranscript.RecordScene3Event(
            "TARGET_EXIT",
            CurrentTrialNumber,
            currentSelectedIndex,
            GetStartNodeId(currentSelectedIndex),
            target.name,
            GetExpectedTargetId(currentSelectedIndex),
            hideDurationSec: GetHideDuration(currentSelectedIndex));
    }

    private void AddPointToLine(Vector3 pos)
    {
        currentLinePoints.Add(pos);
        currentLineRenderer.positionCount = currentLinePoints.Count;
        currentLineRenderer.SetPosition(currentLinePoints.Count - 1, pos);
    }

    private void TryFinishDrawing()
    {
        if (penTip.currentHoveredTarget != null)
        {
            // Get the correct answer for the current start node
            GameObject expectedTarget = correctTargets[currentSelectedIndex];
            GameObject actualTarget = penTip.currentHoveredTarget;
            
            // Check whether the area the pen tip is currently in equals the correct answer
            bool isCorrect = (actualTarget == expectedTarget);

            GlobalTranscript.RecordScene3Event(
                "CONNECTION_CONFIRMED",
                CurrentTrialNumber,
                currentSelectedIndex,
                GetStartNodeId(currentSelectedIndex),
                actualTarget.name,
                GetExpectedTargetId(currentSelectedIndex),
                isCorrect ? "correct" : "incorrect",
                GetHideDuration(currentSelectedIndex));

            if (isCorrect)
            {
                correctCount++; // Correct: add one point
                Debug.Log($"画线完成！回答正确！节点 {currentSelectedIndex} 连到了 {actualTarget.name}");
            }
            else
            {
                Debug.Log($"画线完成！连错啦！节点 {currentSelectedIndex} 应该连 {expectedTarget.name}，但连到了 {actualTarget.name}");
            }

            // After the connection is done, stop the blinking coroutine and force the fruit sprite to stay visible
            if (blinkCoroutine != null)
            {
                StopCoroutine(blinkCoroutine);
                blinkCoroutine = null;
            }

            bool fruitWasHidden = !startNodes[currentSelectedIndex].gameObject.activeSelf;
            startNodes[currentSelectedIndex].gameObject.SetActive(true);

            if (fruitWasHidden)
            {
                GlobalTranscript.RecordScene3Event(
                    "FRUIT_CUE_ON",
                    CurrentTrialNumber,
                    currentSelectedIndex,
                    GetStartNodeId(currentSelectedIndex),
                    expectedTargetId: GetExpectedTargetId(currentSelectedIndex),
                    hideDurationSec: GetHideDuration(currentSelectedIndex));
            }

            // Mark the current start node as used
            isNodeUsed[currentSelectedIndex] = true;

            GlobalTranscript.RecordScene3Event(
                "TRIAL_END",
                CurrentTrialNumber,
                currentSelectedIndex,
                GetStartNodeId(currentSelectedIndex),
                actualTarget.name,
                GetExpectedTargetId(currentSelectedIndex),
                isCorrect ? "correct" : "incorrect",
                GetHideDuration(currentSelectedIndex));
            
            if (CheckIfAllNodesUsed())
            {
                currentState = GameState.Finished;
                penTip.gameObject.SetActive(false);
                selectorHighlight.SetActive(false);
                
                // At the end of the game, compute and output the accuracy
                float accuracy = ((float)correctCount / startNodes.Length) * 100f;

                GlobalTranscript.EndScene3TimestampRecording();
                totalSceneTime = (float)GlobalTranscript.scene3TimestampData.TotalTimeSec;

                GlobalTranscript.scene3TotalQuestions = startNodes.Length;
                GlobalTranscript.scene3CorrectAnswers = correctCount;
                GlobalTranscript.scene3Accuracy = accuracy;
                GlobalTranscript.scene3TotalTime = totalSceneTime;
                Debug.Log($"--- 测试全部完成！---");
                Debug.Log($"总题数: {startNodes.Length} | 答对数: {correctCount} | 正确率: {accuracy}%");
                
                isFinished = true;
            }
            else
            {
                currentTrialIndex++;
                currentState = GameState.SelectingNode;
                penTip.gameObject.SetActive(false);
                selectorHighlight.SetActive(true);
                MoveSelection(1);
                RecordTrialSelectionStart();
            }
        }
        else
        {
            Debug.Log("无效放置，请将笔尖移动到目标区域内再按 A 键。");
        }
    }

    private int CurrentTrialNumber
    {
        get { return currentTrialIndex + 1; }
    }

    private string GetStartNodeId(int index)
    {
        if (startNodes == null || index < 0 || index >= startNodes.Length || startNodes[index] == null)
            return "";

        return startNodes[index].name;
    }

    private string GetExpectedTargetId(int index)
    {
        if (correctTargets == null || index < 0 || index >= correctTargets.Length || correctTargets[index] == null)
            return "";

        return correctTargets[index].name;
    }

    private float GetHideDuration(int index)
    {
        if (hideDurations != null && index >= 0 && index < hideDurations.Length)
            return hideDurations[index];

        return 5f;
    }

    private void RecordTrialSelectionStart()
    {
        GlobalTranscript.RecordScene3Event(
            "TRIAL_SELECTION_START",
            CurrentTrialNumber,
            currentSelectedIndex,
            GetStartNodeId(currentSelectedIndex),
            expectedTargetId: GetExpectedTargetId(currentSelectedIndex),
            hideDurationSec: GetHideDuration(currentSelectedIndex));
    }

    private bool CheckIfAllNodesUsed()
    {
        foreach (bool used in isNodeUsed)
        {
            if (!used) return false;
        }
        return true;
    }

}
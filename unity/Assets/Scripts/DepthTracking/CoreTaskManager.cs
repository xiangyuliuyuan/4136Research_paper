using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Core task state machine: New_DepthTrackingScene.
/// Phases: Fixation -> Capture -> PureGaze -> MemoryPrompt -> HandEye -> (AntiSaccadeTest | MemoryTest) -> Rest, looping for totalTrials trials.
/// Handles phase transitions, timing, the trial loop, UI control, data recording and LSL marker sending.
/// </summary>
public class CoreTaskManager : MonoBehaviour
{
    public enum Phase
    {
        Fixation,
        Capture,
        PureGaze,
        MemoryPrompt,
        HandEye,
        AntiSaccadeTest,
        MemoryTest,
        Rest,
    }

    public enum TrialType { AntiSaccade, Memory }

    [Header("试次")]
    [SerializeField] private int totalTrials = 14;

    [Header("阶段时长（秒）")]
    [SerializeField] private float fixationDuration = 2f;
    [SerializeField] private float captureMinDelay = 0.5f;
    [SerializeField] private float captureMaxDelay = 1.5f;
    [SerializeField] private float captureTimeout = 10f;
    [SerializeField] private float pureGazeDuration = 2f;
    [SerializeField] private float memoryPromptDuration = 2f;
    [SerializeField] private float handEyeDuration = 3f;
    [SerializeField] private float testDuration = 1f;         // Fixed duration of the anti-saccade test
    [SerializeField] private float memoryTestTimeout = 5f;    // Maximum time to wait for a key press in the memory test
    [SerializeField] private float restDuration = 3f;

    [Header("结束")]
    [Tooltip("跑完全部试次后是否自动退出应用（编辑器测试可关掉）")]
    [SerializeField] private bool quitAfterAllTrials = true;

    [Header("闪烁频率（Hz）")]
    [Tooltip("依 Yang 2026（模态特异闪烁引导）：纯眼动/注视 4 Hz、手眼协调 7 Hz。同频(4/4)时手眼 θ 与 4Hz SSVEP 完全同频混淆；4/7 使内源 θ(4Hz) 与 7Hz 驱动在 θ 带内可分离。")]
    [SerializeField] private float gazeFlickerHz = 4f;
    [SerializeField] private float handEyeFlickerHz = 7f;

    [Header("引用")]
    [SerializeField] private BallSpawner ballSpawner;
    [SerializeField] private DepthPlaneManager depthPlaneManager;
    [SerializeField] private HandRayController handRayController;
    [SerializeField] private EyeTrackingManager eyeTrackingManager;

    [Header("UI")]
    [SerializeField] private TextMeshProUGUI instructionText;    // Top-of-screen phase prompt
    [SerializeField] private TextMeshProUGUI fixationCross;
    [SerializeField] private TextMeshProUGUI memoryPromptUI;     // Memory prompt (central shape)
    [SerializeField] private GameObject memoryPromptPanel;       // Semi-transparent background panel
    [SerializeField] private TextMeshProUGUI memoryTestLeft;
    [SerializeField] private TextMeshProUGUI memoryTestRight;
    [SerializeField] private Collider memoryTestLeftCollider;
    [SerializeField] private Collider memoryTestRightCollider;
    [SerializeField] private TextMeshProUGUI restText;
    [SerializeField] private TextMeshProUGUI feedbackText;       // Green ✓ / red ×
    [SerializeField] private LayerMask uiLayerMask = 1 << 5;     // "UI" layer (for gaze detection)

    public Phase CurrentPhase { get; private set; }

    public static CoreTaskManager Instance { get; private set; }
    public bool IsFinished { get; private set; }

    private int currentTrial = 1;
    private bool taskFinished = false;
    private bool taskStarted = false; // Whether the task has formally started (prevents Update from switching phases before StartTrial)
    private float stopHoldStartTime = -1f; // Start time for holding both triggers

    private float phaseStartTime;
    private float phaseMinDuration = 1f; // Minimum duration of the current phase (includes voice playback; the next phase is entered only after the voice finishes)

    // Capture
    private float captureDelayEnd;
    private bool flashTriggered = false;
    private float flashStartTime;
    private float captureReactionTime = -1f;
    private bool captureConfirmed = false;

    // PureGaze RMS
    private float gazeDistSqrSum = 0f;
    private int gazeDistCount = 0;

    // Anti-saccade
    private TrialType trialType;
    private Ball antiSaccadeDistractor;
    private readonly List<float> antiSaccadeSampleTimes = new List<float>();
    private readonly List<Vector3> antiSaccadeSampleDirs = new List<Vector3>();

    // Memory stimulus
    private int promptShapeIndex;
    private int promptColorIndex;
    private bool memoryCorrectAnswerOnLeft;
    private bool memorySelectionConfirmed = false;
    private float memorySelectionTime = 0f;

    [Header("记忆刺激（真实测试默认：▲●■ 与 红蓝黄；demo 场景换一组避免患者记忆）")]
    [SerializeField] private string[] shapeGlyphs = { "▲", "●", "■" };
    [SerializeField] private Color[] memoryColors = { Color.red, Color.blue, Color.yellow };

    // Summary
    private float[] phaseDurations = new float[8];
    private int targetBallId = -1;
    private float targetDepth = 0.30f;
    private float pureGazeRMS = 0f;
    private float handEyeRMS = 0f;
    private bool antiSaccadeCorrect = false;
    private bool memoryCorrect = false;
    private float memoryReactionTime = -1f;

    private void Awake()
    {
        Instance = this;
        if (ballSpawner == null) ballSpawner = FindObjectOfType<BallSpawner>();
        if (depthPlaneManager == null) depthPlaneManager = FindObjectOfType<DepthPlaneManager>();
        if (handRayController == null) handRayController = FindObjectOfType<HandRayController>();
        if (eyeTrackingManager == null) eyeTrackingManager = EyeTrackingManager.Instance;
    }

    private void Start()
    {
        StartCoroutine(InitRoutine());
    }

    /// <summary>Waits until the XR camera is ready before starting: at Start the camera is still at its default placeholder position, so spawning balls immediately would place them at the wrong direction/distance.</summary>
    private System.Collections.IEnumerator InitRoutine()
    {
        yield return new WaitForSeconds(1f);

        if (eyeTrackingManager != null)
            eyeTrackingManager.EnableEyeTracking();

        // Session-start marker: records wall-clock time for manual alignment with the EEG EDF StartTime, marking the task's time-window start in the EEG
        SendMarker("SessionStart");
        Debug.Log($"[CoreTaskManager] SessionStart 墙钟={System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}（请与脑电设备时钟核对偏差）");

        StartTrial();
    }

    private void Update()
    {
        if (!taskStarted || taskFinished) return;

        CheckStopRequest();

        switch (CurrentPhase)
        {
            case Phase.Fixation: UpdateFixation(); break;
            case Phase.Capture: UpdateCapture(); break;
            case Phase.PureGaze: UpdatePureGaze(); break;
            case Phase.MemoryPrompt: UpdateMemoryPrompt(); break;
            case Phase.HandEye: UpdateHandEye(); break;
            case Phase.AntiSaccadeTest: UpdateAntiSaccadeTest(); break;
            case Phase.MemoryTest: UpdateMemoryTest(); break;
            case Phase.Rest: UpdateRest(); break;
        }
    }

    // ==================== Trial loop ====================

    private void StartTrial()
    {
        taskStarted = true;
        for (int i = 0; i < phaseDurations.Length; i++) phaseDurations[i] = 0f;

        GenerateTrialConfig();

        ballSpawner.SpawnBalls(targetDepth);
        ballSpawner.SetMovementEnabled(false);

        handRayController.DisableRay();
        ShowFixationCross(true);
        HideAllTestUI();
        SetRestText(false);

        captureConfirmed = false;
        flashTriggered = false;
        captureReactionTime = -1f;
        gazeDistSqrSum = 0f; gazeDistCount = 0;
        antiSaccadeCorrect = false;
        memoryCorrect = false;
        memoryReactionTime = -1f;
        memorySelectionConfirmed = false;
        pureGazeRMS = 0f;
        handEyeRMS = 0f;

        Ball target = ballSpawner.GetTargetBall();
        targetBallId = target != null ? target.Id : -1;

        SendMarker("TrialStart");

        SetPhase(Phase.Fixation);
    }

    private void GenerateTrialConfig()
    {
        if (TimelineManager.IsDemoModeActive)
        {
            // demo: round 1 is memory, round 2 is anti-saccade, two rounds total
            trialType = (currentTrial == 1) ? TrialType.Memory : TrialType.AntiSaccade;
        }
        else
        {
            trialType = Random.value < 0.5f ? TrialType.AntiSaccade : TrialType.Memory;
        }
        Debug.Log($"[试次] 第 {currentTrial} 试次类型 = {trialType}");

        if (depthPlaneManager != null)
        {
            targetDepth = depthPlaneManager.GetRandomDepth(); // Target depth is randomized among the three planes
        }
        else
        {
            targetDepth = 0.90f;
        }

        if (trialType == TrialType.Memory)
        {
            promptShapeIndex = Random.Range(0, shapeGlyphs.Length);
            promptColorIndex = Random.Range(0, memoryColors.Length);
            memoryCorrectAnswerOnLeft = Random.value < 0.5f;
        }
    }

    private void EndTrial()
    {
        SendMarker("TrialEnd");
        SetPhase(Phase.Rest);
    }

    /// <summary>Summarizes CoreTrialData at trial end (after Rest completes), when the durations of all 8 phases are known.</summary>
    private void RecordTrialData()
    {
        // Fill in the Rest phase duration (the other phases are recorded when SetPhase switches)
        phaseDurations[(int)Phase.Rest] = Time.unscaledTime - phaseStartTime;

        var data = new DataStorageManager.CoreTrialData
        {
            trialIndex = currentTrial,
            trialType = trialType == TrialType.AntiSaccade ? "AntiSaccade" : "Memory",
            targetDepth = targetDepth * 100f, // centimeters
            targetBallID = targetBallId,
            captureReactionTime = captureReactionTime,
            pureGazeTrackingErrorRMS = pureGazeRMS,
            handEyeTrackingErrorRMS = handEyeRMS,
            antiSaccadeCorrect = antiSaccadeCorrect,
            memoryCorrect = memoryCorrect,
            memoryReactionTime = memoryReactionTime,
            phaseDurations = (float[])phaseDurations.Clone(),
        };
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordCoreTrialData(data);
    }

    private void FinishAllTrials()
    {
        taskFinished = true;
        IsFinished = true;

        // Session-end marker: together with SessionStart, marks the task's time-window end in the EEG
        SendMarker("SessionEnd");
        Debug.Log($"[CoreTaskManager] SessionEnd 墙钟={System.DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}，全部 {totalTrials} 个试次完成。");

        // When running standalone, export and quit on its own; when integrated with TimelineManager, its End handles this
        if (TimelineManager.Instance == null)
        {
            if (DataStorageManager.Instance != null)
                DataStorageManager.Instance.OnDataFinalized();
            if (quitAfterAllTrials)
                Application.Quit();
        }
    }

    /// <summary>Hold both triggers for 2 seconds to stop midway and export the collected data.</summary>
    private void CheckStopRequest()
    {
        bool left = TryReadTrigger(XRNode.LeftHand, out bool lt) && lt;
        bool right = TryReadTrigger(XRNode.RightHand, out bool rt) && rt;

        if (left && right)
        {
            if (stopHoldStartTime < 0f) stopHoldStartTime = Time.unscaledTime;
            if (Time.unscaledTime - stopHoldStartTime >= 2f)
            {
                stopHoldStartTime = -1f;
                StopAndExport();
            }
        }
        else
        {
            stopHoldStartTime = -1f;
        }
    }

    private void StopAndExport()
    {
        taskFinished = true;
        IsFinished = true;
        Debug.Log("[CoreTaskManager] 中途停止，导出已采集数据...");

        if (TimelineManager.Instance == null)
        {
            if (DataStorageManager.Instance != null)
                DataStorageManager.Instance.OnDataFinalized();
            if (quitAfterAllTrials)
                Application.Quit();
        }
    }

    /// <summary>Called when the doctor skips/stops the current scene: freezes the state machine (stops further phase transitions) and stops the voice, preventing the voice from continuing after depth tracking is skipped.</summary>
    public void StopTask()
    {
        taskFinished = true;
        IsFinished = true;
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.StopSpeaking();
        Debug.Log("[CoreTaskManager] 医生停止/跳过，任务已冻结并停止语音。");
    }

    // ==================== State machine: per-phase Update ====================

    private void UpdateFixation()
    {
        if (Time.unscaledTime - phaseStartTime >= phaseMinDuration)
            SetPhase(Phase.Capture);
    }

    private void UpdateCapture()
    {
        // The target ball starts flickering after a random delay
        if (!flashTriggered && Time.unscaledTime >= captureDelayEnd)
        {
            flashTriggered = true;
            flashStartTime = Time.unscaledTime;
            Ball target = ballSpawner.GetTargetBall();
            if (target != null)
            {
                target.SetFlickerFrequency(gazeFlickerHz);
                target.SetFlicker(true);
            }
            SendMarker("TargetFlashOn");
        }

        if (!flashTriggered) return;

        // Either the trigger or the A button (primaryButton) can confirm, for compatibility with different controller mappings/press styles
        bool confirmPressed =
            (TryReadTrigger(XRNode.RightHand, out bool trig) && trig) ||
            (TryReadPrimary(XRNode.RightHand, out bool abtn) && abtn);

        if (!captureConfirmed && confirmPressed)
        {
            captureConfirmed = true;
            captureReactionTime = Time.unscaledTime - flashStartTime;
            SendMarker("ParticipantConfirm");
        }

        if (captureConfirmed || Time.unscaledTime - flashStartTime >= captureTimeout)
        {
            if (!captureConfirmed) captureReactionTime = -1f; // timeout
            SetPhase(Phase.PureGaze);
        }
    }

    private void UpdatePureGaze()
    {
        Ball target = ballSpawner.GetTargetBall();
        if (target != null)
        {
            Ray ray = GetGazeRay();
            float d = Utility.DistancePointToRay(target.transform.position, ray.origin, ray.direction);
            gazeDistSqrSum += d * d;
            gazeDistCount++;
        }

        if (Time.unscaledTime - phaseStartTime >= phaseMinDuration)
        {
            pureGazeRMS = gazeDistCount > 0 ? Mathf.Sqrt(gazeDistSqrSum / gazeDistCount) : 0f;
            // Show the memory prompt only for memory trials; anti-saccade trials skip it and go straight to hand-eye coordination
            if (trialType == TrialType.Memory)
                SetPhase(Phase.MemoryPrompt);
            else
                SetPhase(Phase.HandEye);
        }
    }

    private void UpdateMemoryPrompt()
    {
        if (Time.unscaledTime - phaseStartTime >= phaseMinDuration)
            SetPhase(Phase.HandEye);
    }

    private void UpdateHandEye()
    {
        if (Time.unscaledTime - phaseStartTime >= phaseMinDuration)
        {
            handEyeRMS = handRayController != null ? handRayController.GetRMSError() : 0f;
            if (trialType == TrialType.AntiSaccade)
                SetPhase(Phase.AntiSaccadeTest);
            else
                SetPhase(Phase.MemoryTest);
        }
    }

    private void UpdateAntiSaccadeTest()
    {
        if (antiSaccadeDistractor != null)
        {
            Ray ray = GetGazeRay();
            antiSaccadeSampleTimes.Add(Time.unscaledTime);
            antiSaccadeSampleDirs.Add(ray.direction);
        }

        if (Time.unscaledTime - phaseStartTime >= phaseMinDuration)
        {
            JudgeAntiSaccade();
            if (antiSaccadeDistractor != null) antiSaccadeDistractor.SetFlicker(false);
            EndTrial();
        }
    }

    private void UpdateMemoryTest()
    {
        UpdateMemoryGazeHighlight();

        // A choice has been made: highlight the selection for about 1.2 s so the participant sees what they chose, then enter the next phase
        if (memorySelectionConfirmed)
        {
            if (Time.unscaledTime - memorySelectionTime >= 1.2f)
            {
                if (feedbackText != null) feedbackText.gameObject.SetActive(false);
                HideMemoryTest();
                EndTrial();
            }
            return;
        }

        // Right controller: B selects left, A selects right
        bool leftPressed = TryReadSecondary(XRNode.RightHand, out bool left) && left;
        bool rightPressed = TryReadPrimary(XRNode.RightHand, out bool right) && right;

        if (leftPressed || rightPressed)
        {
            // Left button selects the left candidate, right button selects the right candidate
            memoryCorrect = leftPressed ? memoryCorrectAnswerOnLeft : !memoryCorrectAnswerOnLeft;
            memoryReactionTime = Time.unscaledTime - phaseStartTime;
            memorySelectionConfirmed = true;
            memorySelectionTime = Time.unscaledTime;

            // Highlight the chosen candidate + show correct/incorrect feedback, clearly telling the participant they have made a selection
            TextMeshProUGUI selected = leftPressed ? memoryTestLeft : memoryTestRight;
            if (selected != null)
                selected.rectTransform.localScale = Vector3.one * 1.35f;
            if (feedbackText != null)
            {
                feedbackText.text = memoryCorrect ? "✓ 正确" : "✗ 错误";
                feedbackText.color = memoryCorrect ? Color.green : Color.red;
                feedbackText.gameObject.SetActive(true);
            }
            return;
        }

        if (Time.unscaledTime - phaseStartTime >= memoryTestTimeout)
        {
            memoryCorrect = false; // timed out without a response
            memoryReactionTime = -1f;
            HideMemoryTest();
            EndTrial();
        }
    }

    private void UpdateRest()
    {
        if (Time.unscaledTime - phaseStartTime >= restDuration)
        {
            SetRestText(false);

            // Summarize the current trial's data (all 8 phase durations, including Rest, are now known)
            RecordTrialData();

            currentTrial++;
            int trialLimit = TimelineManager.IsDemoModeActive ? 2 : totalTrials;
            if (currentTrial > trialLimit)
                FinishAllTrials();
            else
                StartTrial();
        }
    }

    // ==================== Phase transition ====================

    private void SetPhase(Phase phase)
    {
        // Record the actual duration of the previous phase
        if ((int)CurrentPhase >= 0 && (int)CurrentPhase < phaseDurations.Length && CurrentPhase != phase)
        {
            phaseDurations[(int)CurrentPhase] = Time.unscaledTime - phaseStartTime;
        }

        CurrentPhase = phase;
        phaseStartTime = Time.unscaledTime;
        DataStorageManager.ActivePhaseTag = phase.ToString();
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.RecordPhaseEvent(phase.ToString(), Time.unscaledTime);

        // Phase prompt text + voice duration: the next phase is entered only after the voice finishes (with a 0.5 s buffer)
        string instruction = GetPhaseInstruction(phase);
        float voiceDuration = (VoicePromptManager.Instance != null)
            ? VoicePromptManager.Instance.GetSpeakingDuration(instruction)
            : 0f;
        phaseMinDuration = Mathf.Max(GetBaseDuration(phase), voiceDuration + 1.0f);

        switch (phase)
        {
            case Phase.Fixation:
                SendMarker("FixationStart");
                ShowFixationCross(true);
                ballSpawner.SetMovementEnabled(false);
                handRayController.DisableRay();
                break;

            case Phase.Capture:
                captureDelayEnd = phaseStartTime + Random.Range(captureMinDelay, captureMaxDelay);
                ShowFixationCross(false);
                break;

            case Phase.PureGaze:
                SendMarker("PureGazePhaseStart");
                ballSpawner.SetMovementEnabled(true);
                gazeDistSqrSum = 0f; gazeDistCount = 0;
                if (ballSpawner.GetTargetBall() != null)
                    ballSpawner.GetTargetBall().SetFlickerFrequency(gazeFlickerHz);
                break;

            case Phase.MemoryPrompt:
                SendMarker("PureGazePhaseEnd");
                SendMarker("MemoryPromptShown");
                ballSpawner.SetDistractorsVisible(false); // Hide only the distractors; the target ball stays visible and flickering, so the hand-eye phase does not need to find it again
                ShowMemoryPrompt();
                break;

            case Phase.HandEye:
                SendMarker("HandEyePhaseStart");
                ballSpawner.SetBallsVisible(true);
                handRayController.EnableRay();
                HideMemoryPrompt();
                if (ballSpawner.GetTargetBall() != null)
                    ballSpawner.GetTargetBall().SetFlickerFrequency(handEyeFlickerHz);
                break;

            case Phase.AntiSaccadeTest:
                SendMarker("HandEyePhaseEnd");
                SendMarker("AntiSaccadePromptShown");
                ballSpawner.StopAllMovement();
                handRayController.DisableRay();
                PrepareAntiSaccade();
                break;

            case Phase.MemoryTest:
                SendMarker("HandEyePhaseEnd");
                SendMarker("MemoryTestShown");
                ballSpawner.StopAllMovement();
                ballSpawner.SetBallsVisible(false); // Hide the balls to avoid occluding the candidate shapes
                handRayController.DisableRay();
                if (ballSpawner.GetTargetBall() != null) ballSpawner.GetTargetBall().SetFlicker(false);
                PrepareMemoryTest();
                break;

            case Phase.Rest:
                SetRestText(true);
                break;
        }

        // Phase prompt: text (restText for Rest, instructionText otherwise) + voice
        if (phase == Phase.Rest)
        {
            if (instructionText != null) instructionText.gameObject.SetActive(false);
        }
        else if (instructionText != null)
        {
            instructionText.text = instruction;
            instructionText.gameObject.SetActive(true);
        }
        SpeakInstruction(instruction);
    }

    // ==================== Anti-saccade ====================

    /// <summary>Head (camera) position in world coordinates.</summary>
    private Vector3 GetHeadPosition()
    {
        Transform cam = DepthPlaneManager.ResolveCamera();
        return cam != null ? cam.position : Vector3.zero;
    }

    /// <summary>Horizontal angle of a world direction relative to the head's forward (camera forward), left-negative right-positive, in degrees.</summary>
    private float GetHorizontalAngle(Vector3 worldDirection)
    {
        Transform cam = DepthPlaneManager.ResolveCamera();
        Vector3 fwd = cam != null ? cam.forward : Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized; // Right vector (+X when fwd = +Z)

        Vector3 dir = worldDirection;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return 0f;
        dir.Normalize();

        return Mathf.Atan2(Vector3.Dot(dir, right), Vector3.Dot(dir, fwd)) * Mathf.Rad2Deg;
    }

    private void PrepareAntiSaccade()
    {
        antiSaccadeDistractor = null;
        antiSaccadeSampleTimes.Clear();
        antiSaccadeSampleDirs.Clear();

        Ball target = ballSpawner.GetTargetBall();
        if (target == null) return;
        target.SetFlicker(false); // Turn off the target ball's flicker; below only the distractor flickers

        Vector3 camPos = GetHeadPosition();

        // Pick a distractor clearly to the left or right (|θ| > 25°) so the "opposite side" is intuitive
        const float minSideAngle = 25f;
        Ball fallback = null;
        for (int i = 0; i < ballSpawner.BallCount; i++)
        {
            Ball b = ballSpawner.GetBall(i);
            if (b == null || b == target) continue;
            if (fallback == null) fallback = b;

            float angle = GetHorizontalAngle(b.transform.position - camPos);
            if (Mathf.Abs(angle) > minSideAngle)
            {
                antiSaccadeDistractor = b;
                break;
            }
        }
        if (antiSaccadeDistractor == null) antiSaccadeDistractor = fallback;

        if (antiSaccadeDistractor != null)
        {
            antiSaccadeDistractor.SetFlicker(true);
            Debug.Log($"[抗扫视] 干扰球 ID={antiSaccadeDistractor.Id} 开始闪烁，水平角={GetHorizontalAngle(antiSaccadeDistractor.transform.position - camPos):F1}°");
        }
        else
        {
            Debug.LogWarning("[抗扫视] 未找到干扰球，没有闪烁球！");
        }
    }

    private void JudgeAntiSaccade()
    {
        antiSaccadeCorrect = false;
        if (antiSaccadeDistractor == null) return;

        Vector3 camPos = GetHeadPosition();

        // Distractor's horizontal angle (left-negative, right-positive)
        float distractorAngle = GetHorizontalAngle(antiSaccadeDistractor.transform.position - camPos);

        // Average gaze direction over the last 0.5 s of the test phase
        Vector3 meanDir = Vector3.zero;
        int n = 0;
        float windowStart = Time.unscaledTime - 0.5f;
        for (int i = 0; i < antiSaccadeSampleTimes.Count; i++)
        {
            if (antiSaccadeSampleTimes[i] >= windowStart)
            {
                meanDir += antiSaccadeSampleDirs[i];
                n++;
            }
        }
        if (n == 0) return;
        meanDir /= n;

        // Gaze horizontal angle
        float gazeAngle = GetHorizontalAngle(meanDir);

        // Success = opposite horizontal-angle sign (looking to the other side) and the gaze actually deviates beyond the threshold (15°)
        antiSaccadeCorrect = (distractorAngle * gazeAngle < 0f) && (Mathf.Abs(gazeAngle) > 15f);

        if (feedbackText != null)
            StartCoroutine(FlashFeedback(antiSaccadeCorrect ? "✓" : "×", antiSaccadeCorrect ? Color.green : Color.red, 0.3f));
    }

    // ==================== Memory test ====================

    private void PrepareMemoryTest()
    {
        if (memoryTestLeft == null || memoryTestRight == null) return;

        // Distractor: same shape different color, or same color different shape, randomized across trials
        bool sameShapeDiffColor = Random.value < 0.5f;
        int distractorShapeIndex = promptShapeIndex;
        int distractorColorIndex = promptColorIndex;
        if (sameShapeDiffColor)
            distractorColorIndex = PickDifferentIndex(promptColorIndex, memoryColors.Length);
        else
            distractorShapeIndex = PickDifferentIndex(promptShapeIndex, shapeGlyphs.Length);

        SetShapeText(memoryTestLeft,
            memoryCorrectAnswerOnLeft ? promptShapeIndex : distractorShapeIndex,
            memoryCorrectAnswerOnLeft ? promptColorIndex : distractorColorIndex);
        SetShapeText(memoryTestRight,
            memoryCorrectAnswerOnLeft ? distractorShapeIndex : promptShapeIndex,
            memoryCorrectAnswerOnLeft ? distractorColorIndex : promptColorIndex);

        memoryTestLeft.gameObject.SetActive(true);
        memoryTestRight.gameObject.SetActive(true);
        if (memoryTestLeftCollider != null) memoryTestLeftCollider.enabled = true;
        if (memoryTestRightCollider != null) memoryTestRightCollider.enabled = true;

        SetCandidateHighlight(memoryTestLeft, false);
        SetCandidateHighlight(memoryTestRight, false);
    }

    private void HideMemoryTest()
    {
        if (memoryTestLeft != null) memoryTestLeft.gameObject.SetActive(false);
        if (memoryTestRight != null) memoryTestRight.gameObject.SetActive(false);
        if (memoryTestLeftCollider != null) memoryTestLeftCollider.enabled = false;
        if (memoryTestRightCollider != null) memoryTestRightCollider.enabled = false;
    }

    private void ShowMemoryPrompt()
    {
        if (memoryPromptUI != null)
        {
            memoryPromptUI.text = shapeGlyphs[promptShapeIndex];
            memoryPromptUI.color = memoryColors[promptColorIndex];
            memoryPromptUI.gameObject.SetActive(true);
        }
        if (memoryPromptPanel != null) memoryPromptPanel.SetActive(true);
    }

    private void HideMemoryPrompt()
    {
        if (memoryPromptUI != null) memoryPromptUI.gameObject.SetActive(false);
        if (memoryPromptPanel != null) memoryPromptPanel.SetActive(false);
    }

    private void UpdateMemoryGazeHighlight()
    {
        if (uiLayerMask == 0 || eyeTrackingManager == null) return;

        Ray ray = GetGazeRay();
        TextMeshProUGUI hovered = null;
        if (Physics.Raycast(ray, out RaycastHit hit, 100f, uiLayerMask))
        {
            if (memoryTestLeftCollider != null && hit.collider == memoryTestLeftCollider) hovered = memoryTestLeft;
            else if (memoryTestRightCollider != null && hit.collider == memoryTestRightCollider) hovered = memoryTestRight;
        }
        SetCandidateHighlight(memoryTestLeft, hovered == memoryTestLeft);
        SetCandidateHighlight(memoryTestRight, hovered == memoryTestRight);
    }

    private static void SetCandidateHighlight(TextMeshProUGUI txt, bool on)
    {
        if (txt == null) return;
        txt.rectTransform.localScale = on ? Vector3.one * 1.15f : Vector3.one;
    }

    private void SetShapeText(TextMeshProUGUI txt, int shapeIndex, int colorIndex)
    {
        if (txt == null) return;
        txt.text = shapeGlyphs[Mathf.Clamp(shapeIndex, 0, shapeGlyphs.Length - 1)];
        txt.color = memoryColors[Mathf.Clamp(colorIndex, 0, memoryColors.Length - 1)];
    }

    private static int PickDifferentIndex(int current, int count)
    {
        if (count <= 1) return 0;
        int idx = Random.Range(0, count);
        int guard = 0;
        while (idx == current && guard++ < 20)
            idx = Random.Range(0, count);
        return idx;
    }

    // ==================== UI / utilities ====================

    private void ShowFixationCross(bool show)
    {
        if (fixationCross != null) fixationCross.gameObject.SetActive(show);
    }

    private void SetRestText(bool show)
    {
        if (restText != null) restText.gameObject.SetActive(show);
    }

    private static string GetPhaseInstruction(Phase phase)
    {
        switch (phase)
        {
            case Phase.Fixation: return "请注视中央十字";
            case Phase.Capture: return "请找到闪烁的目标球，找到后按扳机键确认";
            case Phase.PureGaze: return "请用眼睛追踪目标球";
            case Phase.MemoryPrompt: return "请记住这个形状";
            case Phase.HandEye: return "请用手柄射线追踪目标球";
            case Phase.AntiSaccadeTest: return "不要看闪烁球，看向它对面";
            case Phase.MemoryTest: return "请选择刚才记住的形状，B键选左，A键选右";
            case Phase.Rest: return "休息一下";
            default: return "";
        }
    }

    /// <summary>Fixed base duration of each phase (seconds). Capture/MemoryTest/Rest are governed by their own response/timeout logic.</summary>
    private float GetBaseDuration(Phase phase)
    {
        switch (phase)
        {
            case Phase.Fixation: return fixationDuration;
            case Phase.PureGaze: return pureGazeDuration;
            case Phase.MemoryPrompt: return memoryPromptDuration;
            case Phase.HandEye: return handEyeDuration;
            case Phase.AntiSaccadeTest: return testDuration;
            default: return 0f;
        }
    }

    private static void SpeakInstruction(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak(text);
    }

    private void HideAllTestUI()
    {
        HideMemoryPrompt();
        HideMemoryTest();
        if (feedbackText != null) feedbackText.gameObject.SetActive(false);
    }

    private System.Collections.IEnumerator FlashFeedback(string text, Color color, float duration)
    {
        if (feedbackText == null) yield break;
        feedbackText.text = text;
        feedbackText.color = color;
        feedbackText.gameObject.SetActive(true);
        yield return new WaitForSeconds(duration);
        if (feedbackText != null) feedbackText.gameObject.SetActive(false);
    }

    private Ray GetGazeRay()
    {
        if (eyeTrackingManager != null) return eyeTrackingManager.GetGazeRay();
        Transform cam = DepthPlaneManager.ResolveCamera();
        if (cam != null) return new Ray(cam.position, cam.forward);
        return new Ray(Vector3.zero, Vector3.forward);
    }

    private void SendMarker(string name)
    {
        if (LSLMarkerManager.Instance != null) LSLMarkerManager.Instance.SendMarker(name);
    }

    private static bool TryReadTrigger(XRNode node, out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.triggerButton, out pressed);
    }

    private static bool TryReadPrimary(XRNode node, out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }

    private static bool TryReadSecondary(XRNode node, out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.secondaryButton, out pressed);
    }
}

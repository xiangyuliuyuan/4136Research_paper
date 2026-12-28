using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class TimelineManager : MonoBehaviour
{
    public static TimelineManager Instance { get; private set; }

    [SerializeField] private Transform LeftController;
    [SerializeField] private Transform RightController;
    [SerializeField] private TrackedPoseDriver poseDriver;

    [SerializeField] private bool IsDisableController = false;

    [SerializeField] private TextMeshProUGUI InfoDisplayText;

    [SerializeField] private List<string> FreeViewingScene;

    [SerializeField] private String FreeViewInstrumentsSceneName = "FreeViewInstruments";
    [SerializeField] private String TrafficSceneName = "scene1";
    [SerializeField] private String PigeonSceneName = "scene2";
    [SerializeField] private String FruitSceneName = "scene3";
    [SerializeField] private String SupermarketSceneName = "New_Scene4";
    [SerializeField] private String DepthTrackingSceneName = "New_DepthTrackingScene";
    [SerializeField] private String SARTSceneName = "SARTScene";
    [SerializeField] private String ClassroomMonitorSceneName = "ClassroomMonitorScene";
    [SerializeField] private String StroopSceneName = "StroopScene";
    [SerializeField] private String BookSearchSceneName = "BookSearchScene";
    [SerializeField] private String ReadingSceneName = "ReadingScene";
    [SerializeField] private String SearchJudgmentSceneName = "SearchJudgmentScene";

    [Header("演示 demo 模式")]
    [Tooltip("勾选后深度追踪加载 demo 场景（内容与真实不同）。其余任务（含过马路/连线/货架）与正式测试流程一致")]
    [SerializeField] private bool demoMode = false;
    [Tooltip("demo 模式下深度追踪加载的场景名（与真实 New_DepthTrackingScene 内容不同，避免患者熟悉真实内容）")]
    [SerializeField] private String demoDepthTrackingSceneName = "Demo_DepthTrackingScene";

    /// <summary>Whether demo mode is currently active (true only when demoMode is checked on the demo build; lets calibration managers decide whether to simplify to a single round; always false in the experiment build).</summary>
    public static bool IsDemoModeActive => Instance != null && Instance.demoMode;

    [Header("Debug：单场景测试")]
    [Tooltip("勾选后从 debugStartState 开始，跑完这一个任务直接进 End 结算写 JSON，不再切下一个场景")]
    [SerializeField] private bool debugSingleSceneMode = false;
    [Tooltip("要单独测的状态，例如 UserTrafficTask = 场景1过马路")]
    [SerializeField] private TestState debugStartState = TestState.UserTrafficTask;

    private TestState lastTestState = TestState.ReadyToStart;

    [Header("结束收尾")]
    [Tooltip("测试完成后，结束提示停留的秒数，之后自动退出")]
    [SerializeField] private float endPromptDuration = 5f;

    private bool endSequenceStarted = false;

    public enum TestState
    {
        ReadyToStart,
        TwoDCali, // 2D ball test
        ThreeDCali, // 3D ball test
        ResponsiveGazeTest, // Reaction speed test: new balls keep appearing in space
        FixedGazedTest, // Gaze suppression test: visual distractors appear in space, and the user must keep gazing at the ball
        FreeViewingTask, // Free viewing scene: the user must search for a certain object in the scene
        InstrumentViewingTask, // Based on instruments and their corresponding solo music, the user must find and gaze at the matching instrument
        UserTrafficTask,         // <- Added: Scene 1 (crossing the road)
        UserPigeonTask,          // <- Added: Scene 2 (counting pigeons)
        UserFruitConnectionTask, // <- Added: Scene 3 (fruit connection)
        UserSupermarketTask,     // Scene4
        UserDepthTrackingTask,   // Added: 3D depth tracking + hand-eye coordination
        UserSARTTask,            // Added: digit SART (sustained attention response task, standalone scene)
        UserClassroomMonitorTask, // Added: virtual classroom visual sequence monitoring (standalone scene)
        UserStroopTask,            // Added: Stroop color-word interference test
        UserBookSearchTask,        // Added: book search task (find the keyword target book on the shelf)
        UserReadingTask,           // Added: reading comprehension task
        UserSearchJudgmentTask,    // Added: search relevance judgment task
        End,
    }

    private string myCurrentLoadedScene = "";
    private string currentFreeViewingScene;
    

    private TestState testState = TestState.ReadyToStart;

    private void Awake()
    {
        // On scene reload (e.g. jumping back from a user scene to a calibration scene), destroy the new instance and keep the persistent one, to avoid having two TimelineManagers
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void NextState()
    {
    }

    // Deactivated task states: the flow skips them automatically when advancing (to restore a task, remove its entry below).
    // Simplified flow: only keep 2D ball gaze -> SART -> End; the remaining tasks (including the supermarket shelf) are removed from the continuous flow.
    // The supermarket shelf can still be entered individually via the doctor console goto (JumpToScene is not limited by RemovedStates).
    private static readonly HashSet<TestState> RemovedStates = new HashSet<TestState>
    {
        TestState.ThreeDCali,            // 3D ball tracking
        TestState.ResponsiveGazeTest,    // Reaction speed
        TestState.FixedGazedTest,        // Gaze suppression
        TestState.FreeViewingTask,       // Bedroom free viewing
        TestState.InstrumentViewingTask, // Instrument viewing
        TestState.UserTrafficTask,       // Crossing the road
        TestState.UserPigeonTask,        // Counting pigeons
        TestState.UserFruitConnectionTask, // Fruit connection
        TestState.UserSupermarketTask,   // Supermarket shelf (standalone scene, entered via goto)
        TestState.UserDepthTrackingTask, // Depth tracking
        TestState.UserClassroomMonitorTask, // Virtual classroom monitoring (no longer packaged, skipped)
    };

    // Scenes the doctor can toggle dynamically from the console (all off by default; the doctor enables them as needed)
    private bool includeTraffic = false;  // Crossing the road (scene1)
    private bool includeFruit = false;    // Connection (scene3)
    private bool includeShelf = false;    // Shelf (New_Scene4)

    /// <summary>Whether this state is dynamically disabled by the doctor (the flow skips it automatically when disabled).</summary>
    private bool IsDynamicallyDisabled(TestState s)
    {
        if (s == TestState.UserTrafficTask && !includeTraffic) return true;
        if (s == TestState.UserFruitConnectionTask && !includeFruit) return true;
        if (s == TestState.UserSupermarketTask && !includeShelf) return true;
        return false;
    }

    private void AdvanceState()
    {
        testState = (TestState)((int)testState + 1);
        while (RemovedStates.Contains(testState) || IsDynamicallyDisabled(testState))
            testState = (TestState)((int)testState + 1);
    }

    /// <summary>The doctor sets whether the "crossing the road" scene is included (false = skip).</summary>
    public void SetTrafficEnabled(bool on)
    {
        includeTraffic = on;
        Debug.Log($"[TimelineManager] 过马路场景 = {(on ? "包含" : "跳过")}");
    }

    /// <summary>The doctor sets whether the "connection" scene is included (false = skip).</summary>
    public void SetFruitEnabled(bool on)
    {
        includeFruit = on;
        Debug.Log($"[TimelineManager] 连线场景 = {(on ? "包含" : "跳过")}");
    }

    /// <summary>The doctor sets whether the "shelf" scene is included (false = skip).</summary>
    public void SetShelfEnabled(bool on)
    {
        includeShelf = on;
        Debug.Log($"[TimelineManager] 货架场景 = {(on ? "包含" : "跳过")}");
    }

    // ============ Doctor remote control ============
    private bool doctorStopped = false;
    /// <summary>Single-scene mode: after the doctor jumps to a scene, finishing that scene goes straight to End settlement without continuing to the next scene.</summary>
    private bool doctorSingleSceneMode = false;

    /// <summary>
    /// Clean up the current scene's manager when stopping/skipping.
    /// The calibration tests (2D/3D/reaction/gaze suppression) are all in the single CalibrationAndStartScene,
    /// so no scene switch is triggered and they must be stopped manually; the user scenes (scenes 1/3/4) are separate scenes,
    /// which SceneManager.LoadScene unloads automatically, so no extra cleanup is needed.
    /// </summary>
    private void CleanupCurrentState()
    {
        // First stop the current scene's voice prompt, to avoid lingering speech after skip/jump/stop
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.StopSpeaking();

        switch (testState)
        {
            case TestState.TwoDCali:
                if (TwoDCalibrationManager.Instance != null) TwoDCalibrationManager.Instance.StopCalibration();
                break;
            case TestState.ThreeDCali:
                if (ThreeDCalibrationManager.Instance != null) ThreeDCalibrationManager.Instance.StopCalibration();
                break;
            case TestState.ResponsiveGazeTest:
                if (ResponsiveTestManager.Instance != null) ResponsiveTestManager.Instance.StopTest();
                break;
            case TestState.FixedGazedTest:
                if (FixedGazeManager.Instance != null) FixedGazeManager.Instance.StopTest();
                break;
            case TestState.UserDepthTrackingTask:
                if (CoreTaskManager.Instance != null) CoreTaskManager.Instance.StopTask();
                break;
        }
    }

    /// <summary>The doctor stops the current scene: clean up, discard the partial data, finalize and write the completed scenes' data, then play a voice prompt and quit.</summary>
    public void StopCurrentScene()
    {
        if (doctorStopped) return;
        doctorStopped = true;
        Debug.Log("[TimelineManager] 医生停止当前场景: " + testState);

        CleanupCurrentState(); // Clean up the current scene to avoid it continuing after the stop

        if (DataStorageManager.Instance != null)
        {
            DataStorageManager.Instance.ClearSceneData(testState); // Discard the current scene's partial data
            DataStorageManager.Instance.OnDataFinalized();          // Finalize and write the completed scenes' data
        }

        if (EyeTrackingManager.Instance != null)
            EyeTrackingManager.Instance.gameObject.SetActive(false);

        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak(LanguageManager.Pick("测试已结束", "Test finished"));

        StartCoroutine(QuitAfterDelay());
    }

    private IEnumerator QuitAfterDelay()
    {
        yield return new WaitForSeconds(endPromptDuration);
        Application.Quit();
    }

    /// <summary>The doctor skips the current scene: clean up and discard its data, then advance to the next scene.</summary>
    public void SkipCurrentScene()
    {
        if (doctorStopped) return; // No longer respond to skip once stopped
        Debug.Log("[TimelineManager] 医生跳过当前场景: " + testState);

        doctorSingleSceneMode = false; // Skip = cancel single-scene mode and return to continuous advance, to avoid accidentally triggering End
        CleanupCurrentState();

        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.ClearSceneData(testState);
        AdvanceState();
    }

    private const string CalibrationSceneName = "CalibrationAndStartScene";

    /// <summary>Target state staged during a cross-scene jump, applied in FixedUpdate after the scene reload completes.</summary>
    private static TestState? pendingJumpState = null;

    /// <summary>The calibration tests (2D/3D/reaction/gaze suppression) are all in CalibrationAndStartScene.</summary>
    private static bool IsCalibrationState(TestState s)
    {
        return s == TestState.TwoDCali || s == TestState.ThreeDCali
            || s == TestState.ResponsiveGazeTest || s == TestState.FixedGazedTest;
    }

    /// <summary>Reset the target scene's manager so it restarts from the beginning when jumping to it (so it can replay the prompt audio).</summary>
    private void ResetState(TestState s)
    {
        switch (s)
        {
            case TestState.TwoDCali:
                if (TwoDCalibrationManager.Instance != null) TwoDCalibrationManager.Instance.StopCalibration();
                break;
            case TestState.ThreeDCali:
                if (ThreeDCalibrationManager.Instance != null) ThreeDCalibrationManager.Instance.StopCalibration();
                break;
            case TestState.ResponsiveGazeTest:
                if (ResponsiveTestManager.Instance != null) ResponsiveTestManager.Instance.StopTest();
                break;
            case TestState.FixedGazedTest:
                if (FixedGazeManager.Instance != null) FixedGazeManager.Instance.StopTest();
                break;
            case TestState.UserSARTTask:
                if (SARTTaskManager.Instance != null) SARTTaskManager.Instance.StopSART();
                break;
            case TestState.UserClassroomMonitorTask:
                if (ClassroomMonitorTaskManager.Instance != null) ClassroomMonitorTaskManager.Instance.StopTask();
                break;
            case TestState.UserStroopTask:
                if (StroopTaskManager.Instance != null) StroopTaskManager.Instance.StopTask();
                break;
            case TestState.UserBookSearchTask:
                if (BookSearchTaskManager.Instance != null) BookSearchTaskManager.Instance.StopTask();
                break;
            case TestState.UserReadingTask:
                if (ReadingComprehensionTaskManager.Instance != null) ReadingComprehensionTaskManager.Instance.StopTask();
                break;
            case TestState.UserSearchJudgmentTask:
                if (SearchJudgmentTaskManager.Instance != null) SearchJudgmentTaskManager.Instance.StopTask();
                break;
        }
    }

    private void ApplyJump(TestState s)
    {
        currentFreeViewingScene = null;
        testState = s;
        lastTestState = s;           // Reset to avoid the single-scene end detection being falsely triggered at the moment of the jump
        doctorSingleSceneMode = true; // Single-scene mode: finishing this scene goes to End settlement
        ResetState(s);                // Reset the target scene to ensure a fresh start
    }

    /// <summary>The doctor jumps to a specified scene (the scene name uses the TestState enum name, e.g. UserSupermarketTask).</summary>
    public void JumpToScene(string sceneName)
    {
        if (doctorStopped) return; // No longer respond to jumps once stopped
        if (string.IsNullOrEmpty(sceneName)) return;
        foreach (TestState s in System.Enum.GetValues(typeof(TestState)))
        {
            if (string.Equals(s.ToString(), sceneName, System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.Log("[TimelineManager] 医生跳转到场景: " + s);
                CleanupCurrentState();

                // Jumping back from a user scene to the calibration scene: first reload the calibration scene, then apply the target state in FixedUpdate once loaded
                if (IsCalibrationState(s) && SceneManager.GetActiveScene().name != CalibrationSceneName)
                {
                    Debug.Log("[TimelineManager] 重载校准场景: " + CalibrationSceneName);
                    pendingJumpState = s;
                    SceneManager.LoadScene(CalibrationSceneName);
                    return;
                }

                ApplyJump(s);
                return;
            }
        }
        Debug.LogWarning("[TimelineManager] 未识别的场景名: " + sceneName);
    }

    /// <summary>The doctor restarts the continuous test of all scenes.</summary>
    public void StartAllScenes()
    {
        doctorStopped = false;
        doctorSingleSceneMode = false;
        currentFreeViewingScene = null;
        testState = TestState.ReadyToStart;
        lastTestState = testState;
        Debug.Log("[TimelineManager] 医生重新开始连续测试");
    }

    [SerializeField] private bool isStart2DTestInitially = false;// Manual test toggle
    [SerializeField] private Transform SetFollowingObject;
    void Start()
    {
        testState = debugSingleSceneMode ? debugStartState : TestState.ReadyToStart;
        lastTestState = testState;

        // Doctor remote control: the command receiver is auto-created on the persistent object; no need to manually attach the component in the scene
        if (DoctorControlReceiver.Instance == null)
            gameObject.AddComponent<DoctorControlReceiver>();

        // Participant info: read participant_info.txt written by the PC side
        if (ParticipantManager.Instance == null)
            gameObject.AddComponent<ParticipantManager>();

        // Battery reporting: periodically write battery_status.txt for the doctor console to read
        if (GetComponent<BatteryStatusReporter>() == null)
            gameObject.AddComponent<BatteryStatusReporter>();

        StatusUpdateManager.GetInstance().SaveCurrentState("In Progress");
        // ChangeHeadsetTrackerState(false);
    }

    public void ChangeHeadsetTrackerState(bool state)
    {
        EyeTrackingManager.Instance.EnablePoseTracking(state);
    }

    void FixedUpdate()
    {
        // Doctor stopped: freeze the state machine (report already written), waiting for the doctor to restart or end
        if (doctorStopped)
            return;

        // Cross-scene jump: after the calibration scene reload completes, apply the staged target state
        if (pendingJumpState.HasValue)
        {
            var s = pendingJumpState.Value;
            pendingJumpState = null;
            ApplyJump(s);
            return;
        }

        switch (testState)
        {
            case TestState.ReadyToStart:
            {
                AdvanceState();
                break;
            }
            case TestState.TwoDCali:
            {
                if (!TwoDCalibrationManager.Instance.IsStarted)
                {
                    TwoDCalibrationManager.Instance.StartSequenceCalibration();
                }
                if (TwoDCalibrationManager.Instance.IsFinished)
                {
                    AdvanceState();
                }
                break;
            }

            case TestState.ThreeDCali:
            {
                if (!ThreeDCalibrationManager.Instance.IsStarted)
                {
                    ThreeDCalibrationManager.Instance.StartThreeDGazeTest();
                }

                if (ThreeDCalibrationManager.Instance.IsFinished)
                {
                    AdvanceState();
                }

                break;
            }

            case TestState.ResponsiveGazeTest:
            {
                if (!ResponsiveTestManager.Instance.IsStarted)
                {
                    ResponsiveTestManager.Instance.StartResponsiveTest();
                }

                if (ResponsiveTestManager.Instance.IsFinished)
                {
                    AdvanceState();
                }

                break;
            }
            
            case TestState.FixedGazedTest:
            {
                if (!FixedGazeManager.Instance.IsStarted)
                {
                    FixedGazeManager.Instance.StartFixedGazeTest();
                }

                if (FixedGazeManager.Instance.IsFinished)
                {
                    AdvanceState();
                }

                break;
            }

            /* Deactivated: bedroom free viewing (night light)
            case TestState.FreeViewingTask:
            {
                if (currentFreeViewingScene == null)
                {
                    SceneManager.LoadScene(FreeViewingScene[0]);
                    currentFreeViewingScene = FreeViewingScene[0];
                }

                if (FreeViewingTaskManager.Instance.isFinished)
                {
                    if (FreeViewingScene.Count < 2)
                    {
                        AdvanceState();
                    }
                    else if (currentFreeViewingScene == FreeViewingScene[0])
                    {
                        currentFreeViewingScene = FreeViewingScene[1];
                        SceneManager.LoadScene(FreeViewingScene[1]);
                    }
                    else
                    {
                        AdvanceState();
                    }
                }
                break;
            }
            */

            /* Deactivated: instrument viewing
            case TestState.InstrumentViewingTask:
            {

                if (currentFreeViewingScene != FreeViewInstrumentsSceneName)
                {
                    SceneManager.LoadScene(FreeViewInstrumentsSceneName);
                    currentFreeViewingScene = FreeViewInstrumentsSceneName;
                }
                
                else if (InstrumentsViewingTaskManager.Instance.isFinished)
                {
                    AdvanceState();
                }
                break;
            }
            */

            case TestState.UserTrafficTask:
            {
                if (currentFreeViewingScene != TrafficSceneName)
                {
                    SceneManager.LoadScene(TrafficSceneName);
                    currentFreeViewingScene = TrafficSceneName;
                }
                else if (GameManager1_2.Instance != null && GameManager1_2.Instance.isFinished)
                {
                    AdvanceState();
                }
                break;
            }

            /* Deactivated: counting pigeons
            case TestState.UserPigeonTask:
            {
                if (currentFreeViewingScene != PigeonSceneName)
                {
                    SceneManager.LoadScene(PigeonSceneName);
                    currentFreeViewingScene = PigeonSceneName;
                }
                else if (GameManager2.Instance != null && GameManager2.Instance.isFinished)
                {
                    AdvanceState();
                }
                break;
            }
            */


            case TestState.UserFruitConnectionTask:
            {
                if (currentFreeViewingScene != FruitSceneName)
                {
                    SceneManager.LoadScene(FruitSceneName);
                    currentFreeViewingScene = FruitSceneName;
                }
                else if (DrawConnectionManager.Instance != null && DrawConnectionManager.Instance.isFinished)
                {
                    AdvanceState();
                }
                break;
            }

            case TestState.UserSupermarketTask:
            {
                if (currentFreeViewingScene != SupermarketSceneName)
                {
                    SceneManager.LoadScene(SupermarketSceneName);
                    currentFreeViewingScene = SupermarketSceneName;
                }
                else if (ShelfTaskManager.Instance != null && ShelfTaskManager.Instance.IsFinished)
                {
                    AdvanceState();
                }
                break;
            }

            case TestState.UserDepthTrackingTask:
            {
                string depthScene = demoMode ? demoDepthTrackingSceneName : DepthTrackingSceneName;
                if (currentFreeViewingScene != depthScene)
                {
                    SceneManager.LoadScene(depthScene);
                    currentFreeViewingScene = depthScene;
                }
                else if (CoreTaskManager.Instance != null && CoreTaskManager.Instance.IsFinished)
                {
                    AdvanceState();
                }
                break;
            }

            case TestState.UserSARTTask:
            {
                if (currentFreeViewingScene != SARTSceneName)
                {
                    SceneManager.LoadScene(SARTSceneName);
                    currentFreeViewingScene = SARTSceneName;
                }
                else
                {
                    if (SARTTaskManager.Instance != null && !SARTTaskManager.Instance.IsStarted)
                        SARTTaskManager.Instance.StartSART();
                    if (SARTTaskManager.Instance != null && SARTTaskManager.Instance.IsFinished)
                        AdvanceState();
                }
                break;
            }

            case TestState.UserClassroomMonitorTask:
            {
                if (currentFreeViewingScene != ClassroomMonitorSceneName)
                {
                    SceneManager.LoadScene(ClassroomMonitorSceneName);
                    currentFreeViewingScene = ClassroomMonitorSceneName;
                }
                else
                {
                    if (ClassroomMonitorTaskManager.Instance != null && !ClassroomMonitorTaskManager.Instance.IsStarted)
                        ClassroomMonitorTaskManager.Instance.StartTask();
                    if (ClassroomMonitorTaskManager.Instance != null && ClassroomMonitorTaskManager.Instance.IsFinished)
                        AdvanceState();
                }
                break;
            }

            case TestState.UserStroopTask:
            {
                if (currentFreeViewingScene != StroopSceneName)
                {
                    SceneManager.LoadScene(StroopSceneName);
                    currentFreeViewingScene = StroopSceneName;
                }
                else
                {
                    if (StroopTaskManager.Instance != null && !StroopTaskManager.Instance.IsStarted)
                        StroopTaskManager.Instance.StartTask();
                    if (StroopTaskManager.Instance != null && StroopTaskManager.Instance.IsFinished)
                        AdvanceState();
                }
                break;
            }

            case TestState.UserBookSearchTask:
            {
                if (currentFreeViewingScene != BookSearchSceneName)
                {
                    SceneManager.LoadScene(BookSearchSceneName);
                    currentFreeViewingScene = BookSearchSceneName;
                }
                else
                {
                    if (BookSearchTaskManager.Instance != null && !BookSearchTaskManager.Instance.IsStarted)
                        BookSearchTaskManager.Instance.StartTask();
                    if (BookSearchTaskManager.Instance != null && BookSearchTaskManager.Instance.IsFinished)
                        AdvanceState();
                }
                break;
            }

            case TestState.UserReadingTask:
            {
                if (currentFreeViewingScene != ReadingSceneName)
                {
                    SceneManager.LoadScene(ReadingSceneName);
                    currentFreeViewingScene = ReadingSceneName;
                }
                else
                {
                    if (ReadingComprehensionTaskManager.Instance != null && !ReadingComprehensionTaskManager.Instance.IsStarted)
                        ReadingComprehensionTaskManager.Instance.StartTask();
                    if (ReadingComprehensionTaskManager.Instance != null && ReadingComprehensionTaskManager.Instance.IsFinished)
                        AdvanceState();
                }
                break;
            }

            case TestState.UserSearchJudgmentTask:
            {
                if (currentFreeViewingScene != SearchJudgmentSceneName)
                {
                    SceneManager.LoadScene(SearchJudgmentSceneName);
                    currentFreeViewingScene = SearchJudgmentSceneName;
                }
                else
                {
                    if (SearchJudgmentTaskManager.Instance != null && !SearchJudgmentTaskManager.Instance.IsStarted)
                        SearchJudgmentTaskManager.Instance.StartTask();
                    if (SearchJudgmentTaskManager.Instance != null && SearchJudgmentTaskManager.Instance.IsFinished)
                        AdvanceState();
                }
                break;
            }

            case TestState.End:
            {
                if (!endSequenceStarted)
                {
                    endSequenceStarted = true;
                    StartCoroutine(EndSequenceRoutine());
                }
                break;
            }
        }

        // Single-scene mode (debug debugSingleSceneMode or doctor runtime doctorSingleSceneMode):
        // once the target task finishes (the state advanced by one step), go to End settlement
        if ((debugSingleSceneMode || doctorSingleSceneMode) && testState > lastTestState)
        {
            testState = TestState.End;
        }
        lastTestState = testState;

    }

    private IEnumerator EndSequenceRoutine()
    {
        // 1. Disable eye tracking
        if (EyeTrackingManager.Instance != null)
        {
            EyeTrackingManager.Instance.gameObject.SetActive(false);
        }

        // 2. Finalize and write out the JSON report
        DataStorageManager.Instance.OnDataFinalized();

        // 3. Voice prompt (no text shown on the headset)
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak(demoMode
                ? LanguageManager.Pick("演示完成，感谢参与", "Demo complete, thank you for participating")
                : LanguageManager.Pick("测试完成，感谢参与", "Test complete, thank you for participating"));

        // 4. Wait a few seconds, then quit
        yield return new WaitForSeconds(endPromptDuration);

        // 5. Quit the application
        Application.Quit();
    }

    private void ShowEndPrompt()
    {
        const string endText = "测试完成，感谢参与！\nTest complete. Thank you for participating!";

        // Prefer reusing the supermarket scene's instructionText, which already has a Chinese font configured (full-screen prompt)
        var sm = SupermarketManager.Instance;
        if (sm != null && sm.instructionText != null)
        {
            if (sm.instructionPanel != null)
                sm.instructionPanel.SetActive(true);
            sm.instructionText.gameObject.SetActive(true);
            sm.instructionText.text = endText;
            sm.instructionText.alignment = TextAlignmentOptions.Center;
            sm.instructionText.color = Color.white;
            return;
        }

        // Fallback: programmatically create a full-screen prompt (built-in fonts lack Chinese, but English still displays)
        var canvasGO = new GameObject("EndPromptCanvas");
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;
        canvasGO.AddComponent<CanvasScaler>();

        var bgGO = new GameObject("EndPromptBackground", typeof(Image));
        bgGO.transform.SetParent(canvasGO.transform, false);
        var bg = bgGO.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.85f);
        var bgRect = (RectTransform)bgGO.transform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        var textGO = new GameObject("EndPromptText", typeof(Text));
        textGO.transform.SetParent(canvasGO.transform, false);
        var text = textGO.GetComponent<Text>();
        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (builtin == null)
            builtin = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.font = builtin;
        text.text = endText;
        text.fontSize = 48;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        var textRect = (RectTransform)textGO.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
    }
}

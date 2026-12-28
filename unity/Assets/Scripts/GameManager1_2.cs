using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.SceneManagement;

public class GameManager1_2 : MonoBehaviour
{

    public static GameManager1_2 Instance { get; private set; }
    public bool isFinished = false;

    private void Awake()
    {
        Instance = this;
    }

    [Header("场景切换参数")]
    public string nextSceneName = "scene2"; // After scene1 ends, switch to scene2
    private bool isTransitioning = false;   // Prevent loading the scene multiple times within a single frame

    [Header("受试者设置")]
    public Transform playerTransform;
    public Transform startPoint; // Start point position
    public Transform startPoint1; // Start point 1 position
    public Transform startPoint2; // Start point 2 position

    [Header("声音干扰源")]
    public AudioSource[] route1AudioSources; // All speakers on route 1
    public AudioSource[] route2AudioSources; // All speakers on route 2

    [Header("倒计时 UI")]
    public TextMeshPro greenLightCountdown10;   // Route 1 green light countdown
    public TextMeshPro redLightCountdown10; // Route 1 red light countdown
    public TextMeshPro greenLightCountdown11;   // Route 1 green light countdown
    public TextMeshPro redLightCountdown11; // Route 1 red light countdown
    public TextMeshPro greenLightCountdown12;   // Route 1 green light countdown
    public TextMeshPro redLightCountdown12; // Route 1 red light countdown
    public TextMeshPro greenLightCountdown13;   // Route 1 green light countdown
    public TextMeshPro redLightCountdown13; // Route 1 red light countdown
    public TextMeshPro greenLightCountdown20;   // Route 2 green light countdown
    public TextMeshPro redLightCountdown20; // Route 2 red light countdown
    public TextMeshPro greenLightCountdown21;   // Route 2 green light countdown
    public TextMeshPro redLightCountdown21; // Route 2 red light countdown
    public TextMeshPro greenLightCountdown22;   // Route 2 green light countdown
    public TextMeshPro redLightCountdown22; // Route 2 red light countdown
    public TextMeshPro greenLightCountdown23;   // Route 2 green light countdown
    public TextMeshPro redLightCountdown23; // Route 2 red light countdown

    [Header("红绿灯 1 路线 (起始红灯剩20秒)")]
    public GameObject light1_Red;
    public GameObject light1_Green;
    public GameObject airWall1;
    public GameObject airWall3;
    public GameObject airWall4_1;
    public GameObject airWallWrongWay2;
    public GameObject airWallRightWay1;
    public Collider crosswalkZone1; // Crosswalk penalty zone, deprecated
    public Collider crosswalkZone4; // Crosswalk penalty zone, deprecated

    [Header("红绿灯 2 路线 (起始绿灯剩20秒)")]
    public GameObject light2_Red;
    public GameObject light2_Green;
    public GameObject airWall2;
    public GameObject airWall4;
    public GameObject airWall3_1;
    public GameObject airWallWrongWay1;
    public GameObject airWallRightWay2;
    public Collider crosswalkZone2; // Crosswalk penalty zone
    public Collider crosswalkZone3; // Crosswalk penalty zone

    // player is safe?
    private bool playerIsSafe = true; 
    private int checkPointReached = 0; 

    [Header("HUD 与 流程控制 (新增)")]
    public TextMeshProUGUI hudText; // HUD_Text
    public float prompt1Duration = 12.0f; // Duration for the first rule prompt
    // State recording
    private bool isWaitingForJoystick = false;
    public bool isGameActive = false; // It signifies the official start only when set to true

    //Used to record the total duration of Scenario 1
    private float totalSceneTime = 0f;

    void Start()
    {
        // initial state
        SetLightState(1, false); // Light 1 red
        Route1AirWallOn();
        SetLightState(2, true);  // Light 2 green
        Route2AirWallOff();
        airWall3.SetActive(false);
        airWall4.SetActive(false);

        // Clear all text displays (prevent garbled text at startup)
        ClearAllTimers();

        // Start the timeline
        StartCoroutine(GameStartSequence());
    }

    // Accumulate time frame by frame using Update
    void Update()
    {
        // [New]: wait for joystick input
        if (isWaitingForJoystick)
        {
            if (CheckJoystickMoved())
            {
                isWaitingForJoystick = false; // Joystick input detected, immediately release the coroutine!
            }
        }

        // [New]: official game timer
        if (isGameActive && !isFinished)
        {
            totalSceneTime += Time.deltaTime;
        }
    }

    // ==========================================
    // controller checkor
    // ==========================================
    private bool CheckJoystickMoved()
    {
        bool moved = false;
        // detect right hand controller
        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 rightAxis))
        {
            if (rightAxis.magnitude > 0.2f) moved = true;
        }

        return moved;
    }

    // ==========================================
    // introductory onboarding flow
    // ==========================================
    IEnumerator GameStartSequence()
    {
        // 1. Lock player movement (to prevent test subjects from accidentally moving around while reading the text).
        CharacterController cc = playerTransform.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        // 2. Display Phase 1 objectives.
        if (hudText != null)
        {
            hudText.text = "您的目标是前往斜对角的绿色光柱，\n请仔细观察红绿灯时间找出最优路线。\n使用摇杆进行移动。\nYour goal is to reach the green light beam diagonally across. \nPlease carefully observe the traffic light timing to find the optimal route. \nUse the joystick to move.";
        }
        // Voice: read the goal explanation once
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.Speak("您的目标是前往斜对角的绿色光柱，请仔细观察红绿灯时间找出最优路线。使用摇杆进行移动。");
        yield return new WaitForSeconds(prompt1Duration);

        // 3. Prompt for joystick input and wait.
        if (hudText != null)
        {
            hudText.text = "移动摇杆以开始测试\nMove the JoyStick to start the test.";
        }
        isWaitingForJoystick = true;
        // Voice reminder: repeat every 5 seconds until the joystick is pushed
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakAndRepeatUntil("移动摇杆以开始测试", () => !isWaitingForJoystick);

        // Infinite wait loop: continues until the subject pushes the joystick, breaking the loop.
        while (isWaitingForJoystick)
        {
            yield return null;
        }

        // 4. After the input is triggered, play a 3-2-1 countdown.
        if (hudText != null) hudText.text = "3";
        yield return new WaitForSeconds(1f);
        if (hudText != null) hudText.text = "2";
        yield return new WaitForSeconds(1f);
        if (hudText != null) hudText.text = "1";
        yield return new WaitForSeconds(1f);
        if (hudText != null) hudText.text = "<color=green>开始！</color>\n<color=green>Start！</color>";

        // 5. Officially release the players and start the timer.
        if (cc != null) cc.enabled = true;
        yield return new WaitForSeconds(1f);
        if (hudText != null) hudText.text = ""; // clear prompt
        isGameActive = true;
        StartCoroutine(TrafficLightRoutine());
    }

    private IEnumerator TrafficLightRoutine()
    {
        // --- Phase 1: first 20 seconds ---
        // Light 1 is red, light 2 is green
        for (int i = 20; i > 0; i--)
        {
            UpdateTimerUI(i, 2); // Route 2 is green
            if (i == 20) 
            {
                PlayBeepForRoute(2);
                airWallWrongWay1.SetActive(true);
            }else if (i == 10)
            {
                Route2AirWallOn();
            }
            yield return new WaitForSeconds(1f); // Strictly wait 1 second
        }

        StopBeepForRoute(2);

        // 20 seconds reached, light 2 turns red! Check whether a penalty is needed
        SetLightState(2, false);
        SetLightState(1, true);
        Route1AirWallOff();

        // --- Phase 2: the subsequent standard 60-second alternating cycle ---
        while (true)
        {
            // Now: route 1 green, route 2 red
            for (int i = 60; i > 0; i--)
            {
                UpdateTimerUI(i, 1); // Pass 1 to indicate route 1 is currently green
                if (i == 20) PlayBeepForRoute(1);
                if(i==10) Route1AirWallOn();
                yield return new WaitForSeconds(1f);
            }
            StopBeepForRoute(1);

            // 60 seconds done, prepare to switch
            SetLightState(1, false);
            // CheckAndTeleport(crosswalkZone1); 
            // CheckAndTeleport(crosswalkZone4); 
            SetLightState(2, true);
            Route2AirWallOff();

            // Now: route 2 green, route 1 red
            for (int i = 60; i > 0; i--)
            {
                UpdateTimerUI(i, 2); // Pass 2 to indicate route 2 is currently green
                if (i == 20) PlayBeepForRoute(2);
                if(i==10) Route2AirWallOn();
                yield return new WaitForSeconds(1f);
            }

            StopBeepForRoute(2);

            // 60 seconds done, prepare to switch
            SetLightState(2, false);
            // CheckAndTeleport(crosswalkZone2); 
            // CheckAndTeleport(crosswalkZone3); 
            SetLightState(1, true);
            Route1AirWallOff();
        }
    }

    // Iterate through and play all speakers on the specified route
    private void PlayBeepForRoute(int routeIndex)
    {
        if (routeIndex == 1)
        {
            foreach (AudioSource source in route1AudioSources)
            {
                if (source != null) source.Play();
            }
        }
        else if (routeIndex == 2)
        {
            foreach (AudioSource source in route2AudioSources)
            {
                if (source != null) source.Play();
            }
        }
    }

    private void StopBeepForRoute(int routeIndex)
    {
        if (routeIndex == 1)
        {
            foreach (AudioSource source in route1AudioSources)
            {
                if (source != null) source.Stop();
            }
        }
        else if (routeIndex == 2)
        {
            foreach (AudioSource source in route2AudioSources)
            {
                if (source != null) source.Stop();
            }
        }
    }

    // Update the countdown
    private void UpdateTimerUI(int seconds, int activeGreenRoute)
    {
        if (activeGreenRoute == 1)
        {
            // Route 1 green: show the number at the red light, hide it at the green light
            if (greenLightCountdown10 != null) greenLightCountdown10.text = seconds.ToString();
            if (redLightCountdown10 != null) redLightCountdown10.text = "";
            if (greenLightCountdown11 != null) greenLightCountdown11.text = seconds.ToString();
            if (redLightCountdown11 != null) redLightCountdown11.text = "";
            if (greenLightCountdown12 != null) greenLightCountdown12.text = seconds.ToString();
            if (redLightCountdown12 != null) redLightCountdown12.text = "";
            if (greenLightCountdown13 != null) greenLightCountdown13.text = seconds.ToString();
            if (redLightCountdown13 != null) redLightCountdown13.text = "";

            // Now route 2 is red: show the number at the green light, hide it at the red light
            if (greenLightCountdown20 != null) greenLightCountdown20.text = "";
            if (redLightCountdown20 != null) redLightCountdown20.text = seconds.ToString();
            if (greenLightCountdown21 != null) greenLightCountdown21.text = "";
            if (redLightCountdown21 != null) redLightCountdown21.text = seconds.ToString();
            if (greenLightCountdown22 != null) greenLightCountdown22.text = "";
            if (redLightCountdown22 != null) redLightCountdown22.text = seconds.ToString();
            if (greenLightCountdown23 != null) greenLightCountdown23.text = "";
            if (redLightCountdown23 != null) redLightCountdown23.text = seconds.ToString();
        }
        else if (activeGreenRoute == 2)
        {
            // Route 2 green: show the number at the red light, hide it at the green light
            if (greenLightCountdown20 != null) greenLightCountdown20.text = seconds.ToString();
            if (redLightCountdown20 != null) redLightCountdown20.text = "";
            if (greenLightCountdown21 != null) greenLightCountdown21.text = seconds.ToString();
            if (redLightCountdown21 != null) redLightCountdown21.text = "";
            if (greenLightCountdown22 != null) greenLightCountdown22.text = seconds.ToString();
            if (redLightCountdown22 != null) redLightCountdown22.text = "";
            if (greenLightCountdown23 != null) greenLightCountdown23.text = seconds.ToString();
            if (redLightCountdown23 != null) redLightCountdown23.text = "";

            // Now route 1 is red: show the number at the green light, hide it at the red light
            if (greenLightCountdown10 != null) greenLightCountdown10.text = "";
            if (redLightCountdown10 != null) redLightCountdown10.text = seconds.ToString();
            if (greenLightCountdown11 != null) greenLightCountdown11.text = "";
            if (redLightCountdown11 != null) redLightCountdown11.text = seconds.ToString();
            if (greenLightCountdown12 != null) greenLightCountdown12.text = "";
            if (redLightCountdown12 != null) redLightCountdown12.text = seconds.ToString();
            if (greenLightCountdown13 != null) greenLightCountdown13.text = "";
            if (redLightCountdown13 != null) redLightCountdown13.text = seconds.ToString();
        }
    }

    private void ClearAllTimers()
    {
        if (greenLightCountdown10 != null) greenLightCountdown10.text = "";
        if (redLightCountdown10 != null) redLightCountdown10.text = "";
        if (greenLightCountdown11 != null) greenLightCountdown10.text = "";
        if (redLightCountdown11 != null) redLightCountdown10.text = "";
        if (greenLightCountdown12 != null) greenLightCountdown10.text = "";
        if (redLightCountdown12 != null) redLightCountdown10.text = "";
        if (greenLightCountdown13 != null) greenLightCountdown10.text = "";
        if (redLightCountdown13 != null) redLightCountdown10.text = "";
        if (greenLightCountdown20 != null) greenLightCountdown20.text = "";
        if (redLightCountdown20 != null) redLightCountdown20.text = "";
        if (greenLightCountdown21 != null) greenLightCountdown20.text = "";
        if (redLightCountdown21 != null) redLightCountdown20.text = "";
        if (greenLightCountdown22 != null) greenLightCountdown20.text = "";
        if (redLightCountdown22 != null) redLightCountdown20.text = "";
        if (greenLightCountdown23 != null) greenLightCountdown20.text = "";
        if (redLightCountdown23 != null) redLightCountdown20.text = "";
    }

    // Control the lights and the corresponding air walls
    private void SetLightState(int routeIndex, bool isGreen)
    {
        if (routeIndex == 1)
        {
            light1_Red.SetActive(!isGreen);
            light1_Green.SetActive(isGreen);
        }
        else if (routeIndex == 2)
        {
            light2_Red.SetActive(!isGreen);
            light2_Green.SetActive(isGreen);
        }
    }

    private void Route1AirWallOn()
    {
        airWall1.SetActive(true);
        airWall4_1.SetActive(true);
        airWallRightWay1.SetActive(true);
        airWallWrongWay2.SetActive(true);
    }

    private void Route1AirWallOff()
    {
        airWall1.SetActive(false);
        airWall4_1.SetActive(false);
        airWallRightWay1.SetActive(false);
        airWallWrongWay2.SetActive(false);
    }

    private void Route2AirWallOn()
    {
        airWall2.SetActive(true);
        airWall3_1.SetActive(true);
        airWallRightWay2.SetActive(true);
        airWallWrongWay1.SetActive(true);
    }

    private void Route2AirWallOff()
    {
        airWall2.SetActive(false);
        airWall3_1.SetActive(false);
        airWallRightWay2.SetActive(false);
        airWallWrongWay1.SetActive(false);
    }

    // Teleport penalty check, deprecated
    private void CheckAndTeleport(Collider crosswalk)
    {
        if (!playerIsSafe && crosswalk.bounds.Contains(playerTransform.position))
        {
            Transform targetDestination = startPoint; 
            
            if (checkPointReached == 1)
            {
                targetDestination = startPoint1; 
            }
            else if (checkPointReached == 2)
            {
                targetDestination = startPoint2; 
            }

            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            
            playerTransform.position = targetDestination.position;
            
            if (cc != null) cc.enabled = true;
        }
    }

    public void SetPlayerSafe(bool isSafe)
    {
        playerIsSafe = isSafe;
    }

    public void SetCheckPointReached(int checkPoint)
    {
        checkPointReached = checkPoint;
        if (checkPoint == 1)
        {
            airWall3.SetActive(true);
        }
        else if (checkPoint == 2)
        {
            airWall4.SetActive(true);
        }
    }

    public void GoToNextScene()
    {
        if (!isTransitioning)
            {
            GlobalTranscript.scene1TotalTime = totalSceneTime;
            isTransitioning = true;
            isFinished = true;
            }
    }

}
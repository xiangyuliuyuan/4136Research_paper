using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro; 
using Unity.XR.PXR;
using UnityEngine.SceneManagement;


[System.Serializable]
public class PigeonSpawnEvent
{
    [Tooltip("勾选代表白鸽子(目标)，不勾选代表黑鸽子(干扰)")]
    public bool isTargetPigeon = true;
    
    [Tooltip("出生点索引：0，1，2")]
    [Range(0, 2)]
    public int laneIndex = 0;
    
    [Tooltip("距离上一只鸽子出场，需要等待的时间（秒）")]
    public float delayBeforeSpawn = 2.0f;
}

public class GameManager2 : MonoBehaviour
{
    public static GameManager2 Instance { get; private set; }
    public bool isFinished = false;

    private void Awake()
    {
        Instance = this;
    }
    private bool support = false;
    private EyeTrackingMode[] eyeTrackingModes;
    private Transform headTransform;  
    private bool scene2over=false;
    private float WPGazePhaseTime=0.0f;            //How long gazing at the white?
    [Header("UI 设置")]
    public TextMeshProUGUI instructionText; 
    
    [Header("拨号盘 UI")]
    [Tooltip("包含所有数字按钮的父物体或 Canvas")]
    public GameObject numpadPanel; 
    [Tooltip("显示受试者当前输入的数字的 Text")]
    public TextMeshProUGUI inputTextDisplay; 

    [Header("生成设置")]
    public GameObject targetPigeonPrefab; 
    public GameObject notTargetPigeonPrefab;  
    public Transform[] spawnPoints; 

    [Header("实验序列配置 (控制变量法)")]
    [Tooltip("在这里手动配置每一只鸽子的出场顺序！")]
    public List<PigeonSpawnEvent> pigeonSequence;

    private string currentInput = ""; //Record the currently entered string
    private int actualWhiteCounts = 0; // The backend automatically tallies exactly how many white pigeons are in this sequence.

    [Header("场景切换参数")]
    public string nextSceneName = "scene3"; // After scene2 ends, switch to scene3
    private bool isTransitioning = false;   // Prevent loading the scene multiple times within a single frame

    void Start()
    {
        headTransform = Camera.main.transform;
        if (instructionText == null)
        {
            Debug.LogError("警告：未绑定 Instruction Text！");
            return;
        }

        // Hide the dial pad when the game starts.
        if (numpadPanel != null) numpadPanel.SetActive(false);
        if (inputTextDisplay != null) inputTextDisplay.text = "";
        // Check whether the current device supports eye tracking
        int supportModesCount = 0;
        PXR_MotionTracking.GetEyeTrackingSupported(ref support, ref supportModesCount, ref eyeTrackingModes);
        if (support)
        {
            // Start eye tracking
            EyeTrackingStartInfo eyeTrackingStartInfo = new EyeTrackingStartInfo();
            eyeTrackingStartInfo.needCalibration = 1;
            eyeTrackingStartInfo.mode = EyeTrackingMode.PXR_ETM_BOTH;
            PXR_MotionTracking.StartEyeTracking(ref eyeTrackingStartInfo);
        }

        StartCoroutine(RunPigeonTestRoutine());
    }

    void Update()
    {
        if (scene2over) 
        {
            if (!isTransitioning)
            {
                isTransitioning = true;

                GlobalTranscript.scene2UserInput = currentInput;
                GlobalTranscript.scene2CorrectValue = actualWhiteCounts;
                isFinished = true;
            }
            return;
        }

        if(support){
            Vector3 gazeOrigin;
            Vector3 gazeDirection;

            if (PXR_EyeTracking.GetCombineEyeGazePoint(out gazeOrigin) && 
                PXR_EyeTracking.GetCombineEyeGazeVector(out gazeDirection))
            {
                Vector3 worldOrigin = headTransform.TransformPoint(gazeOrigin);
                Vector3 worldDirection = headTransform.TransformDirection(gazeDirection);

                RaycastHit hit;
                if (Physics.SphereCast(worldOrigin, 0.5f, worldDirection, out hit))
                {
                    if (hit.transform.CompareTag("WhitePigeon"))
                    {
                        // The player is gazing at the white dove; time is accumulating.
                        WPGazePhaseTime += Time.deltaTime;
                    }
                }
            }
        }
    }

    private IEnumerator RunPigeonTestRoutine()
    {
        // 1. Initial prompt and countdown
        instructionText.gameObject.SetActive(true);
        instructionText.text = "请集中注意力\n数数飞过去了几只白色鸽子\nPlease concentrate\nCount how many white pigeons have flown past";
        yield return new WaitForSeconds(4.0f); 
        instructionText.text = "请按下A键开始测试\nPlease press A button to start";
        while (true)
        {
            if (CheckAButtonPressed())
            {
                break; // As soon as the A key is pressed, the infinite loop is immediately broken.
            }
            yield return null; // Otherwise, nothing is done in this frame, and detection continues in the next frame.
        }

        for (int i = 3; i > 0; i--)
        {
            instructionText.text = i.ToString();
            yield return new WaitForSeconds(1.0f); 
        }

        instructionText.text = "<color=green>开始！\nStart！</color>";
        yield return new WaitForSeconds(0.5f);
        instructionText.gameObject.SetActive(false);
        yield return new WaitForSeconds(1.5f); // clear screen

        // ================= Generate according to a fixed sequence. =================
        actualWhiteCounts = 0;

        foreach (PigeonSpawnEvent spawnEvent in pigeonSequence)
        {
            //Wait for the set interval
            yield return new WaitForSeconds(spawnEvent.delayBeforeSpawn);

            // Determine the pigeons and trajectories to be generated.
            GameObject pigeonToSpawn = spawnEvent.isTargetPigeon ? targetPigeonPrefab : notTargetPigeonPrefab;
            Transform selectedLane = spawnPoints[spawnEvent.laneIndex];

            // If it is a white pigeon, the backend counter increments by 1.
            if (spawnEvent.isTargetPigeon) actualWhiteCounts++;

            // Spawn pigeon (inheriting the prefab's rotation)
            Instantiate(pigeonToSpawn, selectedLane.position, pigeonToSpawn.transform.rotation);
        }

        // After the last one finishes spawning, wait 15 seconds for it to completely leave the screen.
        yield return new WaitForSeconds(15.0f);

        // ================= test over, dial pad on =================
        instructionText.gameObject.SetActive(true);
        instructionText.text = "请问有多少白色鸽子飞过?\nHow many white pigeons flew by?";
        yield return new WaitForSeconds(3f);
        instructionText.text = "在数字面板上在你认为的答案所对应数字上点击A键\nOn the digital panel, press the A key on the number corresponding to the answer you think";
        yield return new WaitForSeconds(6f);
        instructionText.text = "并在'确认'按钮上点击A键确认答案\nand press the A key on '确认' to confirm the answer.";
        yield return new WaitForSeconds(6f);
        instructionText.gameObject.SetActive(false);
        if (numpadPanel != null) numpadPanel.SetActive(true);
    }

    // ==========================================
    // Detection of the PICO right controller's A button
    // ==========================================
    private bool CheckAButtonPressed()
    {
        bool pressed = false;
        // Detection of the PICO right controller's A button
        UnityEngine.XR.InputDevice rightHand = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool aBtn))
        {
            if (aBtn) pressed = true;
        }
        
        return pressed;
    }

    // Called when a numeric button is pressed (passing a string from "0" to "9").
    public void OnNumberButtonPressed(string numberStr)
    {
        instructionText.gameObject.SetActive(false);
        currentInput += numberStr;
        if (inputTextDisplay != null) inputTextDisplay.text = currentInput;
    }

    // When the "Clear" or "Backspace" button is pressed
    public void OnClearButtonPressed()
    {
        currentInput = "";
        if (inputTextDisplay != null) inputTextDisplay.text = currentInput;
    }

    // When the "Confirm" button is pressed
    public void OnEnterButtonPressed()
    {
        Debug.Log($"【实验结果记录】 受试者输入值: {currentInput} | 实际正确值: {actualWhiteCounts}");
        
        // Hide the dial pad and show the thank-you message
        if (numpadPanel != null) numpadPanel.SetActive(false);
        scene2over=true;
    }
}
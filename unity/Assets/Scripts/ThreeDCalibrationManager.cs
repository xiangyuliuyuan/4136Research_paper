using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using PathSystem;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.Serialization;

public class ThreeDCalibrationManager : MonoBehaviour
{
    public static ThreeDCalibrationManager Instance { get; private set; }

    
    [Header("SmoothGazeTest")]
    [SerializeField] private Transform EntityBall;
    [SerializeField] private Transform EnvironmentScene;
    
    [SerializeField] private float StartDelayDuration = 4f;

    [SerializeField] private float PopUpOffset = 10f;
    
    [SerializeField] private float RotateDuration = 0.5f;

    [SerializeField] private List<PathSystem_Branch> PathBranches;

    [SerializeField] private PathSystem_Branch StraightLineCalibrationPath;
    [SerializeField] private PathSystem_Branch CurveCalibrationPath;

    private string DisplayInfoContent = "请保持注视移动的小球\n（可以眨眼）";
    private string DisplayInfoVoiceContent = "请保持注视移动的小球，可以眨眼";

    
    public bool IsFinished = false;
    public bool IsStarted = false;
    
    private bool isFixedGazeTesting = false;
    
    private PathSystem_Object pathObject;
    
    private Vector3 EntityBallOriginScale;

    private Vector3 EntityBallOriginPos;
    private Vector3 EnvirOriginPos;

    public GazeTestData ThreeDCalibrationTestData;
    
    private void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        pathObject = EntityBall.GetComponent<PathSystem_Object>();
        EntityBallOriginPos = EntityBall.transform.position;
        EnvirOriginPos = EnvironmentScene.transform.position;
    }

    public void StartThreeDGazeTest()
    {
        IsStarted = true;
        TextDisplayManager.Instance.SetDisplayTextWithDuration(DisplayInfoContent, StartDelayDuration);
        // Voice reminder: repeat every 5 seconds until the ball starts moving
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakAndRepeatUntil(
                DisplayInfoVoiceContent,
                () => IsFinished || (EntityBall != null && EntityBall.gameObject.activeSelf));
        StartCoroutine(StartEntityMoveAlongPath(StraightLineCalibrationPath, StartDelayDuration));
    }

    void Update()
    {
    }

    IEnumerator StartEntityMoveAlongPath(PathSystem_Branch branch, float delayTime)
    {
        yield return new WaitForSeconds(delayTime);
        
        pathObject.psCurrentBranch = branch;
        pathObject.enabled = true;
        pathObject.psUpdateMovement = true;
        EntityBall.gameObject.SetActive(true);
        pathObject.PathSys_Start();
    }

    public void StartRotationState()
    {
        
    }

    public void OnPathEnd()
    {
        pathObject.psUpdateMovement = false;
        if (pathObject.psCurrentBranch == StraightLineCalibrationPath)
        {
            // Demo mode: only follow the straight path, skip the curve segment, and finish directly (experiment mode demoMode=false follows the original two-segment path)
            if (TimelineManager.IsDemoModeActive)
            {
                EntityBall.GetComponent<EntityTargetMoveWithPathSystem>().EndMoveWithPathAndReportData();
                EntityBall.gameObject.SetActive(false);
                IsFinished = true;
                return;
            }
            // If the first straight segment is done: hide the ball, wait half a second, then start the second curve segment
            EntityBall.gameObject.SetActive(false);
            StartCoroutine(StartEntityMoveAlongPath(CurveCalibrationPath, StartDelayDuration / 2f));
        }
        else if (pathObject.psCurrentBranch == CurveCalibrationPath)
        {
            // ==========================================
            // [Core fix]: if the final curve segment is done, the following order must be strictly observed!
            // ==========================================
            
            // 1. [Collect first]: while the ball is still alive (Active), immediately extract and report the eye-tracking data!
            EntityBall.GetComponent<EntityTargetMoveWithPathSystem>().EndMoveWithPathAndReportData();
            
            // 2. [Then hide]: after the data is safely stored, hide the ball
            EntityBall.gameObject.SetActive(false);
            
            // 3. [Finally, announce]: after all remaining processing is done, notify TimelineManager to switch scenes!
            IsFinished = true;
        }
    }

    public Vector3 GetTargetObjectPos()
    {
        return EntityBall.position;
    }

    /// <summary>Cleanup when the doctor stops/skips: stop coroutines, stop ball movement, hide the ball, reset state.</summary>
    public void StopCalibration()
    {
        StopAllCoroutines();
        if (pathObject != null)
        {
            pathObject.psUpdateMovement = false;
            pathObject.enabled = false;
        }
        if (EntityBall != null)
            EntityBall.gameObject.SetActive(false);
        IsStarted = false;
        IsFinished = false;
        if (TextDisplayManager.Instance != null)
            TextDisplayManager.Instance.HideText();
    }
    
}

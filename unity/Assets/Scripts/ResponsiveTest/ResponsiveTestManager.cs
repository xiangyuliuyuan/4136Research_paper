using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Unity.VisualScripting;
using UnityEngine;

public class ResponsiveTestManager : MonoBehaviour
{
    public enum PopUpIntervalMode
    {
        Gently,
        RandomWithCurveRange,
    }

    public static ResponsiveTestManager Instance { get; private set; }
    
    [Header("GeneralState")] 
    [SerializeField] private PopUpIntervalMode IntervalMode = PopUpIntervalMode.Gently;

    [Header("Parameters")]
    private string TextDisplayContent = "请持续看向新的小球\nPlease look at the new points constantly";
     [SerializeField] private float TextDisplayDuration = 4f;
    
    [SerializeField] private float PopUpInterval_Gently = 2f;
    [SerializeField] private AnimationCurve PopUpInterval_RandomCurve;
    
    [Header("ObjectPosList")]
    [SerializeField] private List<Transform> PopUpObjectTransformList;

    [Header("Debug")] [SerializeField] private bool startTestTrigger;

    public bool IsFinished => _isDone;
    public bool IsStarted = false;
    
    private bool _isPopUpState = false;
    private bool _isDone = false;
    private int _currentObjectIndex = 0;
    private float _popUpCD = 0;

    private EntityForResponsiveTest _entityTarget;
    void Start()
    {
        
    }

    private void Awake()
    {
        Instance = this;
    }

    void FixedUpdate()
    {
        if (startTestTrigger && _isPopUpState == false)
        {
            StartResponsiveTest();
        }
        if (_isPopUpState && !_isDone)
        {
            _popUpCD += Time.deltaTime;
            if (_popUpCD >= PopUpInterval_Gently)
            {
                _popUpCD = 0f;

                var currentTransform = PopUpObjectTransformList[_currentObjectIndex++];
                _entityTarget.gameObject.SetActive(true);
                _entityTarget.SetMeshAndColliderEnable(true);
                _entityTarget.StartNewPopUpStage();
                
                _entityTarget.transform.position = currentTransform.position;
                _entityTarget.transform.localScale = Vector3.zero;
                _entityTarget.transform.DOScale(1, PopUpInterval_Gently / 2.5f).SetEase(Ease.OutBounce);
                
                // Demo mode: pop up a single ball then finish; experiment mode: pop up all balls (demoMode=false follows the original flow).
                if (TimelineManager.IsDemoModeActive || _currentObjectIndex >= PopUpObjectTransformList.Count)
                {
                    _isDone = true;
                    _entityTarget.ReportData();
                    StartCoroutine(DisableSelfWithDelay(PopUpInterval_Gently));
                }
            }
        }
    }

    IEnumerator StartResponsiveTestWithDelay(float delayDuration)
    {
        yield return new WaitForSeconds(delayDuration);
        if (PopUpObjectTransformList.Count != 0)
        {
            _isPopUpState = true;  
        }

        _entityTarget = GazeTargetManager.Instance.ResponsiveGazeTarget.GetComponent<EntityForResponsiveTest>();
    }

    IEnumerator DisableSelfWithDelay(float delayDuration)
    {
        yield return new WaitForSeconds(delayDuration);
        GazeTargetManager.Instance.GetResponsiveGazeTarget().gameObject.SetActive(false);
        gameObject.SetActive(false);
    }
    
    public void StartResponsiveTest()
    {
        IsStarted = true;
        TextDisplayManager.Instance.SetDisplayTextWithDuration(TextDisplayContent, TextDisplayDuration);
        // Voice prompt: repeats every 5 seconds until the ball starts popping up.
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakAndRepeatUntil(
                TextDisplayContent.Split('\n')[0],
                () => IsFinished || _isPopUpState);
        StartCoroutine(StartResponsiveTestWithDelay(TextDisplayDuration));
    }

    /// <summary>Cleanup when the doctor stops/skips: stop coroutines, hide the target ball, reset state.</summary>
    public void StopTest()
    {
        StopAllCoroutines();
        if (_entityTarget != null)
            _entityTarget.gameObject.SetActive(false);
        _isPopUpState = false;
        _isDone = false;
        _currentObjectIndex = 0;
        IsStarted = false;
        if (TextDisplayManager.Instance != null)
            TextDisplayManager.Instance.HideText();
    }
}

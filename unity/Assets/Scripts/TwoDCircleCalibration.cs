using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

public class TwoDCircleCalibration : EyeTrackerTarget
{
    [SerializeField] private Image CircleProgressBar;
    [SerializeField] private float ProgressAdditionPerSecond = 0.3f;

    [SerializeField] private Transform innerCircle;
    [SerializeField] private float InitialInnerCircleSize = 0.7f;
    [SerializeField] private float OnGazedInnerCircleSize = 1.0f;

    [SerializeField] private float OnStateChangeAnimationDuration = 0.5f;

    [SerializeField] private float AutoFallingDownSpeed = 2f;
    
    [SerializeField] private float calibrationRate = 0;

    [SerializeField] private float fadeDuration = 0.5f;
    
    public int index = 0;

    /// <summary>Verification ball mode: only for post-calibration visual verification; it does not respond to the A button and does not participate in scoring.</summary>
    public bool isVerification = false;

    public RelativePosition position;
    
    private int _gazeOffsetCount = 0;
    private float _gazeOffsetTimeDuration = 0;
    private float _gazeTotalTimeDuration = 0;
    private float _gazeAccuracy = 1;
    private float _saccadicReactionTimeCost = 0;
    private float _saccadicEyeMovementSpeed = 0;

    private float _eyeMovementSpeedSummon;
    private float _framesBeforeFound;
    private bool _hasBeenFound = false;
    private bool _hasReportEvent = false;

    /// <summary>Whether the patient has already gazed at this ball (used in the prompt detection loop).</summary>
    public bool HasBeenFound => _hasBeenFound;

    private DateTime _spawnTime;
    private DateTime _foundTime;
    
    private bool isEnd = false;
    void Start()
    {
        innerCircle.localScale = Vector3.one * InitialInnerCircleSize;
    }

    /// <summary>Reset the ball's internal state; called when the doctor jumps/restarts, otherwise leftover flags like "already gazed" would cause the voice prompt to be skipped.</summary>
    public void ResetCalibration()
    {
        calibrationRate = 0;
        _gazeOffsetCount = 0;
        _gazeOffsetTimeDuration = 0;
        _gazeTotalTimeDuration = 0;
        _gazeAccuracy = 1;
        _saccadicReactionTimeCost = 0;
        _saccadicEyeMovementSpeed = 0;
        _eyeMovementSpeedSummon = 0;
        _framesBeforeFound = 0;
        _hasBeenFound = false;
        _hasReportEvent = false;
        isEnd = false;
        if (innerCircle != null)
            innerCircle.localScale = Vector3.one * InitialInnerCircleSize;
        if (CircleProgressBar != null)
            CircleProgressBar.fillAmount = 0;
    }

    private void OnEnable()
    {
        base.OnEnable();
        ReportEyeStimulateEvent(StimulateEvent.TransparencyChangeAppearance);
        innerCircle.GetComponent<Image>().DOFade(0f, 0f);
        innerCircle.GetComponent<Image>().DOFade(1f, 0.5f);
        
        _spawnTime = DateTime.Now;
        CircleProgressBar.GetComponent<Image>().DOFade(0f, 0f);
        CircleProgressBar.GetComponent<Image>().DOFade(1f, 0.5f);
    }

    // Update is called once per frame
    private void FixedUpdate()
    {
        base.FixedUpdate();

        // detect any situation of gaze offset;
        // last frame gazed on but this frame not:
        if (isLastFrameGazedOn && !isGazedOn)
        {
            _gazeOffsetCount++;
            DataStorageManager.Instance.TestDataCollection.TwoDCalibrationGazeOffsetCount++;
            DataStorageManager.Instance.TestDataCollection.AreaBasedStaticGazeOffsetCount[relativeArea]++;
        }

        // if hasBeenFound but current is not gazed on,
        // this indicates that the person has lost fixation;
        if (_hasBeenFound && !isGazedOn)
        {
            _gazeOffsetTimeDuration += Time.fixedDeltaTime * 1000.0f;
            DataStorageManager.Instance.TestDataCollection.TwoDCalibrationGazeOffsetTimeDuration+= Time.fixedDeltaTime * 1000;
            DataStorageManager.Instance.TestDataCollection.AreaBasedStaticGazeOffsetTimeDuration[relativeArea]+= Time.fixedDeltaTime* 1000;
        }
        
        // if hasNotBeenGazedOn, summon average eye movement speed
        if (_hasBeenFound)
        {
            _eyeMovementSpeedSummon += EyeTrackingManager.Instance.EyeAngularSpeed;
            _framesBeforeFound++;
        }
        
        // if this frame is gazed on, then we compute;
        if (isGazedOn)
        {
            if (!_hasBeenFound)
            {
                _hasBeenFound = true;
                _foundTime = DateTime.Now;
                _saccadicReactionTimeCost = (float)(_foundTime - _spawnTime).TotalMilliseconds;
                DataStorageManager.Instance.TestDataCollection.AreaBasedSaccadicReactionTimeCostList.Add(
                    new DataStorageManager.ReactionTimeCostDataPoint
                    {
                        ScreenSpaceGazePos = this.relativeScreenSpacePos,
                        RelativeArea = this.relativeArea,
                        TimeCost = _saccadicReactionTimeCost,
                    });
                
                // calculate average eye movement speed;
                _saccadicEyeMovementSpeed = _eyeMovementSpeedSummon / _framesBeforeFound;
            }

            innerCircle.DOScale(Vector3.one * OnGazedInnerCircleSize, OnStateChangeAnimationDuration);
        }
        else
        {
            innerCircle.DOScale(Vector3.one * InitialInnerCircleSize, OnStateChangeAnimationDuration);
        }
    }

    // Static "was pressed last frame" flag, shared across all balls, to ensure the next press is only counted after a release
    private static bool lastConfirmPressed = false;

    private void Update()
    {
        if (isVerification || isEnd || !gameObject.activeSelf) return;

        bool pressed = TryReadConfirm(out bool p) && p;
        // Trigger only on the press edge: one long press only triggers the current ball, without cascading to the following balls
        if (pressed && !lastConfirmPressed)
        {
            OnEndCalibration();
        }
        lastConfirmPressed = pressed;
    }

    private static bool TryReadConfirm(out bool pressed)
    {
        pressed = false;
        InputDevice device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        return device.isValid && device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
    }

    void OnEndCalibration()
    {
        if (isEnd)
        {
            return;
        }
        isEnd= true;
        // Record the "measured gaze angle" and "target angle" for the 9-point affine fit
        Vector2 measured = EyeTrackingManager.Instance.GetGazeAnglesDegrees();
        Vector2 target = EyeTrackingManager.Instance.GetTargetAnglesDegrees(transform.position);
        TwoDCalibrationManager.Instance.RecordCalibrationPoint(measured, target);

        _gazeTotalTimeDuration = (float)(DateTime.Now - _foundTime).TotalMilliseconds;
        DataStorageManager.Instance.TestDataCollection.TwoDCalibrationGazeTotalTimeDuration += _gazeTotalTimeDuration;
        DataStorageManager.Instance.TestDataCollection.AreaBasedStaticGazeTotalTimeDuration[relativeArea] +=
            _gazeTotalTimeDuration;
        
        _gazeAccuracy = 1 - _gazeOffsetTimeDuration / _gazeTotalTimeDuration;
        this.GetComponent<Collider>().enabled = false;
        // CircleProgressBar.gameObject.SetActive(false);
        innerCircle.GetComponent<Image>().DOFade(0, fadeDuration);
        TwoDCalibrationManager.Instance.NotifyEndCalibration(index);
        StartCoroutine(DelayDisActive(fadeDuration));

    }

    IEnumerator DelayDisActive(float duration)
    {
        yield return new WaitForSeconds(duration);
        gameObject.SetActive(false);
    }

    void UpdateAppearance()
    {
        CircleProgressBar.fillAmount = calibrationRate;
    }
}

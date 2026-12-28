using System;
using UnityEngine;

public class EntityForResponsiveTest : EyeTrackerTarget
{
    //data fields
    private float _saccadicReactionTimeCost;
    private int _saccadicReactionCount;
    private float _avgSaccadicReactionTime;
    private float _avgSaccadicEyeMovementSpeed;

    private float _eyeMovementSpeedSummon;
    private float _framesBeforeFound;

    private bool _hasBeenFound = true;
    private DateTime _visibleTimeStamp;

    void Start()
    {
        base.Start();
    }

    void Update()
    {
    }

    private void FixedUpdate()
    {
        base.FixedUpdate();
        if (!isGazedOn && !_hasBeenFound)
        {
            _framesBeforeFound++;
            _eyeMovementSpeedSummon += EyeTrackingManager.Instance.EyeAngularSpeed;
        }
        if (isGazedOn && !_hasBeenFound)
        {
            _hasBeenFound = true;
            _saccadicReactionCount++;
            _saccadicReactionTimeCost += (float)(DateTime.Now - _visibleTimeStamp).TotalMilliseconds;
            DataStorageManager.Instance.TestDataCollection.AreaBasedSaccadicReactionTimeCostList.Add(
            new DataStorageManager.ReactionTimeCostDataPoint
            {
                ScreenSpaceGazePos = relativeScreenSpacePos,
                RelativeArea = relativeArea,
                TimeCost = _saccadicReactionTimeCost,
            });
        }
    }

    public void StartNewPopUpStage()
    {
        _hasBeenFound = false;
        _visibleTimeStamp = DateTime.Now;
        ReportEyeStimulateEvent(StimulateEvent.GradualExpansion);
    }

    public void ReportData()
    {
        _avgSaccadicReactionTime = _saccadicReactionCount > 0
            ? _saccadicReactionTimeCost / _saccadicReactionCount
            : 0f;
        _avgSaccadicEyeMovementSpeed = _framesBeforeFound > 0
            ? _eyeMovementSpeedSummon / _framesBeforeFound
            : 0f;
        this.SetMeshAndColliderEnable(false);
        this.gameObject.SetActive(false);
    }
}
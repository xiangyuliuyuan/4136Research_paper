using System;
using TMPro;
using UnityEngine;

public class EntityForFixedGazeTest : EyeTrackerTarget
{
    private float _gazeOffsetCount;
    private float _gazeOffsetTimeDuration;
    private float _gazeAccuracy;
    private float _gazeTotalTimeDuration;

    private DateTime _startGazeTimeStamp;
    private bool hasBeenFound = false;

    void Start()
    {
        base.Start();
    }

    private void FixedUpdate()
    {
        base.FixedUpdate();
        if (!hasBeenFound && isGazedOn)
        {
            hasBeenFound = true;
            _startGazeTimeStamp = DateTime.Now;
        }

        if (hasBeenFound)
        {
            if (isLastFrameGazedOn && !isGazedOn)
            {
                _gazeOffsetCount++;
                DataStorageManager.Instance.TestDataCollection.FixedGazeOffsetCount++;
                DataStorageManager.Instance.TestDataCollection.AreaBasedStaticGazeOffsetCount[relativeArea]++;
            }

            if (!isGazedOn)
            {
                _gazeOffsetTimeDuration += Time.fixedDeltaTime;
                DataStorageManager.Instance.TestDataCollection.FixedGazeOffsetTimeDuration += Time.fixedDeltaTime * 1000f;
                DataStorageManager.Instance.TestDataCollection.AreaBasedStaticGazeOffsetTimeDuration[relativeArea] += Time.fixedDeltaTime * 1000f;
            }
        }
    }

    public void StartFixedGazeTest()
    {
        // this.SetMeshAndColliderEnable(true);
        hasBeenFound = false;
    }

    public void EndTestAndReportData()
    {
        _gazeTotalTimeDuration = (float)(DateTime.Now - _startGazeTimeStamp).TotalMilliseconds;
        if (!hasBeenFound)
        {
            _gazeTotalTimeDuration = 1;
        }
        DataStorageManager.Instance.TestDataCollection.FixedGazeTotalTimeDuration += _gazeTotalTimeDuration;
        DataStorageManager.Instance.TestDataCollection.AreaBasedStaticGazeTotalTimeDuration[relativeArea] += _gazeTotalTimeDuration;
        
        _gazeAccuracy = 1 - _gazeOffsetTimeDuration / _gazeTotalTimeDuration;
        this.SetMeshAndColliderEnable(false);
        this.gameObject.SetActive(false);
    }
}
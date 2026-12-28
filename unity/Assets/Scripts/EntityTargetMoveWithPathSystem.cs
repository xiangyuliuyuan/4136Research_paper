using System;
using System.Collections;
using System.Collections.Generic;
using PathSystem;
using UnityEngine;

[RequireComponent(typeof(PathSystem_Object))]
public class EntityTargetMoveWithPathSystem : EyeTrackerTarget
{
    private PathSystem_Object pathObject;
    [SerializeField] private Transform currentPathNode;
    [SerializeField] private Transform lastPathNode;
    
    //data fields
    private int _gazeOffsetCount;
    private float _gazeOffsetTimeDuration;
    private float _gazeAccuracy;
    
    private float _saccadicReactionTimeCost;
    private int _saccadicReactionCount;
    private float _avgSaccadicReactionTime;
    
    private float _gazeTotalTimeDuration;
    
    //status
    private bool _currentStageHasBeenFound = false;
    private DateTime _currentStageStartTimeStamp;
    private bool _lastFrameVisible = false;
    
    
    void Start()
    {
        base.Start();
        pathObject = this.GetComponent<PathSystem_Object>();
    }

    IEnumerator DelayForSecondsAndInvokeCurrentNode(float seconds, PathNodeInfo pathNodeInfo)
    {
        yield return new WaitForSeconds(seconds);
        pathObject.psUpdateMovement = true;
        InvokePathCurrentNodeInfo(pathNodeInfo);
    }

    IEnumerator DelayForSeconds(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        pathObject.psUpdateMovement = true;
    }

    void FixedUpdate()
    {
        base.FixedUpdate();

        var isBezierCurve = pathObject.psCurrentBranch.psSetToBezier;

        
        if (pathObject.psUpdateMovement || lastPathNode != null)
        {
            if (!isBezierCurve)
            {
                if (currentPathNode == null)
                {
                    currentPathNode = pathObject.psCurrentNode;
                }

                if (pathObject.psCurrentNode != currentPathNode)
                {
                    lastPathNode = currentPathNode;
                    currentPathNode = pathObject.psCurrentNode;
                    //invoke node info;
                    InvokePathNodeInfo(lastPathNode.GetComponent<PathNodeInfo>(),
                        currentPathNode.GetComponent<PathNodeInfo>());
                }
            }
            else
            {
                var nodes = pathObject.psCurrentBranch.psNodes;
                if (pathObject.psCurrentNode != lastPathNode || lastPathNode==null)
                {
                    lastPathNode = pathObject.psCurrentNode;
                    int index = 0;
                    foreach (var psNode in nodes)
                    {
                        index++;
                        if (psNode == lastPathNode)
                        {
                            break;
                        }
                    }
                    currentPathNode = index >= nodes.Count ? null : nodes[index];
                    Debug.Log($"LastPathNode: {lastPathNode.name}, CurrentPathNode: {currentPathNode}");
                    if (currentPathNode != null)
                    {
                        InvokePathNodeInfo(lastPathNode.GetComponent<PathNodeInfo>(), currentPathNode.GetComponent<PathNodeInfo>());
                    }
                }
            }
 
        }

        var isCurrentFrameVisible = mesh.enabled;
        
        // last frame is visible but this frame is visible, 
        // then we reset the stage;
        if (!_lastFrameVisible && isCurrentFrameVisible)
        {
            _currentStageHasBeenFound = false;
            _currentStageStartTimeStamp = DateTime.Now;
            ReportEyeStimulateEvent(StimulateEvent.FlashingAppearance);
        }
        
        // gathering data
        if (isCurrentFrameVisible)
        {
            DataStorageManager.Instance.TestDataCollection.ObjectMovementPathOnDynamicGazeList.Add(
                this.relativeScreenSpacePos);
            DataStorageManager.Instance.TestDataCollection.EyeMovementPathOnDynamicGazeList.Add(
                EyeTrackingManager.Instance.ScreenSpaceEyePos);
            
            _gazeTotalTimeDuration += Time.fixedDeltaTime * 1000f;
            DataStorageManager.Instance.TestDataCollection.AreaBasedDynamicGazeTotalTimeDuration[relativeArea] += Time.fixedDeltaTime * 1000f;
            // the first time that the object being found;
            if (isGazedOn && !_currentStageHasBeenFound)
            {
                _currentStageHasBeenFound = true;
                _saccadicReactionCount++;
                _saccadicReactionTimeCost += (float)(DateTime.Now - _currentStageStartTimeStamp).TotalMilliseconds;
                
                DataStorageManager.Instance.TestDataCollection.AreaBasedSaccadicReactionTimeCostList.Add(
                    new DataStorageManager.ReactionTimeCostDataPoint
                    {
                        RelativeArea = relativeArea,
                        ScreenSpaceGazePos = relativeScreenSpacePos,
                        TimeCost = _saccadicReactionTimeCost,
                    });
                
            }
            
            else if (_currentStageHasBeenFound)
            {
                // gazing lose count:
                // if last frame it is gazed on but this frame is not.
                if (isLastFrameGazedOn && !isGazedOn)
                {
                    _gazeOffsetCount++;
                    DataStorageManager.Instance.TestDataCollection.DynamicGazeOffsetCount++;
                    DataStorageManager.Instance.TestDataCollection.AreaBasedDynamicGazeOffsetCount[relativeArea]++;
                }

                // if it is not gazed on, offset time duration should be added.
                if (!isGazedOn)
                {
                    _gazeOffsetTimeDuration += Time.fixedDeltaTime * 1000f;
                    DataStorageManager.Instance.TestDataCollection.DynamicGazeOffsetTimeDuration += Time.fixedDeltaTime * 1000f;
                    DataStorageManager.Instance.TestDataCollection.AreaBasedDynamicGazeOffsetTimeDuration
                        [relativeArea] += Time.fixedDeltaTime * 1000f;
                    
                }
            }
        }
        
        _lastFrameVisible = mesh.enabled;
    }

    private void InvokePathNodeInfo(PathNodeInfo lastNode, PathNodeInfo currentNode)
    {
        pathObject.psUpdateMovement = false;
        StartCoroutine(DelayForSecondsAndInvokeCurrentNode(lastNode.PauseDuration, currentNode));
    }

    private void InvokePathCurrentNodeInfo(PathNodeInfo info)
    {
        SetMeshAndColliderEnable(info.ShouldDisplay);
        
        pathObject.psUpdateMovement = false;
        StartCoroutine(DelayForSeconds(lastPathNode.GetComponent<PathNodeInfo>().PauseDurationForDisplay));
    }

    public void EndMoveWithPathAndReportData()
    {
        _gazeAccuracy = 1 - _gazeOffsetTimeDuration / _gazeTotalTimeDuration;
        _avgSaccadicReactionTime = _saccadicReactionTimeCost / _saccadicReactionCount;
        
        DataStorageManager.Instance.TestDataCollection.DynamicGazeTotalDuration += _gazeTotalTimeDuration;

        GazeTestData data = new GazeTestData
        {
            gazeOffsetCount = _gazeOffsetCount,
            gazeOffsetTimeDuration = _gazeOffsetTimeDuration,
            gazeTotalTimeDuration = _gazeTotalTimeDuration,
            gazeAccuracy = _gazeAccuracy,
            saccadicReactionTimeCost = _avgSaccadicReactionTime,
        };
        ThreeDCalibrationManager.Instance.ThreeDCalibrationTestData = data;
        this.enabled = false;
    }
}
using System;
using UnityEngine;

public class EyeTrackerTarget : MonoBehaviour, IEyeInteractable
{
    [SerializeField] protected bool isDebugMode = false; 
    protected MeshRenderer mesh;
    protected Collider collider;
    protected Material mat;
    
    protected bool isGazedOn = false;
    protected bool isLastFrameGazedOn = false;

    protected Vector2 relativeScreenSpacePos;
    protected RelativePosition relativeArea;

    protected void Start()
    {
        if (this.GetComponent<MeshRenderer>())
        {
            mesh = GetComponent<MeshRenderer>();
            mat = mesh.material;
        }

        if (this.GetComponent<Collider>())
        {
            collider = GetComponent<Collider>();
        }
    }

    protected virtual void Update()
    {
    }

    protected void FixedUpdate()
    {
        relativeArea = EyeTrackingManager.Instance.GetRelativePosition(this.transform.position, out relativeScreenSpacePos);

        if (isDebugMode)
        {
            // if (mat != null)
            // {
            //     Debug.Log(mat.name);
            //     Debug.Log(mat.GetInt("_isGazedOn"));
            // }
            // if (mat != null)
            // {
            //     mat.SetInt("_isGazedOn", isGazedOn?1:0);
            //
            // }
        }

    }

    protected void OnEnable()
    {
        relativeArea = EyeTrackingManager.Instance.GetRelativePosition(this.transform.position, out relativeScreenSpacePos);
    }

    protected void LateUpdate()
    {
        isLastFrameGazedOn = isGazedOn;
        isGazedOn = false;
    }

    public void OnEyeGazedAt(Vector3 eyePos, Quaternion eyeDirection, Vector3 gazePos)
    {
        isGazedOn = true;
    }

    public void SetMeshAndColliderEnable(bool state)
    {
        mesh.enabled = state;
        collider.enabled = state;
    }

    protected void ReportEyeStimulateEvent(StimulateEvent type)
    {
        DataStorageManager.Instance.TestDataCollection.EyeStimulateEventDataPointList.Add(
            new DataStorageManager.EyeStimulateEventDataPoint
            {
                EventType = type,
                EventArea = relativeArea,
                RelativeScreenSpacePos = relativeScreenSpacePos,
                TimeStampStr = Utility.GetFormattedCurrentDateTime(),
            });
    }
}
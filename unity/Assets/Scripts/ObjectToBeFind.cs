using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ObjectToBeFind : MonoBehaviour, IEyeInteractable
{
    public bool HasBeenFind = false;
    public void OnEyeGazedAt(Vector3 eyePos, Quaternion eyeDirection, Vector3 gazePos)
    {
        HasBeenFind = true;
        this.enabled = false;
    }
}

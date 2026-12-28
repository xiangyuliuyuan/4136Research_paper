using UnityEngine;

public interface IEyeInteractable
{
    void OnEyeGazedAt(Vector3 eyePos, Quaternion eyeDirection, Vector3 gazePos);
}
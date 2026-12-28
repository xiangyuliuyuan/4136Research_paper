using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class DebugUIHandler : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI DebugText;
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        DebugText.text = $"WorldToSc: {EyeTrackingManager.Instance.ScreenSpaceEyePos.ToString()} \n"
                         + $"PXR_Eye: {EyeTrackingManager.Instance.PXR_ScreenSpaceEyePos.ToString()}";
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EyeTrackingFollower : MonoBehaviour
{
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    private void FixedUpdate()
    {
        transform.position = EyeTrackingManager.Instance.EyePos;
        transform.rotation = EyeTrackingManager.Instance.EyeDirection;
    }
}

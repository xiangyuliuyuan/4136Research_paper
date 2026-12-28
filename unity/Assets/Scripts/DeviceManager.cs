using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.XR;

public class DeviceManager : MonoBehaviour
{
    [SerializeField] private TrackedPoseDriver poseDriver;
    public static DeviceManager Instance { get; private set; }

    private void Awake()
    {
        Instance = this;
    }

    
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}

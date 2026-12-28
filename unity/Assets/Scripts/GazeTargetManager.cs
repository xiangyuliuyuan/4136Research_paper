using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GazeTargetManager : MonoBehaviour
{
    public static GazeTargetManager Instance { get; private set; }

    [SerializeField] private Transform GazeTarget;
    public Transform ResponsiveGazeTarget;

    private void Awake()
    {
        Instance = this;
    }

    public Transform GetGazeTarget()
    {
        return GazeTarget;
    }

    public Transform GetResponsiveGazeTarget()
    {
        return ResponsiveGazeTarget;
    }
}

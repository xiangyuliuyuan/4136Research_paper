using System;
using UnityEngine;

public class EnvironmentManager : MonoBehaviour
{
    public static EnvironmentManager Instance { get; private set; }

    [SerializeField] private Material skyboxMaterial;
    private void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        skyboxMaterial.SetInt("_RotationSpeed", 0);
    }

    public void StartSkyboxRotate()
    {
        skyboxMaterial.SetInt("_RotationSpeed", 1);
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}

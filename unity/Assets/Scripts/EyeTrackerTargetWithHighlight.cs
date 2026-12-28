using System;
using UnityEngine;

public class EyeTrackerTargetWithHighlight : EyeTrackerTarget
{
    private Material highLightMaterial;

    private void Start()
    {
        // base.Start();
        this.highLightMaterial = this.GetComponent<MeshRenderer>().material;
    }

    private void Update()
    {
        if (isGazedOn)
        {
            UpdateAppearance();
        }
    }

    private void FixedUpdate()
    {
        // base.FixedUpdate();
    }

    private void UpdateAppearance()
    {
        highLightMaterial.SetInt("_isGazedOn",isGazedOn?1:0);
    }
    
}
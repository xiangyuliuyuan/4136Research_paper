
using System;
using UnityEngine;

public class InteractableProgressBar : MonoBehaviour, IEyeInteractable
{
    private float fillRate = -0.5f;
    private Collider eyeContactCollider;
    [SerializeField] private MeshRenderer progressBarMesh;

    private void Awake()
    {
        eyeContactCollider = this.GetComponent<Collider>();
    }

    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        UpdateAppearance();
    }

    void UpdateAppearance()
    {
        progressBarMesh.material.SetFloat("_FillRate", fillRate);   
    }

    public void OnEyeGazedAt(Vector3 eyePos, Quaternion eyeDirection, Vector3 gazePos)
    {
        var colliderBounds = eyeContactCollider.bounds;
        var yDistance = gazePos.y - colliderBounds.min.y;
        fillRate = yDistance / colliderBounds.size.y - 0.5f;
    }
}

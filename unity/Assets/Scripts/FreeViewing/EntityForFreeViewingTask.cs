using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EntityForFreeViewingTask : MonoBehaviour, IEyeInteractable
{
    private Collider collider;
    void Start()
    {
        collider = this.GetComponent<Collider>();
    }

    public bool found = false;

    void Update()
    {
        
    }

    private void FixedUpdate()
    {
        if (found == true)
        {
            collider.enabled = false;
            FreeViewingTaskManager.Instance.FindObject(this);
        }
    }

    public void OnEyeGazedAt(Vector3 eyePos, Quaternion eyeDirection, Vector3 gazePos)
    {
        collider.enabled = false;
        FreeViewingTaskManager.Instance.FindObject(this);
        StartCoroutine(DelayDisableSelfMesh(0.5f));
    }

    IEnumerator DelayDisableSelfMesh(float delayDuration)
    {
        yield return new WaitForSeconds(delayDuration);
        this.gameObject.SetActive(false);
    }
}

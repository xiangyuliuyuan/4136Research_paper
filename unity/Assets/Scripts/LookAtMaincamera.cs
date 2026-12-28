using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class LookAtMaincamera : MonoBehaviour
{
    [SerializeField] private bool isReversed = false;
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (isReversed)
        {
            transform.LookAt(Vector3.zero - Camera.main.transform.position);
        }
        else
        {
            transform.LookAt(Camera.main.transform);
        }
        
    }
}

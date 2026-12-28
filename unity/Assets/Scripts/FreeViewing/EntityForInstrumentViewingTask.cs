using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EntityForInstrumentViewingTask : MonoBehaviour, IEyeInteractable
{

    private Collider _collider;
    private AudioSource _audio;

    private bool _playState = false;

    private void Awake()
    {
        this._collider = this.GetComponent<Collider>();
    }

    void Start()
    {
        _collider.enabled = false;
        _audio = this.GetComponent<AudioSource>();
        _collider = this.GetComponent<Collider>();
    }

    public void StartPlay()
    {
        _collider.enabled = true;
        _playState = true;
        _audio.Play();
    }


    public void OnEyeGazedAt(Vector3 eyePos, Quaternion eyeDirection, Vector3 gazePos)
    {
        _collider.enabled = false;
        _playState = false;
        InstrumentsViewingTaskManager.Instance.FindObject(this);
        _audio.Stop();
    }
}

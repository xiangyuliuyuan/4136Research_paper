using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class InstrumentsViewingTaskManager : MonoBehaviour
{

    [SerializeField] private List<EntityForInstrumentViewingTask> entitiesToBeFind;

    public bool isFinished = false;
    public static InstrumentsViewingTaskManager Instance { get; private set; }

    [SerializeField] private TextMeshProUGUI infoDisplayText;

    private String endText="你已成功找到所有乐器！\nYou have successfully found all the musical instruments!";
    private String startText="请尝试寻找正在演奏的乐器\nPlease try to find the instrument being played";
    
    private void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        StartCoroutine(StartSequenceCoroutine());
    }

    void Update()
    {
        
    }

    IEnumerator StartSequenceCoroutine()
    {
        if (infoDisplayText != null)
        {
            infoDisplayText.gameObject.SetActive(true);
            infoDisplayText.text = startText; // show the opening text
        }

        // show strictly for 3 seconds
        yield return new WaitForSeconds(3.0f);

        if (infoDisplayText != null)
        {
            infoDisplayText.gameObject.SetActive(false); // hide the prompt after 3 seconds
        }

        // after the prompt is fully closed, formally start and play the first instrument task
        PlayFirstInstrument();
    }

    public void PlayFirstInstrument()
    {
        entitiesToBeFind[0].StartPlay();
    }

    public void FindObject(EntityForInstrumentViewingTask entity)
    {
        entitiesToBeFind.Remove(entity);
        if (entitiesToBeFind.Count == 0)
        {
            StartCoroutine(EndSequenceCoroutine());
        }
        else
        {
            PlayFirstInstrument();
        }
    }

    IEnumerator EndSequenceCoroutine()
    {
        if (infoDisplayText != null)
        {
            infoDisplayText.gameObject.SetActive(true);
            infoDisplayText.text = endText; // show the ending text
        }

        // let the ending message stay visible for a full 3 seconds
        yield return new WaitForSeconds(3.0f);

        // isFinished becomes true only after the 3-second display is complete
        // the TimelineManager in the background detects true and triggers the scene switch, leaving time for reading
        isFinished = true;
    }
}

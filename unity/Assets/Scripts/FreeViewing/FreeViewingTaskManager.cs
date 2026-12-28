using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;

public class FreeViewingTaskManager : MonoBehaviour
{
    [SerializeField] private List<EntityForFreeViewingTask> objectListNeedToBeFind;
    private string MentionText = "你已经找到了全部的目标物！\nYeah! You have found all!";
    [SerializeField] private TextMeshProUGUI InfoDisplayText;
    [SerializeField] private float ShowTextTimeDuration;
    
    public bool isFinished = false;
    public static FreeViewingTaskManager Instance { get; private set; }
    
    
    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
         StartCoroutine(DisableInfoDisplayTextAfterDelay(ShowTextTimeDuration));
    }

    public void FindObject(EntityForFreeViewingTask entity)
    {
        objectListNeedToBeFind.Remove(entity);
        if (objectListNeedToBeFind.Count == 0)
        {
            DisplayEndText();
            StartCoroutine(EndStateWithDelay(3f));
        }
    }

    IEnumerator DisableInfoDisplayTextAfterDelay(float delayDuration)
    {
        yield return new WaitForSeconds(delayDuration);
        InfoDisplayText.DOColor(new Color(0, 0, 0, 0),0.3f);
    }

    private void DisplayEndText()
    {
        InfoDisplayText.DOColor(Color.black, 0.5f);
        InfoDisplayText.text = MentionText;
    }

    IEnumerator EndStateWithDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        isFinished = true;
    }
}

using System;
using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;

public class TextDisplayManager : MonoBehaviour
{
    public static TextDisplayManager Instance { get; private set; }
    [SerializeField] private float TextFadeDuration = 1f;
    
    [SerializeField] private TextMeshProUGUI InfoText;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        InfoText.gameObject.SetActive(true);
    }

    public void SetDisplayTextWithDuration(string text, float duration)
    {
        InfoText.DOFade(0, 0f);
        InfoText.DOFade(1, TextFadeDuration);
        InfoText.text = text;
        StartCoroutine(DisableDurationAfterDuration(duration));
    }

    /// <summary>Show text without auto-hiding (used together with HideText, for prompts that require waiting for the patient to act).</summary>
    public void ShowText(string text)
    {
        InfoText.DOFade(0, 0f);
        InfoText.DOFade(1, TextFadeDuration);
        InfoText.text = text;
    }

    /// <summary>Hide the text.</summary>
    public void HideText()
    {
        InfoText.DOFade(0, TextFadeDuration);
    }


    IEnumerator DisableDurationAfterDuration(float duration)
    {
        yield return new WaitForSeconds(duration);
        InfoText.DOFade(0, TextFadeDuration);
    }
    
    
}

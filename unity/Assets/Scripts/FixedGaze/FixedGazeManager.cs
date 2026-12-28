using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class FixedGazeManager : MonoBehaviour
{
    public static FixedGazeManager Instance { get; private set; }

    private string TextDisplayContent = "请保持注视绿色小球\nPlease Gaze at the target ball.";
    [SerializeField] private float TextDisplayDuration = 4f;
    
    [SerializeField] private EntityForFixedGazeTest _entityTarget;
    [SerializeField] private Transform initialGazePos;
    
    [SerializeField] private bool StartTestTrigger = false;
    [SerializeField] private List<Transform> DisturbObjectList;

    public bool IsFinished = false;
    public bool IsStarted = false;

    private float _maxExistDuration = 10f;
    private bool _hasActiveDisturbObjects = false;
    private bool _isFixedGazeTesting = false;
    private float _duration = 0f;

    private void Awake()
    {
        Instance = this;
    }

    void Start()
    {
    }
    void FixedUpdate()
    {
        if (StartTestTrigger == true && !_isFixedGazeTesting)
        {
            StartFixedGazeTest();
        }

        if (_isFixedGazeTesting)
        {
            FixedGazeTestUpdate();
        }
    }

    public void StartFixedGazeTest()
    {
        IsStarted = true;
        TextDisplayManager.Instance.SetDisplayTextWithDuration(TextDisplayContent, TextDisplayDuration);
        // Voice prompt: repeats every 5 seconds until the green ball appears.
        if (VoicePromptManager.Instance != null)
            VoicePromptManager.Instance.SpeakAndRepeatUntil(
                TextDisplayContent.Split('\n')[0],
                () => IsFinished || (_entityTarget != null && _entityTarget.gameObject.activeSelf));
        StartCoroutine(StartFixedGazeTestWithDelay(TextDisplayDuration));
    }

    IEnumerator StartFixedGazeTestWithDelay(float delayDuration)
    {
        yield return new WaitForSeconds(delayDuration);
        
        _isFixedGazeTesting = true;
        _entityTarget.gameObject.SetActive(true);
        _entityTarget.StartFixedGazeTest();
        _entityTarget.transform.position = initialGazePos.position;
    }
    
    private void FixedGazeTestUpdate()
    {
        if (_duration < 0f)
        {
            return;
        }
        //start pop up disturb objects
        if (!_hasActiveDisturbObjects)
        {
            var maxDuration = 0f;
            foreach (var disturbObject in DisturbObjectList)
            {
                disturbObject.gameObject.SetActive(true);
                var component = disturbObject.GetComponent<DisturbObjectComponent>();
                maxDuration = Mathf.Max(maxDuration, component.MaxExistDuration);
            }

            _maxExistDuration = maxDuration;
            // Demo mode: shorten the distractor duration (about 3 s) to speed up the demo; experiment mode keeps the original duration.
            if (TimelineManager.IsDemoModeActive)
                _maxExistDuration = Mathf.Min(_maxExistDuration, 3f);
            _hasActiveDisturbObjects = true;
        }
        else
        {
            _duration += Time.deltaTime;
            if (_duration >= _maxExistDuration)
            {
                _duration = -1f;
                IsFinished = true;
                _entityTarget.EndTestAndReportData();
                StartCoroutine(DisableSelfWithDelay(1f));
            }
        }
    }
    
    IEnumerator DisableSelfWithDelay(float delayDuration)
    {
        yield return new WaitForSeconds(delayDuration);
        // Debug.Log("Debug it self with delay");
        _entityTarget.gameObject.SetActive(false);
        this.gameObject.SetActive(false);
    }

    /// <summary>Cleanup when the doctor stops/skips: stop coroutines, hide the target and distractors, reset state.</summary>
    public void StopTest()
    {
        StopAllCoroutines();
        if (_entityTarget != null)
            _entityTarget.gameObject.SetActive(false);
        foreach (var disturb in DisturbObjectList)
        {
            if (disturb != null) disturb.gameObject.SetActive(false);
        }
        _isFixedGazeTesting = false;
        _hasActiveDisturbObjects = false;
        _duration = 0f;
        IsStarted = false;
        IsFinished = false;
        if (TextDisplayManager.Instance != null)
            TextDisplayManager.Instance.HideText();
    }
}
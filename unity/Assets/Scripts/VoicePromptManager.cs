using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chinese voice prompt manager.
/// Prefers playing prerecorded audio (voiceClips, matched by text); falls back to Android TTS when no clip matches.
/// Supports a "detection loop": when the prompt requires an action, the text stays visible and the voice repeats every repeatInterval seconds until the condition is met.
/// </summary>
public class VoicePromptManager : MonoBehaviour
{
    public static VoicePromptManager Instance { get; private set; }

    [Header("预录音频（推荐，中文语音用它）")]
    [Tooltip("每个条目填：文字内容 + 对应的中文语音音频（mp3/wav）")]
    [SerializeField] private List<VoiceClipEntry> voiceClips = new List<VoiceClipEntry>();

    [Tooltip("语音重复间隔（秒）")]
    [SerializeField] private float repeatInterval = 5f;

    [Tooltip("货架任务语音前缀（会先读它，再逐个读物品名）")]
    [SerializeField] private string prefixText = "请从货架中取出";

    private AudioSource audioSource;
    private AndroidJavaObject tts;
    private bool ttsReady = false;

    private Coroutine repeatCoroutine;
    private Coroutine itemListCoroutine;

    [Serializable]
    public class VoiceClipEntry
    {
        [Tooltip("对应的文字提示（要和 Speak 传入的文字一致）")]
        public string text;
        public AudioClip clip;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;   // 2D audio: volume is not affected by distance
        audioSource.volume = 1f;
        audioSource.mute = false;
    }

    private void Start()
    {
        InitTTS();
    }

    private void InitTTS()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                tts = new AndroidJavaObject(
                    "android.speech.tts.TextToSpeech",
                    activity,
                    new OnInitListener(OnTTSInit));
            }
        }
        catch (Exception e)
        {
            Debug.LogError("[VoicePrompt] TTS 初始化失败: " + e.Message);
        }
#else
        Debug.Log("[VoicePrompt] TTS 仅在 Android 设备(PICO)上可用，编辑器内跳过。");
#endif
    }

    private void OnTTSInit(int status)
    {
        if (status != 0 || tts == null)
        {
            Debug.LogWarning("[VoicePrompt] TTS 初始化未成功，status=" + status);
            return;
        }

        using (AndroidJavaObject locale = new AndroidJavaObject("java.util.Locale", "zh", "CN"))
        {
            int result = tts.Call<int>("setLanguage", locale);
            ttsReady = result >= 0;
            Debug.Log($"[VoicePrompt] 中文语音设置结果: {result}（可用={ttsReady}）");
        }
    }

    /// <summary>Estimate the playback duration (seconds) of a prompt: use the clip length if prerecorded audio exists, otherwise estimate by Chinese speech rate.</summary>
    public float GetSpeakingDuration(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        AudioClip clip = FindClip(text);
        if (clip != null) return clip.length;
        // TTS duration can't be known in advance; estimate Chinese speech rate at about 0.35 seconds per character (including TTS startup/pause margin)
        return Mathf.Max(1f, text.Length * 0.35f);
    }

    /// <summary>Read a piece of text aloud: prefer playing prerecorded audio, otherwise use TTS.</summary>
    public void Speak(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        // 1. Prefer prerecorded audio
        AudioClip clip = FindClip(text);
        if (clip != null)
        {
            Debug.Log($"[VoicePrompt] 播放预录音频: {text} -> {clip.name}");
            audioSource.clip = clip;
            audioSource.Play();
            return;
        }

        // 2. Fallback TTS
        Debug.LogWarning($"[VoicePrompt] 未找到预录音频，走 TTS: {text}");
        SpeakWithTTS(text);
    }

    /// <summary>Read "prefix + each item name" in order, used by the shelf task for live prompts of the remaining targets.</summary>
    public void SpeakItemList(IEnumerable<string> itemNames)
    {
        if (itemNames == null) return;
        audioSource.Stop();
        if (itemListCoroutine != null)
        {
            StopCoroutine(itemListCoroutine);
            itemListCoroutine = null;
        }
        itemListCoroutine = StartCoroutine(SpeakItemListRoutine(itemNames));
    }

    private IEnumerator SpeakItemListRoutine(IEnumerable<string> itemNames)
    {
        AudioClip prefix = FindClip(prefixText);
        if (prefix != null)
        {
            audioSource.clip = prefix;
            audioSource.Play();
            yield return new WaitForSeconds(prefix.length);
        }

        foreach (var name in itemNames)
        {
            AudioClip clip = FindClip(name);
            if (clip != null)
            {
                audioSource.clip = clip;
                audioSource.Play();
                yield return new WaitForSeconds(clip.length);
            }
        }
        itemListCoroutine = null;
    }

    /// <summary>
    /// Read the text aloud, repeating every repeatInterval seconds until isDone returns true.
    /// </summary>
    public void SpeakAndRepeatUntil(string text, Func<bool> isDone)
    {
        SpeakAndRepeatUntil(text, isDone, repeatInterval);
    }

    /// <summary>
    /// Read the text aloud, repeating every interval seconds until isDone returns true (custom repeat interval).
    /// </summary>
    public void SpeakAndRepeatUntil(string text, Func<bool> isDone, float interval)
    {
        StopRepeating();
        Speak(text);
        repeatCoroutine = StartCoroutine(RepeatLoop(text, isDone, interval));
    }

    public void StopRepeating()
    {
        if (repeatCoroutine != null)
        {
            StopCoroutine(repeatCoroutine);
            repeatCoroutine = null;
        }
    }

    /// <summary>Stop all current speech (repeat loop + audio + TTS). Called on scene switch / doctor stop to avoid lingering speech.</summary>
    public void StopSpeaking()
    {
        StopRepeating();
        if (itemListCoroutine != null)
        {
            StopCoroutine(itemListCoroutine);
            itemListCoroutine = null;
        }
        if (audioSource != null)
            audioSource.Stop();
#if UNITY_ANDROID && !UNITY_EDITOR
        if (tts != null && ttsReady)
            tts.Call("stop");
#endif
    }

    private IEnumerator RepeatLoop(string text, Func<bool> isDone, float interval)
    {
        while (isDone == null || !isDone())
        {
            yield return new WaitForSeconds(interval);
            if (isDone == null || !isDone())
                Speak(text);
        }
        repeatCoroutine = null;
    }

    // Built-in prerecorded audio (under Assets/Resources/VoicePrompt/): prompt text -> resource path
    private static readonly Dictionary<string, string> BuiltinVoiceClips = new Dictionary<string, string>
    {
        { "请注视屏幕中的红球，观察小球变化", "VoicePrompt/calibration_zh" },
        { "Please gaze at the red ball and observe the changes.", "VoicePrompt/calibration_en" },
        { "看字的颜色，用射线选择对应颜色按钮，按A键确认", "VoicePrompt/stroop_zh" },
        { "Check the color of the word, and select the corresponding color button.", "VoicePrompt/stroop_en" },
        { "请注视文本完整阅读", "VoicePrompt/reading_zh" },
        { "Please gaze at the text and read it completely.", "VoicePrompt/reading_en" },
        { "看到除数字3外的数字按A键", "VoicePrompt/sart_zh" },
        { "Press the A button for each digit except 3", "VoicePrompt/sart_en" },
        { "测试完成，感谢参与", "VoicePrompt/end_complete_zh" },
        { "测试已结束", "VoicePrompt/end_stop_zh" },
        { "Test complete, thank you for participating", "VoicePrompt/end_complete_en" },
        { "Test finished", "VoicePrompt/end_stop_en" },
        { "Demo complete, thank you for participating", "VoicePrompt/end_demo_en" },
    };

    private AudioClip FindClip(string text)
    {
        foreach (var entry in voiceClips)
        {
            if (entry == null || entry.clip == null || string.IsNullOrEmpty(entry.text))
                continue;
            if (entry.text == text || text.Contains(entry.text) || entry.text.Contains(text))
                return entry.clip;
        }
        // Built-in Resources prerecorded audio (exact match)
        if (BuiltinVoiceClips.TryGetValue(text, out string resPath))
            return Resources.Load<AudioClip>(resPath);
        return null;
    }

    private void SpeakWithTTS(string text)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!ttsReady || tts == null)
        {
            Debug.LogWarning("[VoicePrompt] TTS 未就绪，跳过朗读: " + text);
            return;
        }
        tts.Call<int>("speak", text, 0, null, null);
#endif
    }

    private void OnDestroy()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (tts != null)
        {
            tts.Call("stop");
            tts.Call("shutdown");
            tts.Dispose();
            tts = null;
        }
#endif
    }

    // Android TextToSpeech init callback proxy
    private class OnInitListener : AndroidJavaProxy
    {
        private readonly Action<int> callback;

        public OnInitListener(Action<int> cb)
            : base("android.speech.tts.TextToSpeech$OnInitListener")
        {
            callback = cb;
        }

        public void onInit(int status)
        {
            callback?.Invoke(status);
        }
    }
}

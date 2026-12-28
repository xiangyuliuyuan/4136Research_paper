using UnityEngine;

/// <summary>
/// Global language switch: the doctor console can toggle all scenes between Chinese/English prompt text and voice with one command.
/// Note: this only affects the displayed text and voice, not any data fields (gaze / reaction time / word index, etc.).
/// </summary>
public static class LanguageManager
{
    // English by default; the doctor console can send lang:zh to switch back to Chinese
    public static bool UseEnglish = true;

    /// <summary>Returns the text for the current language: Pick(Chinese, English).</summary>
    public static string Pick(string zh, string en)
    {
        return UseEnglish ? en : zh;
    }
}

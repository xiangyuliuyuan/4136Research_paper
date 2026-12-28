using System.IO;
using UnityEngine;

/// <summary>
/// Global singleton for participant info: before the experiment starts, the PC-side doctor console writes the participant info
/// to participant_info.txt (persistentDataPath) over ADB; this manager reads it at startup
/// so DataStorageManager and each scene can use the participantID.
/// File format (6 comma-separated columns):
///   participantID,cultureGroup,age,educationLevel,vrExperience,englishProficiency
///   e.g.: P001,CHN,25,Undergraduate,No,Medium
/// </summary>
public class ParticipantManager : MonoBehaviour
{
    public static ParticipantManager Instance { get; private set; }

    public string participantID = "";
    public string cultureGroup = "";
    public int age = 0;
    public string educationLevel = "";
    public string vrExperience = "";
    public string englishProficiency = "";

    private string infoFilePath;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        infoFilePath = Path.Combine(Application.persistentDataPath, "participant_info.txt");
        Load();
    }

    /// <summary>Re-reads participant_info.txt (used to refresh at runtime).</summary>
    public void Reload()
    {
        if (string.IsNullOrEmpty(infoFilePath))
            infoFilePath = Path.Combine(Application.persistentDataPath, "participant_info.txt");
        Load();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(infoFilePath)) return;
            string line = File.ReadAllText(infoFilePath).Trim();
            if (string.IsNullOrEmpty(line)) return;

            string[] p = line.Split(',');
            if (p.Length >= 6)
            {
                participantID = p[0].Trim();
                cultureGroup = p[1].Trim();
                int.TryParse(p[2].Trim(), out age);
                educationLevel = p[3].Trim();
                vrExperience = p[4].Trim();
                englishProficiency = p[5].Trim();
                Debug.Log($"[ParticipantManager] 已载入参与者信息: {participantID}, {cultureGroup}, {age}, {educationLevel}, {vrExperience}, {englishProficiency}");
            }
            else
            {
                Debug.LogWarning("[ParticipantManager] participant_info.txt 格式不符（应为 6 列逗号分隔）: " + line);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[ParticipantManager] 读取参与者信息失败: " + e.Message);
        }
    }

    /// <summary>Whether valid participant info has been loaded.</summary>
    public bool HasInfo => !string.IsNullOrEmpty(participantID);

    /// <summary>Uniformly returns the participantID (returns "unknown" when none is loaded).</summary>
    public string GetParticipantID() => string.IsNullOrEmpty(participantID) ? "unknown" : participantID;
}

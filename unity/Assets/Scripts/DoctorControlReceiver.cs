using System.IO;
using UnityEngine;

/// <summary>
/// Doctor remote control receiver: polls the command file and forwards commands to TimelineManager.
/// Control commands (written to the command file by AttentionDataParser over ADB):
///   stop      —— Stops the current scene, finalizes and writes data for completed scenes, and enters the stopped state.
///   skip      —— Skips the current scene and advances to the next one.
///   goto:scene name —— Jumps to the specified scene.
///   all       —— Runs all scenes consecutively.
/// </summary>
public class DoctorControlReceiver : MonoBehaviour
{
    public static DoctorControlReceiver Instance { get; private set; }

    private string commandFilePath;

    [SerializeField] private float pollInterval = 0.5f;

    private float timer = 0f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        // Locate the command file via persistentDataPath (same directory where DataStorageManager writes JSON,
        // written by the PC side via adb shell), avoiding a hard-coded package-name path.
        commandFilePath = Path.Combine(Application.persistentDataPath, "doctor_command.txt");
    }

    private void Update()
    {
        timer += Time.deltaTime;
        if (timer < pollInterval) return;
        timer = 0f;

        string command = ReadAndClearCommand();
        if (string.IsNullOrEmpty(command)) return;

        Debug.Log("[DoctorControl] 收到命令: " + command);
        HandleCommand(command.Trim().ToLower());
    }

    private string ReadAndClearCommand()
    {
        try
        {
            if (!File.Exists(commandFilePath)) return null;
            string cmd = File.ReadAllText(commandFilePath).Trim();
            File.Delete(commandFilePath);
            return cmd;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[DoctorControl] 读命令失败: " + e.Message);
            return null;
        }
    }

    private void HandleCommand(string command)
    {
        // Language switching (independent of TimelineManager)
        if (command == "lang:en")
        {
            LanguageManager.UseEnglish = true;
            Debug.Log("[DoctorControl] 语言切换为英文");
            return;
        }
        if (command == "lang:zh")
        {
            LanguageManager.UseEnglish = false;
            Debug.Log("[DoctorControl] 语言切换为中文");
            return;
        }

        if (TimelineManager.Instance == null) return;

        if (command == "stop")
        {
            TimelineManager.Instance.StopCurrentScene();
        }
        else if (command == "skip")
        {
            TimelineManager.Instance.SkipCurrentScene();
        }
        else if (command == "all")
        {
            TimelineManager.Instance.StartAllScenes();
        }
        else if (command.StartsWith("goto:"))
        {
            TimelineManager.Instance.JumpToScene(command.Substring(5));
        }
        else if (command == "traffic:on")
        {
            TimelineManager.Instance.SetTrafficEnabled(true);
        }
        else if (command == "traffic:off")
        {
            TimelineManager.Instance.SetTrafficEnabled(false);
        }
        else if (command == "fruit:on")
        {
            TimelineManager.Instance.SetFruitEnabled(true);
        }
        else if (command == "fruit:off")
        {
            TimelineManager.Instance.SetFruitEnabled(false);
        }
        else if (command == "shelf:on")
        {
            TimelineManager.Instance.SetShelfEnabled(true);
        }
        else if (command == "shelf:off")
        {
            TimelineManager.Instance.SetShelfEnabled(false);
        }
    }
}

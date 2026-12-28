using System.IO;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Periodically reads the headset and left/right controller battery levels and writes them to battery_status.txt for the doctor console to read and display.
/// Attached to a persistent object (TimelineManager), kept alive by DontDestroyOnLoad.
/// </summary>
public class BatteryStatusReporter : MonoBehaviour
{
    [Tooltip("电量上报间隔（秒）")]
    [SerializeField] private float interval = 5f;

    private float timer = 0f;

    private void Update()
    {
        timer += Time.deltaTime;
        if (timer < interval) return;
        timer = 0f;
        WriteBatteryStatus();
    }

    private void WriteBatteryStatus()
    {
        int head = (int)(SystemInfo.batteryLevel * 100f); // 0-100

        float leftRaw = -1f, rightRaw = -1f;
        InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).TryGetFeatureValue(CommonUsages.batteryLevel, out leftRaw);
        InputDevices.GetDeviceAtXRNode(XRNode.RightHand).TryGetFeatureValue(CommonUsages.batteryLevel, out rightRaw);

        int left = NormalizeBattery(leftRaw);
        int right = NormalizeBattery(rightRaw);

        string path = Path.Combine(Application.persistentDataPath, "battery_status.txt");
        File.WriteAllText(path, $"head={head} left={left} right={right}");
    }

    /// <summary>Normalizes the PICO controller battery level to 0-100 (handles both the 0-1 and 0-5 scales).</summary>
    private static int NormalizeBattery(float raw)
    {
        if (raw < 0f) return -1;                     // Not available
        if (raw <= 1.05f) return (int)(raw * 100f);  // 0-1 scale
        return (int)(raw / 5f * 100f);               // 0-5 scale
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// LSL event marker manager (global singleton).
/// The project does not yet integrate LSL4Unity/liblsl, so SendMarker uses a built-in fallback:
/// it timestamps with the dual clocks Stopwatch + Time.unscaledTime, writes into a buffer (eventually exported with the JSON),
/// and can optionally print to the Console.
/// After integrating LSL4Unity later, add one line stream_outlet.push_sample in the #if block inside SendMarker to switch over seamlessly.
/// </summary>
public class LSLMarkerManager : MonoBehaviour
{
    public static LSLMarkerManager Instance { get; private set; }

    [Tooltip("是否把每个标记打印到 Console（调试用；默认关闭，避免运行时刷屏）")]
    [SerializeField] private bool verboseLogging = false;

    [Serializable]
    public class LSLMarkerRecord
    {
        public string name;
        public double stopwatchSec;    // Stopwatch monotonic clock (seconds)
        public float unscaledTimeSec;  // Time.unscaledTime (seconds), same source as the internal data timestamps
        public string wallClockStr;    // Local wall clock (millisecond precision), for alignment with the EEG EDF StartTime
        public long wallClockTicks;    // DateTime.Now.Ticks (exact value), for offline alignment computation
    }

    [Serializable]
    private class MarkerListWrapper
    {
        public List<LSLMarkerRecord> markers;
    }

    private readonly System.Diagnostics.Stopwatch stopwatch = new System.Diagnostics.Stopwatch();
    private readonly List<LSLMarkerRecord> markerBuffer = new List<LSLMarkerRecord>();

    public IReadOnlyList<LSLMarkerRecord> MarkerBuffer => markerBuffer;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        stopwatch.Start();

        // Reserved: LSL4Unity initialization (after installing the package, create the stream_outlet here, stream name UnityTaskMarkers)
        // #if HAS_LSL4UNITY
        //   outlet = new StreamOutlet(new StreamInfo("UnityTaskMarkers", "Markers", 1, LSL.IRREGULAR_RATE, channel_format_t.cf_string, "UnityTaskMarkers"));
        // #endif
    }

    private void OnDestroy()
    {
        // Reserved: close the LSL4Unity stream
        // #if HAS_LSL4UNITY
        //   outlet?.Dispose();
        // #endif
        if (Instance == this) Instance = null;
    }

    /// <summary>Sends a string marker. Internally records both clock timestamps and buffers them.</summary>
    public void SendMarker(string markerName)
    {
        if (string.IsNullOrEmpty(markerName)) return;

        DateTime now = DateTime.Now;
        var record = new LSLMarkerRecord
        {
            name = markerName,
            stopwatchSec = stopwatch.Elapsed.TotalSeconds,
            unscaledTimeSec = Time.unscaledTime,
            wallClockStr = now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
            wallClockTicks = now.Ticks,
        };
        markerBuffer.Add(record);

        // Reserved: real LSL4Unity stream output (uncomment after installing the package)
        // #if HAS_LSL4UNITY
        //   outlet?.push_sample(new string[] { markerName });
        // #endif

        if (verboseLogging)
            Debug.Log($"[LSL] {markerName} @ stopwatch={record.stopwatchSec:F6}s, unscaledTime={record.unscaledTimeSec:F3}s, 墙钟={record.wallClockStr}");
    }

    public bool HasMarkers()
    {
        return markerBuffer.Count > 0;
    }

    public void SaveMarkersToFile(string path)
    {
        var wrapper = new MarkerListWrapper { markers = markerBuffer };
        File.WriteAllText(path, JsonUtility.ToJson(wrapper, true));
    }
}

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

/// <summary>
/// Sends the patient's first-person view to the PC-side observation program in real time over TCP.
/// Protocol: [4-byte big-endian length][JPEG frame], default port 8888.
/// Attach to a persistent object (DontDestroyOnLoad together with TimelineManager).
/// </summary>
public class VideoStreamSender : MonoBehaviour
{
    public static VideoStreamSender Instance { get; private set; }

    [Header("网络")]
    [SerializeField] private int port = 9090;

    [Header("画面")]
    [SerializeField] private int width = 640;
    [SerializeField] private int height = 360;
    [Range(5, 30)]
    [SerializeField] private int fps = 15;
    [Range(10, 100)]
    [SerializeField] private int jpegQuality = 50;
    [Tooltip("采集视野角度(垂直FOV)。画面显得太远就调小(如45)，太近就调大(如80)")]
    [SerializeField] private float streamFieldOfView = 60f;
    [Tooltip("是否在画面上叠加注视点红色十字。demo 录屏时可关掉，得到纯场景画面")]
    [SerializeField] private bool drawGazeMarker = true;

    private TcpListener listener;
    private readonly object clientsLock = new object();
    private readonly List<TcpClient> clients = new List<TcpClient>();

    // Camera dedicated to capturing the view (follows the main camera every frame)
    private Camera streamCamera;
    private RenderTexture rt;
    private Texture2D tex;

    // Shared latest JPEG frame, read by the sending thread
    private byte[] latestJpeg;
    private readonly object frameLock = new object();

    private bool streaming = false;
    private Thread acceptThread;
    private Thread sendThread;

    private Camera mainCamera;
    private bool loggedFirstFrame = false;
    private bool loggedNoCamera = false;

    // Smoothed crosshair pixel coordinates ((-1,-1) means not yet initialized), used to suppress flicker caused by raw eye-tracking noise
    private Vector2 smoothedGazePixel = new Vector2(-1f, -1f);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        SetupCapture();
        StartStreaming();
    }

    private void SetupCapture()
    {
        rt = new RenderTexture(width, height, 24);
        tex = new Texture2D(width, height, TextureFormat.RGB24, false);

        var go = new GameObject("StreamCamera");
        go.transform.SetParent(transform, false);
        streamCamera = go.AddComponent<Camera>();
        streamCamera.targetTexture = rt;
        streamCamera.enabled = false; // Don't use it for normal rendering; only render manually
    }

    // Find the current scene's main camera: prefer tag=MainCamera, otherwise take the first enabled camera
    private Camera FindMainCamera()
    {
        if (mainCamera != null) return mainCamera;

        mainCamera = Camera.main;
        if (mainCamera == null)
        {
            foreach (var cam in Camera.allCameras)
            {
                if (cam != null && cam.enabled)
                {
                    mainCamera = cam;
                    break;
                }
            }
        }

        if (mainCamera == null)
            Debug.LogWarning("[VideoStream] 找不到主相机，视频将无法采集。");
        else
            Debug.Log($"[VideoStream] 使用主相机: {mainCamera.name}, 真实FOV={mainCamera.fieldOfView}, 宽高比={mainCamera.aspect}");

        return mainCamera;
    }

    private void Update()
    {
        Camera cam = FindMainCamera();
        // Keep the capture camera always following the current scene's main camera (XR headset view)
        if (streamCamera != null && cam != null)
        {
            streamCamera.transform.SetPositionAndRotation(
                cam.transform.position,
                cam.transform.rotation);
            // Use an adjustable FOV (default 60): if the view looks too far, lower it; if too near, raise it
            streamCamera.fieldOfView = streamFieldOfView;
        }
    }

    public void StartStreaming()
    {
        if (streaming) return;
        streaming = true;

        try
        {
            listener = new TcpListener(IPAddress.Any, port);
            // Allow port reuse: avoids bind failure when an old socket is in TIME_WAIT after an app restart
            listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Start();
        }
        catch (Exception e)
        {
            Debug.LogError($"[VideoStream] 监听端口 {port} 失败: {e.Message}");
            streaming = false;
            return;
        }

        Debug.Log($"[VideoStream] 正在监听端口 {port}");

        acceptThread = new Thread(AcceptLoop) { IsBackground = true };
        acceptThread.Start();

        sendThread = new Thread(SendLoop) { IsBackground = true };
        sendThread.Start();

        InvokeRepeating(nameof(CaptureFrame), 0f, 1f / fps);
    }

    private void AcceptLoop()
    {
        while (streaming)
        {
            try
            {
                TcpClient client = listener.AcceptTcpClient();
                client.NoDelay = true;
                lock (clientsLock)
                {
                    clients.Add(client);
                }
                Debug.Log("[VideoStream] 电脑端已连接");
            }
            catch (SocketException)
            {
                // Exit when stopping the listener
                break;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VideoStream] 接受连接出错: " + e.Message);
            }
        }
    }

    // The main thread captures a frame, encodes it as JPEG, and puts it into the shared buffer
    private void CaptureFrame()
    {
        Camera cam = FindMainCamera();
        if (streamCamera == null || cam == null)
        {
            if (!loggedNoCamera)
            {
                loggedNoCamera = true;
                Debug.LogWarning($"[VideoStream] 采集失败：streamCamera={streamCamera != null}, mainCamera={cam != null}");
            }
            return;
        }

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = rt;

        streamCamera.Render();
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        if (drawGazeMarker && !TimelineManager.IsDemoModeActive)
            DrawGazeMarker();
        byte[] jpeg = tex.EncodeToJPG(jpegQuality);

        RenderTexture.active = previous;

        lock (frameLock)
        {
            latestJpeg = jpeg;
        }

        if (!loggedFirstFrame)
        {
            loggedFirstFrame = true;
            Debug.Log($"[VideoStream] 已开始发送画面，首帧 {jpeg.Length} 字节");
        }
    }

    // Overlay the gaze marker (red cross) on the view, so the doctor can see the participant's gaze position in the live video
    private void DrawGazeMarker()
    {
        if (EyeTrackingManager.Instance == null || streamCamera == null) return;

        // Fix: project the gaze point with the capture camera itself, instead of the main camera's ScreenSpaceEyePos.
        // Previously ScreenSpaceEyePos was the main camera's (~100° FOV) viewport coordinates, while the capture camera is 60° FOV;
        // the FOV mismatch made the cross misaligned with the target in the image (worse near the edges).
        Vector3 gazeDir = EyeTrackingManager.Instance.EyeDirection * Vector3.forward;
        // When the eye direction is degenerate (data not ready / zero vector), don't update this frame and keep the previous crosshair position to avoid snapping back to the origin
        if (gazeDir.sqrMagnitude < 1e-6f)
            return;

        Vector3 lookAtPoint = EyeTrackingManager.Instance.EyePos + gazeDir * 10f;
        Vector3 vp = streamCamera.WorldToViewportPoint(lookAtPoint);

        // When the projection is invalid (point behind the camera / NaN coordinates), don't update this frame
        if (vp.z < 0f || float.IsNaN(vp.x) || float.IsNaN(vp.y))
            return;

        float tx = Mathf.Clamp(vp.x * width, 0f, width - 1f);
        float ty = Mathf.Clamp(vp.y * height, 0f, height - 1f);

        // Smoothing: suppress crosshair jitter/flicker caused by raw eye-tracking noise. Only affects the video display, not the recorded eye data.
        if (smoothedGazePixel.x < 0f)
            smoothedGazePixel = new Vector2(tx, ty);
        else
            smoothedGazePixel = Vector2.Lerp(smoothedGazePixel, new Vector2(tx, ty), 0.35f);

        int cx = Mathf.RoundToInt(smoothedGazePixel.x);
        int cy = Mathf.RoundToInt(smoothedGazePixel.y);

        int r = 6;
        Color marker = Color.red;
        for (int i = -r; i <= r; i++)
        {
            int x = cx + i;
            int y = cy + i;
            if (x >= 0 && x < width) tex.SetPixel(x, cy, marker);
            if (y >= 0 && y < height) tex.SetPixel(cx, y, marker);
        }
        tex.Apply();
    }

    // ===== Old implementation (kept as a comment for easy rollback) =====
    // The old version used the main camera's ScreenSpaceEyePos as the capture camera's pixel coordinates; the cross drifts when the capture camera FOV differs from the main camera.
    /*
    private void DrawGazeMarker_Old()
    {
        if (EyeTrackingManager.Instance == null) return;

        // ScreenSpaceEyePos is a viewport offset (-0.5~0.5), converted to pixel coordinates
        Vector2 gaze = EyeTrackingManager.Instance.ScreenSpaceEyePos;
        int cx = Mathf.Clamp((int)((0.5f + gaze.x) * width), 0, width - 1);
        int cy = Mathf.Clamp((int)((0.5f + gaze.y) * height), 0, height - 1);

        int r = 6;
        Color marker = Color.red;
        for (int i = -r; i <= r; i++)
        {
            int x = cx + i;
            int y = cy + i;
            if (x >= 0 && x < width) tex.SetPixel(x, cy, marker);
            if (y >= 0 && y < height) tex.SetPixel(cx, y, marker);
        }
        tex.Apply();
    }
    */

    // Background thread sends the latest frame to all clients
    private void SendLoop()
    {
        while (streaming)
        {
            byte[] frame;
            lock (frameLock)
            {
                frame = latestJpeg;
            }

            if (frame == null)
            {
                Thread.Sleep(16);
                continue;
            }

            byte[] lengthPrefix = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(frame.Length));

            lock (clientsLock)
            {
                for (int i = clients.Count - 1; i >= 0; i--)
                {
                    TcpClient client = clients[i];
                    try
                    {
                        NetworkStream stream = client.GetStream();
                        stream.Write(lengthPrefix, 0, lengthPrefix.Length);
                        stream.Write(frame, 0, frame.Length);
                    }
                    catch (Exception)
                    {
                        client.Close();
                        clients.RemoveAt(i);
                    }
                }
            }

            Thread.Sleep(Mathf.Max(1, 1000 / fps));
        }
    }

    private void OnDestroy()
    {
        streaming = false;

        if (listener != null)
        {
            listener.Stop();
            listener = null;
        }

        lock (clientsLock)
        {
            foreach (var c in clients) c.Close();
            clients.Clear();
        }

        if (rt != null) rt.Release();
    }
}

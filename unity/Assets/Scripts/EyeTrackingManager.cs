using System;
using TMPro;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

public class EyeTrackingManager : MonoBehaviour
{
    public static EyeTrackingManager Instance { get; private set; }

    public bool DeviceSupportState;
    [SerializeField] private Transform MainCamera;
    private Camera camera;
    [SerializeField] private Quaternion testQuaternion = Quaternion.identity;

    [SerializeField] private Transform EyeTrackerUIFollower;
    
    public Vector3 EyePos;
    public Quaternion EyeDirection;
    public Vector2 ScreenSpaceEyePos;
    public Vector2 PXR_ScreenSpaceEyePos;

    /// <summary>Eye-gaze calibration affine coefficients (horizontal): correctedHoriz = a.x + a.y*measuredHoriz + a.z*measuredVert. Default is no correction (0,1,0).</summary>
    public static Vector3 GazeCalibrationHoriz = new Vector3(0f, 1f, 0f);
    /// <summary>Eye-gaze calibration affine coefficients (vertical): correctedVert = b.x + b.y*measuredHoriz + b.z*measuredVert. Default is no correction (0,0,1).</summary>
    public static Vector3 GazeCalibrationVert = new Vector3(0f, 0f, 1f);

    [SerializeField] private TrackedPoseDriver poseDriver;
    private bool isTrackingPose = true;

    private Quaternion pausedHeadQuat;
    
    
    private bool isEyeTrackingSupported;

    TrackingStateCode trackingState;
    private EyeTrackingDataGetInfo data;
    private EyeTrackingData eyeTrackingData;

    [SerializeField] private float SphereCastRadius = 1.0f;
    [SerializeField] private TextMeshProUGUI EyeTrackingDebugText;

    [SerializeField] private TextMeshProUGUI EyeChangeStatusText;

    private Quaternion _lastHeadSpaceEyeDirection = Quaternion.identity;
    private long _lastEyeSpeedUnixMs = 0; // Absolute timestamp of the last frame's gaze angular-velocity computation (uses the actual frame interval instead of Time.deltaTime)
    public float EyeAngularSpeed;
    public Vector3 EyeDirectionChangeAngle;

    // For diagnostics
    private int diagLogCounter = 0;
    private bool loggedGazeFailOnce = false;
    public Vector3 RawGazeLocalDirection;   // Raw local gaze direction (for diagnostics)
    
    void Start()
    {
        EnableEyeTracking();
        ResolveCameraIfNeeded();
        isTrackingPose = poseDriver != null && poseDriver.enabled;
    }

    // After a scene switch the serialized MainCamera reference can become dangling, so re-resolve it on demand at runtime.
    // Prefer reusing the still-valid serialized reference; when it is dangling, fall back to Camera.main / the first enabled camera.
    private void ResolveCameraIfNeeded()
    {
        if (MainCamera != null)
        {
            if (camera == null)
                camera = MainCamera.GetComponent<Camera>();
            if (camera != null)
                return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            foreach (var c in Camera.allCameras)
            {
                if (c != null && c.enabled) { cam = c; break; }
            }
        }
        if (cam != null)
        {
            MainCamera = cam.transform;
            camera = cam;
        }
    }

    // The debug UI text can become dangling when a scene is unloaded, so null-check before writing
    private void SetEyeChangeStatusText(string text)
    {
        if (EyeChangeStatusText != null)
            EyeChangeStatusText.text = text;
    }

    private void OnEnable()
    {
    }

    private void Awake()
    {
        // Persistent: keep alive across scene switches (e.g. entering Scene 4), otherwise Scene 4 cannot read the gaze velocity
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void EnablePoseTracking(bool enable)
    {
        isTrackingPose = enable;
        if (poseDriver != null)
            poseDriver.enabled = enable;

        if (!enable)
        {
            PXR_EyeTracking.GetHeadPosMatrix(out var pauseHeadPosMatrix);
            pausedHeadQuat = pauseHeadPosMatrix.rotation;
        }
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        // Critical fix: refresh the eye-tracking data every frame, otherwise GetCombineEyeGaze* returns stale frozen data
        if (isEyeTrackingSupported)
        {
            PXR_MotionTracking.GetEyeTrackingData(ref data, ref eyeTrackingData);
        }

        GetEyeTrackingPositionInfo(out EyePos, out EyeDirection);
        SendOutGazeRaycast();
        ReportEyeMovementDataPoints();

        // Diagnostic: log every 100 frames (~2 seconds) to check whether eye tracking produces a non-zero angular velocity
        if (++diagLogCounter % 100 == 0)
        {
            bool trk = false;
            EyeTrackingState ets = new EyeTrackingState();
            var ts = (TrackingStateCode)PXR_MotionTracking.GetEyeTrackingState(ref trk, ref ets);
            Debug.Log($"[EyeTrack] 诊断 支持={isEyeTrackingSupported}, 追踪中={trk}({ts}), 原始方向={RawGazeLocalDirection}, 眼动角速度={EyeAngularSpeed:F2} 度/秒, 方向变化角={EyeDirectionChangeAngle}, 注视点={ScreenSpaceEyePos}");
        }
    }

    private void ReportEyeMovementDataPoints()
    {
        var lookAtPoint = EyePos + EyeDirection * Vector3.forward * 10.0f;
        var relativeArea = GetRelativePosition(lookAtPoint, out var screenSpaceGazePoint);
        var eyeMovementDataPoint = new DataStorageManager.EyeMovementDataPoint
        {
            TimeStampStr = Utility.GetFormattedCurrentDateTime(),
            UnixMs = Utility.GetCurrentUnixMs(),
            ScreenSpaceGazePoint = screenSpaceGazePoint,
            RelativeArea = relativeArea,
            EyeSpeed = EyeAngularSpeed,
            PhaseTag = DataStorageManager.ActivePhaseTag,
            AOIId = DataStorageManager.ActiveAOI,
            InAOI = DataStorageManager.ActiveInAOI,
            GazeLocalX = DataStorageManager.ActiveGazeLocalX,
            GazeLocalY = DataStorageManager.ActiveGazeLocalY,
        };
        ScreenSpaceEyePos = screenSpaceGazePoint;
        if (DataStorageManager.Instance != null)
            DataStorageManager.Instance.ReportSingleFrameEyeMovementDataPoint(eyeMovementDataPoint);
    }

    private void SendOutGazeRaycast()
    {
        LayerMask layerMask = 1 << LayerMask.NameToLayer("EyeInteractable");
        RaycastHit hit;
        bool castResult = Physics.SphereCast(EyePos, SphereCastRadius, EyeDirection * Vector3.forward, out hit, 100.0f);
        if (castResult)
        {
            if (hit.collider.gameObject.TryGetComponent(out IEyeInteractable eyeInteractable))
            {
                eyeInteractable.OnEyeGazedAt(EyePos, EyeDirection, hit.point);
            }
        }
    }

    /// <summary>
    /// Returns the current gaze ray (world space). EyePos is the world-space origin and EyeDirection is the world-space orientation;
    /// the direction is explicitly normalized so that CoreTaskManager/HandRayController can compute the point-to-ray perpendicular distance.
    /// </summary>
    public Ray GetGazeRay()
    {
        Vector3 dir = (EyeDirection * Vector3.forward);
        if (dir.sqrMagnitude < 1e-12f) dir = Vector3.forward;
        return new Ray(EyePos, dir.normalized);
    }

    /// <summary>Decomposes a world direction into horizontal/vertical angles (degrees) relative to the camera forward. x=horizontal (around up) y=vertical (around right).</summary>
    private Vector2 GetAnglesDegrees(Vector3 worldDir)
    {
        ResolveCameraIfNeeded();
        if (camera == null) return Vector2.zero;
        float horiz = Vector3.SignedAngle(camera.transform.forward, worldDir, camera.transform.up);
        float vert = Vector3.SignedAngle(camera.transform.forward, worldDir, camera.transform.right);
        return new Vector2(horiz, vert);
    }

    /// <summary>Horizontal/vertical angles (degrees) of the current gaze direction relative to the camera forward, used to record the "measured" values in 9-point calibration.</summary>
    public Vector2 GetGazeAnglesDegrees()
    {
        Vector3 gazeDir = (EyeDirection * Vector3.forward);
        if (gazeDir.sqrMagnitude < 1e-6f) gazeDir = Vector3.forward;
        return GetAnglesDegrees(gazeDir.normalized);
    }

    /// <summary>Horizontal/vertical angles (degrees) of the target point relative to the camera forward, used to record the "target" values in 9-point calibration.</summary>
    public Vector2 GetTargetAnglesDegrees(Vector3 targetWorldPos)
    {
        Vector3 toTarget = targetWorldPos - EyePos;
        if (toTarget.sqrMagnitude < 1e-6f) return Vector2.zero;
        return GetAnglesDegrees(toTarget.normalized);
    }

    /// <summary>Corrects the gaze direction using the affine transform fitted by 9-point calibration (fixes offset + scale + rotation).</summary>
    private Vector3 ApplyGazeCalibration(Vector3 worldDir)
    {
        ResolveCameraIfNeeded();
        if (camera == null) return worldDir;

        Vector2 measured = GetAnglesDegrees(worldDir);

        float cHoriz = GazeCalibrationHoriz.x + GazeCalibrationHoriz.y * measured.x + GazeCalibrationHoriz.z * measured.y;
        float cVert = GazeCalibrationVert.x + GazeCalibrationVert.y * measured.x + GazeCalibrationVert.z * measured.y;

        Vector3 correctedLocal = Quaternion.AngleAxis(cHoriz, Vector3.up)
                               * (Quaternion.AngleAxis(cVert, Vector3.right) * Vector3.forward);
        return camera.transform.TransformDirection(correctedLocal.normalized);
    }

    public void EnableEyeTracking()
    {
        // Defensive: after a scene switch PXR_Manager may be recreated (the eyeTracking flag resets to false),
        // which makes GetCombineEyeGaze* return false and freezes the gaze velocity. Force re-enable here.
        if (PXR_Manager.Instance != null)
            PXR_Manager.Instance.eyeTracking = true;
        PXR_Plugin.System.UPxr_EnableEyeTracking(true);

        EyeTrackingMode[] eyeTrackingModes = null;
        bool supported = false;
        int supportedModesCount = 0;
        trackingState =
            (TrackingStateCode)PXR_MotionTracking.GetEyeTrackingSupported(ref supported, ref supportedModesCount,
                ref eyeTrackingModes);

        DeviceSupportState = supported;
        Debug.Log($"EyeTrackingDeviceSupportState: {supported}, 支持模式数={supportedModesCount}");
        isEyeTrackingSupported = supported;
        if (!supported)
        {
            return;
        }

        // On cross-scene re-entry, stop then restart to make sure PICO fully restarts eye tracking and GetCombineEyeGaze* doesn't return stale frozen data
        bool tracking = false;
        EyeTrackingState eyeTrackingState = new EyeTrackingState();
        trackingState = (TrackingStateCode)PXR_MotionTracking.GetEyeTrackingState(ref tracking, ref eyeTrackingState);
        Debug.Log($"[EyeTrack] 眼动追踪状态: tracking={tracking}, trackingState={trackingState}");
        if (tracking)
        {
            EyeTrackingStopInfo stopInfo = new EyeTrackingStopInfo();
            var stopRet = (TrackingStateCode)PXR_MotionTracking.StopEyeTracking(ref stopInfo);
            Debug.Log($"[EyeTrack] 停止旧眼动追踪: {stopRet}");
        }

        EyeTrackingStartInfo info = new EyeTrackingStartInfo();
        info.needCalibration = 1;  // 1 = no calibration needed (the user already calibrated in the system)
        info.mode = EyeTrackingMode.PXR_ETM_BOTH;
        trackingState = (TrackingStateCode)PXR_MotionTracking.StartEyeTracking(ref info);
        Debug.Log($"[EyeTrack] StartEyeTracking 返回: {trackingState}");

        // After restarting, clear the previous-frame gaze-direction baseline so an old baseline doesn't make the velocity stay at a drift artifact
        _lastHeadSpaceEyeDirection = Quaternion.identity;

        data = new EyeTrackingDataGetInfo();
        data.displayTime = 0;
        data.flags = EyeTrackingDataGetFlags.PXR_EYE_DEFAULT | EyeTrackingDataGetFlags.PXR_EYE_POSITION |
                     EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION;
        eyeTrackingData = new EyeTrackingData();
        trackingState = (TrackingStateCode)PXR_MotionTracking.GetEyeTrackingData(ref data, ref eyeTrackingData);
        Debug.Log($"[EyeTrack] GetEyeTrackingData 返回: {trackingState}");
    }

    /// <summary>Whether eye tracking is actually tracking (used to wait for readiness before Scene 4 starts).</summary>
    public bool IsTrackingActive()
    {
        bool tracking = false;
        EyeTrackingState st = new EyeTrackingState();
        PXR_MotionTracking.GetEyeTrackingState(ref tracking, ref st);
        return tracking;
    }

    public void GetEyeTrackingPositionInfo(out Vector3 origin, out Quaternion direction)
    {
        ResolveCameraIfNeeded();

        if (!isEyeTrackingSupported)
        {
            origin = MainCamera.position;
            direction = Quaternion.FromToRotation(Vector3.forward, MainCamera.forward);
            
            ScreenSpaceEyePos = camera.WorldToScreenPoint(origin + direction * Vector3.forward);
            return;
        }
        
        // ==========================================
        // Discard the old matrix calculation implementation and switch to the new high-precision API.
        // ==========================================
        Vector3 localGazeOrigin;
        Vector3 localGazeDirection;

        // Get the gaze point and direction (these are local coordinates relative to the headset)
        if (PXR_EyeTracking.GetCombineEyeGazePoint(out localGazeOrigin) && 
            PXR_EyeTracking.GetCombineEyeGazeVector(out localGazeDirection))
        {
            RawGazeLocalDirection = localGazeDirection;
            // Convert the local coordinates to world coordinates
            origin = MainCamera.TransformPoint(localGazeOrigin);
            Vector3 worldDir = MainCamera.TransformDirection(localGazeDirection);
            worldDir = ApplyGazeCalibration(worldDir); // Apply the 9-point calibration offset
            direction = Quaternion.LookRotation(worldDir);

            // Gaze angular velocity = angle between gaze directions of adjacent frames / actual frame interval (seconds)
            // Use the actual UnixMs difference to avoid Time.deltaTime (fixed time step) mismatching the real frame rate and inflating the velocity
            Quaternion headSpaceEyeDirection = Quaternion.LookRotation(localGazeDirection);
            Vector3 lastDir = _lastHeadSpaceEyeDirection * Vector3.forward;
            Vector3 curDir = localGazeDirection.sqrMagnitude > 1e-12f ? localGazeDirection.normalized : lastDir;
            long nowMs = Utility.GetCurrentUnixMs();
            float dt = _lastEyeSpeedUnixMs > 0 ? (nowMs - _lastEyeSpeedUnixMs) / 1000.0f : Time.deltaTime;
            if (dt <= 0f) dt = Time.deltaTime;
            EyeAngularSpeed = Vector3.Angle(lastDir, curDir) / dt;
            _lastEyeSpeedUnixMs = nowMs;

            Quaternion headSpaceEyeDirectionChange = Quaternion.Inverse(_lastHeadSpaceEyeDirection) * headSpaceEyeDirection;
            EyeDirectionChangeAngle = headSpaceEyeDirectionChange.eulerAngles;
            // Normalize the data to prevent angle jumps
            while (EyeDirectionChangeAngle.y > 180f) EyeDirectionChangeAngle.y -= 360f;
            while (EyeDirectionChangeAngle.y < -180f) EyeDirectionChangeAngle.y += 360f;
            while (EyeDirectionChangeAngle.x > 180f) EyeDirectionChangeAngle.x -= 360f;
            while (EyeDirectionChangeAngle.x < -180f) EyeDirectionChangeAngle.x += 360f;

            _lastHeadSpaceEyeDirection = headSpaceEyeDirection;
        }
        else
        {
            // Fallback when data retrieval fails
            if (!loggedGazeFailOnce)
            {
                Debug.LogWarning("[EyeTrack] GetCombineEyeGazePoint/Vector 返回 false，眼动数据获取失败（此后眼动角速度保持 0）");
                loggedGazeFailOnce = true;
            }
            origin = MainCamera.position;
            direction = MainCamera.rotation;
        }
    }

    private Quaternion ConvertWorldRotationToLocal(Quaternion worldRotation, Matrix4x4 localTransform)
    {
        Matrix4x4 worldToLocalMatrix = localTransform.inverse;
        
        Matrix4x4 worldRotationMatrix = Matrix4x4.TRS(Vector3.zero, worldRotation, Vector3.one);
        Matrix4x4 localRotationMatrix = worldToLocalMatrix * worldRotationMatrix;
        Quaternion localRotation =
            Quaternion.LookRotation(localRotationMatrix.GetColumn(2),
                localRotationMatrix.GetColumn(1));

        return localRotation;
    }

    public RelativePosition GetRelativePosition(Vector3 pointWorldPosition, out Vector2 offsetFromCenter)
    {
        ResolveCameraIfNeeded();

        float w = XRSettings.eyeTextureWidth;
        float h = XRSettings.eyeTextureHeight;
        w = Screen.width;
        h = Screen.height;
        float ar = w / h;
        
        Vector3 pointScreenPosition = camera.WorldToScreenPoint(pointWorldPosition);

        Vector3 viewPortPos = camera.WorldToViewportPoint(pointWorldPosition, Camera.MonoOrStereoscopicEye.Left);
        
        Vector3  screenCenter = new Vector3(0.5f, 0.5f, 0.0f);
        offsetFromCenter = pointScreenPosition - screenCenter;
        offsetFromCenter = viewPortPos - screenCenter;
        // offsetFromCenter = viewPortPos;
        
        float radiusX = w / 6f;
        //float radiusY = h / 6f;

        float radiusY_Top = 0.08f;    // Looking upward, a deviation of 8% is required to qualify as the "top."
        float radiusY_Bottom = 0.04f; // Looking down, a deviation of only 4% is considered a bottom.

        radiusX = 0.1f;

   
        if (Mathf.Abs(offsetFromCenter.x) <= radiusX && offsetFromCenter.y <= radiusY_Top&& offsetFromCenter.y >= -radiusY_Bottom)
        {
            SetEyeChangeStatusText("Center");
            return RelativePosition.Center;
        }
        else if (offsetFromCenter.x < -radiusX)
        {
            if (offsetFromCenter.y < -radiusY_Bottom)
            {
                SetEyeChangeStatusText("BottomLeft");
                return RelativePosition.BottomLeft;
            }
            else if (offsetFromCenter.y > radiusY_Top)
            {
                SetEyeChangeStatusText("TopLeft");
                return RelativePosition.TopLeft;
            }
            else
            {
                SetEyeChangeStatusText("Left");
                return RelativePosition.Left;
            }
        }
        else if (offsetFromCenter.x > radiusX)
        {
            if (offsetFromCenter.y < -radiusY_Bottom)
            {
                SetEyeChangeStatusText("BottomRight");
                return RelativePosition.BottomRight;
            }
            else if (offsetFromCenter.y > radiusY_Top)
            {
                SetEyeChangeStatusText("TopRight");
                return RelativePosition.TopRight;
            }
            else
            {
                SetEyeChangeStatusText("Right");
                return RelativePosition.Right;
            }
        }
        else
        {
            if (offsetFromCenter.y < -radiusY_Bottom)
            {
                SetEyeChangeStatusText("Bottom");
                return RelativePosition.Bottom;
            }
            else // (offsetFromCenter.y > radiusY_Top)
            {
                SetEyeChangeStatusText("Top");
                return RelativePosition.Top;
            }
        }

    }
    
}
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class TwoDCalibrationManager : MonoBehaviour
{
    public static TwoDCalibrationManager Instance { get; private set; }

    private string InfoTextContent => LanguageManager.Pick("请注视屏幕中的红球，观察小球变化", "Please gaze at the red ball and observe the changes.");
    [SerializeField] private float InfoDisplayDuration = 4f;
    [SerializeField] private List<TwoDCircleCalibration> circleCalibrationList;


    [FormerlySerializedAs("IsFinish")] [FormerlySerializedAs("isFinish")] public bool IsFinished = false;
    [FormerlySerializedAs("IsStared")] public bool IsStarted = false;

    private List<GazeTestData> dataList = new List<GazeTestData>();
    private int InTestStateCaliIndex = 0;

    // The "measured gaze angle vs target angle" pairs collected by the 9-point calibration, used for affine fitting
    private List<Vector2> measuredAngles = new List<Vector2>();
    private List<Vector2> targetAngles = new List<Vector2>();
    private void OnEnable()
    {
        int index = 0;
        foreach (var circleCal in circleCalibrationList)
        {
            circleCal.index = index++;
        }
    }

    public void StartSequenceCalibration()
    {
        IsStarted = true;
        measuredAngles.Clear();
        targetAngles.Clear();
        EyeTrackingManager.GazeCalibrationHoriz = new Vector3(0f, 1f, 0f); // Reset to no correction
        EyeTrackingManager.GazeCalibrationVert = new Vector3(0f, 0f, 1f);
        // Continuous text display + Chinese voice prompt (repeat every 10 seconds until the patient starts gazing at the ball)
        TextDisplayManager.Instance.ShowText(InfoTextContent);
        StartCoroutine(PromptWithVoiceUntilGaze());
        StartCoroutine(StartCalibrationAfterDuration(InfoDisplayDuration));
    }

    private IEnumerator PromptWithVoiceUntilGaze()
    {
        string speakText = InfoTextContent;

        while (!HasPatientStartedGazing())
        {
            if (VoicePromptManager.Instance != null)
                VoicePromptManager.Instance.Speak(speakText);

            yield return new WaitForSeconds(10f);
        }

        TextDisplayManager.Instance.HideText();
    }

    private bool HasPatientStartedGazing()
    {
        foreach (var circle in circleCalibrationList)
        {
            if (circle != null && circle.HasBeenFound)
                return true;
        }
        return false;
    }

    IEnumerator StartCalibrationAfterDuration(float duration)
    {
        yield return new WaitForSeconds(duration);
        circleCalibrationList[InTestStateCaliIndex].gameObject.SetActive(true);
    }

    public void SaveGazeTestParameters(GazeTestData data)
    {
        dataList.Add(data);
    }

    private void Awake()
    {
        Instance = this;
    }

    void Start()
    {
    }

    void Update()
    {
        
    }
    
    public void NotifyEndCalibration(int index)
    {
        // Demo mode: finish after a single ball, without running multiple ball rounds (experiment mode demoMode=false follows the original flow)
        if (TimelineManager.IsDemoModeActive)
        {
            EndAllCalibration();
            return;
        }

        InTestStateCaliIndex++;
        if (InTestStateCaliIndex >= circleCalibrationList.Count)
        {
            EndAllCalibration();
        }
        else
        {
            circleCalibrationList[InTestStateCaliIndex].gameObject.SetActive(true);
        }
    }

    private void EndAllCalibration()
    {
        FitCalibration();
        StartCoroutine(ShowVerificationBall());
    }

    /// <summary>After calibration completes, show a verification ball so the doctor can observe via the Observer video whether the gaze crosshair lands on the ball.</summary>
    private IEnumerator ShowVerificationBall()
    {
        int vi = Mathf.Clamp(circleCalibrationList.Count / 2, 0, circleCalibrationList.Count - 1);
        TwoDCircleCalibration verify = circleCalibrationList[vi];
        if (verify != null)
        {
            verify.isVerification = true;
            verify.ResetCalibration();
            verify.gameObject.SetActive(true);
        }

        yield return new WaitForSeconds(5f); // Display for 5 seconds for observation

        if (verify != null)
        {
            verify.isVerification = false;
            verify.gameObject.SetActive(false);
        }
        IsFinished = true;
    }

    /// <summary>Record a single calibration point: measured gaze angle vs target angle (in degrees).</summary>
    public void RecordCalibrationPoint(Vector2 measured, Vector2 target)
    {
        measuredAngles.Add(measured);
        targetAngles.Add(target);
        Debug.Log($"[校准] 第{measuredAngles.Count}点 测量=({measured.x:F2}°, {measured.y:F2}°)  目标=({target.x:F2}°, {target.y:F2}°)");
    }

    /// <summary>Use the 9 points to do an affine least-squares fit: targetHoriz = a0+a1*mH+a2*mV, targetVert = b0+b1*mH+b2*mV.</summary>
    private void FitCalibration()
    {
        if (measuredAngles.Count < 3)
        {
            Debug.LogWarning("[校准] 采样点不足，跳过仿射拟合");
            return;
        }

        Vector3 h = FitLinear(measuredAngles, targetAngles, true);
        Vector3 v = FitLinear(measuredAngles, targetAngles, false);

        EyeTrackingManager.GazeCalibrationHoriz = h;
        EyeTrackingManager.GazeCalibrationVert = v;
        Debug.Log($"[校准] 仿射拟合完成（{measuredAngles.Count} 点）：水平系数=({h.x:F4}, {h.y:F4}, {h.z:F4}) 垂直系数=({v.x:F4}, {v.y:F4}, {v.z:F4})");

        ComputeAndReportResidual();
    }

    /// <summary>Compute the residual error (in degrees) after correction: use the correction coefficients to map the measured angle back to the target angle, then take the distance to the true target angle.</summary>
    private void ComputeAndReportResidual()
    {
        if (measuredAngles.Count == 0) return;

        float sum = 0f, max = 0f;
        for (int i = 0; i < measuredAngles.Count; i++)
        {
            Vector2 m = measuredAngles[i], t = targetAngles[i];
            Vector2 corrected = ApplyCalibrationCorrection(m);
            float err = Vector2.Distance(corrected, t);
            sum += err;
            if (err > max) max = err;
        }

        float mean = sum / measuredAngles.Count;
        Debug.Log($"[校准] 校正后残差误差：均值={mean:F2}° 最大={max:F2}°");

        // Pass line: mean > 2° or max > 4° is judged as poor calibration quality (adjustable)
        if (mean > 2.0f || max > 4.0f)
        {
            Debug.LogWarning($"[校准] ⚠️ 校准误差过大（均值 {mean:F2}° / 最大 {max:F2}°），建议重新校准！");
        }
    }

    /// <summary>Use the affine coefficients to correct the measured angle to the target angle (consistent with EyeTrackingManager.ApplyGazeCalibration).</summary>
    private static Vector2 ApplyCalibrationCorrection(Vector2 m)
    {
        float cH = EyeTrackingManager.GazeCalibrationHoriz.x + EyeTrackingManager.GazeCalibrationHoriz.y * m.x + EyeTrackingManager.GazeCalibrationHoriz.z * m.y;
        float cV = EyeTrackingManager.GazeCalibrationVert.x + EyeTrackingManager.GazeCalibrationVert.y * m.x + EyeTrackingManager.GazeCalibrationVert.z * m.y;
        return new Vector2(cH, cV);
    }

    /// <summary>3-parameter linear least squares: y = c0 + c1*x1 + c2*x2 (x1=horizontal angle, x2=vertical angle).</summary>
    private static Vector3 FitLinear(List<Vector2> x, List<Vector2> y, bool horiz)
    {
        int n = x.Count;
        double s1 = 0, s2 = 0, sy = 0, s11 = 0, s12 = 0, s22 = 0, s1y = 0, s2y = 0;
        for (int i = 0; i < n; i++)
        {
            double x1 = x[i].x, x2 = x[i].y;
            double yy = horiz ? y[i].x : y[i].y;
            s1 += x1; s2 += x2; sy += yy;
            s11 += x1 * x1; s12 += x1 * x2; s22 += x2 * x2;
            s1y += x1 * yy; s2y += x2 * yy;
        }

        // Normal equations [n, s1, s2; s1, s11, s12; s2, s12, s22] [c0;c1;c2] = [sy; s1y; s2y]
        double[,] A = { { n, s1, s2 }, { s1, s11, s12 }, { s2, s12, s22 } };
        double[] b = { sy, s1y, s2y };
        double[] c = Solve3x3(A, b);
        return new Vector3((float)c[0], (float)c[1], (float)c[2]);
    }

    /// <summary>Solve the 3x3 linear system A*c=b via Gaussian elimination.</summary>
    private static double[] Solve3x3(double[,] A, double[] b)
    {
        int n = 3;
        double[,] M = new double[n, n + 1];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++) M[i, j] = A[i, j];
            M[i, n] = b[i];
        }

        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            for (int i = k + 1; i < n; i++)
                if (Math.Abs(M[i, k]) > Math.Abs(M[pivot, k])) pivot = i;
            if (pivot != k)
                for (int j = 0; j <= n; j++) { double t = M[k, j]; M[k, j] = M[pivot, j]; M[pivot, j] = t; }

            double d = M[k, k];
            if (Math.Abs(d) < 1e-12) continue;
            for (int j = k; j <= n; j++) M[k, j] /= d;
            for (int i = 0; i < n; i++)
            {
                if (i == k) continue;
                double f = M[i, k];
                for (int j = k; j <= n; j++) M[i, j] -= f * M[k, j];
            }
        }

        return new double[] { M[0, n], M[1, n], M[2, n] };
    }

    /// <summary>Cleanup when the doctor stops/skips: stop coroutines, hide all balls, reset state.</summary>
    public void StopCalibration()
    {
        StopAllCoroutines();
        foreach (var circle in circleCalibrationList)
        {
            if (circle != null)
            {
                circle.ResetCalibration();   // Reset the ball's internal state (progress / already-gazed flag, etc.) to ensure a fresh start
                circle.gameObject.SetActive(false);
            }
        }
        InTestStateCaliIndex = 0;
        measuredAngles.Clear();
        targetAngles.Clear();
        EyeTrackingManager.GazeCalibrationHoriz = new Vector3(0f, 1f, 0f);
        EyeTrackingManager.GazeCalibrationVert = new Vector3(0f, 0f, 1f);
        IsStarted = false;
        IsFinished = false;
        if (TextDisplayManager.Instance != null)
            TextDisplayManager.Instance.HideText();
    }
    
    
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ball spawning and management: spawns N balls, updates their positions and boundary bounces in Update,
/// and provides target-ball selection and flicker control.
/// Positions are based on the HMD camera reference frame at experiment start; the spawn area is fixed in world space and does not move with the head.
/// </summary>
public class BallSpawner : MonoBehaviour
{
    [Header("球体")]
    [SerializeField] private GameObject ballPrefab;
    [SerializeField] private int ballCount = 25;
    [SerializeField] private float ballSpeed = 0.3f;
    [SerializeField] private Transform ballsParent;

    [Header("干扰球分布深度（米）")]
    [SerializeField] private float distractorDepthMin = 0.80f;
    [SerializeField] private float distractorDepthMax = 1.50f;

    [Header("颜色（等亮度六色）")]
    [SerializeField] private Color[] ballColors = new Color[]
    {
        new Color(1f, 0f, 0f),     // red
        new Color(0f, 1f, 0f),     // green
        new Color(0f, 0f, 1f),     // blue
        new Color(1f, 1f, 0f),     // yellow
        new Color(0f, 1f, 1f),     // cyan
        new Color(1f, 0f, 1f),     // magenta
    };

    private readonly List<Ball> balls = new List<Ball>();
    private Ball targetBall;
    private DepthPlaneManager depthPlaneManager;
    private Bounds movementBounds;
    private bool movementEnabled = false;

    public Ball TargetBall => targetBall;
    public int BallCount => balls.Count;
    public Bounds MovementBounds => movementBounds;

    private void Awake()
    {
        depthPlaneManager = GetComponent<DepthPlaneManager>();
        if (depthPlaneManager == null)
            depthPlaneManager = FindObjectOfType<DepthPlaneManager>();
    }

    /// <summary>Spawns all balls, selects one as the target ball, and sets its depth to the given depth.</summary>
    public void SpawnBalls(float targetDepth)
    {
        ClearBalls();

        Transform cam = DepthPlaneManager.ResolveCamera();
        Vector3 camPos = cam != null ? cam.position : Vector3.zero;
        Vector3 fwd = cam != null ? cam.forward : Vector3.forward;

        float halfAngle = depthPlaneManager != null ? depthPlaneManager.HorizontalHalfAngleDeg : 70f;
        float vertRange = depthPlaneManager != null ? depthPlaneManager.VerticalHalfRange : 0.3f;

        // Bounding box: center = camPos + fwd * mean depth; half-extents x = max depth * tan(half angle), y = vertRange, z = depth range / 2
        float midDepth = (distractorDepthMin + distractorDepthMax) * 0.5f;
        float depthHalf = (distractorDepthMax - distractorDepthMin) * 0.5f;
        Vector3 center = camPos + fwd * midDepth;
        Vector3 halfExtents = new Vector3(
            distractorDepthMax * Mathf.Tan(halfAngle * Mathf.Deg2Rad),
            vertRange,
            depthHalf);
        movementBounds = new Bounds(center, halfExtents * 2f);

        for (int i = 0; i < ballCount; i++)
        {
            GameObject go = ballPrefab != null
                ? Instantiate(ballPrefab, ballsParent)
                : CreateFallbackBall();
            if (go == null) continue;

            Ball ball = go.GetComponent<Ball>();
            if (ball == null) ball = go.AddComponent<Ball>();

            float depth = Random.Range(distractorDepthMin, distractorDepthMax);
            Vector3 pos = depthPlaneManager != null
                ? depthPlaneManager.GetRandomPositionOnPlane(depth)
                : FanPosition(camPos, fwd, depth, halfAngle, vertRange);

            go.transform.position = pos;

            Color color = ballColors.Length > 0 ? ballColors[Random.Range(0, ballColors.Length)] : Color.white;
            Vector3 dir = Random.insideUnitSphere;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.right;
            dir.Normalize();

            ball.Initialize(i, color, dir, ballSpeed);
            balls.Add(ball);
        }

        // Pick a target ball and place it exactly on the given depth plane (marks identity only, no flicker)
        int targetIndex = Random.Range(0, balls.Count);
        targetBall = balls[targetIndex];
        Vector3 targetPos = depthPlaneManager != null
            ? depthPlaneManager.GetRandomPositionOnPlane(targetDepth)
            : FanPosition(camPos, fwd, targetDepth, halfAngle, vertRange);
        targetBall.transform.position = targetPos;
        targetBall.SetAsTarget(true);

        Debug.Log($"[BallSpawner] 生成 {balls.Count} 个球，目标球 ID={targetBall.Id}，目标深度={targetDepth:F2}m");
    }

    private void ClearBalls()
    {
        foreach (var b in balls)
        {
            if (b != null) Destroy(b.gameObject);
        }
        balls.Clear();
        targetBall = null;
    }

    /// <summary>Toggles ball movement (on in PureGaze/HandEye phases, off in Fixation/Capture/test/Rest phases).</summary>
    public void SetMovementEnabled(bool on)
    {
        movementEnabled = on;
    }

    /// <summary>Stops all ball movement (zeroes speeds and disables movement).</summary>
    public void StopAllMovement()
    {
        movementEnabled = false;
        foreach (var b in balls)
        {
            if (b != null) b.Stop();
        }
    }

    /// <summary>Shows/hides all balls (hidden during memory prompt / memory test to avoid occluding the UI).</summary>
    public void SetBallsVisible(bool visible)
    {
        foreach (var b in balls)
        {
            if (b != null) b.SetVisible(visible);
        }
    }

    /// <summary>Shows/hides only the distractor balls (the target ball stays visible, preserving the target cue during the memory phase so it does not need to be found again in the hand-eye phase).</summary>
    public void SetDistractorsVisible(bool visible)
    {
        foreach (var b in balls)
        {
            if (b != null && b != targetBall) b.SetVisible(visible);
        }
    }

    private void Update()
    {
        if (movementEnabled)
            UpdateBalls(Time.deltaTime);
    }

    /// <summary>Updates all ball positions centrally and handles boundary bounces.</summary>
    public void UpdateBalls(float deltaTime)
    {
        foreach (var b in balls)
        {
            if (b != null) b.Move(deltaTime, movementBounds);
        }
    }

    public void SetTargetBall(Ball ball) { targetBall = ball; }
    public Ball GetTargetBall() { return targetBall; }

    public Ball GetBall(int index)
    {
        if (index < 0 || index >= balls.Count) return null;
        return balls[index];
    }

    /// <summary>Returns a non-target ball (used to pick a distractor for the anti-saccade test).</summary>
    public Ball GetRandomDistractorBall()
    {
        foreach (var b in balls)
            if (b != null && b != targetBall) return b;
        return null;
    }

    private static Vector3 FanPosition(Vector3 camPos, Vector3 fwd, float depth, float halfAngle, float vertRange)
    {
        float angleDeg = Random.Range(-halfAngle, halfAngle);
        float horizontalOffset = depth * Mathf.Tan(angleDeg * Mathf.Deg2Rad);
        float verticalOffset = Random.Range(-vertRange, vertRange);
        return camPos + fwd * depth + Vector3.Cross(fwd, Vector3.up).normalized * horizontalOffset + Vector3.up * verticalOffset;
    }

    private GameObject CreateFallbackBall()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.transform.localScale = Vector3.one * 0.03f;
        if (ballsParent != null) go.transform.SetParent(ballsParent);
        return go;
    }
}

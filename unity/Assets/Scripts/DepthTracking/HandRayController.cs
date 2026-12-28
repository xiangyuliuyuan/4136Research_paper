using UnityEngine;

/// <summary>
/// Hand ray controller: shows the right-controller ray during the hand-eye coordination phase, computes the perpendicular distance from the ray to the target ball center each frame,
/// accumulates it to compute RMS, and records a HandRayDataPoint every frame.
/// </summary>
public class HandRayController : MonoBehaviour
{
    [Header("引用")]
    [SerializeField] private Transform handAnchor;     // Right controller (connected by the generator, falling back to a name lookup at runtime)
    [SerializeField] private LineRenderer rayVisual;   // Ray visualization
    [SerializeField] private BallSpawner ballSpawner;
    [SerializeField] private float maxRayLength = 3f;

    private bool rayActive = false;
    private float distSqrSum = 0f;
    private int distCount = 0;

    public bool IsRayActive => rayActive;

    public void EnableRay()
    {
        rayActive = true;
        distSqrSum = 0f;
        distCount = 0;
        if (rayVisual != null) rayVisual.enabled = true;
    }

    public void DisableRay()
    {
        rayActive = false;
        if (rayVisual != null) rayVisual.enabled = false;
    }

    /// <summary>Current hand-tracking error RMS (meters).</summary>
    public float GetRMSError()
    {
        return distCount > 0 ? Mathf.Sqrt(distSqrSum / distCount) : 0f;
    }

    private void Awake()
    {
        if (ballSpawner == null) ballSpawner = FindObjectOfType<BallSpawner>();
    }

    private void Update()
    {
        if (!rayActive) return;

        if (handAnchor == null)
        {
            handAnchor = ResolveRightController();
            if (handAnchor == null) return;
        }

        Vector3 origin = handAnchor.position;
        Vector3 dir = handAnchor.forward.normalized;

        if (rayVisual != null)
        {
            rayVisual.SetPosition(0, origin);
            rayVisual.SetPosition(1, origin + dir * maxRayLength);
        }

        Ball target = ballSpawner != null ? ballSpawner.GetTargetBall() : null;
        if (target != null)
        {
            float dist = Utility.DistancePointToRay(target.transform.position, origin, dir);
            distSqrSum += dist * dist;
            distCount++;

            if (DataStorageManager.Instance != null)
            {
                DataStorageManager.Instance.RecordHandRayDataPoint(new DataStorageManager.HandRayDataPoint
                {
                    timestamp = Time.unscaledTime,
                    rayOrigin = origin,
                    rayDirection = dir,
                    distanceToTarget = dist,
                });
            }
        }
    }

    private Transform ResolveRightController()
    {
        // Under XR Origin the right controller is usually named "Right Controller"
        var found = GameObject.Find("Right Controller");
        return found != null ? found.transform : null;
    }
}

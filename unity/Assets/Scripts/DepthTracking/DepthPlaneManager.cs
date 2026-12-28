using UnityEngine;

/// <summary>
/// Depth plane manager: manages the three target depth planes (0.90/1.15/1.40 m).
/// The three-plane concept comes from the 30/38/46 cm setup in Yang 2026 (a near-body reaching task); this project's ray-tracking task uses farther distances instead.
/// Provides random positions within a fan relative to the HMD camera reference frame.
/// Formula: world = camPos + camForward*depth + camRight*(depth*tan(angle)) + camUp*vertical.
/// </summary>
public class DepthPlaneManager : MonoBehaviour
{
    [Header("三个目标深度平面（米）")]
    [SerializeField] private float[] depthPlanes = { 0.90f, 1.15f, 1.40f };

    [Header("扇形几何")]
    [Tooltip("水平半角（度），总扇形 60°，眼珠舒适范围内固定头可看全")]
    [SerializeField] private float horizontalHalfAngleDeg = 30f;
    [Tooltip("垂直范围（米），±0.3")]
    [SerializeField] private float verticalHalfRange = 0.3f;

    public float HorizontalHalfAngleDeg => horizontalHalfAngleDeg;
    public float VerticalHalfRange => verticalHalfRange;
    public float[] DepthPlanes => depthPlanes;

    /// <summary>Randomly returns one of the three target depths (meters).</summary>
    public float GetRandomDepth()
    {
        if (depthPlanes == null || depthPlanes.Length == 0) return 0.30f;
        return depthPlanes[Random.Range(0, depthPlanes.Length)];
    }

    /// <summary>
    /// Returns a random world coordinate on the given depth plane, inside the fan relative to the HMD camera.
    /// </summary>
    public Vector3 GetRandomPositionOnPlane(float depth)
    {
        Transform cam = ResolveCamera();
        Vector3 camPos = cam != null ? cam.position : Vector3.zero;
        Vector3 fwd = cam != null ? cam.forward : Vector3.forward;
        Vector3 right = cam != null ? cam.right : Vector3.right;
        Vector3 up = cam != null ? cam.up : Vector3.up;

        float angleDeg = Random.Range(-horizontalHalfAngleDeg, horizontalHalfAngleDeg);
        float horizontalOffset = depth * Mathf.Tan(angleDeg * Mathf.Deg2Rad);
        float verticalOffset = Random.Range(-verticalHalfRange, verticalHalfRange);

        return camPos + fwd * depth + right * horizontalOffset + up * verticalOffset;
    }

    /// <summary>Resolves the main camera (Camera.main first, falling back to the first enabled camera).</summary>
    public static Transform ResolveCamera()
    {
        if (Camera.main != null) return Camera.main.transform;
        foreach (var c in Camera.allCameras)
            if (c != null && c.enabled) return c.transform;
        return null;
    }
}

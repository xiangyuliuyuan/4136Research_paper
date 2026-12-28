using UnityEngine;

/// <summary>
/// A single ball: identity, movement direction, speed, base color, material reference, and whether it is the target.
/// Position updates are driven centrally by BallSpawner's Move calls (the transform is changed directly, without physics).
/// The target ball / anti-saccade distractor flicker by sinusoidally adjusting material brightness (0.3–1.0) at a configurable frequency (default 4 Hz); the frequency is set to 4/7 Hz per phase by CoreTaskManager.
/// </summary>
public class Ball : MonoBehaviour
{
    public int Id { get; private set; }
    public bool IsTarget { get; private set; }

    private float flickerFrequencyHz = 4f;   // Default 4 Hz; CoreTaskManager sets it to 4/7 Hz per phase
    private const float FlickerMinBrightness = 0.3f;
    private const float FlickerMaxBrightness = 1.0f;

    private Vector3 moveDirection = Vector3.forward;
    private float speed = 0f;
    private Color baseColor = Color.white;
    private Renderer cachedRenderer;
    private Material materialInstance; // Independent material instance per ball, to avoid polluting the shared material
    private bool flickerEnabled = false;

    public void Initialize(int id, Color color, Vector3 direction, float moveSpeed)
    {
        Id = id;
        baseColor = color;
        moveDirection = direction.normalized;
        speed = moveSpeed;

        cachedRenderer = GetComponent<Renderer>();
        if (cachedRenderer != null)
        {
            materialInstance = cachedRenderer.material;
            SetMaterialColor(materialInstance, baseColor);
        }

        IsTarget = false;
        flickerEnabled = false;
    }

    /// <summary>Only marks the target identity (does not start flicker; flicker is controlled by SetFlicker).</summary>
    public void SetAsTarget(bool target)
    {
        IsTarget = target;
    }

    /// <summary>Enables/disables 4 Hz flicker (used for the target ball in the capture phase and the anti-saccade distractor in the test phase).</summary>
    public void SetFlicker(bool on)
    {
        flickerEnabled = on;
        if (!on && materialInstance != null)
            SetMaterialColor(materialInstance, baseColor);
    }

    /// <summary>Sets the flicker frequency (Hz). Per Yang 2026 modality specificity: 4 Hz for gaze, 7 Hz for hand-eye coordination.</summary>
    public void SetFlickerFrequency(float hz) { flickerFrequencyHz = Mathf.Max(0.1f, hz); }

    /// <summary>Moves and handles boundary bounces. bounds is a world-space AABB.</summary>
    public void Move(float deltaTime, Bounds bounds)
    {
        if (speed <= 0f) return;

        Vector3 dir = moveDirection;
        Vector3 next = transform.position + dir * speed * deltaTime;
        if (next.x < bounds.min.x || next.x > bounds.max.x) dir.x = -dir.x;
        if (next.y < bounds.min.y || next.y > bounds.max.y) dir.y = -dir.y;
        if (next.z < bounds.min.z || next.z > bounds.max.z) dir.z = -dir.z;

        moveDirection = dir;
        transform.position += moveDirection * speed * deltaTime;
    }

    public void SetSpeed(float s) { speed = s; }
    public void Stop() { speed = 0f; }

    /// <summary>Shows/hides the ball renderer (hidden during memory prompt / memory test to avoid occluding the central shape).</summary>
    public void SetVisible(bool visible)
    {
        if (cachedRenderer != null) cachedRenderer.enabled = visible;
    }

    private void Update()
    {
        if (flickerEnabled && materialInstance != null)
        {
            float t = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * flickerFrequencyHz * Time.unscaledTime);
            float brightness = Mathf.Lerp(FlickerMinBrightness, FlickerMaxBrightness, t);
            SetMaterialColor(materialInstance, baseColor * brightness);
        }
    }

    private static void SetMaterialColor(Material m, Color c)
    {
        if (m == null) return;
        // URP uses _BaseColor and the built-in pipeline uses _Color; set both for compatibility
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }
}

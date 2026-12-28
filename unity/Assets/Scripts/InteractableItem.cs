using UnityEngine;
using UnityEngine.XR;

public class InteractableItem : MonoBehaviour
{
    [Header("基础设置")]
    [Tooltip("稳定实验ID，例如 Target_A_Apple")]
    public string itemId = "Target_A";

    [Tooltip("A/B/C/D")]
    public string zoneId = "A";

    [Tooltip("显示名称，例如：红色苹果")]
    public string itemName;

    [Tooltip("PICO头显的Main Camera；未绑定时会自动尝试 Camera.main")]
    public Transform playerCamera;

    [Header("距离阈值")]
    [Tooltip("距离目标小于等于该值时显示绿色闪烁高亮")]
    public float highlightDistance = 3f;

    [Tooltip("距离目标小于等于该值时显示按A提示，并允许拾取")]
    public float interactDistance = 1f;

    [Header("视觉与UI反馈")]
    public GameObject highlightOutline;
    public GameObject promptUI;

    [Header("呼吸灯设置")]
    public float pulseSpeed = 3f;
    public float minAlpha = 0.1f;
    public float maxAlpha = 0.6f;

    private bool isCollected;
    private bool lastAButtonState;
    private bool lastHighlightState;
    private bool lastPromptState;

    private Material[] outlineMaterials;
    private Color outlineColor;

    private void Start()
    {
        if (playerCamera == null && Camera.main != null)
        {
            playerCamera = Camera.main.transform;
        }

        if (highlightOutline != null)
        {
            highlightOutline.SetActive(false);

            Renderer[] renderers =
                highlightOutline.GetComponentsInChildren<Renderer>(true);

            if (renderers.Length > 0)
            {
                outlineMaterials = new Material[renderers.Length];

                for (int i = 0; i < renderers.Length; i++)
                {
                    outlineMaterials[i] = renderers[i].material;
                }

                outlineColor = outlineMaterials[0].HasProperty("_BaseColor")
                    ? outlineMaterials[0].GetColor("_BaseColor")
                    : outlineMaterials[0].color;
            }
        }

        if (promptUI != null)
            promptUI.SetActive(false);
    }

    private void Update()
    {
        bool aButtonDown = ReadAButtonDown();

        if (isCollected)
            return;

        if (playerCamera == null)
        {
            Debug.LogWarning($"{name}: playerCamera is not assigned.");
            return;
        }

        // Pure distance-based determination: the distance from the headset's Main Camera to the origin of the current target GameObject.
        float distance = Vector3.Distance(
            playerCamera.position,
            transform.position);

        // <= 3m: highlight.
        bool shouldHighlight = distance <= highlightDistance;

        // <= 1m: Display the prompt and allow pickup by pressing A.
        bool canInteract = distance <= interactDistance;

        if (shouldHighlight)
            UpdateBreathingLight();

        if (highlightOutline != null)
            highlightOutline.SetActive(shouldHighlight);

        if (promptUI != null)
        {
            promptUI.SetActive(canInteract);

            if (canInteract)
            {
                promptUI.transform.LookAt(playerCamera);
                promptUI.transform.Rotate(0f, 180f, 0f);
            }
        }

        // Retain the eye-tracking/interaction event logs for Scene 4.
        ReportStateTransitions(
            distance,
            shouldHighlight,
            canInteract);

        // Picking up is permitted only if both conditions are met: distance ≤ 1m AND the 'A' key is newly pressed in the current frame.
        if (canInteract && aButtonDown)
        {
            TryCollect(distance);
        }
    }

    private void ReportStateTransitions(
        float distance,
        bool highlightState,
        bool promptState)
    {
        if (highlightState != lastHighlightState)
        {
            SupermarketEyeTracker.Instance?.LogInteractionEvent(
                highlightState ? "HighlightEnter" : "HighlightExit",
                itemId,
                itemName,
                zoneId,
                distance);

            lastHighlightState = highlightState;
        }

        if (promptState != lastPromptState)
        {
            SupermarketEyeTracker.Instance?.LogInteractionEvent(
                promptState ? "PromptEnter" : "PromptExit",
                itemId,
                itemName,
                zoneId,
                distance);

            lastPromptState = promptState;
        }
    }

    private void UpdateBreathingLight()
    {
        if (outlineMaterials == null || outlineMaterials.Length == 0)
            return;

        float wave = (Mathf.Sin(Time.time * pulseSpeed) + 1f) / 2f;
        float currentAlpha = Mathf.Lerp(minAlpha, maxAlpha, wave);

        outlineColor.a = currentAlpha;

        foreach (Material mat in outlineMaterials)
        {
            if (mat == null)
                continue;

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", outlineColor);
            else
                mat.color = outlineColor;
        }
    }

    private bool ReadAButtonDown()
    {
        bool pressed = false;

        InputDevice rightHand =
            InputDevices.GetDeviceAtXRNode(XRNode.RightHand);

        if (rightHand.isValid &&
            rightHand.TryGetFeatureValue(
                CommonUsages.primaryButton,
                out bool aBtn))
        {
            pressed = aBtn;
        }

        bool down = pressed && !lastAButtonState;
        lastAButtonState = pressed;

        return down;
    }

    private void TryCollect(float distance)
    {
        if (SupermarketManager.Instance == null)
        {
            Debug.LogError(
                $"{name}: SupermarketManager.Instance is null.");
            return;
        }

        bool accepted =
            SupermarketManager.Instance.TryCollectItem(this, distance);

        if (!accepted)
            return;

        isCollected = true;

        if (highlightOutline != null)
            highlightOutline.SetActive(false);

        if (promptUI != null)
            promptUI.SetActive(false);

        gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        
        if (outlineMaterials == null)
            return;

        foreach (Material mat in outlineMaterials)
        {
            if (mat != null)
                Destroy(mat);
        }
    }
}
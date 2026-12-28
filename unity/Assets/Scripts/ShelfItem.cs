using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A single item icon on the 2D shelf.
/// Handles: showing the item name/icon, detecting controller pointer hover, accumulating dwell time, triggering selection when the dwell threshold is reached,
/// and firing a callback the moment the pointer enters (for timestamping).
/// </summary>
public class ShelfItem : MonoBehaviour
{
    [SerializeField] private Image itemImage;           // Item icon (optional)
    [SerializeField] private TextMeshProUGUI nameText;  // Item name (optional)
    [SerializeField] private Image highlightImage;      // Selection progress ring (optional, fillAmount 0~1)

    [HideInInspector] public string itemName = "";      // Item name, e.g. "Apple"
    [HideInInspector] public int gridIndex = 0;         // 0~14

    public bool IsTarget { get; private set; }          // Whether this is the current trial's target
    public bool IsSelected { get; private set; }        // Whether it has been selected
    public bool PointerHovering { get; private set; }   // Whether the controller pointer is hovering over it

    private float dwellTimer = 0f;

    // Event callbacks
    public Action<ShelfItem> OnPointerEnter;   // Fired the moment the pointer enters (for timestamping)
    public Action<ShelfItem> OnSelected;       // Fired when the dwell threshold is reached and the item is selected

    public void SetItem(string name, Sprite icon)
    {
        itemName = name;
        if (itemImage != null) itemImage.sprite = icon;
        if (nameText != null) nameText.text = name;
        ResetState();
    }

    public void SetAsTarget(bool target)
    {
        IsTarget = target;
    }

    /// <summary>Sets the pointer hover state; fires OnPointerEnter the moment the pointer enters.</summary>
    public void SetPointerHover(bool hovering)
    {
        if (hovering && !PointerHovering)
        {
            OnPointerEnter?.Invoke(this);
        }
        PointerHovering = hovering;

        // Visual feedback: the icon turns yellow while hovering, making it easy to confirm whether the ray hits
        if (itemImage != null)
            itemImage.color = hovering ? new Color(1f, 0.85f, 0.3f) : Color.white;
    }

    /// <summary>Called every frame: accumulates dwell time while hovering, and selects once the threshold is reached.</summary>
    public void TickDwell(float deltaTime, float requiredDuration)
    {
        if (!PointerHovering || IsSelected || !IsTarget)
        {
            dwellTimer = 0f;
            if (highlightImage != null) highlightImage.fillAmount = 0f;
            return;
        }

        dwellTimer += deltaTime;
        if (highlightImage != null)
            highlightImage.fillAmount = Mathf.Clamp01(dwellTimer / requiredDuration);

        if (dwellTimer >= requiredDuration)
        {
            IsSelected = true;
            if (highlightImage != null) highlightImage.fillAmount = 1f;
            OnSelected?.Invoke(this);
        }
    }

    /// <summary>Hides a collected item: only the visuals are hidden and the object stays active, to avoid GridLayoutGroup re-layout shifting the other icons.</summary>
    public void HideVisual()
    {
        if (itemImage != null) itemImage.enabled = false;
        if (nameText != null) nameText.enabled = false;
        if (highlightImage != null) highlightImage.enabled = false;
        var col = GetComponent<Collider>();
        if (col != null) col.enabled = false;
    }

    public void ResetState()
    {
        IsTarget = false;
        IsSelected = false;
        PointerHovering = false;
        dwellTimer = 0f;
        if (highlightImage != null) highlightImage.fillAmount = 0f;
    }
}

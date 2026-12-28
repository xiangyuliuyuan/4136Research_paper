using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Scene 5 search-judgment button: UI Image + BoxCollider (for controller ray hits) + locks with a color change after being clicked.
/// Records which result entry the button belongs to (entryIndex), whether it is Relevant or Not Relevant, and whether it is Submit.
/// Note: image/original color are lazily fetched + serialized to avoid runtime null fields causing no color change.
/// </summary>
public class SearchButton : MonoBehaviour
{
    public int entryIndex = -1;   // 0~9 maps to a result entry, -1 means Submit
    public bool isRelevant = false; // valid when entryIndex >= 0
    public bool isSubmit = false;

    [SerializeField] private Color originalColor = Color.white;
    [SerializeField] private bool judged = false;

    private Image image;

    private Image CachedImage
    {
        get
        {
            if (image == null) image = GetComponent<Image>();
            return image;
        }
    }

    public void Init(Color color)
    {
        originalColor = color;
        var img = CachedImage;
        if (img != null) img.color = color;
    }

    /// <summary>Highlight on ray hover (only when not yet judged), restore the original color when leaving.</summary>
    public void SetHover(bool hovered)
    {
        var img = CachedImage;
        if (img == null || judged) return;
        img.color = hovered ? Color.Lerp(originalColor, Color.white, 0.5f) : originalColor;
    }

    /// <summary>After judging, turn green (relevant) / red (not relevant) and lock against further hover.</summary>
    public void SetJudgedColor(bool relevant)
    {
        var img = CachedImage;
        if (img == null) return;
        judged = true;
        img.color = relevant
            ? new Color(0.18f, 0.68f, 0.30f)
            : new Color(0.82f, 0.24f, 0.20f);
    }

    /// <summary>Reset the button before the next query: unlock and restore the original color.</summary>
    public void Reset()
    {
        judged = false;
        var img = CachedImage;
        if (img != null) img.color = originalColor;
    }
}

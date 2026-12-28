using UnityEngine;

/// <summary>
/// A single book on the shelf (a physical slot): a thin box body (BoxCollider for controller ray hits).
/// The spine title text is maintained centrally by BookSearchTaskManager (a TextMeshProUGUI on a world-space Canvas);
/// this component only handles the body color / pointer hover highlight / metadata.
/// The body and collider are created by BookSearchSceneBuilder, which attaches this component.
/// </summary>
public class BookItem : MonoBehaviour
{
    [HideInInspector] public string bookID = "";    // Currently assigned book ID, e.g. "B01"
    [HideInInspector] public string title = "";     // Currently assigned book title
    [HideInInspector] public int gridRow = 0;       // Book cell row (1-based, fixed physical slot)
    [HideInInspector] public int gridCol = 0;       // Book cell column (1-based, fixed physical slot)

    public bool IsTarget { get; private set; }
    public bool PointerHovering { get; private set; }

    private Renderer bodyRenderer;
    private Color originalColor;
    private Material cachedMaterial;
    private static readonly Color HoverColor = new Color(1f, 0.85f, 0.25f); // Hover highlight (yellow)

    /// <summary>Assigns a book to this physical slot (sets body color + metadata). Safe to call repeatedly (changing titles does not leak materials).</summary>
    public void SetBook(string id, string bookTitle, Color color)
    {
        bookID = id;
        title = bookTitle;
        IsTarget = false;

        if (bodyRenderer == null) bodyRenderer = GetComponent<Renderer>();
        if (bodyRenderer != null)
        {
            if (cachedMaterial == null)
                cachedMaterial = bodyRenderer.material; // Instantiate an independent material on first use
            cachedMaterial.color = color;
            originalColor = color;
        }
    }

    public void SetAsTarget(bool target) { IsTarget = target; }

    public void SetGridPosition(int row, int col) { gridRow = row; gridCol = col; }

    /// <summary>Hover highlight: the body turns yellow on hit and restores its original color on exit.</summary>
    public void SetHover(bool hovering)
    {
        PointerHovering = hovering;
        if (cachedMaterial != null)
            cachedMaterial.color = hovering ? HoverColor : originalColor;
    }
}

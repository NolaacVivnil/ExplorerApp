using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[RequireComponent(typeof(GridLayoutGroup))]
public class AutoGridLayoutColumns : MonoBehaviour
{
    private GridLayoutGroup gridLayout;
    private RectTransform rectTransform;

    [Tooltip("Number of columns (must match GridLayoutGroup constraint count)")]
    public int columnCount = 2;

    [Tooltip("Desired aspect ratio (Width / Height). Set to 0 if you want to control height manually.")]
    public float cellAspectRatio = 1.0f; 

    void OnEnable()
    {
        Initialize();
        UpdateCellSize();
    }

    void Start()
    {
        Initialize();
        UpdateCellSize();
    }

    void OnRectTransformDimensionsChange()
    {
        UpdateCellSize();
    }

    // Optional: Keeps values updating cleanly when tweaking values in the Inspector while in Edit Mode
    void OnValidate()
    {
        if (columnCount < 1) columnCount = 1;
        UpdateCellSize();
    }

    private void Initialize()
    {
        if (gridLayout == null) gridLayout = GetComponent<GridLayoutGroup>();
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
    }

    public void UpdateCellSize()
    {
        Initialize();
        if (gridLayout == null || rectTransform == null) return;

        // 1. Get available width inside padding
        float totalWidth = rectTransform.rect.width;
        float horizontalPadding = gridLayout.padding.left + gridLayout.padding.right;
        float availableWidth = totalWidth - horizontalPadding;

        // Prevent division issues if columnCount is 0 or negative
        if (columnCount <= 0) columnCount = 1;

        // 2. Subtract total spacing between columns
        float totalSpacing = gridLayout.spacing.x * (columnCount - 1);
        float netWidth = availableWidth - totalSpacing;

        // 3. Calculate cell width
        float cellWidth = netWidth / columnCount;
        if (cellWidth < 0) cellWidth = 0;

        // 4. Determine cell height (using aspect ratio or fallback)
        float cellHeight = cellAspectRatio > 0 ? cellWidth / cellAspectRatio : gridLayout.cellSize.y;

        // 5. Apply new cell size
        gridLayout.cellSize = new Vector2(cellWidth, cellHeight);
    }
}
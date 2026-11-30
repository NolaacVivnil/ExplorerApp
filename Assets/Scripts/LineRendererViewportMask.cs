
using UnityEngine;

[DefaultExecutionOrder(1)]
[RequireComponent(typeof(LineRenderer))]
public class LineRendererViewportMask : MonoBehaviour
{
    [SerializeField] private RectTransform viewport;
    [SerializeField] private Camera canvasCamera;

    private LineRenderer lineRenderer;
    private MaterialPropertyBlock properties;

    private static readonly int ClipRectID =
        Shader.PropertyToID("_ClipRect");

    private readonly Vector3[] corners = new Vector3[4];

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        properties = new MaterialPropertyBlock();
    }

    private void LateUpdate()
    {
        if (!viewport || !canvasCamera)
            return;

        viewport.GetWorldCorners(corners);

        Vector2 bottomLeft =
            RectTransformUtility.WorldToScreenPoint(
                canvasCamera, corners[0]);

        Vector2 topRight =
            RectTransformUtility.WorldToScreenPoint(
                canvasCamera, corners[2]);

        float width = Screen.width;
        float height = Screen.height;

        Vector4 clipRect = new Vector4(
            bottomLeft.x / Screen.width,
            bottomLeft.y / Screen.height,
            topRight.x / Screen.width,
            topRight.y / Screen.height
        );

        lineRenderer.GetPropertyBlock(properties);
        properties.SetVector(ClipRectID, clipRect);
        lineRenderer.SetPropertyBlock(properties);
    }
}

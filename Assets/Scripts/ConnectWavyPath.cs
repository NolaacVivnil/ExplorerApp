using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(LineRenderer))]
public class ConnectWavyPath : MonoBehaviour
{
    private LineRenderer lineRenderer;
    private RectTransform rectTransform;
    private RectTransform referenceRectTransform;

    [Header("UI Reference")]
    [Tooltip("Leave blank if Canvas is Screen Space - Overlay. Assign the UI camera if Canvas is Screen Space - Camera or World Space.")]
    public Camera canvasCamera;

    [Header("Filtering Settings")]
    [Tooltip("Only connect children that are instances of this prefab.")]
    public GameObject targetPrefab;

    [Header("Curve Settings")]
    [Tooltip("How much the lines bulge or bend outward between children.")]
    public float curveIntensity = 1.5f;

    [Tooltip("How many small segments to draw per connection. Higher = smoother.")]
    [Range(2, 40)]
    public int resolution = 20;

    [Tooltip("If checked, alternates the curve direction (left/right or up/down) like a wave or rope.")]
    public bool alternatingWaves = true;

    void Start()
    {
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.useWorldSpace = true;
        rectTransform = GetComponent<RectTransform>();
        GameObject scrollView = GameObject.Find("Canvas/Scroll View");
        if (scrollView != null)
        {
            referenceRectTransform = scrollView.GetComponent<RectTransform>();
        }
    }

    void LateUpdate()
    {
        int childCount = transform.childCount;
        if (childCount < 2)
        {
            lineRenderer.positionCount = 0;
            return;
        }

        // 1. Gather all valid child centers matching the prefab & rect bounds
        List<Vector3> points = new List<Vector3>();
        for (int i = 0; i < childCount; i++)
        {
            Transform child = transform.GetChild(i);

            // Check if the child matches the target prefab filter
            if (targetPrefab != null && !IsValidPrefabChild(child.gameObject))
            {
                continue;
            }

            Vector3 trueCenter = GetTrueCenter(child);
            trueCenter.z += 0.1f; // Depth adjustment
            points.Add(trueCenter);
        }

        if (points.Count < 2)
        {
            lineRenderer.positionCount = 0;
            return;
        }

        // 2. Generate smooth Bézier curve points between each pair of valid children
        List<Vector3> curvePoints = GenerateBezierCurvePoints(points, resolution, curveIntensity, alternatingWaves);

        // 3. Filter curve points to ensure they stay inside the rect bounds
        List<Vector3> filteredCurvePoints = new List<Vector3>();
        foreach (var pt in curvePoints)
        {
            //if (IsWithinRectBounds(pt))
            {
                filteredCurvePoints.Add(pt);
            }
        }

        // 4. Feed points into Line Renderer
        lineRenderer.positionCount = filteredCurvePoints.Count;
        lineRenderer.SetPositions(filteredCurvePoints.ToArray());
    }

    bool IsValidPrefabChild(GameObject childObj)
    {
#if UNITY_EDITOR
        // In the Unity Editor, verify against the prefab source
        GameObject sourcePrefab = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(childObj);
        if (sourcePrefab == targetPrefab)
        {
            return true;
        }
#endif
        // Runtime fallback: compares name (ignoring "(Clone)")
        string childName = childObj.name.Replace("(Clone)", "").Trim();
        string prefabName = targetPrefab.name.Trim();
        return childName == prefabName;
    }

    bool IsWithinRectBounds(Vector3 worldPoint)
    {
        if (referenceRectTransform == null) return true;
        Vector3 localPoint = referenceRectTransform.InverseTransformPoint(worldPoint);
        return referenceRectTransform.rect.Contains(new Vector2(localPoint.x, localPoint.y));
    }

    Vector3 GetTrueCenter(Transform child)
    {
        RectTransform rect = child.GetComponent<RectTransform>();
        if (rect != null)
        {
            float halfHeight = rect.rect.height * 0.5f;
            return rect.TransformPoint(new Vector3(0, -halfHeight, 0));
        }

        SpriteRenderer spriteRenderer = child.GetComponent<SpriteRenderer>();
        if (spriteRenderer != null)
        {
            return spriteRenderer.bounds.center;
        }

        return child.position;
    }

    List<Vector3> GenerateBezierCurvePoints(List<Vector3> nodes, int numSegments, float intensity, bool alternate)
    {
        List<Vector3> result = new List<Vector3>();

        for (int i = 0; i < nodes.Count - 1; i++)
        {
            Vector3 startPoint = nodes[i];
            Vector3 endPoint = nodes[i + 1];

            Vector3 midPoint = (startPoint + endPoint) * 0.5f;
            Vector3 direction = (endPoint - startPoint).normalized;
            Vector3 perpendicular = new Vector3(-direction.y, direction.x, 0);

            if (alternate && i % 2 == 0)
            {
                perpendicular = -perpendicular;
            }

            Vector3 controlPoint = midPoint + (perpendicular * intensity);

            for (int j = 0; j < numSegments; j++)
            {
                float t = j / (float)numSegments;
                Vector3 evaluatedPoint = CalculateQuadraticBezierPoint(t, startPoint, controlPoint, endPoint);
                result.Add(evaluatedPoint);
            }
        }

        result.Add(nodes[nodes.Count - 1]);
        return result;
    }

    Vector3 CalculateQuadraticBezierPoint(float t, Vector3 p0, Vector3 p1, Vector3 p2)
    {
        float u = 1f - t;
        float tt = t * t;
        float uu = u * u;

        Vector3 p = uu * p0;
        p += 2f * u * t * p1;
        p += tt * p2;

        return p;
    }
}
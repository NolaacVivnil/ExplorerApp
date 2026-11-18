using UnityEngine;

[ExecuteAlways] // Allows you to see it update in real-time in the Scene view
public class FollowTopEdge : MonoBehaviour
{
    [Tooltip("The reference GameObject whose top edge you want to follow.")]
    public RectTransform target;
    [Tooltip("Added padding")]
    public int padding = 0;

    private RectTransform rect;

    void Start()
    {
        rect = GetComponent<RectTransform>();
    }

    void Update()
    {
        if (target == null || rect == null) return;

        // 1. Get the world space corners of the target GameObject
        Vector3[] cornersB = new Vector3[4];
        target.GetWorldCorners(cornersB);
        // cornersB[1] is the top-left corner in world space (cornersB[2] is top-right)
        float topYWorld = cornersB[1].y;

        // 2. Get GameObject A's parent RectTransform
        RectTransform parentRect = rect.parent as RectTransform;
        if (parentRect == null) return;

        // 3. Convert the target's top world Y into the parent's local space
        Vector3 localPos = parentRect.InverseTransformPoint(new Vector3(0, topYWorld, 0));
        float targetLocalY = localPos.y;

        // 4. Calculate the distance from the parent's bottom edge to the target's top edge
        float parentBottomY = parentRect.rect.yMin;
        float bottomOffset = targetLocalY - parentBottomY;

        // 5. Apply the offset to GameObject A's bottom (offsetMin.y)
        Vector2 offsetMin = rect.offsetMin;
        offsetMin.y = bottomOffset + padding;
        rect.offsetMin = offsetMin;
    }
}
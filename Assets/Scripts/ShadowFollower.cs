using UnityEngine;

/// <summary>
/// Keeps a "shadow caster" object exactly under another UI element (same parent, same position, size and scale).
/// Needed because a child is always drawn ABOVE its parent: a shadow behind an element has to be its own sibling
/// that sits earlier in the sibling order. The target's size can still change after creation (layout), so it is copied every frame.
/// </summary>
public class ShadowFollower : MonoBehaviour
{
    public RectTransform target;

    private RectTransform rect;

    private void Awake()
    {
        rect = (RectTransform)transform;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            Destroy(gameObject);
            return;
        }

        rect.anchorMin = target.anchorMin;
        rect.anchorMax = target.anchorMax;
        rect.pivot = target.pivot;
        rect.anchoredPosition = target.anchoredPosition;
        rect.sizeDelta = target.sizeDelta;
        rect.localScale = target.localScale;
    }
}

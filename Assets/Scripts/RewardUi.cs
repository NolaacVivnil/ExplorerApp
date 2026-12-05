using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Small UI helpers shared by the shop (chest) and the pop-ups (quest reward),
// so both show a new stamp in exactly the same way.

/// <summary>Tiny coroutine tween + easing functions.</summary>
public static class UiTween
{
    /// <summary>
    /// Calls apply(t) every frame with t going from 0 to 1 over <paramref name="duration"/> seconds.
    /// If <paramref name="guard"/> is destroyed meanwhile (e.g. the pop-up was closed), it stops quietly.
    /// </summary>
    public static IEnumerator Run(float duration, Action<float> apply, UnityEngine.Object guard = null)
    {
        bool hasGuard = guard != null;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (hasGuard && guard == null) yield break;
            elapsed += Time.deltaTime;
            apply(Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        if (hasGuard && guard == null) yield break;
        apply(1f);
    }

    /// <summary>Slow start, fast middle, slow end (no sudden changes of speed).</summary>
    public static float SmoothStep(float t)
    {
        return t * t * (3f - 2f * t);
    }

    public static float EaseOutCubic(float t)
    {
        float inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    /// <summary>Like ease-out, but swings slightly past the end value and settles back.</summary>
    public static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}

/// <summary>Generated sprites, so the UI needs no extra image assets.</summary>
public static class UiSprites
{
    private static Sprite rounded;

    /// <summary>White 9-sliced rounded rectangle (use with Image.Type.Sliced).</summary>
    public static Sprite Rounded()
    {
        if (rounded != null) return rounded;

        const int size = 128;
        const int radius = 48;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float cx = Mathf.Clamp(px, radius, size - radius);
                float cy = Mathf.Clamp(py, radius, size - radius);
                float distance = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy)) - radius;
                byte alpha = (byte)(Mathf.Clamp01(0.5f - distance) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return rounded;
    }
}

/// <summary>
/// The part of the "new stamp" animation that is identical for the quest reward and the chest:
/// the stamp sits in the middle at its normal size, grows big, then settles to its final size.
/// (The chest adds its own lead-in before this: shaking, opening, stamp rising out of the chest.)
/// </summary>
public static class StampReveal
{
    // Scales relative to the stamp's own size (StampPrefab is 300 x 300 px)
    public const float StartScale = 1f;   // 300 px
    public const float PeakScale = 3f;    // 900 px
    public const float FinalScale = 2.3f; // 690 px

    /// <summary>Total length of the reveal in seconds.</summary>
    public const float Duration = 1.2f;

    /// <summary>
    /// ONE continuous motion: a smooth move from the start to the final size, plus a swell that
    /// reaches the peak in the middle and eases back down. No stop between "grow" and "settle",
    /// so the speed never jumps (that was what made the old version look stiff).
    /// </summary>
    public static IEnumerator Play(Transform stamp)
    {
        if (stamp == null) yield break;
        stamp.localScale = Vector3.one * StartScale;

        float swell = PeakScale - FinalScale; // how far the stamp swells beyond its final size

        IEnumerator motion = UiTween.Run(Duration, t =>
        {
            float baseScale = Mathf.Lerp(StartScale, FinalScale, UiTween.SmoothStep(t));
            float bump = Mathf.Sin(t * Mathf.PI);          // 0 -> 1 -> 0, smooth
            stamp.localScale = Vector3.one * (baseScale + swell * bump * bump * (1f - 0.35f * t));
        }, stamp);
        while (motion.MoveNext()) yield return motion.Current;
        if (stamp == null) yield break;

        stamp.localScale = Vector3.one * FinalScale;
    }
}

/// <summary>
/// The two buttons shown under a new stamp, one above the other:
/// a red primary button (e.g. "See in album") and a light secondary button (e.g. "Continue").
/// </summary>
public static class RewardButtons
{
    private static readonly Color PrimaryColor = new Color32(0x9C, 0x1C, 0x2F, 255);
    private static readonly Color SecondaryColor = new Color32(0xFF, 0xFC, 0xF9, 255);
    private static readonly Color LightText = new Color32(0xFF, 0xFC, 0xF9, 255);
    private static readonly Color DarkText = new Color32(0x14, 0x11, 0x0F, 255);

    private const float Width = 780f;
    private const float PrimaryHeight = 130f;
    private const float SecondaryHeight = 110f;
    private const float Gap = 30f;

    /// <summary>How far the light button ("Back to shop" / "Continue") is moved down. The red button stays where it is.</summary>
    public const float SecondaryDrop = 25f;

    /// <summary>Height of the container when both buttons are shown.</summary>
    public const float TotalHeight = PrimaryHeight + Gap + SecondaryHeight;

    /// <summary>
    /// Creates the buttons at the bottom center of <paramref name="parent"/> and returns their container.
    /// Pass <c>null</c> as <paramref name="secondaryLabel"/> to get only the primary button (e.g. "Next").
    /// </summary>
    public static RectTransform Create(
        Transform parent, TMP_FontAsset font,
        string primaryLabel, Action onPrimary,
        string secondaryLabel, Action onSecondary,
        float bottomMargin)
    {
        bool hasSecondary = secondaryLabel != null;

        RectTransform container = NewRect("RewardButtons", parent);
        container.anchorMin = container.anchorMax = new Vector2(0.5f, 0f);
        container.pivot = new Vector2(0.5f, 0f);
        container.sizeDelta = new Vector2(Width, hasSecondary ? TotalHeight : PrimaryHeight);
        container.anchoredPosition = new Vector2(0f, bottomMargin);

        CreateButton("PrimaryButton", container, font, primaryLabel, PrimaryColor, LightText, PrimaryHeight, true, onPrimary);
        if (hasSecondary)
        {
            CreateButton("SecondaryButton", container, font, secondaryLabel, SecondaryColor, DarkText, SecondaryHeight, false, onSecondary);
        }
        return container;
    }

    /// <summary>Little pop-in (scale 0.8 to 1 with a small spring) for the button container.</summary>
    public static IEnumerator PopIn(RectTransform target)
    {
        if (target == null) yield break;
        target.localScale = Vector3.one * 0.8f;

        IEnumerator pop = UiTween.Run(0.35f,
            t => target.localScale = Vector3.one * Mathf.LerpUnclamped(0.8f, 1f, UiTween.EaseOutBack(t)),
            target);
        while (pop.MoveNext()) yield return pop.Current;

        if (target != null) target.localScale = Vector3.one;
    }

    private static void CreateButton(
        string name, RectTransform parent, TMP_FontAsset font, string label,
        Color background, Color textColor, float height, bool atTop, Action onClick)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = new Vector2(0f, atTop ? 1f : 0f);
        rect.anchorMax = new Vector2(1f, atTop ? 1f : 0f);
        rect.pivot = new Vector2(0.5f, atTop ? 1f : 0f);
        rect.sizeDelta = new Vector2(0f, height);
        // The light (secondary) button sits a bit lower than the block's bottom edge: more air between the two buttons
        rect.anchoredPosition = atTop ? Vector2.zero : new Vector2(0f, -SecondaryDrop);

        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = UiSprites.Rounded();
        image.type = Image.Type.Sliced;
        image.color = background;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => onClick());

        RectTransform textRect = NewRect("Text", rect);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(20f, 0f);
        textRect.offsetMax = new Vector2(-20f, 0f);

        TextMeshProUGUI text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = label;
        text.color = textColor;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 30f;
        text.fontSizeMax = 52f;
        text.raycastTarget = false;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }
}

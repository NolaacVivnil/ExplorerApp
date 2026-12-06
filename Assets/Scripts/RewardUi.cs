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

    private static Sprite chevron;

    /// <summary>White "&lt;" (two strokes meeting in a point, no line through the middle) with rounded ends, pointing left.</summary>
    public static Sprite Chevron()
    {
        if (chevron != null) return chevron;

        const int size = 128;
        const float half = 9f; // half of the stroke thickness
        Vector2 tip = new Vector2(40f, 64f);
        Vector2 top = new Vector2(88f, 18f);
        Vector2 bottom = new Vector2(88f, 110f);

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(DistanceToSegment(p, tip, top), DistanceToSegment(p, tip, bottom));
                byte alpha = (byte)(Mathf.Clamp01(half - d + 0.5f) * 255f); // soft 1px edge
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        chevron = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return chevron;
    }

    private static Sprite disc;
    private static Sprite ring;

    /// <summary>White filled circle with a soft 1px edge.</summary>
    public static Sprite Disc()
    {
        if (disc == null) disc = CircleSprite(0f);
        return disc;
    }

    /// <summary>White thin circle line (no fill). Size it to the outer diameter you want.</summary>
    public static Sprite Ring()
    {
        // stroke = 3 % of the diameter: about 10 px on a 330 px ring
        if (ring == null) ring = CircleSprite(0.03f);
        return ring;
    }

    private static Sprite tailTriangle;

    /// <summary>
    /// Speech-bubble tail like WhatsApp: a right triangle, the tip is the top-left corner,
    /// the top edge is flat (so it sits flush on the top edge of the bubble).
    /// </summary>
    public static Sprite TailTriangle()
    {
        if (tailTriangle != null) return tailTriangle;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // filled where the point lies above/right of the line from the top-left tip (0,size) to (size,0)
                float d = ((x + 0.5f) + (y + 0.5f) - size) / 1.41421f; // distance to that line, > 0 = filled side
                float alpha = Mathf.Clamp01(d + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        tailTriangle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return tailTriangle;
    }

    private static Sprite roundedRing;
    private static float roundedRingRadius, roundedRingStroke;

    /// <summary>
    /// White outline of a rounded square (no fill), for borders around round-cornered images.
    /// Both values are fractions of the width: radius 0.5 = a full circle, stroke 0.012 = a thin line.
    /// </summary>
    public static Sprite RoundedRing(float radiusFraction, float strokeFraction)
    {
        if (roundedRing != null && Mathf.Approximately(roundedRingRadius, radiusFraction) && Mathf.Approximately(roundedRingStroke, strokeFraction))
            return roundedRing;

        const int size = 256;
        float half = size * 0.5f;
        float radius = Mathf.Clamp(radiusFraction, 0.01f, 0.5f) * size;
        float stroke = strokeFraction * size;

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // distance to the edge of a rounded box: < 0 inside, 0 on the edge
                float qx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                float qy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;

                float alpha = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + stroke + 0.5f); // soft outer edge, cut out the inside
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        roundedRing = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        roundedRingRadius = radiusFraction;
        roundedRingStroke = strokeFraction;
        return roundedRing;
    }

    // strokeFraction 0 = filled disc, otherwise a ring with this stroke width (as a fraction of the diameter)
    private static Sprite CircleSprite(float strokeFraction)
    {
        const int size = 256;
        float outer = size * 0.5f - 1f;
        float stroke = strokeFraction * size;

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half));
                float alpha = Mathf.Clamp01(outer - d + 0.5f); // soft outer edge
                if (stroke > 0f) alpha = Mathf.Min(alpha, Mathf.Clamp01(d - (outer - stroke) + 0.5f)); // cut out the inside
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite check;

    /// <summary>White check mark (✓) with rounded ends.</summary>
    public static Sprite Check()
    {
        if (check != null) return check;

        const int size = 128;
        const float half = 8f; // half of the stroke thickness
        // y grows upwards in a texture: left end, the low corner, right end
        Vector2 left = new Vector2(28f, 66f);
        Vector2 corner = new Vector2(54f, 38f);
        Vector2 right = new Vector2(102f, 94f);

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                float d = Mathf.Min(DistanceToSegment(p, left, corner), DistanceToSegment(p, corner, right));
                byte alpha = (byte)(Mathf.Clamp01(half - d + 0.5f) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        check = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return check;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    private static Sprite glow;

    /// <summary>Soft warm radial light (bright in the middle, fading to transparent at the edge).</summary>
    public static Sprite Glow()
    {
        if (glow != null) return glow;

        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2f);
                pixels[y * size + x] = new Color32(255, 244, 176, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        glow = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return glow;
    }
}

/// <summary>
/// Where things sit on the "new stamp" page. The numbers copy the layout of the shop's chest page
/// (shop area starts above the bottom bar, header on top, stamp in the middle of the chest area),
/// so the quest reward pop-up looks exactly like the page after opening a chest.
/// All heights are measured from the bottom of the screen in canvas units.
/// </summary>
public static class RewardLayout
{
    public const float BottomBarFraction = 0.08f; // the shop area starts above the bottom bar
    public const float HeaderHeight = 150f;       // shop header (title + balances)
    public const float StampAreaAnchor = 0.48f;   // chest area centre, as a fraction of the shop detail height
    public const float StampRiseOffset = 130f;    // the stamp rests this far above the chest area centre
    public const float CongratsTop = 130f;        // "Congrats!" starts this far below the header
    public const float CongratsHeight = 190f;     // two lines
    public const float MinButtonsMargin = 20f;    // buttons never closer than this to the bottom bar

    public const float LightSize = 1700f;
    public const float LightRestAlpha = 0.85f;
    public const float LightLead = 0.6f; // seconds the light shines alone before the stamp appears (quest page)
    public static readonly Color LightColor = new Color(1f, 0.82f, 0.35f, 1f);
    public static readonly Color TextColor = new Color32(0xFF, 0xFC, 0xF9, 255); // light text on the dark overlay

    /// <summary>Height of the stamp centre above the bottom of the screen.</summary>
    public static float StampCenterY(float screenHeight)
    {
        float detailHeight = screenHeight * (1f - BottomBarFraction) - HeaderHeight;
        return screenHeight * BottomBarFraction + StampAreaAnchor * detailHeight + StampRiseOffset;
    }

    /// <summary>Distance from the bottom of the screen to the buttons: equal gaps above (stamp) and below (bottom bar).</summary>
    public static float ButtonsMargin(float screenHeight, float stampBaseSize)
    {
        float bottomBar = screenHeight * BottomBarFraction;
        float stampBottom = StampCenterY(screenHeight) - stampBaseSize * StampReveal.FinalScale * 0.5f;
        float gap = (stampBottom - bottomBar - RewardButtons.TotalHeight) * 0.5f;
        return bottomBar + Mathf.Max(gap, MinButtonsMargin + RewardButtons.SecondaryDrop);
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
    public const float SpawnScale = 0.15f; // where the stamp starts when it appears (tiny, transparent) in both shop and quest page
    public const float PeakScale = 2.75f; // 825 px
    public const float FinalScale = 2.3f; // 690 px

    /// <summary>Total length of the reveal in seconds.</summary>
    public const float Duration = 1.05f;

    /// <summary>Stamp scale at progress t (0..1). Used by the stamp itself and by effects that must stay in sync with it.</summary>
    public static float ScaleAt(float t, float fromScale = StartScale)
    {
        // Two smooth halves that meet at the peak (speed is zero there, so it feels like a natural "pop", not a stall):
        //   0 .. PeakAt : grows from fromScale up to PeakScale (really reaches it)
        //   PeakAt .. 1 : settles back down to FinalScale
        // Growth: ease-OUT = shoots up fast, then brakes right before the peak (that is the "pop" feeling).
        // Settling: ease-in-out, starts from speed zero at the peak, so there is no jerk.
        if (t < PeakAt)
            return Mathf.Lerp(fromScale, PeakScale, UiTween.EaseOutCubic(t / PeakAt));
        return Mathf.Lerp(PeakScale, FinalScale, UiTween.SmoothStep((t - PeakAt) / (1f - PeakAt)));
    }

    /// <summary>Progress (0..1) at which the stamp is at its biggest. Smaller = faster, snappier pop; bigger = slower growth.</summary>
    public const float PeakAt = 0.4f;

    /// <summary>Progress (0..1) at which the stamp is biggest, for a reveal that starts at fromScale. Found by scanning the curve, so it follows any tweak of the numbers above.</summary>
    public static float PeakTimeFor(float fromScale)
    {
        float bestT = 0f, best = 0f;
        for (int i = 0; i <= 200; i++)
        {
            float t = i / 200f;
            float s = ScaleAt(t, fromScale);
            if (s > best) { best = s; bestT = t; }
        }
        return bestT;
    }

    /// <summary>Peak time of the normal reveal (starting at StartScale).</summary>
    public static readonly float PeakTime = PeakTimeFor(StartScale);

    /// <summary>
    /// ONE continuous motion: a smooth move from the start to the final size, plus a swell that
    /// reaches the peak in the middle and eases back down. No stop between "grow" and "settle",
    /// so the speed never jumps (that was what made the old version look stiff).
    /// </summary>
    /// <param name="fadeIn">Optional: image that fades from transparent to its own colour during the first part of the motion.</param>
    /// <param name="fromScale">Scale at the very start (smaller than StartScale = grows out of a small, transparent stamp).</param>
    public static IEnumerator Play(Transform stamp, Image fadeIn = null, float fromScale = StartScale)
    {
        if (stamp == null) yield break;
        stamp.localScale = Vector3.one * fromScale;

        Color target = fadeIn != null ? fadeIn.color : Color.white;
        if (fadeIn != null) fadeIn.color = new Color(target.r, target.g, target.b, 0f);

        IEnumerator motion = UiTween.Run(Duration, t =>
        {
            stamp.localScale = Vector3.one * ScaleAt(t, fromScale);
            if (fadeIn != null)
            {
                // Clear after about the first quarter, while it is already growing (one motion, no separate steps)
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.25f));
                fadeIn.color = new Color(target.r, target.g, target.b, target.a * a);
            }
        }, stamp);
        while (motion.MoveNext()) yield return motion.Current;
        if (stamp == null) yield break;
        if (fadeIn != null) fadeIn.color = target;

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

    /// <summary>Height of the red primary button.</summary>
    public const float PrimaryButtonHeight = PrimaryHeight;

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
        UiKit.AddCardShadow(rect.gameObject); // same soft shadow as the white cards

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

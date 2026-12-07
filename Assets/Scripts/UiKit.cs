using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small shared helpers for UI that is built in code (colours, rectangles, texts, pills),
/// plus two ready-made widgets: the level circle (<see cref="LevelBadge"/>) and the level card (<see cref="LevelCard"/>).
/// Used by the profile page and the "Quest completed" screen, so both look exactly the same.
/// (The shop still has its own copies of the small helpers; it can switch to this later.)
/// </summary>
public static class UiKit
{
    // App colours
    public static readonly Color TextColor = new Color32(0x14, 0x11, 0x0F, 255);
    public static readonly Color CardColor = new Color32(0xFF, 0xFC, 0xF9, 255);
    public static readonly Color GreenColor = new Color32(0x61, 0x8B, 0x25, 255);
    public static readonly Color PaleGreenColor = new Color32(0xE6, 0xEC, 0xD3, 255);   // soft circle behind the level badge
    public static readonly Color TrackColor = new Color32(0xE9, 0xE4, 0xD8, 255);       // empty part of the progress bar
    public static readonly Color RewardCardColor = new Color32(0xF6, 0xE9, 0xB8, 255);  // pale gold card
    public static readonly Color RedColor = new Color32(0x9C, 0x1C, 0x2F, 255);

    public const float CurrencyPillHeight = 84f;
    public const float CurrencyIconSize = 56f;

    public static Color Faded(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    // ---- Floating round buttons at the top (150 px, 50 from the edge, 200 from the top, strong shadow) ----
    public static readonly Color ProfileButtonColor = new Color32(0x04, 0x8B, 0xA8, 0xFF);
    public const float RoundButtonSize = 150f;
    // Top bar line shared by all pages: the round buttons and the gold / gem pills have their centre this far from the top
    // and this far from the side edge
    public const float TopBarCenter = 125f;
    public const float TopBarSide = 50f;
    public const float TopBarTop = TopBarCenter - CurrencyPillHeight * 0.5f; // top edge of the gold / gem pills (83): the back buttons start here too
    public const float BackButtonCenter = TopBarTop + RoundButtonSize * 0.5f; // centre of a back button whose top edge is flush with the pills

    // Loads a scene the same way as the bottom menu (resets the selection, remembers where we came from)
    public static void GoToScene(string scene)
    {
        if (DataManager.Instance == null) return;
        DataManager.Instance.selectedArea = -1;
        DataManager.Instance.selectedCategory = "";
        DataManager.Instance.selectedPlaceId = "";
        DataManager.Instance.lastScene = DataManager.Instance.currentScene;
        DataManager.Instance.currentScene = scene;
        UnityEngine.SceneManagement.SceneManager.LoadScene(scene);
    }

    private static Button NewRoundButton(string name, RectTransform parent, bool right, Color discColor, Sprite icon, Color iconColor, float iconSize, System.Action onClick, float centerFromTop = TopBarCenter)
    {
        RectTransform rect = NewRect(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(right ? 1f : 0f, 1f);
        rect.pivot = new Vector2(right ? 1f : 0f, 0.5f);
        rect.anchoredPosition = new Vector2(right ? -50f : 50f, -centerFromTop); // 125 = same spot as the back buttons elsewhere
        rect.sizeDelta = new Vector2(RoundButtonSize, RoundButtonSize);

        Image disc = rect.gameObject.AddComponent<Image>();
        disc.sprite = UiSprites.Disc();
        disc.color = discColor;
        SoftShadow.Add(disc.gameObject, false, PlaceDetailsManager.BackButtonShadow);

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = disc;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => onClick());

        Image iconImage = NewImage("Icon", rect, icon, iconColor);
        iconImage.preserveAspect = true;
        iconImage.raycastTarget = false;
        iconImage.rectTransform.anchorMin = iconImage.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        iconImage.rectTransform.sizeDelta = new Vector2(iconSize, iconSize);
        rect.SetAsLastSibling(); // above everything else on the page, so it can be tapped
        return button;
    }

    // Blue round profile button at the top right: opens the profile page
    // centerFromTop: distance of the button's centre from the top edge (default = same height as the back buttons)
    public static void AddProfileButton(RectTransform parent, float centerFromTop = TopBarCenter)
    {
        NewRoundButton("ProfileButton", parent, true, ProfileButtonColor, LoadSprite("Icons/menu-profile-1"), Color.white, 80f,
            () => GoToScene("Profile"), centerFromTop);
    }

    // White round back button at the top left, goes to the given scene
    public static void AddBackButton(RectTransform parent, string targetScene)
    {
        NewRoundButton("BackButton", parent, false, CardColor, UiSprites.Chevron(), TextColor, 70f,
            () => GoToScene(targetScene), BackButtonCenter);
    }

    public static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    public static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
    {
        RectTransform rect = NewRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        return image;
    }

    /// <summary>Image in the middle of its parent with a fixed square size (not clickable).</summary>
    public static Image CenteredImage(string name, Transform parent, Sprite sprite, Color color, float size)
    {
        Image image = NewImage(name, parent, sprite, color);
        image.raycastTarget = false;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        image.rectTransform.sizeDelta = new Vector2(size, size);
        return image;
    }

    public static TextMeshProUGUI NewText(TMP_FontAsset font, string name, Transform parent, string text, float size,
        Color color, TextAlignmentOptions alignment)
    {
        RectTransform rect = NewRect(name, parent);
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.raycastTarget = false;
        return label;
    }

    public static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    public static void SetAnchors(RectTransform rect, float minX, float minY, float maxX, float maxY)
    {
        rect.anchorMin = new Vector2(minX, minY);
        rect.anchorMax = new Vector2(maxX, maxY);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>Fixed height, full width (minus the margin on both sides), hanging from the top of the parent at distance y.</summary>
    public static void PlaceTop(RectTransform rect, float y, float height, float marginX)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -y);
        rect.sizeDelta = new Vector2(-2f * marginX, height);
    }

    // Soft grey shadow for white cards, so the white edge stays visible on the light paper background.
    // Several very light layers, each one reaching a bit further down: together a wide shadow that is not dark.
    // SoftShadow copies only the original graphic (the built-in Shadow components multiply each other).
    public static void AddCardShadow(GameObject target)
    {
        SoftShadow.Add(target, false, CardBottomLayers());
    }

    private static SoftShadow.Layer[] CardBottomLayers()
    {
        return new[]
        {
            new SoftShadow.Layer(0f, -21f, 0.025f),
            new SoftShadow.Layer(0f, -14f, 0.035f),
            new SoftShadow.Layer(0f, -8f, 0.045f),
            new SoftShadow.Layer(0f, -3f, 0.060f),
        };
    }
    // Card shadow for elements that cannot carry a Shadow themselves (e.g. because of the rounded-corner material):
    // a white rounded square of the same size sits right behind the element (sibling directly before it) and casts the shadow.
    // The element covers it completely. ShadowFollower keeps it in place. It is ignored by layout groups.
    public static void AddShadowBehind(GameObject target, float cornerRadius, bool allSides = false, SoftShadow.Layer[] layers = null)
    {
        RectTransform targetRect = target.GetComponent<RectTransform>();
        if (targetRect == null || targetRect.parent == null)
            return;

        GameObject caster = new GameObject(target.name + "_Shadow", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(ShadowFollower));
        caster.layer = target.layer;
        RectTransform rect = caster.GetComponent<RectTransform>();
        rect.SetParent(targetRect.parent, false);
        rect.SetSiblingIndex(targetRect.GetSiblingIndex()); // directly before the target = drawn behind it

        caster.GetComponent<LayoutElement>().ignoreLayout = true;

        Image image = caster.GetComponent<Image>();
        MakeRounded(image);
        image.pixelsPerUnitMultiplier = 48f / Mathf.Max(1f, cornerRadius); // the sprite has a corner radius of 48
        image.color = Color.white;
        image.raycastTarget = false;

        caster.GetComponent<ShadowFollower>().target = targetRect;
        if (layers != null) SoftShadow.Add(caster, false, layers); // own shadow strength (e.g. for buttons floating on a picture)
        else if (allSides) AddCardShadowAllSides(caster);
        else AddCardShadow(caster);
    }

    // Like AddCardShadow, plus a very light, soft shadow on the sides and on top (shop cards, stamp cards, place cards).
    public static void AddCardShadowAllSides(GameObject target)
    {
        const float d = 6f;
        const float a = 0.02f;
        SoftShadow.Layer[] bottom = CardBottomLayers();
        SoftShadow.Layer[] ring =
        {
            new SoftShadow.Layer(-d, 0f, a), new SoftShadow.Layer(d, 0f, a), new SoftShadow.Layer(0f, d, a),
            new SoftShadow.Layer(-d, d, a), new SoftShadow.Layer(d, d, a),
        };

        SoftShadow.Layer[] all = new SoftShadow.Layer[bottom.Length + ring.Length];
        ring.CopyTo(all, 0);
        bottom.CopyTo(all, ring.Length);
        SoftShadow.Add(target, false, all);
    }
    private static Sprite fadeDown;

    // Vertical gradient: black at the top, fully transparent at the bottom (tint it with the Image colour's alpha)
    public static Sprite FadeDownSprite()
    {
        if (fadeDown != null) return fadeDown;

        const int height = 64;
        Texture2D tex = new Texture2D(1, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < height; y++)
        {
            float t = y / (height - 1f);            // 0 = bottom, 1 = top
            float alpha = t * t;                    // soft: strong right at the edge, fading out quickly
            tex.SetPixel(0, y, new Color(0f, 0f, 0f, alpha));
        }
        tex.Apply();

        fadeDown = Sprite.Create(tex, new Rect(0, 0, 1, height), new Vector2(0.5f, 0.5f), 100f);
        return fadeDown;
    }

    // Shadow for a picture on a white card (stamp, chest): follows the picture's shape (transparent corners),
    // falls mainly downwards, plus a very light halo on the other sides so there is a hint of shadow above it too.
    public static void AddPictureShadow(GameObject target)
    {
        const float d = 6f;
        const float a = 0.02f;
        SoftShadow.Add(target, true,
            new SoftShadow.Layer(-d, 0f, a), new SoftShadow.Layer(d, 0f, a), new SoftShadow.Layer(0f, d, a),
            new SoftShadow.Layer(-d, d, a), new SoftShadow.Layer(d, d, a),
            new SoftShadow.Layer(0f, -13f, 0.06f),
            new SoftShadow.Layer(0f, -6f, 0.12f));
    }
    public static void AddShadow(GameObject target, Color color, Vector2 distance)
    {
        Shadow shadow = target.AddComponent<Shadow>();
        shadow.effectColor = color;
        shadow.effectDistance = distance;
        shadow.useGraphicAlpha = false;
    }

    public static void MakeRounded(Image image)
    {
        image.sprite = UiSprites.Rounded();
        image.type = Image.Type.Sliced;
    }

    public static Sprite LoadSprite(string resourcePath)
    {
        Sprite sprite = Resources.Load<Sprite>(resourcePath);
        if (sprite != null) return sprite;

        // Texture imported as "Default" instead of "Sprite"
        Texture2D texture = Resources.Load<Texture2D>(resourcePath);
        if (texture != null)
        {
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        }
        return null;
    }

    /// <summary>White rounded pill with icon + number (like the currency display in the shop). Returns the number label.</summary>
    public static TextMeshProUGUI BuildCurrencyPill(TMP_FontAsset font, RectTransform parent, string name, string iconResource)
    {
        RectTransform pill = NewRect(name, parent);
        pill.sizeDelta = new Vector2(0f, CurrencyPillHeight);
        Image background = pill.gameObject.AddComponent<Image>();
        MakeRounded(background);
        background.color = Color.white;
        background.raycastTarget = false;

        HorizontalLayoutGroup layout = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(14, 30, 0, 0);
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        Image icon = NewImage("Icon", pill, LoadSprite(iconResource), Color.white);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.rectTransform.sizeDelta = new Vector2(CurrencyIconSize, CurrencyIconSize);
        LayoutElement iconSize = icon.gameObject.AddComponent<LayoutElement>();
        iconSize.preferredWidth = CurrencyIconSize;
        iconSize.preferredHeight = CurrencyIconSize;

        TextMeshProUGUI amount = NewText(font, "Amount", pill, "0", 40f, TextColor, TextAlignmentOptions.Left);
        amount.fontStyle = FontStyles.Bold;
        amount.rectTransform.sizeDelta = new Vector2(0f, CurrencyPillHeight);
        return amount;
    }

    /// <summary>Row in the middle of the parent that holds the two reward pills (gold + gems). Returns both number labels.</summary>
    public static void BuildRewardPills(TMP_FontAsset font, RectTransform row, out TextMeshProUGUI goldText, out TextMeshProUGUI gemsText)
    {
        HorizontalLayoutGroup layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 20f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        goldText = BuildCurrencyPill(font, row, "GoldReward", "Shop/icon-coin");
        gemsText = BuildCurrencyPill(font, row, "GemsReward", "Shop/icon-gem");
    }
}

/// <summary>
/// The level circle: pale disc, thin ring, green disc with either the level number or a check mark.
/// </summary>
public class LevelBadge
{
    public RectTransform Root { get; private set; }
    private TextMeshProUGUI numberText;
    private Image checkImage;

    /// <param name="size">Diameter of the pale outer disc. The ring and the green disc are in proportion to it.</param>
    public static LevelBadge Build(TMP_FontAsset font, Transform parent, float size)
    {
        LevelBadge badge = new LevelBadge();
        float ringSize = size * 0.833f;
        float discSize = size * 0.69f;

        badge.Root = UiKit.NewRect("Badge", parent);
        badge.Root.sizeDelta = new Vector2(size, size);

        UiKit.CenteredImage("Ring", badge.Root, UiSprites.Ring(), UiKit.GreenColor, ringSize);
        UiKit.CenteredImage("Disc", badge.Root, UiSprites.Disc(), UiKit.GreenColor, discSize);

        badge.numberText = UiKit.NewText(font, "LevelNumber", badge.Root, "1", discSize * 0.52f, Color.white, TextAlignmentOptions.Center);
        badge.numberText.fontStyle = FontStyles.Bold;
        badge.numberText.rectTransform.anchorMin = badge.numberText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        badge.numberText.rectTransform.sizeDelta = new Vector2(discSize, discSize);

        badge.checkImage = UiKit.CenteredImage("Check", badge.Root, UiSprites.Check(), Color.white, discSize * 0.62f);
        badge.checkImage.gameObject.SetActive(false);
        return badge;
    }

    public void ShowNumber(int level)
    {
        numberText.text = level.ToString();
        numberText.gameObject.SetActive(true);
        checkImage.gameObject.SetActive(false);
    }

    public void ShowCheck()
    {
        numberText.gameObject.SetActive(false);
        checkImage.gameObject.SetActive(true);
    }
}

/// <summary>
/// White card: "LEVEL 24 ........ LEVEL 25", green progress bar, "300 / 500 XP ...... 200 XP to go".
/// </summary>
public class LevelCard
{
    public RectTransform Root { get; private set; }
    private TextMeshProUGUI currentLevelLabel;
    private TextMeshProUGUI nextLevelLabel;
    private TextMeshProUGUI xpText;
    private TextMeshProUGUI rightText;
    private Image fill;

    private const float BarHeight = 40f;

    public static LevelCard Build(TMP_FontAsset font, Transform parent)
    {
        LevelCard card = new LevelCard();
        card.Root = UiKit.NewRect("LevelCard", parent);
        Image cardImage = card.Root.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(cardImage);
        cardImage.color = UiKit.CardColor;
        cardImage.raycastTarget = false;

        RectTransform inner = UiKit.NewRect("Inner", card.Root);
        UiKit.Stretch(inner, 44f, 30f, 44f, 30f);

        card.currentLevelLabel = UiKit.NewText(font, "CurrentLevel", inner, "LEVEL 1", 34f, UiKit.TextColor, TextAlignmentOptions.Left);
        card.currentLevelLabel.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(card.currentLevelLabel.rectTransform, 0f, 0.68f, 0.5f, 1f);

        card.nextLevelLabel = UiKit.NewText(font, "NextLevel", inner, "LEVEL 2", 34f, UiKit.Faded(UiKit.TextColor, 0.55f), TextAlignmentOptions.Right);
        card.nextLevelLabel.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(card.nextLevelLabel.rectTransform, 0.5f, 0.68f, 1f, 1f);

        // Bar: light track with a rounded green fill on top
        RectTransform track = UiKit.NewRect("Track", inner);
        track.anchorMin = new Vector2(0f, 0.5f);
        track.anchorMax = new Vector2(1f, 0.5f);
        track.sizeDelta = new Vector2(0f, BarHeight);
        Image trackImage = track.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(trackImage);
        trackImage.color = UiKit.TrackColor;
        trackImage.raycastTarget = false;

        card.fill = UiKit.NewImage("Fill", track, null, UiKit.GreenColor);
        UiKit.MakeRounded(card.fill);
        card.fill.raycastTarget = false;
        card.fill.rectTransform.anchorMin = Vector2.zero;
        card.fill.rectTransform.anchorMax = Vector2.one;
        card.fill.rectTransform.offsetMin = card.fill.rectTransform.offsetMax = Vector2.zero;

        card.xpText = UiKit.NewText(font, "Xp", inner, "0 / 100 XP", 36f, UiKit.Faded(UiKit.TextColor, 0.75f), TextAlignmentOptions.Left);
        UiKit.SetAnchors(card.xpText.rectTransform, 0f, 0f, 0.55f, 0.32f);

        card.rightText = UiKit.NewText(font, "XpToGo", inner, "100 XP to go", 36f, UiKit.GreenColor, TextAlignmentOptions.Right);
        card.rightText.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(card.rightText.rectTransform, 0.45f, 0f, 1f, 0.32f);
        return card;
    }

    /// <summary>Writes the labels for a level and its XP (the bar is moved separately with <see cref="SetBar"/>, so it can animate).</summary>
    public void Show(int level, int xp)
    {
        int need = LevelSystem.XpForNextLevel(level);
        currentLevelLabel.text = "LEVEL " + level;
        nextLevelLabel.text = "LEVEL " + (level + 1);
        xpText.text = xp + " / " + need + " XP";
        rightText.text = (need - xp) + " XP to go";
    }

    /// <summary>Replaces the green text on the right (for example "+200 XP" or "New level!").</summary>
    public void SetRightText(string text)
    {
        rightText.text = text;
    }

    /// <summary>fraction 0..1. A very small fill is drawn a little wider, so the rounded end does not look squashed.</summary>
    /// <summary>
    /// Moves the bar AND counts the small number with it ("730 / 2430 XP"). Use this while the bar animates.
    /// </summary>
    /// <param name="level">The level the bar belongs to (its XP target is the maximum of the bar).</param>
    /// <param name="updateXpToGo">true: the green text on the right ("... XP to go") counts too; false: it stays as it is.</param>
    public void SetProgress(int level, float fraction, bool updateXpToGo)
    {
        SetBar(fraction);
        int need = LevelSystem.XpForNextLevel(level);
        int xp = Mathf.RoundToInt(Mathf.Clamp01(fraction) * need);
        xpText.text = xp + " / " + need + " XP";
        if (updateXpToGo) rightText.text = (need - xp) + " XP to go";
    }

    public void SetBar(float fraction)
    {
        float shown = fraction <= 0f ? 0f : Mathf.Max(fraction, 0.04f);
        fill.rectTransform.anchorMax = new Vector2(shown, 1f);
        fill.enabled = shown > 0f;
    }

    public Image BarFill { get { return fill; } }

    public static float Fraction(int level, int xp)
    {
        return Mathf.Clamp01(xp / (float)LevelSystem.XpForNextLevel(level));
    }
}

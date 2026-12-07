using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.InputSystem;
using System.IO;
using System.Collections;

public class PlaceDetailsManager : MonoBehaviour
{
    [Header("UI References")]
    public TMP_Text nameText;
    public TMP_Text descriptionText;
    //public Button mapLinkButton;
    public Transform categoryContainer;       // Horizontal layout container
    public GameObject categoryBubblePrefab;   // Bubble prefab
    public Image placeImage;                  // Reference to the Image component
    public Button startButton;

    //[Header("Completion Toggle")]
    //public Toggle completedToggle; // Drag your Toggle component here in the Inspector

    private PlaceData currentPlace; // Keep track of the current place object

    // --- Look (tweak here) ---
    private const float BackButtonRadius = 75f;     // half of the 150 px button = round
    private const float ChipRadius = 39f;           // chip height ~ 80 px = pill
    private const float EdgeShadowHeight = 90f;     // how far the shadow reaches onto the picture
    private const float EdgeShadowStrength = 0.30f; // darkness right at the tile edge
    private const float TileCornerRadius = 110f;     // corner radius of the white tile (see the scene: Background)
    // Tile behind the texts: only 25 % opaque = 75 % transparent, the paper background shines through strongly
    private static readonly Color TileBackgroundColor = new Color(1f, 1f, 1f, 0.25f);
    private const int CollapsedLines = 3;           // description lines before "Show more"
    private const float StartHeight = 130f;         // same height as the big buttons on the reward screens
    private const float StartFontSize = 52f;        // same size as the buy button in the shop

    // Stronger than the default card shadow: the back button floats on a (possibly bright) photo
    public static readonly SoftShadow.Layer[] BackButtonShadow =
    {
        new SoftShadow.Layer(0f, -4f, 0.12f),
        new SoftShadow.Layer(0f, -10f, 0.10f),
        new SoftShadow.Layer(0f, -18f, 0.07f),
        new SoftShadow.Layer(0f, -28f, 0.045f),
        new SoftShadow.Layer(-6f, -8f, 0.05f),
        new SoftShadow.Layer(6f, -8f, 0.05f),
    };

    void Start()
    {
        LoadDetails();
        StyleScene();
        BuildQuestInfo();
        MoveHeaderOntoPicture(); // after BuildQuestInfo: that one needs name + chips in their old container
        StartCoroutine(SetupContentScroll());
        StartCoroutine(SetupDescription());
        if (TutorialManager.Instance != null)
        {
            TutorialManager.Instance.Tutorial("start");
        }
    }

    // --- Reward + progress under the chips: "what do I get?" and "how far am I?" ---
    private const float PillHeight = 80f;           // all three pills: same height ...
    private const float PillIconSize = 52f;
    private const float PillFontSize = 36f;         // ... same font size ...
    private const float RowSpacing = 20f;           // ... and the same width (they share the row equally)
    private const float ContainerSpacing = 60f;     // vertical gap between name, chips, pills and the info card (was 40)
    private const float InfoCardRadius = 44f;
    private const float CompletedButtonTint = 0.22f;  // how green the "Completed" button is (0 = cream, 1 = full green)
    private const float StartDrop = 75f;            // start button moves this much further down
    private const float SegmentHeight = 18f;

    private void BuildQuestInfo()
    {
        if (currentPlace == null || currentPlace.tasks == null || categoryContainer == null) return;
        Transform parent = categoryContainer.parent; // the vertical container: name, chips, [new rows], description
        contentContainer = parent as RectTransform;
        TMP_FontAsset font = nameText != null ? nameText.font : null;
        int insertAt = categoryContainer.GetSiblingIndex() + 1;

        // Row 1: reward pills (XP, optional gold / gems, stamp)
        RectTransform rewards = UiKit.NewRect("RewardRow", parent);
        rewards.SetSiblingIndex(insertAt++);
        HorizontalLayoutGroup rewardLayout = rewards.gameObject.AddComponent<HorizontalLayoutGroup>();
        rewardLayout.spacing = RowSpacing;
        rewardLayout.childAlignment = TextAnchor.MiddleCenter;
        rewardLayout.childControlWidth = true;
        rewardLayout.childControlHeight = false;
        rewardLayout.childForceExpandWidth = true; // + flexibleWidth on every pill = all pills equally wide
        rewardLayout.childForceExpandHeight = false;
        LayoutElement rewardsSize = rewards.gameObject.AddComponent<LayoutElement>();
        rewardsSize.preferredHeight = PillHeight + 10f; // + a little room for the pill shadow

        VerticalLayoutGroup containerLayout = parent.GetComponent<VerticalLayoutGroup>();
        if (containerLayout != null) containerLayout.spacing = ContainerSpacing;

        NewPill(font, rewards, "XpPill", null, Color.white, "+" + LevelSystem.QuestXp(currentPlace) + " XP", UiKit.GreenColor);

        // Gold and gems are NOT in places.json: they come out of the quest chest, as a random amount in a range.
        // The stamp stays a surprise (not shown).
        if (currentPlace.tasks.reward != null)
        {
            NewPill(font, rewards, "GoldPill", UiKit.LoadSprite("Shop/icon-coin"), Color.white,
                LevelSystem.ChestGoldMin + "-" + LevelSystem.ChestGoldMax, UiKit.TextColor);
            NewPill(font, rewards, "GemsPill", UiKit.LoadSprite("Shop/icon-gem"), Color.white,
                LevelSystem.ChestGemsMin + "-" + LevelSystem.ChestGemsMax, UiKit.TextColor);
        }

        // Order under the picture: "Rewards" + pills, description card, "Progress" + progress card
        // One big, lightly white see-through panel holds rewards, description and progress
        RectTransform panel = NewPanel(parent);
        RectTransform descriptionCard = NewWhiteCard("DescriptionCard", parent, 40, 44); // description + progress in ONE white card, outside the see-through panel
        descriptionCard.GetComponent<VerticalLayoutGroup>().spacing = 50f; // more space between the description and the progress row
        if (descriptionText != null) descriptionText.transform.SetParent(descriptionCard, false); // moves into its card

        // each block = a small group: grey heading + content, close together (the gap BETWEEN groups stays large)
        RectTransform rewardsSection = NewSection(panel, "RewardsSection");
        NewSectionHeading(font, rewardsSection, "Rewards");
        rewards.SetParent(rewardsSection, false);

        // Progress: "2/4 tasks" + one segment per task (green = done)
        int total = 0, done = 0;
        CountTask(currentPlace.tasks.arrive != null, currentPlace.tasks.arrive != null && currentPlace.tasks.arrive.completed, ref total, ref done);
        CountTask(currentPlace.tasks.photo != null && currentPlace.tasks.photo.path != null, currentPlace.tasks.photo != null && currentPlace.tasks.photo.completed, ref total, ref done);
        CountTask(currentPlace.tasks.quiz != null && currentPlace.tasks.quiz.questions != null && currentPlace.tasks.quiz.questions.Count > 0,
            currentPlace.tasks.quiz != null && currentPlace.tasks.quiz.completed, ref total, ref done);
        CountTask(currentPlace.tasks.reward != null && currentPlace.tasks.reward.reward != null,
            currentPlace.tasks.reward != null && currentPlace.tasks.reward.completed, ref total, ref done);

        RectTransform progressCard = null;
        if (total > 0)
        {
            progressCard = descriptionCard; // the progress row goes into the same white card (no heading: the word "Progress" stands in the row)

            RectTransform progress = UiKit.NewRect("TaskProgress", progressCard);
            HorizontalLayoutGroup progressLayout = progress.gameObject.AddComponent<HorizontalLayoutGroup>();
            progressLayout.spacing = 12f;
            progressLayout.childAlignment = TextAnchor.MiddleLeft;
            progressLayout.childControlWidth = true;
            progressLayout.childControlHeight = false;
            progressLayout.childForceExpandWidth = false;
            progressLayout.childForceExpandHeight = false;
            LayoutElement progressSize = progress.gameObject.AddComponent<LayoutElement>();
            progressSize.preferredHeight = 56f;

            TextMeshProUGUI label = UiKit.NewText(font, "Label", progress, "Progress", 36f, SectionHeadingColor, TextAlignmentOptions.MidlineLeft); // Midline: really centred in the row (plain "Left" = top-aligned in TMP)
            label.fontStyle = FontStyles.Bold;
            label.rectTransform.sizeDelta = new Vector2(0f, 56f);
            label.margin = new Vector4(0f, 0f, 14f, 0f);

            for (int i = 0; i < total; i++)
            {
                Image segment = UiKit.NewImage("Segment" + i, progress, null, i < done ? UiKit.GreenColor : UiKit.TrackColor);
                UiKit.MakeRounded(segment);
                segment.pixelsPerUnitMultiplier = 48f / (SegmentHeight / 2f); // fully round ends
                segment.color = i < done ? UiKit.GreenColor : UiKit.TrackColor;
                segment.raycastTarget = false;
                segment.rectTransform.sizeDelta = new Vector2(0f, SegmentHeight);
                LayoutElement segmentSize = segment.gameObject.AddComponent<LayoutElement>();
                segmentSize.flexibleWidth = 1f; // all segments share the remaining width equally
                segmentSize.minWidth = 20f;
            }
        }

        // Put everything into the final order (the pieces were created one after the other, not in this order)
        descriptionCard.SetSiblingIndex(insertAt - 1); // white card (description + progress) first ...
        panel.SetSiblingIndex(insertAt);                // ... then the see-through area with the rewards
    }

    // Big see-through white area behind the three blocks
    private const float PanelAlpha = 0.35f;
    private const float PanelRadius = 60f;
    private static RectTransform NewPanel(Transform parent)
    {
        RectTransform panel = UiKit.NewRect("InfoPanel", parent);
        Image image = panel.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(image);
        image.pixelsPerUnitMultiplier = 48f / PanelRadius;
        image.color = new Color(1f, 1f, 1f, PanelAlpha);
        image.raycastTarget = false;
        VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(30, 30, 36, 36);
        layout.spacing = 44f;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return panel;
    }

    // White rounded card with shadow; its content stacks vertically
    private static RectTransform NewWhiteCard(string name, Transform parent, int sidePadding, int verticalPadding)
    {
        RectTransform card = UiKit.NewRect(name, parent);
        Image cardImage = card.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(cardImage);
        cardImage.pixelsPerUnitMultiplier = 48f / InfoCardRadius;
        cardImage.color = Color.white;
        cardImage.raycastTarget = false;
        UiKit.AddCardShadow(card.gameObject);
        VerticalLayoutGroup cardLayout = card.gameObject.AddComponent<VerticalLayoutGroup>();
        cardLayout.padding = new RectOffset(sidePadding, sidePadding, verticalPadding, verticalPadding);
        cardLayout.spacing = 26f;
        cardLayout.childAlignment = TextAnchor.UpperLeft;
        cardLayout.childControlWidth = true;
        cardLayout.childControlHeight = true;
        cardLayout.childForceExpandWidth = true;
        cardLayout.childForceExpandHeight = false;
        return card;
    }

    // Group of heading + content: the heading sits close above its content
    private const float SectionGap = 12f;
    private static RectTransform NewSection(Transform parent, string name)
    {
        RectTransform section = UiKit.NewRect(name, parent);
        VerticalLayoutGroup layout = section.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = SectionGap;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return section;
    }

    // Small grey section title ("Rewards", "Progress") above a block
    private static readonly Color SectionHeadingColor = new Color(0.52f, 0.50f, 0.48f, 1f);
    private const float SectionHeadingSize = 40f;
    private static RectTransform NewSectionHeading(TMP_FontAsset font, Transform parent, string text)
    {
        TextMeshProUGUI heading = UiKit.NewText(font, text + "Heading", parent, text, SectionHeadingSize, SectionHeadingColor, TextAlignmentOptions.Left);
        heading.fontStyle = FontStyles.Bold;
        heading.raycastTarget = false;
        LayoutElement size = heading.gameObject.AddComponent<LayoutElement>();
        size.preferredHeight = SectionHeadingSize + 6f;
        return heading.rectTransform;
    }
    private static void CountTask(bool exists, bool completed, ref int total, ref int done)
    {
        if (!exists) return;
        total++;
        if (completed) done++;
    }

    // White pill with shadow: optional icon + text (like the gold / gem chips in the shop)
    private static RectTransform NewPill(TMP_FontAsset font, RectTransform parent, string name, Sprite icon, Color iconTint, string text, Color textColor)
    {
        RectTransform pill = UiKit.NewRect(name, parent);
        pill.sizeDelta = new Vector2(0f, PillHeight);

        Image background = pill.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(background);
        background.pixelsPerUnitMultiplier = 48f / (PillHeight / 2f); // corner radius = half the height: a pill
        background.color = Color.white;
        background.raycastTarget = false;
        UiKit.AddCardShadow(pill.gameObject);

        HorizontalLayoutGroup layout = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(icon != null ? 16 : 40, 40, 0, 0);
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        if (icon != null)
        {
            Image iconImage = UiKit.NewImage("Icon", pill, icon, iconTint);
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            iconImage.rectTransform.sizeDelta = new Vector2(PillIconSize, PillIconSize);
            LayoutElement iconSize = iconImage.gameObject.AddComponent<LayoutElement>();
            iconSize.preferredWidth = PillIconSize;
            iconSize.preferredHeight = PillIconSize;
        }

        TextMeshProUGUI label = UiKit.NewText(font, "Text", pill, text, PillFontSize, textColor, TextAlignmentOptions.Left);
        label.fontStyle = FontStyles.Bold;
        label.textWrappingMode = TextWrappingModes.NoWrap; // never "+200\nXP"
        label.rectTransform.sizeDelta = new Vector2(0f, PillHeight);

        // Same width for every pill: tiny preferred width + equal flexible share of the row
        LayoutElement pillSize = pill.gameObject.AddComponent<LayoutElement>();
        pillSize.minWidth = 0f;
        pillSize.preferredWidth = 10f;
        pillSize.flexibleWidth = 1f;
        return pill;
    }

    // Back button shadow + soft shadow from the white tile onto the picture
    private void StyleScene()
    {
        GameObject canvasObject = GameObject.Find("Canvas");
        if (canvasObject == null) return;
        Transform canvas = canvasObject.transform;

        Transform back = canvas.Find("BackButton");
        if (back != null) UiKit.AddShadowBehind(back.gameObject, BackButtonRadius, false, BackButtonShadow);

        // The white tile = the "Background" child that does not cover the whole screen
        RectTransform tile = null;
        foreach (Transform child in canvas)
        {
            RectTransform childRect = child as RectTransform;
            if (child.name == "Background" && childRect != null && childRect.anchorMax.y < 0.99f)
            {
                tile = childRect;
                break;
            }
        }
        if (tile == null) return;
        tileRect = tile;

        // The tile is slightly see-through, so a shadow BEHIND it would shine through.
        // Therefore: a shadow image that lies only OUTSIDE the tile: along the top edge AND around the two rounded corners.
        GameObject strip = new GameObject("TileEdgeShadow", typeof(RectTransform), typeof(Image));
        RectTransform stripRect = (RectTransform)strip.transform;
        stripRect.SetParent(canvas, false);
        stripRect.SetSiblingIndex(tile.GetSiblingIndex()); // after the picture, before the tile
        stripRect.anchorMin = new Vector2(0f, tile.anchorMax.y);
        stripRect.anchorMax = new Vector2(1f, tile.anchorMax.y);
        stripRect.pivot = new Vector2(0.5f, 0.5f);
        // reaches from (corner radius) below the tile's top edge to (shadow height) above it
        stripRect.sizeDelta = new Vector2(0f, TileCornerRadius + EdgeShadowHeight);
        stripRect.anchoredPosition = new Vector2(0f, (EdgeShadowHeight - TileCornerRadius) * 0.5f);

        Image stripImage = strip.GetComponent<Image>();
        stripImage.sprite = TileShadowSprite();
        stripImage.type = Image.Type.Sliced; // corners stay as drawn, only the middle stretches
        stripImage.color = new Color(0f, 0f, 0f, EdgeShadowStrength);
        stripImage.raycastTarget = false;

        ReplaceTileFill(canvas, tile);
    }

    // The tile's gradient (white on top, fading out into the paper) is switched off and replaced by a plain, fully white
    // fill with the same rounded top corners. (To go back to the gradient: delete this method call in StyleScene.)
    private void ReplaceTileFill(Transform canvas, RectTransform tile)
    {
        Graphic oldFill = tile.GetComponent<Graphic>();
        if (oldFill != null) oldFill.enabled = false;

        RectTransform fill = UiKit.NewRect("TileBackground", canvas);
        fill.SetSiblingIndex(tile.GetSiblingIndex()); // after the shadow, before the texts
        fill.anchorMin = tile.anchorMin;
        fill.anchorMax = tile.anchorMax;
        fill.offsetMin = new Vector2(0f, -300f);       // lower corners lie below the screen, only the top ones are visible
        fill.offsetMax = Vector2.zero;

        // The tile is see-through, so the picture must not shine through it: the picture is cut out around the tile
        MaskPictureAroundTile(canvas, tile);

        Image image = fill.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(image);
        image.pixelsPerUnitMultiplier = 48f / TileCornerRadius;
        image.color = TileBackgroundColor;
        image.raycastTarget = false;
    }

    private RectTransform tileRect;
    private const float HeroSideMargin = 50f;      // name + chips on the picture: same side margin as everywhere
    private const float HeroBottomGap = 36f;       // distance from the white tile
    private const float HeroFadeHeight = 950f;     // how far the dark gradient reaches up the picture
    private const float HeroFadeStrength = 1f;

    // Name (white) and category chips sit ON the picture, bottom left, over a dark gradient (like the banner of the place list).
    // The white tile below then has room for rewards, progress and description.
    private void MoveHeaderOntoPicture()
    {
        if (tileRect == null || nameText == null || categoryContainer == null || placeImage == null) return;
        Transform canvas = tileRect.parent;
        float top = tileRect.anchorMax.y;

        // 1. dark gradient from the bottom edge of the picture upwards (above the picture, below everything else)
        RectTransform fade = UiKit.NewRect("HeroFade", canvas);
        fade.SetSiblingIndex((pictureRoot != null ? pictureRoot : placeImage.transform).GetSiblingIndex() + 1);
        fade.anchorMin = new Vector2(0f, top);
        fade.anchorMax = new Vector2(1f, top);
        fade.sizeDelta = new Vector2(0f, HeroFadeHeight);
        // The sprite is dark at the top; flipped (scale -1) = dark at the bottom. Flipping mirrors around the pivot:
        // pivot at the top edge of the rect -> after the flip the rect stands ABOVE the tile edge, on the picture.
        fade.pivot = new Vector2(0.5f, 1f);
        fade.localScale = new Vector3(1f, -1f, 1f);
        fade.anchoredPosition = Vector2.zero;
        Image fadeImage = fade.gameObject.AddComponent<Image>();
        fadeImage.sprite = UiKit.FadeDownSprite();
        fadeImage.color = new Color(0f, 0f, 0f, HeroFadeStrength);
        fadeImage.raycastTarget = false;

        // 2. container for name + chips, bottom left, standing on the tile edge
        RectTransform hero = UiKit.NewRect("HeroInfo", canvas);
        hero.anchorMin = new Vector2(0f, top);
        hero.anchorMax = new Vector2(1f, top);
        hero.pivot = new Vector2(0.5f, 0f);
        hero.offsetMin = new Vector2(HeroSideMargin, HeroBottomGap);
        hero.offsetMax = new Vector2(-HeroSideMargin, HeroBottomGap);
        VerticalLayoutGroup layout = hero.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 22f;
        layout.childAlignment = TextAnchor.LowerLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = hero.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        nameText.transform.SetParent(hero, false);
        // The category chips (e.g. "Must-See") stay in the beige tile, at the very top: the title can sit lower on the picture
        if (categoryContainer.parent != null) categoryContainer.SetSiblingIndex(0);
        nameText.color = Color.white;
    }

    private RectTransform pictureRoot; // the mask object around the picture

    // The picture reaches down behind the two rounded top corners of the white tile, but NOT behind the tile itself
    // (the tile is see-through, the picture would shine through the text area). Solution: a Mask whose shape is
    // "everything except the tile": the picture is a child of it and only shows where the mask has alpha.
    private void MaskPictureAroundTile(Transform canvas, RectTransform tile)
    {
        if (placeImage == null) return;
        RectTransform pictureRect = placeImage.rectTransform;
        int slot = pictureRect.GetSiblingIndex();

        GameObject go = new GameObject("PictureMask", typeof(RectTransform), typeof(Image), typeof(Mask));
        go.layer = canvas.gameObject.layer;
        RectTransform maskRect = (RectTransform)go.transform;
        maskRect.SetParent(canvas, false);
        maskRect.SetSiblingIndex(slot);
        maskRect.anchorMin = new Vector2(0f, tile.anchorMax.y);
        maskRect.anchorMax = new Vector2(1f, 1f);
        maskRect.offsetMin = new Vector2(0f, -TileCornerRadius); // reaches down by the corner radius
        maskRect.offsetMax = Vector2.zero;

        Image maskImage = go.GetComponent<Image>();
        maskImage.sprite = PictureMaskSprite();
        maskImage.type = Image.Type.Sliced;
        maskImage.raycastTarget = false;
        go.GetComponent<Mask>().showMaskGraphic = false;

        // the picture keeps its width logic (horizontal anchors), vertically it fills the mask
        pictureRect.SetParent(maskRect, false);
        pictureRect.anchorMin = new Vector2(pictureRect.anchorMin.x, 0f);
        pictureRect.anchorMax = new Vector2(pictureRect.anchorMax.x, 1f);
        pictureRect.offsetMin = new Vector2(pictureRect.offsetMin.x, 0f);
        pictureRect.offsetMax = new Vector2(pictureRect.offsetMax.x, 0f);
        pictureRoot = maskRect;

        // The little triangles next to the rounded corners of the tile: black (instead of showing the picture).
        // The black strip is a child of the mask, so it is cut to the same shape: it only shows OUTSIDE the tile's corners.
        RectTransform corners = UiKit.NewRect("CornerBlack", maskRect);
        corners.anchorMin = new Vector2(0f, 0f);
        corners.anchorMax = new Vector2(1f, 0f);
        corners.pivot = new Vector2(0.5f, 0f);
        corners.anchoredPosition = Vector2.zero;
        corners.sizeDelta = new Vector2(0f, TileCornerRadius);
        Image cornersImage = corners.gameObject.AddComponent<Image>();
        cornersImage.color = Color.black;
        cornersImage.raycastTarget = false;
    }

    private static Sprite pictureMaskSprite;

    // Alpha 1 everywhere, except inside the tile's rounded corner area (the bottom TileCornerRadius rows): alpha 0 there.
    // Sliced: the two corner pieces stay as drawn, the middle stretches (there the tile is simply "everything below the top edge").
    private static Sprite PictureMaskSprite()
    {
        if (pictureMaskSprite != null) return pictureMaskSprite;

        int r = Mathf.RoundToInt(TileCornerRadius);
        int width = 2 * r + 2;
        int height = r + 2;
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[width * height];
        for (int row = 0; row < height; row++)
        {
            float yBelowTop = r - (row + 0.5f); // distance below the tile's top edge (row 0 = bottom, r below it)
            for (int col = 0; col < width; col++)
            {
                float alpha = 1f;
                if (yBelowTop > 0f)
                {
                    float x = col + 0.5f;
                    float fromSide = Mathf.Min(x, width - x);           // distance to the nearest side
                    float dx = Mathf.Max(0f, r - fromSide);
                    float dy = r - yBelowTop;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;      // < 0: inside the tile
                    alpha = Mathf.Clamp01(dist + 0.5f);
                }
                pixels[row * width + col] = new Color(1f, 1f, 1f, alpha);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();

        pictureMaskSprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(r, r, r, 0f));
        return pictureMaskSprite;
    }
    // ---------- The content under the picture scrolls (if it is longer than the white area) ----------

    private RectTransform contentContainer;          // the vertical container with description, rewards, progress
    private const float ContentSideMargin = 50f;     // same side margin as the title on the picture
    private const float ContentTopInset = 30f;       // below the rounded corners of the tile
    private const float ContentBottomGap = 30f;      // above the Start button

    private IEnumerator SetupContentScroll()
    {
        if (contentContainer == null) yield break;
        yield return null; // one frame: the canvas must know its size and the Start button its final position

        RectTransform canvasRect = contentContainer.parent as RectTransform;
        if (canvasRect == null) yield break;

        // Window (viewport): same place as the container before, but with the common side margin and above the Start button
        RectTransform view = UiKit.NewRect("ContentScroll", canvasRect);
        view.SetSiblingIndex(contentContainer.GetSiblingIndex());
        view.anchorMin = contentContainer.anchorMin;
        view.anchorMax = contentContainer.anchorMax;
        float bottom = 0f;
        if (startButton != null)
        {
            Vector3[] corners = new Vector3[4];
            ((RectTransform)startButton.transform).GetWorldCorners(corners);
            float startTop = canvasRect.InverseTransformPoint(corners[1]).y;
            bottom = startTop - canvasRect.rect.yMin + ContentBottomGap; // the window's bottom edge sits at the canvas bottom (anchor y = 0)
        }
        view.offsetMin = new Vector2(ContentSideMargin, bottom);
        view.offsetMax = new Vector2(-ContentSideMargin, -ContentTopInset);
        view.gameObject.AddComponent<RectMask2D>();
        Image catcher = view.gameObject.AddComponent<Image>(); // invisible, only so dragging works anywhere in the window
        catcher.color = new Color(1f, 1f, 1f, 0f);

        // The container becomes the scrolled content: hangs at the top, as high as its children need
        contentContainer.SetParent(view, false);
        contentContainer.anchorMin = new Vector2(0f, 1f);
        contentContainer.anchorMax = new Vector2(1f, 1f);
        contentContainer.pivot = new Vector2(0.5f, 1f);
        contentContainer.anchoredPosition = Vector2.zero;
        contentContainer.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = contentContainer.GetComponent<VerticalLayoutGroup>();
        if (layout != null)
        {
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(0, 0, 0, (int)ContentBottomGap);
        }
        ContentSizeFitter fitter = contentContainer.GetComponent<ContentSizeFitter>();
        if (fitter == null) fitter = contentContainer.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = contentContainer;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
    }
    private static Sprite tileShadowSprite;

    // Draws the shadow outside a rounded rectangle (rounded at the top): 1 at the edge, fading to 0 after EdgeShadowHeight,
    // nothing inside. Texel = canvas unit. Uses the "distance to a rounded box" formula, like a tiny shader on the CPU.
    private static Sprite TileShadowSprite()
    {
        if (tileShadowSprite != null) return tileShadowSprite;

        int r = Mathf.RoundToInt(TileCornerRadius);
        int b = Mathf.RoundToInt(EdgeShadowHeight);
        int width = 2 * (r + b) + 2;
        int height = r + b;
        float halfWidth = width * 0.5f;
        const float boxHalfHeight = 500f; // the tile is much taller than the texture

        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[width * height];
        for (int row = 0; row < height; row++)
        {
            float y = r - (row + 0.5f); // distance below the tile's top edge (negative = above it); row 0 is the bottom
            for (int col = 0; col < width; col++)
            {
                float x = col + 0.5f;
                float qx = Mathf.Abs(x - halfWidth) - (halfWidth - r);
                float qy = Mathf.Abs(y - boxHalfHeight) - (boxHalfHeight - r);
                float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                float t = Mathf.Clamp01(1f - d / b);
                pixels[row * width + col] = new Color(0f, 0f, 0f, d > 0f ? t * t : 0f);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();

        tileShadowSprite = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(r + b, 0f, r + b, 0f));
        return tileShadowSprite;
    }

    // Long description: 3 lines + "Show more" / "Show less"
    private IEnumerator SetupDescription()
    {
        if (descriptionText == null) yield break;
        yield return null; // wait one frame so the layout has given the text its real width

        descriptionText.overflowMode = TextOverflowModes.Overflow;
        descriptionText.maxVisibleLines = 99999;
        descriptionText.ForceMeshUpdate();
        if (descriptionText.textInfo.lineCount <= CollapsedLines) yield break; // short text: nothing to fold

        Transform parent = descriptionText.transform.parent;
        TextMeshProUGUI toggle = UiKit.NewText(descriptionText.font, "DescriptionToggle", parent, "Show more", 38f, UiKit.GreenColor, TextAlignmentOptions.Left);
        toggle.fontStyle = FontStyles.Bold;
        toggle.raycastTarget = true;
        toggle.transform.SetSiblingIndex(descriptionText.transform.GetSiblingIndex() + 1);
        toggle.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
        Button toggleButton = toggle.gameObject.AddComponent<Button>();
        toggleButton.targetGraphic = toggle;

        // The text gets an explicit height (3 lines when folded, full height when open). The layout follows this height,
        // so the card grows/shrinks with the text, and we can animate it: the text unfolds downwards.
        ContentSizeFitter oldFitter = descriptionText.GetComponent<ContentSizeFitter>();
        if (oldFitter != null) oldFitter.enabled = false;
        LayoutElement textSize = descriptionText.GetComponent<LayoutElement>();
        if (textSize == null) textSize = descriptionText.gameObject.AddComponent<LayoutElement>();
        textSize.flexibleHeight = 0f;

        float width = descriptionText.rectTransform.rect.width;
        float fullHeight = descriptionText.GetPreferredValues(descriptionText.text, width, 0f).y;
        float lineHeight = fullHeight / descriptionText.textInfo.lineCount;
        float foldedHeight = lineHeight * CollapsedLines;

        bool expanded = false;
        float current = foldedHeight;
        Coroutine running = null;

        descriptionText.overflowMode = TextOverflowModes.Ellipsis; // "..." at the end of line 3 while folded
        descriptionText.maxVisibleLines = CollapsedLines;
        textSize.preferredHeight = current;
        toggle.text = "Show more";

        toggleButton.onClick.AddListener(() =>
        {
            expanded = !expanded;
            toggle.text = expanded ? "Show less" : "Show more";
            if (running != null) StopCoroutine(running);
            running = StartCoroutine(AnimateDescription());
        });

        IEnumerator AnimateDescription()
        {
            if (expanded) // show all lines first, then grow
            {
                descriptionText.overflowMode = TextOverflowModes.Overflow;
                descriptionText.maxVisibleLines = 99999;
            }

            float from = current;
            float to = expanded ? fullHeight : foldedHeight;
            const float duration = 0.25f;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                current = Mathf.Lerp(from, to, k);
                textSize.preferredHeight = current;
                RebuildAround();
                yield return null;
            }
            current = to;
            textSize.preferredHeight = current;
            RebuildAround();

            if (!expanded) // folded again: "..." back at the end of line 3
            {
                descriptionText.overflowMode = TextOverflowModes.Ellipsis;
                descriptionText.maxVisibleLines = CollapsedLines;
            }
            running = null;
        }

        void RebuildAround()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentContainer != null ? contentContainer : (RectTransform)parent);
        }
    }

    // White pill with shadow, like the gold/gem chips in the shop
    private void StyleCategoryChip(GameObject bubble)
    {
        Image outline = bubble.GetComponent<Image>();
        if (outline != null) outline.color = Color.white;      // the teal outline becomes the white chip body

        Transform inner = bubble.transform.Find("Image");
        if (inner != null) inner.gameObject.SetActive(false);  // cream inner fill not needed any more

        TMP_Text label = bubble.GetComponentInChildren<TMP_Text>();
        if (label != null) label.fontStyle = FontStyles.Bold;

        UiKit.AddShadowBehind(bubble, ChipRadius);
    }

    void Update()
    {
        
    }

    void LoadDetails()
    {
        if (DataManager.Instance == null)
        {
            Debug.LogError("DataManager not found!");
            return;
        }

        string placeId = DataManager.Instance.selectedPlaceId;
        currentPlace = DataManager.Instance.placeDatabase.places.Find(p => p.id == placeId);

        if (currentPlace == null)
        {
            Debug.LogError("Place data not found for ID: " + placeId);
            return;
        }

        // Populate Name & Description
        if (nameText != null) nameText.text = currentPlace.name;
        if (descriptionText != null) descriptionText.text = currentPlace.description;

        // Setup Google Maps Link Button
        /*
        if (mapLinkButton != null)
        {
            mapLinkButton.onClick.RemoveAllListeners();
            mapLinkButton.onClick.AddListener(() => {
                if (!string.IsNullOrEmpty(currentPlace.link))
                {
                    Application.OpenURL(currentPlace.link);
                }
            });
        }
        */

        // Populate Categories in Bubbles
        if (categoryContainer != null && categoryBubblePrefab != null && currentPlace.categories != null)
        {
            foreach (Transform child in categoryContainer)
            {
                Destroy(child.gameObject);
            }
            foreach (string cat in currentPlace.categories)
            {
                GameObject bubble = Instantiate(categoryBubblePrefab, categoryContainer);
                TMP_Text bubbleText = bubble.GetComponentInChildren<TMP_Text>();
                if (bubbleText != null) bubbleText.text = cat;
                StyleCategoryChip(bubble);
            }
        }

        // Setup Toggle State & Persistence Listener
        /*
        if (completedToggle != null) {
            // Set initial toggle state without firing the listener event
            completedToggle.SetIsOnWithoutNotify(currentPlace.completed);

            // Listen for user clicks to update completion and save to JSON
            completedToggle.onValueChanged.RemoveAllListeners();
            completedToggle.onValueChanged.AddListener((bool isOn) =>
            {
                currentPlace.completed = isOn;

                // Save changes instantly to the JSON file via DataManager
                if (DataManager.Instance != null)
                {
                    DataManager.Instance.SaveData();
                    Debug.Log($"Place '{currentPlace.name}' completion state saved as: {isOn}");
                }
            });
        }
        */
        if (startButton != null) {
            // Bind the button to change the scene to "PlaceStartScene"
            startButton.onClick.RemoveAllListeners();
            startButton.onClick.AddListener(() => {
                SceneManager.LoadScene("PlaceStartScene");
            });

            // Get references to the button's text and image components
            TMP_Text btnText = startButton.GetComponentInChildren<TMP_Text>();
            Image btnImage = startButton.GetComponent<Image>();
            Transform childImageTransform = startButton.transform.Find("Background");
            Image btnBackgroundImage = childImageTransform != null ? childImageTransform.GetComponent<Image>() : null;

            RectTransform startRect = (RectTransform)startButton.transform;
            // flatter, like the buttons on the other pages: fixed height instead of stretching between two anchors
            float centerY = (startRect.anchorMin.y + startRect.anchorMax.y) * 0.5f;
            startRect.anchorMin = new Vector2(startRect.anchorMin.x, centerY);
            startRect.anchorMax = new Vector2(startRect.anchorMax.x, centerY);
            startRect.sizeDelta = new Vector2(startRect.sizeDelta.x, StartHeight);
            startRect.anchoredPosition += new Vector2(0f, -StartDrop); // a bit lower

            // Same look as the buy button in the shop: 52 bold, normal upper/lower case (no caps)
            if (btnText != null)
            {
                btnText.text = "Start";
                btnText.enableAutoSizing = false;
                btnText.fontSize = StartFontSize;
                btnText.fontStyle = FontStyles.Bold;
                btnText.color = UiKit.CardColor;
            }

            // Route start = the typical app green (the finished state below is the softer "done" green)
            if (btnBackgroundImage != null) btnBackgroundImage.enabled = false;
            if (btnImage != null) btnImage.color = UiKit.GreenColor;

            // Completed: still tappable (view the route), so a calm light green "done" state instead of red
            if (currentPlace.completed) {
                if (btnText != null) {
                    btnText.text = "Completed";
                    btnText.color = Color.white;
                }
                if (btnImage != null)
                    btnImage.color = BoarTrail.DoneGreen; // the app green with a light white veil, like the done circles on the route
            }
        }

        // Load and Setup Place Image
        if (placeImage != null && currentPlace != null)
        {
            // Name without extension (Resources.Load expects that); the placeholder if there is no image or it is missing
            string imageName = PlaceImages.ResolveName(currentPlace.image);
            Sprite loadedSprite = Resources.Load<Sprite>("Images/" + imageName);

            if (loadedSprite != null)
            {
                placeImage.sprite = loadedSprite;

                // Keep height intact and calculate width based on aspect ratio to overflow sides
                RectTransform rectTransform = placeImage.GetComponent<RectTransform>();
                if (rectTransform != null)
                {
                    float currentHeight = rectTransform.rect.height;
                    if (currentHeight <= 0) currentHeight = rectTransform.sizeDelta.y;

                    float spriteAspect = (float)loadedSprite.rect.width / loadedSprite.rect.height;
                    float targetWidth = currentHeight * spriteAspect;

                    // Switch horizontal anchors to center so it overflows equally to both sides
                    rectTransform.anchorMin = new Vector2(0.5f, rectTransform.anchorMin.y);
                    rectTransform.anchorMax = new Vector2(0.5f, rectTransform.anchorMax.y);
                    rectTransform.sizeDelta = new Vector2(targetWidth, rectTransform.sizeDelta.y);
                }
            }
            else
            {
                Debug.LogWarning($"Could not load image from Resources/Images/{imageName} (filename in data: {currentPlace.image})");
            }
        }
    }
}
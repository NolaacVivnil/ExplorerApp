using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class PlaceCardPopulator : MonoBehaviour
{
    [Header("UI References")]
    public Transform scrollContent;        // The Content rect transform inside Scroll View
    public GameObject placeCardPrefab;     // Your PlaceCardPrefab
    public TMP_Text headerTitleText;       // Optional: To display the category name
    public GameObject categoryImage;

    // Mapping dictionary with sprite names and mapped background colors
    private static readonly Dictionary<string, string> CategoryMapping = new Dictionary<string, string>()
    {
        { "Must-See", "cat-mustsee" },
        { "Culture", "cat-culture" },
        { "Nature", "cat-nature" },
        { "Shopping", "cat-shopping" },
        { "Sport", "cat-sport" },
        { "WHAT'S NEARBY?", "cat-nearby" }
    };

    void Start()
    {
        PopulateList();
    }

    // ---------- Same look as the chest cards in the shop: margin, gap, card colour and shadow ----------

    private static readonly Color CardColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);
    private const float SideMargin = 50f;     // shop: padding 50
    private const float GridGap = 40f;        // shop: spacing 40
    private const float CardCornerRadius = 50f; // radius of the rounded corners in the prefab

    // Margin and gap like in the shop. The cell size comes from AutoGridLayoutColumns (already on the content object),
    // so the cards end exactly SideMargin from the screen edges.
    private void ConfigureGrid()
    {
        GridLayoutGroup grid = scrollContent.GetComponent<GridLayoutGroup>();
        if (grid == null)
            return;

        grid.padding = new RectOffset((int)SideMargin, (int)SideMargin, 40, 40);
        grid.spacing = new Vector2(GridGap, GridGap);
        grid.childAlignment = TextAnchor.UpperLeft;

        AutoGridLayoutColumns auto = scrollContent.GetComponent<AutoGridLayoutColumns>();
        if (auto != null)
            auto.UpdateCellSize();
    }

    // ---------- Banner at the top: the category picture as a wide rounded card, title + number of places on it ----------

    private const float BannerTop = 130f;         // distance from the top edge of the screen
    private const float BannerHeight = 320f;
    private const float BannerSideMargin = 50f;  // same side margin as the cards
    private const float BannerCorner = 50f;       // same corner radius as the place cards
    private const float BannerFocusY = 0.5f;      // which part of the (square) picture stays visible: 0 = bottom, 1 = top
    private const float BannerTitleSize = 84f;    // same size as the page titles in the shop, album and profile
    private const float BannerSubtitleSize = 40f;
    private const float BannerTextMargin = 40f;
    private GameObject banner;
    private GameObject bannerCount;                 // "5 places to explore", below the banner
    private const float BannerCountHeight = 56f;

    private void BuildBanner(string title, int placeCount, int completedCount)
    {
        if (categoryImage == null || headerTitleText == null)
            return;

        RectTransform header = categoryImage.transform.parent as RectTransform;
        if (header == null)
            return;

        // The old header (small picture + title) is replaced: take the picture, then hide both
        Image oldImage = categoryImage.GetComponent<Image>();
        Sprite picture = oldImage != null ? oldImage.sprite : null;
        TMP_FontAsset font = headerTitleText.font;
        categoryImage.SetActive(false);
        headerTitleText.gameObject.SetActive(false);

        if (banner != null)
            Destroy(banner);
        if (bannerCount != null)
            Destroy(bannerCount);

        // The banner hangs directly on the canvas (the old header block has its own layout components, which would interfere).
        // The list below starts right under the banner.
        RectTransform canvasRect = header.parent as RectTransform;
        if (canvasRect == null) canvasRect = header;
        RectTransform scrollView = scrollContent.parent != null ? scrollContent.parent.parent as RectTransform : null;
        if (scrollView != null)
        {
            // The scroll view has a FollowBottomEdge (follows the OLD header) which rewrites offsetMax every frame
            // and would undo our value below: switch it off, the banner decides where the list starts now.
            FollowBottomEdge oldFollow = scrollView.GetComponent<FollowBottomEdge>();
            if (oldFollow != null)
                oldFollow.enabled = false;

            // pin the top edge to the top of the screen first, so the offset below really means "distance from the top"
            scrollView.anchorMax = new Vector2(scrollView.anchorMax.x, 1f);
            scrollView.offsetMax = new Vector2(scrollView.offsetMax.x, -(BannerTop + BannerHeight + FilterBarGap + FilterBarHeight + 30f));
        }

        // Banner card: rounded shape that also clips (Mask) its content to the rounded corners
        banner = new GameObject("CategoryBanner", typeof(RectTransform), typeof(Image), typeof(Mask));
        banner.layer = canvasRect.gameObject.layer;
        RectTransform bannerRect = banner.GetComponent<RectTransform>();
        bannerRect.SetParent(canvasRect, false);
        bannerRect.anchorMin = new Vector2(0f, 1f);
        bannerRect.anchorMax = new Vector2(1f, 1f);
        bannerRect.pivot = new Vector2(0.5f, 1f);
        bannerRect.anchoredPosition = new Vector2(0f, -BannerTop);
        bannerRect.sizeDelta = new Vector2(-2f * BannerSideMargin, BannerHeight);

        Image shape = banner.GetComponent<Image>();
        UiKit.MakeRounded(shape);
        shape.pixelsPerUnitMultiplier = 48f / BannerCorner;
        shape.color = Color.white;
        banner.GetComponent<Mask>().showMaskGraphic = false;

        // picture, cropped to the wide format around the focus point (a RawImage can show just a part of the texture)
        if (picture != null)
        {
            GameObject pictureGo = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
            pictureGo.layer = banner.layer;
            RectTransform pictureRect = pictureGo.GetComponent<RectTransform>();
            pictureRect.SetParent(bannerRect, false);
            pictureRect.anchorMin = Vector2.zero;
            pictureRect.anchorMax = Vector2.one;
            pictureRect.offsetMin = pictureRect.offsetMax = Vector2.zero;

            Texture texture = picture.texture;
            float bannerWidth = canvasRect.rect.width > 1f ? canvasRect.rect.width - 2f * BannerSideMargin : 980f;
            float visibleHeight = Mathf.Clamp01((BannerHeight / bannerWidth) * ((float)texture.width / texture.height));
            float y = Mathf.Clamp01(BannerFocusY - visibleHeight / 2f);
            y = Mathf.Min(y, 1f - visibleHeight);

            RawImage raw = pictureGo.GetComponent<RawImage>();
            raw.texture = texture;
            raw.uvRect = new Rect(0f, y, 1f, visibleHeight);
            raw.raycastTarget = false;
        }
        else
        {
            shape.color = UiKit.GreenColor; // no picture for this category: plain colour so the white text stays readable
            banner.GetComponent<Mask>().showMaskGraphic = true;
        }

        // dark gradient from the bottom, so the white text can be read on any picture
        GameObject fade = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        fade.layer = banner.layer;
        RectTransform fadeRect = fade.GetComponent<RectTransform>();
        fadeRect.SetParent(bannerRect, false);
        fadeRect.anchorMin = Vector2.zero;
        fadeRect.anchorMax = new Vector2(1f, 0.95f);
        fadeRect.offsetMin = fadeRect.offsetMax = Vector2.zero;
        fadeRect.localScale = new Vector3(1f, -1f, 1f); // the sprite is dark at the top: turned upside down = dark at the bottom
        Image fadeImage = fade.GetComponent<Image>();
        fadeImage.sprite = UiKit.FadeDownSprite();
        fadeImage.color = new Color(0f, 0f, 0f, 0.9f); // slightly stronger shadow from the bottom behind the title
        fadeImage.raycastTarget = false;

        // title and number of places, bottom left
        TextMeshProUGUI titleLabel = NewBannerText("Title", bannerRect, font, title, BannerTitleSize, Color.white, FontStyles.Bold);
        titleLabel.rectTransform.anchoredPosition = new Vector2(BannerTextMargin, 62f);   // above the count line
        titleLabel.rectTransform.sizeDelta = new Vector2(-2f * BannerTextMargin, 100f);
        // long names ("WHAT'S NEARBY?") get smaller instead of breaking into two lines
        titleLabel.enableAutoSizing = true;
        titleLabel.fontSizeMax = BannerTitleSize;
        titleLabel.fontSizeMin = 44f;
        titleLabel.textWrappingMode = TextWrappingModes.NoWrap;

        // "x of X explored" under the title, on the picture
        string countText = completedCount + " of " + placeCount + " explored";
        TextMeshProUGUI countLabel = NewBannerText("Count", bannerRect, font, countText, BannerSubtitleSize,
            new Color(1f, 1f, 1f, 0.88f), FontStyles.Normal);
        countLabel.rectTransform.anchoredPosition = new Vector2(BannerTextMargin, 22f);
        countLabel.rectTransform.sizeDelta = new Vector2(-2f * BannerTextMargin, 50f);

        // soft shadow behind the banner (a separate element, because the banner clips its content)
        UiKit.AddShadowBehind(banner, BannerCorner, allSides: true);

        BuildFilterBar(canvasRect, font);
    }

    private static TextMeshProUGUI NewBannerText(string name, RectTransform parent, TMP_FontAsset font, string text,
        float size, Color color, FontStyles style)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0f, 0f);

        TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = text;
        label.fontSize = size;
        label.fontStyle = style;
        label.color = color;
        label.alignment = TextAlignmentOptions.BottomLeft;
        label.enableAutoSizing = false;
        label.raycastTarget = false;

        // soft dark edge behind the letters (TextMeshPro "Underlay"): readable on bright and busy pictures.
        // The UI Shadow component does not work on TextMeshPro text, so the font material is used.
        Material material = label.fontMaterial; // own copy for this label
        if (material != null && material.HasProperty("_UnderlayColor"))
        {
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.6f));
            material.SetFloat("_UnderlayOffsetX", 0f);
            material.SetFloat("_UnderlayOffsetY", -0.6f);
            material.SetFloat("_UnderlaySoftness", 0.35f);
        }
        return label;
    }

    private void StyleCard(GameObject card, PlaceData place, string distanceText)
    {
        Image background = card.GetComponent<Image>();
        if (background != null)
            background.color = CardColor;

        UiKit.AddShadowBehind(card, CardCornerRadius, allSides: true); // soft shadow, also sides and top
        StartCoroutine(MakeImageSquare(card, place, distanceText));
    }

    private const float CompletedPictureAlpha = 0.55f; // completed route: how strong the picture still is (1 = unchanged)
    private const float CompletedNameAlpha = 0.6f;     // and its name
    private const float NameFontSize = 44f;   // same as the chest names on the shop cards
    private const float ChipHeight = 60f;         // XP and distance chips on the picture
    private const float ChipFontSize = 34f;
    private const float ChipPadding = 24f;
    private const float ChipMargin = 18f;         // distance of chips and badge from the picture edge
    private const float CheckBadgeSize = 76f;
    private const float PictureEdgeShadowHeight = 60f;    // how far the shadow under the picture reaches
    private const float PictureEdgeShadowStrength = 0.22f; // how dark it is right at the edge (0 - 1)
    private const int NameTopPadding = 22;    // gap between the picture and the name

    // Name in the same size as the chest names in the shop, and under it how much XP the exploration gives.
    private void StyleName(GameObject card)
    {
        TMP_Text nameText = null;
        Transform nameTransform = card.transform.Find("NameText");
        if (nameTransform != null)
        {
            nameText = nameTransform.GetComponent<TMP_Text>();
            if (nameText != null)
            {
                nameText.enableAutoSizing = false;
                nameText.fontSize = NameFontSize;
            }

            // The name sticks to the bottom edge of the picture (FollowBottomEdge): its padding is the gap to the picture
            FollowBottomEdge follow = nameTransform.GetComponent<FollowBottomEdge>();
            if (follow != null)
                follow.padding = NameTopPadding;
        }

        cardFont = nameText != null ? nameText.font : null;
    }

    private TMP_FontAsset cardFont;

    // Small white pill on the picture (XP, distance): text inside, width follows the text
    private RectTransform NewChip(string name, RectTransform parent, string text, Color textColor, bool fitSelf = true,
        float height = ChipHeight, float fontSize = ChipFontSize, float padding = ChipPadding)
    {
        RectTransform chip = UiKit.NewRect(name, parent);
        chip.sizeDelta = new Vector2(0f, height);

        Image background = chip.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(background);
        background.pixelsPerUnitMultiplier = 48f / (height / 2f); // corner radius = half the height: a pill
        background.color = CardColor;
        background.raycastTarget = false;
        UiKit.AddCardShadow(chip.gameObject);

        HorizontalLayoutGroup layout = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset((int)padding, (int)padding, 0, 0);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        if (fitSelf) // inside another layout group (filter bar) that group sizes the chip instead
        {
            ContentSizeFitter fitter = chip.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        TextMeshProUGUI label = UiKit.NewText(cardFont, "Text", chip, text, fontSize, textColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
        return chip;
    }

    // Round green badge with a white check (the one from the quest-complete screen, without the outer ring)
    private RectTransform NewCheckBadge(RectTransform parent)
    {
        RectTransform badge = UiKit.NewRect("CompletedBadge", parent);
        badge.sizeDelta = new Vector2(CheckBadgeSize, CheckBadgeSize);
        UiKit.CenteredImage("Disc", badge, UiSprites.Disc(), UiKit.GreenColor, CheckBadgeSize);
        UiKit.CenteredImage("Check", badge, UiSprites.Check(), Color.white, CheckBadgeSize * 0.62f);
        UiKit.AddCardShadow(badge.GetChild(0).gameObject);
        return badge;
    }

    // Chips and badge on the picture: XP (top left), done-check (top right), distance (bottom right, only in "What's nearby")
    private void BuildPictureOverlays(GameObject card, PlaceData place, string distanceText, float pictureHeight)
    {
        RectTransform cardRect = (RectTransform)card.transform;

        // Completed: no "+200 XP" to chase any more, a quiet "Done" instead
        RectTransform xpChip = place.completed
            ? NewChip("XpChip", cardRect, "Done", UiKit.Faded(UiKit.TextColor, 0.55f))
            : NewChip("XpChip", cardRect, "+" + XpFor(place) + " XP", UiKit.GreenColor);
        xpChip.anchorMin = xpChip.anchorMax = new Vector2(0f, 1f);
        xpChip.pivot = new Vector2(0f, 1f);
        xpChip.anchoredPosition = new Vector2(ChipMargin, -ChipMargin);

        if (place.completed)
        {
            RectTransform check = NewCheckBadge(cardRect);
            check.anchorMin = check.anchorMax = new Vector2(1f, 1f);
            check.pivot = new Vector2(1f, 1f);
            check.anchoredPosition = new Vector2(-ChipMargin, -ChipMargin);
        }

        if (!string.IsNullOrEmpty(distanceText))
        {
            RectTransform distance = NewChip("DistanceChip", cardRect, distanceText, UiKit.TextColor);
            distance.anchorMin = distance.anchorMax = new Vector2(1f, 1f);
            distance.pivot = new Vector2(1f, 0f);
            distance.anchoredPosition = new Vector2(-ChipMargin, -pictureHeight + ChipMargin);

            // Completed route: the picture is faded, so the chip on it gets the same veil: a card-coloured layer of the
            // same pill shape lies over the whole chip (background and text), as strong as the picture is faded.
            if (place.completed)
            {
                RectTransform veil = UiKit.NewRect("FadeVeil", distance);
                veil.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; // not part of the chip's row
                veil.anchorMin = Vector2.zero;
                veil.anchorMax = Vector2.one;
                veil.offsetMin = veil.offsetMax = Vector2.zero;
                Image veilImage = veil.gameObject.AddComponent<Image>();
                UiKit.MakeRounded(veilImage);
                veilImage.pixelsPerUnitMultiplier = 48f / (ChipHeight / 2f); // same pill shape as the chip
                veilImage.color = new Color(CardColor.r, CardColor.g, CardColor.b, 1f - CompletedPictureAlpha);
                veilImage.raycastTarget = false;
            }
        }
    }

    // "350 m" below one kilometre, otherwise "1.2 km". Empty if the position is not known.
    private static string DistanceText(PlaceData place)
    {
        if (LocationManager.Instance == null || !LocationManager.Instance.TryGetDistanceMeters(place.lat, place.lon, out double meters))
            return "";

        if (meters < 1000.0)
            return (Mathf.Max(10, Mathf.RoundToInt((float)meters / 10f) * 10)) + " m";
        return (meters / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km";
    }

    private static int XpFor(PlaceData place)
    {
        return LevelSystem.QuestXp(place); // the real XP of the quest (same number as on the details page and after the quest)
    }

    // The prefab was made for a card width of about 420 with a 420 high picture. The cards are wider now,
    // so the picture gets the card's width as height (square again) once the grid has calculated the size.
    private System.Collections.IEnumerator MakeImageSquare(GameObject card, PlaceData place, string distanceText)
    {
        yield return null;
        if (card == null)
            yield break;

        RectTransform cardRect = card.transform as RectTransform;
        Transform imageTransform = card.transform.Find("Image");
        float width = cardRect.rect.width;
        if (imageTransform == null || width <= 1f)
            yield break;

        RectTransform imageRect = imageTransform as RectTransform;
        imageRect.sizeDelta = new Vector2(imageRect.sizeDelta.x, width);

        // Completed route: picture and name a bit faded (not fully grey, so it does not look "locked").
        // The picture becomes see-through over the cream card: lighter and less colourful, its rounded corners stay.
        if (place.completed)
        {
            Image pictureImage = imageTransform.GetComponent<Image>();
            if (pictureImage != null)
                pictureImage.color = new Color(1f, 1f, 1f, CompletedPictureAlpha);

            Transform nameTransform = card.transform.Find("NameText");
            TMP_Text nameLabel = nameTransform != null ? nameTransform.GetComponent<TMP_Text>() : null;
            if (nameLabel != null)
                nameLabel.color = UiKit.Faded(nameLabel.color, CompletedNameAlpha);
        }

        // Small shadow on the white part, directly under the picture, so the picture is clearly separated from the white area
        GameObject edge = new GameObject("PictureEdgeShadow", typeof(RectTransform), typeof(Image));
        edge.layer = card.layer;
        RectTransform edgeRect = edge.GetComponent<RectTransform>();
        edgeRect.SetParent(card.transform, false);
        edgeRect.anchorMin = new Vector2(0f, 1f);
        edgeRect.anchorMax = new Vector2(1f, 1f);
        // Flipping (scale -1) mirrors around the pivot: with the pivot at the top edge, the strip ends up ABOVE it, i.e. inside the picture
        edgeRect.pivot = new Vector2(0.5f, 1f);
        edgeRect.anchoredPosition = new Vector2(0f, -width);   // pivot = bottom edge of the picture
        edgeRect.sizeDelta = new Vector2(0f, PictureEdgeShadowHeight);
        edgeRect.localScale = new Vector3(1f, -1f, 1f);        // sprite is dark at the top: flipped = dark at the bottom edge
        Image edgeImage = edge.GetComponent<Image>();
        edgeImage.sprite = UiKit.FadeDownSprite();
        edgeImage.color = new Color(0f, 0f, 0f, PictureEdgeShadowStrength);
        edgeImage.raycastTarget = false;

        // XP chip, done-check and distance chip on the picture (the old dark "COMPLETED" cover is not used any more)
        BuildPictureOverlays(card, place, distanceText, width);
    }

    void PopulateList()
    {
        if (DataManager.Instance == null || DataManager.Instance.placeDatabase == null)
        {
            Debug.LogError("DataManager or database not found!");
            return;
        }

        int targetArea = DataManager.Instance.selectedArea;
        string targetCategory = DataManager.Instance.selectedCategory;

        if (headerTitleText != null)
        {
            headerTitleText.text = targetCategory;
        }

        if (categoryImage != null)
        {
            Image categoryImageImage = categoryImage.GetComponent<Image>();

            if (CategoryMapping.TryGetValue(targetCategory, out string spriteName))
            {
                if (categoryImageImage != null)
                {
                    string resourcePath = "Categories/" + spriteName;
                    Sprite iconSprite = Resources.Load<Sprite>(resourcePath);
                    if (iconSprite != null)
                    {
                        categoryImageImage.sprite = iconSprite;
                    }
                    else
                    {
                        Debug.LogWarning($"Sprite '{spriteName}' could not be found in 'Resources/Categories/'.");
                    }
                }
                else
                {
                    Debug.Log("No categoryImageImage");
                }
            }
            else
            {
                Debug.LogWarning($"Category '{targetCategory}' not found in CategoryMapping.");
            }
        }
        else
        {
            Debug.Log("No categoryImage");
        }

        List<PlaceData> filteredPlaces = new List<PlaceData>();
        if (LocationManager.Instance != null && targetCategory == "WHAT'S NEARBY?")
        {
            float threshold = 500f;
            float maxThreshold = 5000f;
            float step = 500f;
            while (threshold <= maxThreshold)
            {
                filteredPlaces = DataManager.Instance.placeDatabase.places
                    .Where(place => LocationManager.Instance.IsPlaceNearby(place.lat, place.lon, threshold))
                    .ToList();
                if (filteredPlaces.Count >= 3 || threshold >= maxThreshold)
                {
                    break;
                }
                threshold += step;
            }
        }
        else
        {
            filteredPlaces = DataManager.Instance.placeDatabase.places
                .FindAll(p => (targetArea == -1 || p.area == targetArea) && p.categories != null && p.categories.Contains(targetCategory))
                .OrderBy(p => p.completed) 
                .ToList();
        }

        allPlaces = filteredPlaces;
        nearbyMode = targetCategory == "WHAT'S NEARBY?"; // only there: distance on the cards and "Sort by distance"
        onlyUnexplored = false;
        sortByDistance = true;

        ConfigureGrid();
        BuildBanner(targetCategory, filteredPlaces.Count, filteredPlaces.Count(p => p.completed));
        RebuildCards();
    }

    // ---------- Filter / sort bar under the banner: "Filter by [Not explored]   Sort by [Distance]" ----------

    private List<PlaceData> allPlaces = new List<PlaceData>(); // everything in this category, before filtering
    private bool nearbyMode;
    private bool onlyUnexplored;
    private bool sortByDistance;
    private GameObject filterBar;
    private Image unexploredChipBackground, distanceChipBackground;
    private TMP_Text unexploredChipText, distanceChipText;

    private const float FilterChipHeight = 96f;   // same size as the gold / gems pills in the shop
    private const float FilterChipFontSize = BannerSubtitleSize;
    private const float FilterChipPadding = 34f;
    private const float FilterLabelSize = BannerSubtitleSize; // same size as "0 of 1 explored"
    private const float FilterLabelHeight = 52f;
    private const float FilterLabelGap = 18f;      // label -> chip
    private const float FilterBarHeight = FilterLabelHeight + FilterLabelGap + FilterChipHeight;
    private const float FilterBarGap = 20f;       // gap between the number line and the bar

    private void BuildFilterBar(RectTransform canvasRect, TMP_FontAsset font)
    {
        if (filterBar != null)
            Destroy(filterBar);

        cardFont = font; // the chips use this font

        RectTransform bar = UiKit.NewRect("FilterBar", canvasRect);
        filterBar = bar.gameObject;
        bar.anchorMin = new Vector2(0f, 1f);
        bar.anchorMax = new Vector2(1f, 1f);
        bar.pivot = new Vector2(0.5f, 1f);
        bar.anchoredPosition = new Vector2(SideMargin, -(BannerTop + BannerHeight + FilterBarGap));
        bar.sizeDelta = new Vector2(-2f * SideMargin, FilterBarHeight);
        // anchoredPosition.x with stretched anchors would shift the bar: use offsets instead
        bar.offsetMin = new Vector2(SideMargin, bar.offsetMin.y);
        bar.offsetMax = new Vector2(-SideMargin, bar.offsetMax.y);

        HorizontalLayoutGroup row = filterBar.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 40f;                       // space between the "Filter by" column and the "Sort by" column
        row.childAlignment = TextAnchor.UpperLeft;
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;

        // each column: label on top, chip below
        RectTransform filterColumn = NewBarColumn(bar, "FilterColumn", "Filter by");
        CreateToggleChip(filterColumn, "Not explored", () => { onlyUnexplored = !onlyUnexplored; RefreshChipLooks(); RebuildCards(); },
            out unexploredChipBackground, out unexploredChipText);

        if (nearbyMode)
        {
            RectTransform sortColumn = NewBarColumn(bar, "SortColumn", "Sort by");
            CreateToggleChip(sortColumn, "Distance", () => { sortByDistance = !sortByDistance; RefreshChipLooks(); RebuildCards(); },
                out distanceChipBackground, out distanceChipText);
        }

        RefreshChipLooks();
    }

    private RectTransform NewBarColumn(RectTransform bar, string name, string labelText)
    {
        RectTransform column = UiKit.NewRect(name, bar);
        VerticalLayoutGroup layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = FilterLabelGap;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        TextMeshProUGUI label = UiKit.NewText(cardFont, "Label", column, labelText, FilterLabelSize,
            new Color(UiKit.TextColor.r, UiKit.TextColor.g, UiKit.TextColor.b, 0.7f), TextAlignmentOptions.MidlineLeft);
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        LayoutElement labelSize = label.gameObject.AddComponent<LayoutElement>();
        labelSize.preferredHeight = FilterLabelHeight;
        labelSize.minHeight = FilterLabelHeight;
        return column;
    }

    private void CreateToggleChip(RectTransform parent, string text, UnityEngine.Events.UnityAction onClick, out Image background, out TMP_Text label)
    {
        RectTransform chip = NewChip(text + "Chip", parent, text, UiKit.TextColor, fitSelf: false,
            height: FilterChipHeight, fontSize: FilterChipFontSize, padding: FilterChipPadding);
        LayoutElement element = chip.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = FilterChipHeight;
        element.minHeight = FilterChipHeight;

        background = chip.GetComponent<Image>();
        background.raycastTarget = true;
        label = chip.GetComponentInChildren<TMP_Text>();

        Button button = chip.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(onClick);
    }

    // active = red with white text, inactive = white with dark text
    private void RefreshChipLooks()
    {
        ApplyChipLook(unexploredChipBackground, unexploredChipText, onlyUnexplored);
        ApplyChipLook(distanceChipBackground, distanceChipText, sortByDistance);
    }

    private static void ApplyChipLook(Image background, TMP_Text label, bool active)
    {
        if (background == null || label == null)
            return;
        background.color = active ? UiKit.RedColor : CardColor;
        label.color = active ? Color.white : UiKit.TextColor;
    }

    private static double DistanceMeters(PlaceData place)
    {
        if (LocationManager.Instance != null && LocationManager.Instance.TryGetDistanceMeters(place.lat, place.lon, out double meters))
            return meters;
        return double.MaxValue;
    }

    // Applies filter + sort to allPlaces and rebuilds the cards
    private void RebuildCards()
    {
        foreach (Transform child in scrollContent)
            Destroy(child.gameObject);

        IEnumerable<PlaceData> list = allPlaces;
        if (onlyUnexplored)
            list = list.Where(p => !p.completed);
        if (nearbyMode && sortByDistance)
            list = list.OrderBy(p => DistanceMeters(p));

        RectTransform contentRect = scrollContent as RectTransform;
        if (contentRect != null)
            contentRect.anchoredPosition = new Vector2(contentRect.anchoredPosition.x, 0f); // back to the top
        BuildCards(list.ToList());
    }

    private void BuildCards(List<PlaceData> places)
    {
        foreach (var place in places)
        {
            GameObject card = Instantiate(placeCardPrefab, scrollContent);
            StyleCard(card, place, nearbyMode ? DistanceText(place) : "");
            StyleName(card);

            Transform imageTransform = card.transform.Find("Image");
            if (imageTransform != null)
            {
                // Get the CenterCropImage component attached to the image object
                CenterCropImage cropImageComponent = imageTransform.GetComponent<CenterCropImage>();
                if (cropImageComponent != null)
                {
                    // Load Texture2D from Assets/Resources/Images/{filename} (the placeholder if there is no image or it is missing)
                    string imageName = PlaceImages.ResolveName(place.image);
                    Texture2D loadedTexture = Resources.Load<Texture2D>("Images/" + imageName);
                    
                    if (loadedTexture != null)
                    {
                        // Pass the texture to CenterCropImage, which will crop and apply it automatically
                        cropImageComponent.SetSourceTexture(loadedTexture);
                        LayoutRebuilder.ForceRebuildLayoutImmediate(imageTransform as RectTransform);
                    }
                    else
                    {
                        Debug.LogWarning($"Could not find texture at Resources/Images/{place.image}");
                    }
                }
            }

            Transform nameTransform = card.transform.Find("NameText");
            if (nameTransform != null)
            {
                TMP_Text nameText = nameTransform.GetComponent<TMP_Text>();
                if (nameText != null)
                {
                    nameText.text = place.name;
                }
            }

            Transform coverTransform = card.transform.Find("Cover");
            if (coverTransform != null)
            {
                // Enables the cover GameObject if place is marked completed
                coverTransform.gameObject.SetActive(false); // replaced by the green check badge on the picture
            }

            Button btn = card.GetComponent<Button>();
            if (btn != null)
            {
                string currentPlaceId = place.id;
                bool isLocked = place.locked;

                btn.onClick.AddListener(() => {
                    if (isLocked)
                    {
                        Debug.Log("This place is locked!");
                        return;
                    }

                    DataManager.Instance.selectedPlaceId = currentPlaceId;
                    SceneManager.LoadScene("PlaceDetailsScene");
                });
            }
        }
    }
}
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AlbumPopulator : MonoBehaviour
{
    private const string PhotosState = "photos";
    private const string StampsState = "stamps";

    private static readonly Color ActiveButtonColor = new Color32(0x61, 0x8B, 0x25, 0xFF);
    private static readonly Color InactiveButtonColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);

    [Header("Navigation Buttons")]
    [SerializeField] private Button buttonPhotos;
    [SerializeField] private Button buttonStamps;

    [Header("Scroll Views")]
    [SerializeField] private GameObject scrollViewStamps;
    [SerializeField] private GameObject scrollViewPhotos;

    [Header("Prefabs")]
    [SerializeField] private GameObject stampPrefab;
    [SerializeField] private GameObject photoPrefab;

    private Transform stampsContent;
    private Transform photosContent;

    private string currentState = PhotosState;
    private bool stampsPopulated = false;
    private bool photosPopulated = false;

    private void Awake()
    {
        stampsContent = FindContent(scrollViewStamps);
        photosContent = FindContent(scrollViewPhotos);

        BuildTabs();
        StyleEmptyHint();
        ConfigureGrid(photosContent, 2, 0.82f); // photos: the same tiles as the stamps

        if (buttonPhotos != null)
            buttonPhotos.onClick.AddListener(ShowPhotos);

        if (buttonStamps != null)
            buttonStamps.onClick.AddListener(ShowStamps);
    }

    private void Start()
    {
        // Another scene (e.g. the shop) can ask the album to open on the stamps tab and show one stamp.
        string focusColor = null;
        string focusPath = null;
        bool openOnStamp = DataManager.Instance != null &&
            DataManager.Instance.ConsumeAlbumStampRequest(out focusColor, out focusPath);

        SetState(openOnStamp ? StampsState : PhotosState);

        if (openOnStamp)
            StartCoroutine(ScrollToAndRevealStamp(focusColor, focusPath));
    }

    // Remembers the last spawned object per stamp type, so we can find "the newest copy" again.
    private readonly Dictionary<string, GameObject> lastStampObjects = new Dictionary<string, GameObject>();

    private static string StampKey(string color, string path)
    {
        return color + "|" + path;
    }

    // Scrolls the stamps list to the given stamp and lets it pop in.
    private IEnumerator ScrollToAndRevealStamp(string color, string path)
    {
        if (!lastStampObjects.TryGetValue(StampKey(color, path), out GameObject target) || target == null)
            yield break;

        RectTransform targetRect = target.transform as RectTransform;
        ScrollRect scrollRect = scrollViewStamps != null ? scrollViewStamps.GetComponent<ScrollRect>() : null;

        // Hide it first, so it does not flash at full size before the pop-in.
        target.transform.localScale = Vector3.zero;

        // Wait one frame, so the grid layout has its final positions.
        yield return null;
        Canvas.ForceUpdateCanvases();

        if (scrollRect != null && scrollRect.content != null && scrollRect.viewport != null && targetRect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);

            // Move the content so the stamp ends up in the middle of the viewport (clamped to the list end).
            Vector2 targetInViewport = scrollRect.viewport.InverseTransformPoint(targetRect.TransformPoint(targetRect.rect.center));
            Vector2 content = scrollRect.content.anchoredPosition;
            content.y += scrollRect.viewport.rect.center.y - targetInViewport.y;

            scrollRect.StopMovement();
            scrollRect.content.anchoredPosition = content;
            scrollRect.verticalNormalizedPosition = Mathf.Clamp01(scrollRect.verticalNormalizedPosition);
        }

        // Short pause so the player sees the list first, then the stamp pops in.
        yield return new WaitForSeconds(0.25f);

        const float duration = 0.5f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (target == null)
                yield break;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration) - 1f;
            float scale = 1f + 2.70158f * t * t * t + 1.70158f * t * t; // ease out back (slight overshoot)
            target.transform.localScale = Vector3.one * scale;
            yield return null;
        }

        if (target != null)
            target.transform.localScale = Vector3.one;
    }

    private void OnDestroy()
    {
        if (buttonPhotos != null)
            buttonPhotos.onClick.RemoveListener(ShowPhotos);

        if (buttonStamps != null)
            buttonStamps.onClick.RemoveListener(ShowStamps);
    }

    public void ShowPhotos()
    {
        SetState(PhotosState);
    }

    public void ShowStamps()
    {
        SetState(StampsState);
    }

    private void SetState(string newState)
    {
        currentState = newState;

        if (scrollViewPhotos != null)
            scrollViewPhotos.SetActive(currentState == PhotosState);

        if (scrollViewStamps != null)
            scrollViewStamps.SetActive(currentState == StampsState);

        UpdateTabs(animate: tabsBuilt && gameObject.activeInHierarchy && tabsShown);
        tabsShown = true;

        if (currentState == PhotosState)
            PopulatePhotos();
        else
            PopulateStamps();
    }

    // ---------- Tab bar: one white pill with a sliding red "selection" pill behind the two labels ----------

    private static readonly Color TabActiveColor = new Color32(0x9C, 0x1C, 0x2F, 0xFF);   // same red as the active menu icon / buttons
    private static readonly Color TabBarColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);
    private static readonly Color TabInactiveTextColor = new Color32(0x14, 0x11, 0x0F, 0xB3);

    private const float TabBarMinY = 0.82f;      // vertical position (share of the screen height)
    private const float TabBarMaxY = 0.895f;
    private const float TabBarSideMargin = 50f / 1080f; // 50 from each side on the 1080 wide canvas (= SideMargin of the grids, = shop)
    private const float TabInset = 8f;           // space between the white pill and the red pill
    private const float TabLabelSize = 46f;

    private RectTransform tabIndicator;
    private TMP_Text photosLabel;
    private TMP_Text stampsLabel;
    private bool tabsBuilt;
    private bool tabsShown;
    private float indicatorLeft;                 // current left anchor of the red pill: 0 (Photos) or 0.5 (Stamps)
    private Coroutine indicatorRoutine;

    private void BuildTabs()
    {
        if (buttonPhotos == null || buttonStamps == null)
            return;

        RectTransform parent = buttonPhotos.transform.parent as RectTransform;
        if (parent == null)
            return;

        // white bar
        GameObject bar = new GameObject("AlbumTabs", typeof(RectTransform), typeof(Image));
        bar.layer = buttonPhotos.gameObject.layer;
        RectTransform barRect = bar.GetComponent<RectTransform>();
        barRect.SetParent(parent, false);
        barRect.anchorMin = new Vector2(TabBarSideMargin, TabBarMinY);
        barRect.anchorMax = new Vector2(1f - TabBarSideMargin, TabBarMaxY);
        barRect.offsetMin = barRect.offsetMax = Vector2.zero;
        Image barImage = bar.GetComponent<Image>();
        UiKit.MakeRounded(barImage);
        barImage.pixelsPerUnitMultiplier = 0.7f; // bigger corner radius -> looks like a pill
        barImage.color = TabBarColor;
        barImage.raycastTarget = false;

        // red selection pill (behind the buttons, so it is created first)
        GameObject indicator = new GameObject("Selection", typeof(RectTransform), typeof(Image));
        indicator.layer = bar.layer;
        tabIndicator = indicator.GetComponent<RectTransform>();
        tabIndicator.SetParent(barRect, false);
        Image indicatorImage = indicator.GetComponent<Image>();
        UiKit.MakeRounded(indicatorImage);
        indicatorImage.pixelsPerUnitMultiplier = 0.75f;
        indicatorImage.color = TabActiveColor;
        indicatorImage.raycastTarget = false;
        ApplyIndicator(0f);

        // the two existing buttons move into the bar: left half and right half, invisible background, only the label shows
        PlaceTabButton(buttonPhotos, 0f);
        PlaceTabButton(buttonStamps, 0.5f);
        photosLabel = StyleTabLabel(buttonPhotos);
        stampsLabel = StyleTabLabel(buttonStamps);

        BuildTitle(parent, photosLabel != null ? photosLabel.font : null);

        tabsBuilt = true;
    }

    // "Album" heading, same look as "Shop" and "Profile": 84 big, dark, left-aligned, 50 from the left edge, header 150 high
    private const float TitleSize = 84f;
    private const float TitleLeftMargin = 50f;
    private const float TitleHeaderHeight = 150f;

    private static void BuildTitle(RectTransform parent, TMP_FontAsset font)
    {
        GameObject go = new GameObject("Title", typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, TitleHeaderHeight);
        rect.offsetMin = new Vector2(TitleLeftMargin, rect.offsetMin.y);
        rect.offsetMax = new Vector2(-TitleLeftMargin, rect.offsetMax.y);

        TextMeshProUGUI label = go.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = "Album";
        label.fontSize = TitleSize; // normal weight, like the "Shop" and "Profile" titles
        label.color = new Color32(0x14, 0x11, 0x0F, 0xFF);
        label.alignment = TextAlignmentOptions.Left;
        label.raycastTarget = false;
    }

    private static void PlaceTabButton(Button button, float left)
    {
        RectTransform rect = button.transform as RectTransform;
        rect.SetParent(button.transform.parent.Find("AlbumTabs"), false);
        rect.anchorMin = new Vector2(left, 0f);
        rect.anchorMax = new Vector2(left + 0.5f, 1f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;

        button.transition = Selectable.Transition.None;
        Graphic background = button.targetGraphic;
        if (background != null)
        {
            Color c = background.color;
            c.a = 0f;                       // invisible, but it still catches the tap
            background.color = c;
        }
    }

    private static TMP_Text StyleTabLabel(Button button)
    {
        TMP_Text label = button.GetComponentInChildren<TMP_Text>();
        if (label == null)
            return null;

        label.enableAutoSizing = false;
        label.fontSize = TabLabelSize;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private void ApplyIndicator(float left)
    {
        indicatorLeft = left;
        tabIndicator.anchorMin = new Vector2(left, 0f);
        tabIndicator.anchorMax = new Vector2(left + 0.5f, 1f);
        tabIndicator.offsetMin = new Vector2(TabInset, TabInset);
        tabIndicator.offsetMax = new Vector2(-TabInset, -TabInset);
    }

    private void UpdateTabs(bool animate)
    {
        if (!tabsBuilt)
            return;

        bool photos = currentState == PhotosState;
        if (photosLabel != null) photosLabel.color = photos ? Color.white : TabInactiveTextColor;
        if (stampsLabel != null) stampsLabel.color = photos ? TabInactiveTextColor : Color.white;

        float target = photos ? 0f : 0.5f;
        if (indicatorRoutine != null)
            StopCoroutine(indicatorRoutine);

        if (animate)
            indicatorRoutine = StartCoroutine(SlideIndicator(target));
        else
            ApplyIndicator(target);
    }

    private IEnumerator SlideIndicator(float target)
    {
        float from = indicatorLeft;
        const float duration = 0.22f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            t = 1f - (1f - t) * (1f - t) * (1f - t); // ease out
            ApplyIndicator(Mathf.Lerp(from, target, t));
            yield return null;
        }
        ApplyIndicator(target);
        indicatorRoutine = null;
    }

    private static Transform FindContent(GameObject scrollView)
    {
        if (scrollView == null)
            return null;

        Transform viewport = scrollView.transform.Find("Viewport");
        if (viewport == null)
        {
            Debug.LogError($"AlbumPopulator: Viewport was not found under {scrollView.name}.");
            return null;
        }

        Transform content = viewport.Find("Content");
        if (content == null)
            Debug.LogError($"AlbumPopulator: Content was not found under {scrollView.name}/Viewport.");

        return content;
    }

    private void PopulateStamps()
    {
        if (stampsContent == null || stampPrefab == null)
        {
            Debug.LogError("AlbumPopulator: Stamps Content or Stamp Prefab is not assigned/found.");
            return;
        }

        if (DataManager.Instance == null || DataManager.Instance.inventory == null)
        {
            Debug.LogWarning("AlbumPopulator: DataManager or inventory was not found.");
            return;
        }

        var stamps = DataManager.Instance.inventory.stamps;
        bool hasStamps = false;

        if (stamps != null)
        {
            foreach (StampItem stampItem in stamps)
            {
                if (stampItem != null && stampItem.amount > 0)
                {
                    hasStamps = true;
                    break;
                }
            }
        }

        if (hasStamps && !stampsPopulated)
        {
            DestroyChildren(stampsContent);
            lastStampObjects.Clear();
            stampsPopulated = false;
        }

        if (!hasStamps || stampsPopulated)
            return;

        // Stamps that were collected before the dates existed get "now" as their date (once), so everything can be sorted
        DataManager.Instance.BackfillStampDates();
        DataManager.Instance.BackfillStampSources();

        PrepareStampLayout();

        // One entry per single stamp (a stamp type with amount 3 = 3 entries), each with its own date
        List<StampEntry> entries = new List<StampEntry>();
        foreach (StampItem stampItem in stamps)
        {
            if (stampItem == null || stampItem.amount <= 0)
                continue;

            for (int i = 0; i < stampItem.amount; i++)
            {
                long date = stampItem.obtained != null && i < stampItem.obtained.Count ? stampItem.obtained[i] : 0L;
                string source = stampItem.sources != null && i < stampItem.sources.Count ? stampItem.sources[i] : "";
                entries.Add(new StampEntry { item = stampItem, date = date, source = source, order = entries.Count });
            }
        }

        // Newest first; stamps from the same moment keep their order
        entries.Sort((a, b) =>
        {
            int byDate = b.date.CompareTo(a.date);
            return byDate != 0 ? byDate : a.order.CompareTo(b.order);
        });

        // Two groups with a grey heading each: stamps from routes, and stamps from loot boxes (chests)
        List<StampEntry> routeEntries = new List<StampEntry>();
        List<StampEntry> chestEntries = new List<StampEntry>();
        foreach (StampEntry entry in entries)
        {
            bool fromRoute = DataManager.IsRouteSource(entry.source);
            (fromRoute ? routeEntries : chestEntries).Add(entry); // (older stamps got a guessed source, see BackfillStampSources)
        }
        BuildStampSection("Route stamps", routeEntries);
        BuildStampSection("Loot box stamps", chestEntries);
        stampsPopulated = true;
    }

    // The stamp list is a vertical stack of sections (heading + grid) instead of one big grid
    private bool stampLayoutReady;

    private void PrepareStampLayout()
    {
        if (stampLayoutReady) return;

        AutoGridLayoutColumns auto = stampsContent.GetComponent<AutoGridLayoutColumns>();
        if (auto != null) DestroyImmediate(auto);
        GridLayoutGroup oldGrid = stampsContent.GetComponent<GridLayoutGroup>();
        if (oldGrid != null) DestroyImmediate(oldGrid);

        VerticalLayoutGroup stack = stampsContent.GetComponent<VerticalLayoutGroup>();
        if (stack == null) stack = stampsContent.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.padding = new RectOffset(0, 0, 40, 120);
        stack.spacing = 50f;
        stack.childAlignment = TextAnchor.UpperLeft;
        stack.childControlWidth = true;
        stack.childControlHeight = true;
        stack.childForceExpandWidth = true;
        stack.childForceExpandHeight = false;

        ContentSizeFitter fitter = stampsContent.GetComponent<ContentSizeFitter>();
        if (fitter == null) fitter = stampsContent.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        stampLayoutReady = true;
    }

    private static readonly Color SectionHeadingColor = new Color(0.52f, 0.50f, 0.48f, 1f); // same grey as the headings on the place page
    private const float SectionHeadingSize = 40f;

    private void BuildStampSection(string title, List<StampEntry> list)
    {
        if (list.Count == 0) return;

        GameObject sectionGo = new GameObject(title + "Section", typeof(RectTransform), typeof(VerticalLayoutGroup));
        sectionGo.layer = stampsContent.gameObject.layer;
        sectionGo.transform.SetParent(stampsContent, false);
        VerticalLayoutGroup sectionLayout = sectionGo.GetComponent<VerticalLayoutGroup>();
        sectionLayout.spacing = 24f;
        sectionLayout.childControlWidth = true;
        sectionLayout.childControlHeight = true;
        sectionLayout.childForceExpandWidth = true;
        sectionLayout.childForceExpandHeight = false;

        GameObject headingGo = new GameObject(title + "Heading", typeof(RectTransform));
        headingGo.layer = sectionGo.layer;
        headingGo.transform.SetParent(sectionGo.transform, false);
        TextMeshProUGUI heading = headingGo.AddComponent<TextMeshProUGUI>();
        if (photosLabel != null) heading.font = photosLabel.font;
        heading.text = title;
        heading.fontSize = SectionHeadingSize;
        heading.fontStyle = FontStyles.Bold;
        heading.color = SectionHeadingColor;
        heading.alignment = TextAlignmentOptions.Left;
        heading.margin = new Vector4(SideMargin, 0f, 0f, 0f);
        heading.raycastTarget = false;
        headingGo.AddComponent<LayoutElement>().preferredHeight = SectionHeadingSize + 6f;

        GameObject gridGo = new GameObject("Grid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
        gridGo.layer = sectionGo.layer;
        gridGo.transform.SetParent(sectionGo.transform, false);
        gridGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ConfigureGrid(gridGo.transform, 2, 0.82f, 0, 0);

        foreach (StampEntry entry in list)
        {
            GameObject stampObject = BuildStampTile(entry.item, entry.date, gridGo.transform);

            string stampColor = entry.item.color;
            string stampPath = entry.item.path;

            // The list is sorted newest first, so the FIRST tile of a type is its newest copy
            string key = StampKey(stampColor, stampPath);
            if (!lastStampObjects.ContainsKey(key))
                lastStampObjects[key] = stampObject;

            Button stampButton = GetOrAddButton(stampObject);
            string stampCaption = PopUpManager.StampCaption(entry.date, entry.source);
            stampButton.onClick.AddListener(() =>
                PopUpManager.Instance.ShowStamp(stampColor, stampPath, stampCaption));
        }
    }
    private class StampEntry
    {
        public StampItem item;
        public long date;   // unix seconds (UTC), 0 = unknown
        public string source; // where this copy came from ("" = unknown)
        public int order;
    }

    // ---------- Stamp tiles: white card like the chests in the shop, soft grey shadow, stamp on top, date below ----------

    private static readonly Color CardColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);
    private static readonly Color DateTextColor = new Color32(0x14, 0x11, 0x0F, 0xB3);

    private const float StampDateSize = 38f;

    // Same side margin and gap as the shop grid (ShopManager: padding 50, spacing 40). Everything in the album uses it.
    private const float SideMargin = 50f;
    private const float GridGap = 40f;

    // Sets margin, gap and column count; AutoGridLayoutColumns (also used in the shop) then calculates the cell size
    // so the cards always end exactly SideMargin from the screen edges.
    private static void ConfigureGrid(Transform content, int columns, float cellAspectRatio, int paddingTop = 40, int paddingBottom = 120)
    {
        if (content == null)
            return;

        GridLayoutGroup grid = content.GetComponent<GridLayoutGroup>();
        if (grid == null)
            return;

        grid.padding = new RectOffset((int)SideMargin, (int)SideMargin, paddingTop, paddingBottom);
        grid.spacing = new Vector2(GridGap, GridGap);
        grid.childAlignment = TextAnchor.UpperLeft; // a row that is not full (e.g. one single tile) starts at the left, not in the middle
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = columns;

        AutoGridLayoutColumns auto = content.GetComponent<AutoGridLayoutColumns>();
        if (auto == null)
            auto = content.gameObject.AddComponent<AutoGridLayoutColumns>();
        auto.columnCount = columns;
        auto.cellAspectRatio = cellAspectRatio;
        auto.UpdateCellSize();
    }

    private void ConfigureStampGrid()
    {
        ConfigureGrid(stampsContent, 2, 0.82f);
    }

    private GameObject BuildStampTile(StampItem stampItem, long date, Transform parent)
    {
        // The prefab (a plain Image) becomes the white card
        GameObject tile = Instantiate(stampPrefab, parent);
        Image card = tile.GetComponent<Image>();
        if (card == null)
            card = tile.AddComponent<Image>();

        card.sprite = UiSprites.Rounded();
        card.type = Image.Type.Sliced;
        card.color = CardColor;

        // Soft grey shadow, so the white edge stays visible on the light paper background: two layers, a tight and a wide one
        UiKit.AddCardShadowAllSides(tile);

        // the stamp picture
        GameObject pictureGo = new GameObject("Stamp", typeof(RectTransform), typeof(Image));
        pictureGo.layer = tile.layer;
        RectTransform pictureRect = pictureGo.GetComponent<RectTransform>();
        pictureRect.SetParent(tile.transform, false);
        pictureRect.anchorMin = new Vector2(0.08f, 0.22f);
        pictureRect.anchorMax = new Vector2(0.92f, 0.95f);
        pictureRect.offsetMin = pictureRect.offsetMax = Vector2.zero;

        Image picture = pictureGo.GetComponent<Image>();
        picture.preserveAspect = true;
        picture.raycastTarget = false;

        // Small shadow right under the stamp itself (it follows the stamp's shape), because its white frame
        // would otherwise vanish on the white card
        UiKit.AddPictureShadow(pictureGo); // same shadow as the chests in the shop

        if (ColorUtility.TryParseHtmlString(stampItem.color, out Color parsedColor) ||
            ColorUtility.TryParseHtmlString("#" + stampItem.color, out parsedColor))
            picture.color = parsedColor;
        else
            picture.color = Color.white;

        if (!string.IsNullOrEmpty(stampItem.path))
        {
            Sprite stampSprite = Resources.Load<Sprite>("Stamps/" + stampItem.path);
            if (stampSprite != null)
                picture.sprite = stampSprite;
            else
                Debug.LogWarning($"AlbumPopulator: Stamp sprite not found at Resources/Stamps/{stampItem.path}.");
        }

        // the date
        GameObject dateGo = new GameObject("Date", typeof(RectTransform));
        dateGo.layer = tile.layer;
        RectTransform dateRect = dateGo.GetComponent<RectTransform>();
        dateRect.SetParent(tile.transform, false);
        dateRect.anchorMin = new Vector2(0.03f, 0.04f);
        dateRect.anchorMax = new Vector2(0.97f, 0.20f);
        dateRect.offsetMin = dateRect.offsetMax = Vector2.zero;

        TextMeshProUGUI dateLabel = dateGo.AddComponent<TextMeshProUGUI>();
        if (photosLabel != null) dateLabel.font = photosLabel.font;
        dateLabel.text = FormatDate(date);
        dateLabel.fontSize = StampDateSize;
        dateLabel.color = DateTextColor;
        dateLabel.alignment = TextAlignmentOptions.Center;
        dateLabel.raycastTarget = false;

        return tile;
    }

    // "NO PHOTOS YET. GO EXPLORE!" (an object called "temp" in the scene): normal letters, upright, smaller, grey,
    // and in the middle of the photo area (horizontally and vertically)
    private const float EmptyHintSize = 46f;
    private TMP_Text emptyHint;

    private void StyleEmptyHint()
    {
        if (scrollViewPhotos == null) return;

        foreach (TMP_Text candidate in scrollViewPhotos.GetComponentsInChildren<TMP_Text>(true))
        {
            if (candidate.text.StartsWith("NO PHOTOS", StringComparison.OrdinalIgnoreCase))
            {
                emptyHint = candidate;
                break;
            }
        }
        if (emptyHint == null) return;
        /*
        emptyHint.text = "No photos yet.\nGo explore!";
        emptyHint.fontStyle = FontStyles.Normal;   // no italic, no caps
        emptyHint.enableAutoSizing = false;
        emptyHint.fontSize = EmptyHintSize;
        emptyHint.alignment = TextAlignmentOptions.Center; // horizontally and vertically in the middle
        emptyHint.raycastTarget = false;

        // Fills the whole photo area, so "middle" really is the middle of it (and it is not part of the photo grid)
        RectTransform rect = emptyHint.rectTransform;
        rect.SetParent(scrollViewPhotos.transform, false);
        UiKit.Stretch(rect, 0f, 0f, 0f, 0f);
        rect.localScale = Vector3.one;*/
    }

    // Photo tile = the same white card as a stamp tile (2 columns, soft shadow), the photo fills a frame on top, the date below
    private GameObject BuildPhotoTile(string dateText, out Image photoImage)
    {
        GameObject tile = Instantiate(photoPrefab, photosContent);
        for (int i = tile.transform.childCount - 1; i >= 0; i--)
            Destroy(tile.transform.GetChild(i).gameObject); // the old prefab content is replaced

        Image card = tile.GetComponent<Image>();
        if (card == null)
            card = tile.AddComponent<Image>();
        card.sprite = UiSprites.Rounded();
        card.type = Image.Type.Sliced;
        card.preserveAspect = false;
        card.color = CardColor;
        UiKit.AddCardShadowAllSides(tile);

        // Frame that crops the photo
        RectTransform frame = UiKit.NewRect("PhotoFrame", tile.transform);
        // same area as the stamp picture (the same distance to the white edge)
        frame.anchorMin = new Vector2(0.08f, 0.22f);
        frame.anchorMax = new Vector2(0.92f, 0.95f);
        frame.offsetMin = frame.offsetMax = Vector2.zero;

        // Rounded corners: a Mask in the shape of a rounded square cuts the photo to that shape
        Image frameShape = frame.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(frameShape);
        frameShape.pixelsPerUnitMultiplier = 48f / PhotoCornerRadius; // the sprite has a corner radius of 48
        frameShape.raycastTarget = false;
        frame.gameObject.AddComponent<Mask>().showMaskGraphic = false;

        photoImage = UiKit.NewImage("Photo", frame, null, Color.white);
        photoImage.raycastTarget = false;
        UiKit.SetAnchors(photoImage.rectTransform, 0f, 0f, 1f, 1f);
        AspectRatioFitter fit = photoImage.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = 1f;

        // the date (same look as on the stamps)
        TextMeshProUGUI dateLabel = UiKit.NewText(photosLabel != null ? photosLabel.font : null, "Date", tile.transform,
            dateText, StampDateSize, DateTextColor, TextAlignmentOptions.Center);
        UiKit.SetAnchors(dateLabel.rectTransform, 0.03f, 0.04f, 0.97f, 0.20f); // same place as the stamp date
        return tile;
    }

    private const float PhotoCornerRadius = 30f; // rounded corners of the photo inside the card

    private static string FormatDate(long unixSeconds)
    {
        if (unixSeconds <= 0)
            return "";

        DateTime local = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime;
        return local.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture); // e.g. "6 Dec 2026"
    }

    private void PopulatePhotos()
    {
        if (photosContent == null || photoPrefab == null)
        {
            Debug.LogError("AlbumPopulator: Photos Content or Photo Prefab is not assigned/found.");
            return;
        }

        if (DataManager.Instance == null ||
            DataManager.Instance.placeDatabase == null ||
            DataManager.Instance.placeDatabase.places == null)
        {
            Debug.LogWarning("AlbumPopulator: DataManager or place database was not found.");
            return;
        }

        bool hasPhotos = false;
        foreach (var place in DataManager.Instance.placeDatabase.places)
        {
            if (place != null && place.tasks != null &&
                place.tasks.photo != null && place.tasks.photo.completed)
            {
                hasPhotos = true;
                break;
            }
        }

        if (emptyHint != null) emptyHint.gameObject.SetActive(!hasPhotos); // the hint only shows while there are no photos

        if (hasPhotos && !photosPopulated)
        {
            DestroyChildren(photosContent);
            photosPopulated = false;
        }

        if (!hasPhotos || photosPopulated)
            return;

        string privateDirectory = GetAppPrivateDirectory();

        // Newest photo first (like the stamps)
        List<PlaceData> photoPlaces = new List<PlaceData>();
        foreach (var candidate in DataManager.Instance.placeDatabase.places)
        {
            if (candidate == null || candidate.tasks == null ||
                candidate.tasks.photo == null || !candidate.tasks.photo.completed)
                continue;

            if (!File.Exists(Path.Combine(privateDirectory, candidate.id + ".jpg")))
            {
                Debug.LogWarning($"AlbumPopulator: Photo file was not found: {Path.Combine(privateDirectory, candidate.id + ".jpg")}");
                continue;
            }
            photoPlaces.Add(candidate);
        }
        photoPlaces.Sort((a, b) => File.GetLastWriteTimeUtc(Path.Combine(privateDirectory, b.id + ".jpg"))
            .CompareTo(File.GetLastWriteTimeUtc(Path.Combine(privateDirectory, a.id + ".jpg"))));

        foreach (var place in photoPlaces)
        {
            string photoPath = Path.Combine(privateDirectory, place.id + ".jpg");
            long photoDate = new DateTimeOffset(File.GetLastWriteTimeUtc(photoPath)).ToUnixTimeSeconds(); // the day it was taken

            // White card with the photo and the date below: same look as the stamp tiles
            GameObject photoObject = BuildPhotoTile(FormatDate(photoDate), out Image photoImage);

            if (photoImage != null)
            {
                byte[] imageBytes = File.ReadAllBytes(photoPath);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);

                if (texture.LoadImage(imageBytes))
                {
                    photoImage.sprite = Sprite.Create(
                        texture,
                        new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f));
                    photoImage.preserveAspect = true;

                    // the photo fills its frame (cropped at the edges), keeping its proportions
                    AspectRatioFitter fitter = photoImage.GetComponent<AspectRatioFitter>();
                    if (fitter != null) fitter.aspectRatio = texture.width / (float)texture.height;
                }
                else
                {
                    Debug.LogWarning($"AlbumPopulator: Could not load photo image: {photoPath}");
                    Destroy(texture);
                }
            }
            else
            {
                Debug.LogWarning("AlbumPopulator: PhotoPrefab is missing an Image component.");
            }

            Button photoButton = GetOrAddButton(photoObject);
            string capturedPhotoPath = photoPath;

            photoButton.onClick.AddListener(() =>
                PopUpManager.Instance.ShowPhoto(place.id, capturedPhotoPath));
        }

        photosPopulated = true;
    }

    private static Button GetOrAddButton(GameObject target)
    {
        Button button = target.GetComponent<Button>();
        if (button == null)
            button = target.AddComponent<Button>();

        Graphic graphic = target.GetComponent<Graphic>();
        if (graphic == null)
            graphic = target.GetComponentInChildren<Graphic>();

        if (button.targetGraphic == null)
            button.targetGraphic = graphic;

        return button;
    }

    private static void DestroyChildren(Transform content)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
            Destroy(content.GetChild(i).gameObject);
    }

    private string GetAppPrivateDirectory()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using (AndroidJavaClass unityPlayerClass = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (AndroidJavaObject activity = unityPlayerClass.GetStatic<AndroidJavaObject>("currentActivity"))
        using (AndroidJavaObject filesDirectory = activity.Call<AndroidJavaObject>("getFilesDir"))
        {
            return filesDirectory.Call<string>("getAbsolutePath");
        }
#else
        return Application.persistentDataPath;
#endif
    }
}

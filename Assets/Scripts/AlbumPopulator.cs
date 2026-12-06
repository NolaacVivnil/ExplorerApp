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
        ConfigureGrid(photosContent, 3, 234f / 416f); // photo cells keep their old proportions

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

        ConfigureStampGrid();

        // One entry per single stamp (a stamp type with amount 3 = 3 entries), each with its own date
        List<StampEntry> entries = new List<StampEntry>();
        foreach (StampItem stampItem in stamps)
        {
            if (stampItem == null || stampItem.amount <= 0)
                continue;

            for (int i = 0; i < stampItem.amount; i++)
            {
                long date = stampItem.obtained != null && i < stampItem.obtained.Count ? stampItem.obtained[i] : 0L;
                entries.Add(new StampEntry { item = stampItem, date = date, order = entries.Count });
            }
        }

        // Newest first; stamps from the same moment keep their order
        entries.Sort((a, b) =>
        {
            int byDate = b.date.CompareTo(a.date);
            return byDate != 0 ? byDate : a.order.CompareTo(b.order);
        });

        foreach (StampEntry entry in entries)
        {
            GameObject stampObject = BuildStampTile(entry.item, entry.date);

            string stampColor = entry.item.color;
            string stampPath = entry.item.path;

            // The list is sorted newest first, so the FIRST tile of a type is its newest copy
            string key = StampKey(stampColor, stampPath);
            if (!lastStampObjects.ContainsKey(key))
                lastStampObjects[key] = stampObject;

            Button stampButton = GetOrAddButton(stampObject);
            stampButton.onClick.AddListener(() =>
                PopUpManager.Instance.ShowStamp(stampColor, stampPath));
        }

        stampsPopulated = true;
    }

    private class StampEntry
    {
        public StampItem item;
        public long date;   // unix seconds (UTC), 0 = unknown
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
    private static void ConfigureGrid(Transform content, int columns, float cellAspectRatio)
    {
        if (content == null)
            return;

        GridLayoutGroup grid = content.GetComponent<GridLayoutGroup>();
        if (grid == null)
            return;

        grid.padding = new RectOffset((int)SideMargin, (int)SideMargin, 40, 120);
        grid.spacing = new Vector2(GridGap, GridGap);
        grid.childAlignment = TextAnchor.UpperCenter;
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

    private GameObject BuildStampTile(StampItem stampItem, long date)
    {
        // The prefab (a plain Image) becomes the white card
        GameObject tile = Instantiate(stampPrefab, stampsContent);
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

        if (hasPhotos && !photosPopulated)
        {
            DestroyChildren(photosContent);
            photosPopulated = false;
        }

        if (!hasPhotos || photosPopulated)
            return;

        string privateDirectory = GetAppPrivateDirectory();

        foreach (var place in DataManager.Instance.placeDatabase.places)
        {
            if (place == null || place.tasks == null ||
                place.tasks.photo == null || !place.tasks.photo.completed)
                continue;

            string photoPath = Path.Combine(privateDirectory, place.id + ".jpg");

            if (!File.Exists(photoPath))
            {
                Debug.LogWarning($"AlbumPopulator: Photo file was not found: {photoPath}");
                continue;
            }

            GameObject photoObject = Instantiate(photoPrefab, photosContent);
            Image photoImage = photoObject.GetComponent<Image>();

            if (photoImage == null)
                photoImage = photoObject.GetComponentInChildren<Image>();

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

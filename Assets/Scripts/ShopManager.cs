using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>A stamp that can drop out of a chest. Same format as the "stamp:color:path:amount" rewards.</summary>
[Serializable]
public class ShopStamp
{
    public string colorHex = "FFFFFF";   // without '#'
    public string path = "stamp-1";      // file name inside Resources/Stamps/

    public ShopStamp() { }
    public ShopStamp(string colorHex, string path)
    {
        this.colorHex = colorHex;
        this.path = path;
    }
}

/// <summary>One chest that can be bought in the shop.</summary>
[Serializable]
public class ShopChest
{
    public string id;
    public string displayName;
    public int price;
    [Tooltip("File name (without extension) inside Resources/Shop/. Optional open-state image: <imageName>-open")]
    public string imageName;
    public List<ShopStamp> possibleStamps = new List<ShopStamp>();
}

/// <summary>
/// Builds and runs the shop tab:
/// chest overview -> chest detail -> buy -> press 3x -> open animation -> stamp reveal -> go to album.
/// The whole UI is created at runtime so no scene objects have to be wired up (only the font, optionally).
/// </summary>
public class ShopManager : MonoBehaviour
{
    private enum ChestState { NotBought, Bought, Opening, Opened }

    private const int PressesToOpen = 3;

    [Header("Look & Feel")]
    [Tooltip("Font used for all shop texts (Rubik-SemiBold SDF like the rest of the app).")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Chests")]
    [SerializeField] private List<ShopChest> chests = DefaultChests();

    [Header("Testing")]
    [Tooltip("Only in the Unity Editor: top up missing gold when buying, so the flow can be tested without earning gold first.")]
    [SerializeField] private bool grantMissingGoldInEditor = true;

    // App colors (same as the rest of the UI)
    private static readonly Color BackgroundColor = new Color32(0xF3, 0xDF, 0xA2, 255);
    private static readonly Color TextColor = new Color32(0x14, 0x11, 0x0F, 255);
    private static readonly Color CardColor = new Color32(0xFF, 0xFC, 0xF9, 255);
    private static readonly Color AccentColor = new Color32(0x9C, 0x1C, 0x2F, 255);

    // Grid view
    private RectTransform root;
    private GameObject gridView;
    private TextMeshProUGUI goldText;
    private AutoGridLayoutColumns autoGrid;
    private RectTransform gridContent;

    // Detail view
    private GameObject detailView;
    private TextMeshProUGUI nameText;
    private TextMeshProUGUI infoText;
    private Button backButton;
    private Button actionButton;
    private TextMeshProUGUI actionButtonText;
    private RectTransform chestArea;
    private RectTransform chestRect;
    private Image chestImage;
    private Image glowImage;
    private RectTransform stampRect;
    private Image stampImage;

    // Runtime state
    private ShopChest currentChest;
    private ChestState state = ChestState.NotBought;
    private int pressCount;
    private Coroutine shakeRoutine;

    private static Sprite roundedSprite;
    private static Sprite glowSprite;

    private static List<ShopChest> DefaultChests()
    {
        var tinted = new List<ShopStamp>
        {
            new ShopStamp("9C1C2F", "stamp"),
            new ShopStamp("618B25", "stamp"),
            new ShopStamp("023436", "stamp"),
            new ShopStamp("048BA8", "stamp"),
        };

        var better = new List<ShopStamp>(tinted)
        {
            new ShopStamp("FFFFFF", "stamp-2"),
        };

        var best = new List<ShopStamp>
        {
            new ShopStamp("FFFFFF", "stamp-1"),
            new ShopStamp("FFFFFF", "stamp-2"),
        };

        return new List<ShopChest>
        {
            new ShopChest { id = "wood",   displayName = "Wooden Chest", price = 100, imageName = "chest-wood",   possibleStamps = tinted },
            new ShopChest { id = "silver", displayName = "Silver Chest", price = 250, imageName = "chest-silver", possibleStamps = better },
            new ShopChest { id = "gold",   displayName = "Golden Chest", price = 500, imageName = "chest-gold",   possibleStamps = best },
        };
    }

    // ------------------------------------------------------------------------------------------
    // Lifecycle
    // ------------------------------------------------------------------------------------------

    void Start()
    {
        GameObject canvasObj = GameObject.Find("Canvas");
        if (canvasObj == null)
        {
            Debug.LogError("ShopManager: No Canvas found in the scene.");
            return;
        }

        BuildUi(canvasObj.transform);
        ShowGrid();

        // The player bought a chest earlier but left before opening it -> continue where they stopped.
        DataManager data = DataManager.Instance;
        if (data != null && !string.IsNullOrEmpty(data.inventory.pendingChest))
        {
            ShopChest pending = chests.Find(c => c.id == data.inventory.pendingChest);
            if (pending != null) ShowDetail(pending, true);
            else Debug.LogWarning($"ShopManager: pending chest '{data.inventory.pendingChest}' is not in the chest list.");
        }

        StartCoroutine(FixGridNextFrame());
    }

    private IEnumerator FixGridNextFrame()
    {
        // The canvas size is only reliable after the first layout pass.
        yield return null;
        if (autoGrid != null)
        {
            autoGrid.UpdateCellSize();
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridContent);
        }
    }

    // ------------------------------------------------------------------------------------------
    // UI construction
    // ------------------------------------------------------------------------------------------

    private void BuildUi(Transform canvas)
    {
        // Everything lives above the bottom menu (menu uses the lower 8% of the screen)
        root = NewRect("ShopRoot", canvas);
        root.anchorMin = new Vector2(0f, 0.08f);
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        root.SetAsFirstSibling();

        BuildGridView();
        BuildDetailView();
        BuildHeader(); // last, so it is drawn above both views
    }

    private void BuildHeader()
    {
        RectTransform header = NewRect("Header", root);
        header.anchorMin = new Vector2(0f, 1f);
        header.anchorMax = Vector2.one;
        header.pivot = new Vector2(0.5f, 1f);
        header.sizeDelta = new Vector2(0f, 150f);
        header.anchoredPosition = Vector2.zero;

        TextMeshProUGUI title = NewText("Title", header, "Shop", 84f, TextColor, TextAlignmentOptions.Left);
        Stretch(title.rectTransform, 60f, 0f, 400f, 0f);

        goldText = NewText("Gold", header, "0 gold", 52f, AccentColor, TextAlignmentOptions.Right);
        goldText.rectTransform.anchorMin = new Vector2(0.4f, 0f);
        goldText.rectTransform.anchorMax = Vector2.one;
        goldText.rectTransform.offsetMin = Vector2.zero;
        goldText.rectTransform.offsetMax = new Vector2(-60f, 0f);
    }

    private void BuildGridView()
    {
        // ScrollRect -> Viewport -> Content (grid)
        RectTransform scroll = NewRect("GridView", root);
        Stretch(scroll, 0f, 0f, 0f, 150f);
        gridView = scroll.gameObject;

        RectTransform viewport = NewRect("Viewport", scroll);
        Stretch(viewport, 0f, 0f, 0f, 0f);
        viewport.gameObject.AddComponent<RectMask2D>();
        Image viewportRaycast = viewport.gameObject.AddComponent<Image>(); // transparent, only so dragging works anywhere
        viewportRaycast.color = new Color(1f, 1f, 1f, 0f);

        gridContent = NewRect("Content", viewport);
        gridContent.anchorMin = new Vector2(0f, 1f);
        gridContent.anchorMax = new Vector2(1f, 1f);
        gridContent.pivot = new Vector2(0.5f, 1f);
        gridContent.sizeDelta = Vector2.zero;
        gridContent.anchoredPosition = Vector2.zero;

        GridLayoutGroup grid = gridContent.gameObject.AddComponent<GridLayoutGroup>();
        grid.padding = new RectOffset(50, 50, 40, 40);
        grid.spacing = new Vector2(40f, 40f);
        grid.childAlignment = TextAnchor.UpperCenter;
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 2;
        grid.cellSize = new Vector2(440f, 560f);

        autoGrid = gridContent.gameObject.AddComponent<AutoGridLayoutColumns>();
        autoGrid.columnCount = 2;
        autoGrid.cellAspectRatio = 0.78f;

        ContentSizeFitter fitter = gridContent.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scrollRect = scroll.gameObject.AddComponent<ScrollRect>();
        scrollRect.viewport = viewport;
        scrollRect.content = gridContent;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Elastic;
        scrollRect.scrollSensitivity = 40f;

        foreach (ShopChest chest in chests)
        {
            CreateChestCard(chest);
        }
    }

    private void CreateChestCard(ShopChest chest)
    {
        RectTransform card = NewRect("Card_" + chest.id, gridContent);
        Image cardImage = card.gameObject.AddComponent<Image>();
        MakeRounded(cardImage);
        cardImage.color = CardColor;

        Button button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = cardImage;
        button.onClick.AddListener(() => ShowDetail(chest, false));

        Image chestPicture = NewImage("Chest", card, LoadSprite("Shop/" + chest.imageName), Color.white);
        chestPicture.preserveAspect = true;
        chestPicture.raycastTarget = false;
        SetAnchors(chestPicture.rectTransform, 0.08f, 0.30f, 0.92f, 0.96f);

        TextMeshProUGUI cardName = NewText("Name", card, chest.displayName, 44f, TextColor, TextAlignmentOptions.Center);
        SetAnchors(cardName.rectTransform, 0.03f, 0.15f, 0.97f, 0.30f);

        TextMeshProUGUI cardPrice = NewText("Price", card, $"{chest.price} gold", 40f, AccentColor, TextAlignmentOptions.Center);
        SetAnchors(cardPrice.rectTransform, 0.03f, 0.03f, 0.97f, 0.15f);
    }

    private void BuildDetailView()
    {
        RectTransform detail = NewRect("DetailView", root);
        Stretch(detail, 0f, 0f, 0f, 150f);
        Image detailBackground = detail.gameObject.AddComponent<Image>(); // hides the grid + blocks clicks behind
        detailBackground.color = BackgroundColor;
        detailView = detail.gameObject;

        // Back button (top left)
        RectTransform back = NewRect("BackButton", detail);
        back.anchorMin = back.anchorMax = new Vector2(0f, 1f);
        back.pivot = new Vector2(0f, 1f);
        back.anchoredPosition = new Vector2(40f, -10f);
        back.sizeDelta = new Vector2(280f, 100f);
        Image backImage = back.gameObject.AddComponent<Image>();
        backImage.color = new Color(1f, 1f, 1f, 0f);
        backButton = back.gameObject.AddComponent<Button>();
        backButton.targetGraphic = backImage;
        backButton.transition = Selectable.Transition.None;
        backButton.onClick.AddListener(ShowGrid);
        TextMeshProUGUI backText = NewText("Text", back, "< Back", 52f, TextColor, TextAlignmentOptions.Left);
        Stretch(backText.rectTransform, 20f, 0f, 0f, 0f);

        // Chest name
        nameText = NewText("ChestName", detail, "", 72f, TextColor, TextAlignmentOptions.Center);
        nameText.rectTransform.anchorMin = new Vector2(0f, 1f);
        nameText.rectTransform.anchorMax = new Vector2(1f, 1f);
        nameText.rectTransform.pivot = new Vector2(0.5f, 1f);
        nameText.rectTransform.anchoredPosition = new Vector2(0f, -130f);
        nameText.rectTransform.sizeDelta = new Vector2(0f, 110f);

        // Chest area: glow (behind) -> chest -> stamp (in front)
        chestArea = NewRect("ChestArea", detail);
        chestArea.anchorMin = chestArea.anchorMax = new Vector2(0.5f, 0.55f);
        chestArea.sizeDelta = new Vector2(760f, 760f);
        chestArea.anchoredPosition = Vector2.zero;

        glowImage = NewImage("Glow", chestArea, GetGlowSprite(), new Color(1f, 1f, 1f, 0f));
        glowImage.raycastTarget = false;
        glowImage.rectTransform.sizeDelta = new Vector2(1000f, 1000f);

        chestImage = NewImage("Chest", chestArea, null, Color.white);
        chestImage.preserveAspect = true;
        chestRect = chestImage.rectTransform;
        Stretch(chestRect, 0f, 0f, 0f, 0f);
        Button chestButton = chestImage.gameObject.AddComponent<Button>();
        chestButton.targetGraphic = chestImage;
        chestButton.transition = Selectable.Transition.None;
        chestButton.onClick.AddListener(OnChestPressed);

        stampImage = NewImage("Stamp", chestArea, null, Color.white);
        stampImage.preserveAspect = true;
        stampImage.raycastTarget = false;
        stampRect = stampImage.rectTransform;
        stampRect.sizeDelta = new Vector2(640f, 640f);
        stampImage.gameObject.SetActive(false);

        // Info text under the chest
        infoText = NewText("Info", detail, "", 56f, TextColor, TextAlignmentOptions.Center);
        infoText.rectTransform.anchorMin = new Vector2(0f, 0f);
        infoText.rectTransform.anchorMax = new Vector2(1f, 0f);
        infoText.rectTransform.pivot = new Vector2(0.5f, 0f);
        infoText.rectTransform.anchoredPosition = new Vector2(0f, 290f);
        infoText.rectTransform.sizeDelta = new Vector2(-120f, 150f);

        // Buy / "Stick stamp in passport" button
        RectTransform action = NewRect("ActionButton", detail);
        action.anchorMin = action.anchorMax = new Vector2(0.5f, 0f);
        action.pivot = new Vector2(0.5f, 0f);
        action.anchoredPosition = new Vector2(0f, 110f);
        action.sizeDelta = new Vector2(780f, 150f);
        Image actionImage = action.gameObject.AddComponent<Image>();
        MakeRounded(actionImage);
        actionImage.color = AccentColor;
        actionButton = action.gameObject.AddComponent<Button>();
        actionButton.targetGraphic = actionImage;
        actionButtonText = NewText("Text", action, "", 56f, CardColor, TextAlignmentOptions.Center);
        Stretch(actionButtonText.rectTransform, 20f, 0f, 20f, 0f);
    }

    // ------------------------------------------------------------------------------------------
    // Views
    // ------------------------------------------------------------------------------------------

    private void ShowGrid()
    {
        detailView.SetActive(false);
        gridView.SetActive(true);
        currentChest = null;
        RefreshGold();
    }

    private void ShowDetail(ShopChest chest, bool alreadyBought)
    {
        currentChest = chest;
        pressCount = 0;

        gridView.SetActive(false);
        detailView.SetActive(true);

        // Reset visuals (the same objects are reused for every chest)
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        chestImage.gameObject.SetActive(true);
        chestImage.sprite = LoadSprite("Shop/" + chest.imageName);
        SetAlpha(chestImage, 1f);
        chestRect.localRotation = Quaternion.identity;
        chestRect.localScale = Vector3.one;
        SetAlpha(glowImage, 0f);
        glowImage.rectTransform.localScale = Vector3.one;
        stampImage.gameObject.SetActive(false);
        actionButton.transform.localRotation = Quaternion.identity;
        actionButton.transform.localScale = Vector3.one;
        nameText.text = chest.displayName;

        if (alreadyBought)
        {
            EnterBoughtState();
        }
        else
        {
            state = ChestState.NotBought;
            infoText.color = TextColor;
            infoText.text = "Contains 1 random stamp";
            backButton.gameObject.SetActive(true);
            ShowActionButton($"Buy for {chest.price} gold", OnBuyPressed);
        }

        RefreshGold();
    }

    private void EnterBoughtState()
    {
        state = ChestState.Bought;
        pressCount = 0;
        infoText.color = TextColor;
        infoText.text = "Press on the chest to open it";
        actionButton.gameObject.SetActive(false);
        backButton.gameObject.SetActive(false); // the chest is paid for, so the player should open it now
    }

    private void ShowActionButton(string label, Action onClick)
    {
        actionButtonText.text = label;
        actionButton.onClick.RemoveAllListeners();
        actionButton.onClick.AddListener(() => onClick());
        actionButton.gameObject.SetActive(true);
    }

    private void RefreshGold()
    {
        int gold = DataManager.Instance != null ? DataManager.Instance.inventory.gold : 0;
        if (goldText != null) goldText.text = $"{gold} gold";
    }

    // ------------------------------------------------------------------------------------------
    // Gameplay
    // ------------------------------------------------------------------------------------------

    private void OnBuyPressed()
    {
        if (state != ChestState.NotBought || currentChest == null) return;

        DataManager data = DataManager.Instance;
        if (data == null)
        {
            infoText.color = AccentColor;
            infoText.text = "Please start the app from the Home screen";
            return;
        }

        if (grantMissingGoldInEditor && Application.isEditor && data.inventory.gold < currentChest.price)
        {
            data.AddGold(currentChest.price - data.inventory.gold);
        }

        if (!data.SpendGold(currentChest.price))
        {
            infoText.color = AccentColor;
            infoText.text = "Not enough gold";
            StartShake(actionButton.GetComponent<RectTransform>(), 4f, 0.4f, 4);
            return;
        }

        // Remember the paid chest, so it is not lost if the player leaves before opening it
        data.inventory.pendingChest = currentChest.id;
        data.SaveInventory();

        RefreshGold();
        EnterBoughtState();
    }

    private void OnChestPressed()
    {
        if (state != ChestState.Bought) return;

        pressCount++;
        if (pressCount < PressesToOpen)
        {
            infoText.text = "Press again!";
            StartShake(chestRect, 5f + pressCount * 3f, 0.4f, 5);
        }
        else
        {
            StartCoroutine(OpenRoutine());
        }
    }

    private IEnumerator OpenRoutine()
    {
        state = ChestState.Opening;
        infoText.text = "";

        // Decide + save the reward right away, so it can never get lost mid-animation
        ShopStamp reward = PickReward(currentChest);
        GrantReward(reward);
        PrepareStamp(reward);

        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        chestRect.localRotation = Quaternion.identity;

        // 1. Chest shakes harder and harder
        yield return StartCoroutine(Tween(0.8f, t =>
        {
            float amplitude = Mathf.Lerp(4f, 12f, t);
            chestRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f * 8f) * amplitude);
            chestRect.localScale = Vector3.one * Mathf.Lerp(1f, 1.1f, t);
        }));
        chestRect.localRotation = Quaternion.identity;

        // 2. Chest opens: swap to the "open" image (if there is one) and let a light burst out
        Sprite openSprite = LoadSprite("Shop/" + currentChest.imageName + "-open");
        if (openSprite != null) chestImage.sprite = openSprite;

        StartCoroutine(Tween(0.6f, t =>
        {
            SetAlpha(glowImage, Mathf.Lerp(1f, 0.45f, t));
            glowImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.6f, EaseOutCubic(t));
        }));
        yield return StartCoroutine(Tween(0.35f, t => chestRect.localScale = Vector3.one * (1.1f + 0.1f * Mathf.Sin(t * Mathf.PI))));
        chestRect.localScale = Vector3.one * 1.1f;

        infoText.text = "Congrats! You got a new stamp!";

        // 3. Small stamp rises out of the chest
        stampImage.gameObject.SetActive(true);
        yield return StartCoroutine(Tween(0.8f, t =>
        {
            float e = EaseOutCubic(t);
            stampRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-60f, 160f, e));
            stampRect.localScale = Vector3.one * Mathf.Lerp(0.15f, 0.45f, e);
            SetAlpha(stampImage, Mathf.Clamp01(t * 3f));
        }));
        yield return new WaitForSeconds(0.35f);

        // 4. Stamp grows and replaces the chest
        Vector2 stampStart = stampRect.anchoredPosition;
        yield return StartCoroutine(Tween(0.9f, t =>
        {
            stampRect.anchoredPosition = Vector2.LerpUnclamped(stampStart, Vector2.zero, EaseOutCubic(t));
            stampRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.45f, 1f, EaseOutBack(t));

            float fade = 1f - Mathf.Clamp01(t / 0.6f);
            SetAlpha(chestImage, fade);
            SetAlpha(glowImage, 0.45f * fade);
        }));
        chestImage.gameObject.SetActive(false);
        stampRect.anchoredPosition = Vector2.zero;
        stampRect.localScale = Vector3.one;

        // 5. Offer the next step
        state = ChestState.Opened;
        backButton.gameObject.SetActive(true);
        ShowActionButton("Stick stamp in passport", GoToAlbum);
        RectTransform actionRect = actionButton.GetComponent<RectTransform>();
        yield return StartCoroutine(Tween(0.35f, t => actionRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.8f, 1f, EaseOutBack(t))));
        actionRect.localScale = Vector3.one;
    }

    private ShopStamp PickReward(ShopChest chest)
    {
        if (chest.possibleStamps == null || chest.possibleStamps.Count == 0)
        {
            return new ShopStamp("FFFFFF", "stamp-1");
        }
        return chest.possibleStamps[UnityEngine.Random.Range(0, chest.possibleStamps.Count)];
    }

    private void GrantReward(ShopStamp reward)
    {
        DataManager data = DataManager.Instance;
        if (data == null) return;

        data.inventory.pendingChest = "";          // chest is used up ...
        data.AddStamp(reward.colorHex, reward.path, 1); // ... and AddStamp saves both changes in one go
    }

    private void PrepareStamp(ShopStamp reward)
    {
        Sprite sprite = Resources.Load<Sprite>("Stamps/" + reward.path);
        if (sprite == null) Debug.LogWarning($"ShopManager: Could not find stamp sprite Stamps/{reward.path}");
        stampImage.sprite = sprite;

        Color tint = Color.white;
        if (!ColorUtility.TryParseHtmlString("#" + reward.colorHex, out tint)) tint = Color.white;
        tint.a = 0f;
        stampImage.color = tint;

        stampRect.anchoredPosition = new Vector2(0f, -60f);
        stampRect.localScale = Vector3.one * 0.15f;
    }

    private void GoToAlbum()
    {
        DataManager data = DataManager.Instance;
        if (data != null)
        {
            // Same bookkeeping as the bottom menu does when switching tabs
            data.selectedArea = -1;
            data.selectedCategory = "";
            data.selectedPlaceId = "";
            data.lastScene = data.currentScene;
            data.currentScene = "Album";
        }
        SceneManager.LoadScene("Album");
    }

    // ------------------------------------------------------------------------------------------
    // Animation helpers
    // ------------------------------------------------------------------------------------------

    private void StartShake(RectTransform target, float amplitude, float duration, int cycles)
    {
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        shakeRoutine = StartCoroutine(ShakeRoutine(target, amplitude, duration, cycles));
    }

    private IEnumerator ShakeRoutine(RectTransform target, float amplitude, float duration, int cycles)
    {
        yield return StartCoroutine(Tween(duration, t =>
        {
            float decay = 1f - t;
            target.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f * cycles) * amplitude * decay);
        }));
        target.localRotation = Quaternion.identity;
    }

    private static IEnumerator Tween(float duration, Action<float> apply)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            apply(Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        apply(1f);
    }

    private static float EaseOutCubic(float t)
    {
        float inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    // ------------------------------------------------------------------------------------------
    // UI helpers
    // ------------------------------------------------------------------------------------------

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private static void SetAnchors(RectTransform rect, float minX, float minY, float maxX, float maxY)
    {
        rect.anchorMin = new Vector2(minX, minY);
        rect.anchorMax = new Vector2(maxX, maxY);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
    {
        RectTransform rect = NewRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        return image;
    }

    private TextMeshProUGUI NewText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions alignment)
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

    private static void SetAlpha(Graphic graphic, float alpha)
    {
        Color c = graphic.color;
        c.a = alpha;
        graphic.color = c;
    }

    private static void MakeRounded(Image image)
    {
        image.sprite = GetRoundedSprite();
        image.type = Image.Type.Sliced;
    }

    private static Sprite LoadSprite(string resourcePath)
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

    /// <summary>White 9-sliced rounded rectangle, generated in code so no extra asset is needed.</summary>
    private static Sprite GetRoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;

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

        roundedSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return roundedSprite;
    }

    /// <summary>Soft warm radial light used for the "chest opens" burst.</summary>
    private static Sprite GetGlowSprite()
    {
        if (glowSprite != null) return glowSprite;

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

        glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return glowSprite;
    }
}

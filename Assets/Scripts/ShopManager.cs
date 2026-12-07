using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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
    public int price;                 // gold
    public int gemPrice;              // additional gems (0 = gold only)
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
    private const float CurrencyPillHeight = 84f; // height of the gold / gems pills in the header
    private const float CurrencyIconSize = 56f;
    private const float CountDuration = 0.6f;     // how long the gold / gems number needs to count to its new value
    private const float DeltaDuration = 2.4f;     // how long the "-150" / "+150" is visible
    private const float DeltaDrift = 30f;         // how far it drifts down
    private const float DeltaGap = 6f;            // space between the pill and the "-150"
    private static readonly Color GainColor = new Color32(0x2E, 0x9E, 0x4F, 255); // green for "+"
    private const float TitleLeftMargin = 50f;   // "Shop" title: distance from the left edge ...
    private const float TitleLeftMarginWithBack = 190f; // ... and when the back arrow is shown in front of it
    private const float BackLeftPadding = 30f;  // distance of the back arrow's touch area from the left screen edge
    private const float BackAreaWidth = 140f;    // touch area of the back arrow
    private const float BackIconSize = 70f;      // size of the "<" icon (the drawn arrow is about 2/3 of this)
    private const float LightStartDelay = 0.25f;    // seconds after the chest opens until the light starts
    private const float LightBurstDuration = 0.95f; // how long the light needs to fade in and settle
    private const float BuyIconSize = 64f;          // coin / gem icon inside the buy button
    private const float HeaderHeight = 190f;      // height of the header (title + balances)
    private const float ChestBoughtLift = 90f;  // how far the chest moves up (towards the middle) after buying
    private const float CongratsHeight = 190f;  // height of the two-line "Congrats!" text at the top
    private const float MinButtonsMargin = 20f; // the reward buttons never get closer than this to the bottom bar
    private const float ChestOpeningY = 110f;     // where the opening of the open chest sits, above the chest centre
    private const float LightFlashAlpha = 1f;     // brightness of the light right when the chest opens

    // Extra light animation while the stamp swells (on top of the chest light). OFF = only the chest light, as before.
    private const bool ShowStampRevealLight = false;
    private const float LightRestAlpha = 0.85f;   // brightness while the stamp rises
    private static readonly Vector2 LightSize = new Vector2(1700f, 1700f); // size of the light: square = round

    // Light colour per chest type
    private static readonly Color CopperLight = new Color(1f, 0.55f, 0.28f, 1f);
    private static readonly Color SilverLight = new Color(0.86f, 0.89f, 0.93f, 1f); // neutral grey, only a hint of blue
    private static readonly Color GoldLight = new Color(1f, 0.82f, 0.35f, 1f);

    private static Color LightColorFor(ShopChest chest)
    {
        switch (chest.id)
        {
            case "wood": return CopperLight;
            case "silver": return SilverLight;
            default: return GoldLight;
        }
    }
    private const float StampRiseOffset = 130f; // how far above the chest centre the stamp comes to rest before it grows

    [Header("Look & Feel")]
    [Tooltip("Font used for all shop texts (Rubik-SemiBold SDF like the rest of the app).")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Chests")]
    [SerializeField] private List<ShopChest> chests = DefaultChests();

    [Header("Testing")]
    [Tooltip("Only in the Unity Editor: top up missing gold when buying, so the flow can be tested without earning gold first.")]
    [SerializeField] private bool grantMissingGoldInEditor = true;

    // App colors (same as the rest of the UI)
    private static readonly Color TextColor = new Color32(0x14, 0x11, 0x0F, 255);
    private static readonly Color CardColor = new Color32(0xFF, 0xFC, 0xF9, 255);
    private static readonly Color AccentColor = new Color32(0x9C, 0x1C, 0x2F, 255);

    // Grid view
    private RectTransform root;
    private GameObject gridView;
    private TextMeshProUGUI goldText;
    private TextMeshProUGUI gemsText;
    private int shownGold = -1;                // the number currently displayed (-1 = nothing shown yet)
    private int shownGems = -1;
    private int lastGold = -1;                 // the real value we last counted to (used for the "-150" label)
    private int lastGems = -1;
    private Coroutine chestMoveRoutine;        // chest moving up (after buying) or down (while opening)
    private Coroutine goldCountRoutine;
    private Coroutine gemsCountRoutine;
    private AutoGridLayoutColumns autoGrid;
    private RectTransform gridContent;

    // Detail view
    private GameObject detailView;
    private TextMeshProUGUI nameText;
    private TextMeshProUGUI infoText;
    private Button backButton;
    private TextMeshProUGUI titleText;         // "Shop" in the header
    private Button actionButton;
    private TextMeshProUGUI actionButtonText;
    private RectTransform buyContent;          // row inside the buy button: "Buy for" + icons + prices
    private readonly List<GameObject> buyPriceItems = new List<GameObject>();
    private RectTransform rewardButtons;       // "See in album" + "Back to shop", created after the chest is opened
    private ShopStamp lastReward;              // the stamp that just came out of the chest
    private RectTransform chestArea;
    private RectTransform chestRect;
    private Image chestImage;
    private Image dimOverlay;                  // dark overlay behind the bought chest (same as behind a stamp in the album)
    private Image lightImage;                  // the one golden light in FRONT of the chest, shining out of the opening
    private RectTransform stampRect;
    private Image stampImage;

    // Runtime state
    private ShopChest currentChest;
    private ChestState state = ChestState.NotBought;
    private int pressCount;
    private Coroutine shakeRoutine;

    private static Sprite glowSprite;

    // ---- Key: put in the lock, then "turn" it by drawing a circle anywhere on the screen ----
    private const float KeyHeight = 300f;                 // height of the key picture
    private const float KeyAspect = 91f / 189f;           // width / height of Shop/key (cropped)
    private static readonly Vector2 KeyPivot = new Vector2(0.47f, 0.08f); // the middle of the shaft, at the tip
    private static readonly Vector2 LockCenter = new Vector2(0f, 60f);    // the keyhole, measured from the middle of the chest area
    private const float KeySquash = 0.55f;                // seen at a slant: the key is squeezed to this height in the lock
    private const float KeyInsertDuration = 1.1f;         // how long the key needs to travel into the lock
    private const float KeyInsertDepth = KeyHeight * 0.3f; // how far the key slides into the keyhole: this part is hidden (tip + teeth)
    private const float KeyTurnDone = 350f;               // degrees of "circle drawn" that unlock the chest
    private const float KeyMinSegmentScreen = 0.012f;     // the finger must move this far (x screen height) to count as a step

    private RectTransform keyTouch;       // invisible area over the whole page that catches the finger
    private RectTransform keyPerspective; // squeezes the key, so it looks like it points into the chest
    private RectTransform keyClip;        // hides the part of the key that is inside the lock
    private RectTransform keyRotator;     // only used for the little tilt while the key moves into the lock
    private Image keyImage;
    private float keyTurnSum;             // how much the finger path has turned so far (degrees, + clockwise)
    private float keyAngle;               // the same, 0 to 360, decides how far the key has turned around its own axis
    private float keyInsertTilt;
    private bool keyInserting;            // the key is still travelling into the lock: no turning yet
    private bool keyGrabbed;              // a finger is down and draws
    private Vector2 lastKeyPoint;         // last finger point that counted (screen pixels)
    private float lastKeyHeading;         // direction of the last finger step
    private bool hasKeyHeading;
    private Coroutine keyBackRoutine;

    private static List<ShopChest> DefaultChests()
    {
        // TEMPORARY (to look at the full pictures): all chests only drop the finished stamp pictures.
        // The plain tinted frame ("stamp", in 4 colours) is left out for now. To bring it back:
        //   new ShopStamp("9C1C2F", "stamp"), new ShopStamp("618B25", "stamp"), new ShopStamp("023436", "stamp"), new ShopStamp("048BA8", "stamp")
        var fullPictures = new List<ShopStamp>
        {
            new ShopStamp("FFFFFF", "stamp-1"),
            new ShopStamp("FFFFFF", "stamp-2"),
        };
        var tinted = fullPictures;
        var better = fullPictures;
        var best = fullPictures;
        return new List<ShopChest>
        {
            new ShopChest { id = "wood",   displayName = "Wooden Chest", price = 100, imageName = "chest-wood",   possibleStamps = tinted },
            new ShopChest { id = "silver", displayName = "Silver Chest", price = 250, gemPrice = 2, imageName = "chest-silver", possibleStamps = better },
            new ShopChest { id = "gold",   displayName = "Golden Chest", price = 500, gemPrice = 5, imageName = "chest-gold",   possibleStamps = best },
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
        PlaceAboveBackgroundBelowMenu(canvas);

        BuildGridView();
        BuildDetailView();
        BuildHeader(); // last, so it is drawn above both views
    }

    /// <summary>
    /// Draw order in a Canvas = order of the children (last child is drawn on top).
    /// The shop must be above the scene background (full-screen image) but below the bottom menu,
    /// so we insert it right in front of the menu instead of at a fixed position.
    /// </summary>
    private void PlaceAboveBackgroundBelowMenu(Transform canvas)
    {
        MenuButton menu = canvas.GetComponentInChildren<MenuButton>(true);
        if (menu == null)
        {
            return; // no menu found: just stay on top (last child)
        }

        // Walk up from the MenuButton script to the direct child of the canvas (the "Menu" object)
        Transform menuRoot = menu.transform;
        while (menuRoot.parent != null && menuRoot.parent != canvas)
        {
            menuRoot = menuRoot.parent;
        }

        if (menuRoot.parent == canvas)
        {
            root.SetSiblingIndex(menuRoot.GetSiblingIndex());
        }
    }

    private void BuildHeader()
    {
        RectTransform header = NewRect("Header", root);
        header.anchorMin = new Vector2(0f, 1f);
        header.anchorMax = Vector2.one;
        header.pivot = new Vector2(0.5f, 1f);
        header.sizeDelta = new Vector2(0f, HeaderHeight);
        header.anchoredPosition = Vector2.zero;

        titleText = NewText("Title", header, "Shop", 84f, TextColor, TextAlignmentOptions.Left);
        Stretch(titleText.rectTransform, TitleLeftMargin, 0f, 400f, 0f);
        titleText.gameObject.SetActive(false); // no page headings any more

        // Back button: floating round button at the top left, exactly like on the quest overview page
        // (150 px, 50 from the left, 50 from the top, with a stronger shadow). Only visible in the detail view of a
        // chest that is not bought yet. It is a child of the shop root (not of the header), so it can be drawn above the detail view.
        RectTransform back = NewRect("BackButton", root);
        back.anchorMin = back.anchorMax = new Vector2(0f, 1f);
        back.pivot = new Vector2(0f, 0f);
        back.anchoredPosition = new Vector2(50f, -(UiKit.TopBarTop + 150f)); // pivot = bottom: top edge flush with the top of the pills
        back.sizeDelta = new Vector2(150f, 150f);
        Image backDisc = back.gameObject.AddComponent<Image>();
        backDisc.sprite = UiSprites.Disc();
        backDisc.color = CardColor;
        SoftShadow.Add(backDisc.gameObject, false, PlaceDetailsManager.BackButtonShadow); // follows the round shape of the disc
        backButton = back.gameObject.AddComponent<Button>();
        backButton.targetGraphic = backDisc;
        backButton.transition = Selectable.Transition.None;
        backButton.onClick.AddListener(ShowGrid);
        Image backIcon = NewImage("Icon", back, UiSprites.Chevron(), TextColor);
        backIcon.raycastTarget = false;
        backIcon.rectTransform.anchorMin = backIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        backIcon.rectTransform.sizeDelta = new Vector2(BackIconSize, BackIconSize);
        back.gameObject.SetActive(false);

        // Currency display top right: two white pills, each with an icon and a number (no words)
        RectTransform currencies = NewRect("Currencies", header);
        currencies.anchorMin = currencies.anchorMax = new Vector2(1f, 0.5f);
        currencies.pivot = new Vector2(1f, 0.5f);
        currencies.anchoredPosition = new Vector2(-UiKit.TopBarSide, -(UiKit.TopBarCenter - HeaderHeight * 0.5f)); // the pills stay; the back button is flush with their top edge
        currencies.sizeDelta = new Vector2(0f, CurrencyPillHeight);
        HorizontalLayoutGroup row = currencies.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 16f;
        row.childAlignment = TextAnchor.MiddleRight;
        row.childControlWidth = true;
        row.childControlHeight = false;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        ContentSizeFitter rowFitter = currencies.gameObject.AddComponent<ContentSizeFitter>();
        rowFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        rowFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        goldText = BuildCurrencyPill(currencies, "Gold", "Shop/icon-coin");
        gemsText = BuildCurrencyPill(currencies, "Gems", "Shop/icon-gem");
    }

    // White rounded pill (no outline) with icon + number. Returns the number label.
    private TextMeshProUGUI BuildCurrencyPill(RectTransform parent, string name, string iconResource)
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

        TextMeshProUGUI amount = NewText("Amount", pill, "0", 40f, TextColor, TextAlignmentOptions.Left);
        amount.fontStyle = FontStyles.Bold;
        amount.rectTransform.sizeDelta = new Vector2(0f, CurrencyPillHeight);
        return amount;
    }

    private void BuildGridView()
    {
        // ScrollRect -> Viewport -> Content (grid)
        RectTransform scroll = NewRect("GridView", root);
        Stretch(scroll, 0f, 0f, 0f, HeaderHeight);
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
        UiKit.AddCardShadowAllSides(card.gameObject); // same soft shadow (also sides and top) as the stamp and place cards

        Button button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = cardImage;
        button.onClick.AddListener(() => ShowDetail(chest, false));

        Image chestPicture = NewImage("Chest", card, LoadSprite("Shop/" + chest.imageName), Color.white);
        chestPicture.preserveAspect = true;
        chestPicture.raycastTarget = false;
        UiKit.AddPictureShadow(chestPicture.gameObject); // same shadow as the stamps in the album
        SetAnchors(chestPicture.rectTransform, 0.08f, 0.36f, 0.92f, 0.97f);

        TextMeshProUGUI cardName = NewText("Name", card, chest.displayName, 44f, TextColor, TextAlignmentOptions.Center);
        SetAnchors(cardName.rectTransform, 0.03f, 0.23f, 0.97f, 0.36f);

        // Price under the chest: same pills as the currency display in the header (icon + number).
        // Gold always; gems only if the chest costs gems.
        RectTransform priceRow = NewRect("Price", card);
        SetAnchors(priceRow, 0.03f, 0.03f, 0.97f, 0.22f);
        HorizontalLayoutGroup row = priceRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 12f;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = true;
        row.childControlHeight = false;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;

        BuildCurrencyPill(priceRow, "GoldPrice", "Shop/icon-coin").text = chest.price.ToString();
        if (chest.gemPrice > 0)
        {
            BuildCurrencyPill(priceRow, "GemPrice", "Shop/icon-gem").text = chest.gemPrice.ToString();
        }
    }

    private void BuildDetailView()
    {
        RectTransform detail = NewRect("DetailView", root);
        Stretch(detail, 0f, 0f, 0f, HeaderHeight);
        Image detailBackground = detail.gameObject.AddComponent<Image>(); // invisible; only blocks clicks behind
        detailBackground.color = new Color(1f, 1f, 1f, 0f);               // the scene's own Background stays visible
        detailView = detail.gameObject;

        // Dark overlay behind the chest once it is bought: the same one as behind a stamp in the album
        Color dim = PopUpManager.ViewerBackgroundColor;
        dimOverlay = NewImage("DimOverlay", detail, null, new Color(dim.r, dim.g, dim.b, 0f));
        dimOverlay.raycastTarget = false;
        Stretch(dimOverlay.rectTransform, 0f, 0f, 0f, -HeaderHeight); // reaches up over the header, so "Shop" and the balances are dimmed too

        // (The back arrow lives in the header, see BuildHeader)

        // Chest name
        nameText = NewText("ChestName", detail, "", 72f, TextColor, TextAlignmentOptions.Center);
        nameText.rectTransform.anchorMin = new Vector2(0f, 1f);
        nameText.rectTransform.anchorMax = new Vector2(1f, 1f);
        nameText.rectTransform.pivot = new Vector2(0.5f, 1f);
        nameText.rectTransform.anchoredPosition = new Vector2(0f, -130f);
        nameText.rectTransform.sizeDelta = new Vector2(-80f, 110f);
        // Also shows "Congrats! You got a new stamp!" after opening, so a long text shrinks to fit instead of overflowing
        nameText.enableAutoSizing = true;
        nameText.fontSizeMin = 44f;
        nameText.fontSizeMax = 72f;

        // Chest area: glow (behind) -> chest -> stamp (in front)
        chestArea = NewRect("ChestArea", detail);
        // A bit lower than the middle: the stamp rises out of the chest up to the middle (see StampRiseOffset)
        chestArea.anchorMin = chestArea.anchorMax = new Vector2(0.5f, 0.48f);
        chestArea.sizeDelta = new Vector2(700f, 700f);
        chestArea.anchoredPosition = Vector2.zero;

        chestImage = NewImage("Chest", chestArea, null, Color.white);
        chestImage.preserveAspect = true;
        chestRect = chestImage.rectTransform;
        UiKit.AddPictureShadow(chestImage.gameObject); // same shadow as the chests on the cards
        Stretch(chestRect, 0f, 0f, 0f, 0f);
        Button chestButton = chestImage.gameObject.AddComponent<Button>();
        chestButton.targetGraphic = chestImage;
        chestButton.transition = Selectable.Transition.None;
        chestButton.onClick.AddListener(OnChestPressed);

        BuildKeyUi();

        // The ONE light of the opened chest: a golden glow in the opening. Drawn above the chest but below the stamp.
        lightImage = NewImage("Light", chestArea, GetGlowSprite(), new Color(1f, 1f, 1f, 0f)); // colour is set per chest in ShowDetail
        lightImage.raycastTarget = false;
        lightImage.rectTransform.anchoredPosition = new Vector2(0f, ChestOpeningY);
        lightImage.rectTransform.sizeDelta = LightSize;

        stampImage = NewImage("Stamp", chestArea, null, Color.white);
        stampImage.preserveAspect = true;
        stampImage.raycastTarget = false;
        stampRect = stampImage.rectTransform;
        stampRect.sizeDelta = new Vector2(300f, 300f); // same base size as StampPrefab, so StampReveal scales it identically
        stampImage.gameObject.SetActive(false);

        // The big light and the swelling stamp must not hide the text at the top: draw it above the chest area
        nameText.rectTransform.SetSiblingIndex(chestArea.GetSiblingIndex() + 1);

        // Info text under the chest
        infoText = NewText("Info", detail, "", 56f, TextColor, TextAlignmentOptions.Center);
        infoText.rectTransform.anchorMin = new Vector2(0f, 0f);
        infoText.rectTransform.anchorMax = new Vector2(1f, 0f);
        infoText.rectTransform.pivot = new Vector2(0.5f, 0f);
        infoText.rectTransform.anchoredPosition = new Vector2(0f, 290f);
        infoText.rectTransform.sizeDelta = new Vector2(-120f, 150f);

        // Buy button (after the chest is opened, the shared RewardButtons are shown instead)
        RectTransform action = NewRect("ActionButton", detail);
        action.anchorMin = action.anchorMax = new Vector2(0.5f, 0f);
        action.pivot = new Vector2(0.5f, 0f);
        action.anchoredPosition = new Vector2(0f, 110f);
        action.sizeDelta = new Vector2(780f, 150f);
        Image actionImage = action.gameObject.AddComponent<Image>();
        MakeRounded(actionImage);
        actionImage.color = AccentColor;
        UiKit.AddCardShadow(action.gameObject);
        actionButton = action.gameObject.AddComponent<Button>();
        actionButton.targetGraphic = actionImage;

        // Button content as one centred row: "Buy for" + [coin] 250 + [gem] 2 (icons instead of the words gold / gems)
        buyContent = NewRect("Content", action);
        Stretch(buyContent, 20f, 0f, 20f, 0f);
        HorizontalLayoutGroup buyRow = buyContent.gameObject.AddComponent<HorizontalLayoutGroup>();
        buyRow.spacing = 14f;
        buyRow.childAlignment = TextAnchor.MiddleCenter;
        buyRow.childControlWidth = true;
        buyRow.childControlHeight = true;
        buyRow.childForceExpandWidth = false;
        buyRow.childForceExpandHeight = false;

        actionButtonText = NewText("Text", buyContent, "", 52f, CardColor, TextAlignmentOptions.Center);
        actionButtonText.fontStyle = FontStyles.Bold;
    }

    // ------------------------------------------------------------------------------------------
    // Views
    // ------------------------------------------------------------------------------------------

    private void ShowGrid()
    {
        detailView.SetActive(false);
        gridView.SetActive(true);
        SetBackButtonVisible(false); // it lives outside the detail view, so the detail view cannot hide it by itself
        currentChest = null;
        RefreshGold();
    }

    // Shows or hides the floating back button
    private void SetBackButtonVisible(bool visible)
    {
        backButton.gameObject.SetActive(visible);
        if (visible) backButton.transform.SetAsLastSibling(); // above the detail view, so it can be tapped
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
        // Light colour depends on the chest (copper / silver / gold)
        Color light = LightColorFor(chest);
        light.a = 0f;
        lightImage.color = light;
        lightImage.rectTransform.localScale = Vector3.one;
        lightImage.rectTransform.anchoredPosition = new Vector2(0f, ChestOpeningY);
        stampImage.gameObject.SetActive(false);
        HideKeyUi();
        actionButton.transform.localRotation = Quaternion.identity;
        actionButton.transform.localScale = Vector3.one;
        if (rewardButtons != null)
        {
            Destroy(rewardButtons.gameObject);
            rewardButtons = null;
        }
        // After an opening the name text was reused for the congrats text: back to the normal chest name look
        if (chestMoveRoutine != null) StopCoroutine(chestMoveRoutine);
        chestArea.anchoredPosition = Vector2.zero; // chest back in its normal spot
        nameText.color = TextColor;
        nameText.enableAutoSizing = true;
        SetAlpha(dimOverlay, 0f); // background bright again
        nameText.rectTransform.localScale = Vector3.one;
        nameText.rectTransform.pivot = new Vector2(0.5f, 1f);
        nameText.rectTransform.anchoredPosition = new Vector2(0f, -130f);
        nameText.rectTransform.sizeDelta = new Vector2(-80f, 110f);
        nameText.text = chest.displayName;

        if (alreadyBought)
        {
            EnterBoughtState(false); // resumed chest: already in "bought" position, no animation
        }
        else
        {
            state = ChestState.NotBought;
            infoText.color = TextColor;
            infoText.text = "Contains 1 random stamp";
            SetBackButtonVisible(true);
            ShowActionButton("Buy for", OnBuyPressed);
            ShowBuyPrice(chest);
        }

        RefreshGold();
    }

    private void EnterBoughtState(bool animate)
    {
        state = ChestState.Bought;
        pressCount = 0;
        infoText.color = CardColor; // light text, because the background gets dark now
        infoText.text = "Draw a circle in the air\nto turn the key";
        actionButton.gameObject.SetActive(false);
        ShowKeyUi(animate);
        SetBackButtonVisible(false); // the chest is paid for, so the player should open it now

        // The chest name disappears and the chest moves up a bit towards the middle
        if (chestMoveRoutine != null) StopCoroutine(chestMoveRoutine);
        if (animate)
        {
            StartCoroutine(UiTween.Run(0.3f, t => SetAlpha(nameText, TextColor.a * (1f - t)), nameText));
            StartCoroutine(UiTween.Run(0.45f, t => SetAlpha(dimOverlay, DimAlpha() * t), dimOverlay)); // background darkens
            chestMoveRoutine = StartCoroutine(MoveChestTo(ChestBoughtLift, 0.5f));
        }
        else
        {
            SetAlpha(nameText, 0f);
            SetAlpha(dimOverlay, DimAlpha());
            chestArea.anchoredPosition = new Vector2(0f, ChestBoughtLift);
        }
    }

    private static float DimAlpha()
    {
        return PopUpManager.ViewerBackgroundColor.a;
    }

    // Smoothly moves the whole chest area (chest + light) to the given height offset
    private IEnumerator MoveChestTo(float targetY, float duration)
    {
        float startY = chestArea.anchoredPosition.y;
        yield return StartCoroutine(UiTween.Run(duration, t =>
            chestArea.anchoredPosition = new Vector2(0f, Mathf.Lerp(startY, targetY, UiTween.SmoothStep(t))), chestArea));
        chestArea.anchoredPosition = new Vector2(0f, targetY);
    }

    // Puts the price behind "Buy for": coin icon + gold, and gem icon + gems if the chest also costs gems
    private void ShowBuyPrice(ShopChest chest)
    {
        foreach (GameObject item in buyPriceItems) Destroy(item); // from the previously shown chest
        buyPriceItems.Clear();

        AddBuyPriceItem("Shop/icon-coin", chest.price);
        if (chest.gemPrice > 0) AddBuyPriceItem("Shop/icon-gem", chest.gemPrice);
    }

    private void AddBuyPriceItem(string iconResource, int amount)
    {
        Image icon = NewImage("PriceIcon", buyContent, LoadSprite(iconResource), Color.white);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        LayoutElement iconSize = icon.gameObject.AddComponent<LayoutElement>();
        iconSize.preferredWidth = BuyIconSize;
        iconSize.preferredHeight = BuyIconSize;

        TextMeshProUGUI number = NewText("PriceAmount", buyContent, amount.ToString(), 52f, CardColor, TextAlignmentOptions.Center);
        number.fontStyle = FontStyles.Bold;

        buyPriceItems.Add(icon.gameObject);
        buyPriceItems.Add(number.gameObject);
    }

    private void ShowActionButton(string label, Action onClick)
    {
        actionButtonText.text = label;
        actionButton.onClick.RemoveAllListeners();
        actionButton.onClick.AddListener(() => onClick());
        actionButton.gameObject.SetActive(true);
    }

    // Shows the real gold / gems numbers in the header. If a number changed, it counts to the new value
    // (down after buying, up after earning: it is the same animation in both directions).
    private void RefreshGold()
    {
        int gold = DataManager.Instance != null ? DataManager.Instance.inventory.gold : 0;
        int gems = DataManager.Instance != null ? DataManager.Instance.inventory.gems : 0;
        CountTo(goldText, ref shownGold, ref lastGold, ref goldCountRoutine, gold);
        CountTo(gemsText, ref shownGems, ref lastGems, ref gemsCountRoutine, gems);
    }

    /// <summary>Adds gold and lets the header number count up. Use this for rewards in the shop.</summary>
    public void AddGoldAnimated(int amount)
    {
        if (DataManager.Instance == null) return;
        DataManager.Instance.AddGold(amount);
        RefreshGold();
    }

    /// <summary>Adds gems and lets the header number count up. Use this for rewards in the shop.</summary>
    public void AddGemsAnimated(int amount)
    {
        if (DataManager.Instance == null) return;
        DataManager.Instance.AddGems(amount);
        RefreshGold();
    }

    private void CountTo(TextMeshProUGUI label, ref int shown, ref int lastTarget, ref Coroutine routine, int target)
    {
        if (label == null) return;
        if (routine != null) StopCoroutine(routine);
        routine = null;

        // First time (or nothing to animate): just show the number
        if (shown < 0 || shown == target || !isActiveAndEnabled)
        {
            shown = target;
            lastTarget = target;
            label.text = target.ToString();
            return;
        }

        // Little "-150" / "+150" under the pill, based on the real change (not on a half-counted display)
        ShowDelta(label.rectTransform.parent as RectTransform, label, target - lastTarget);
        lastTarget = target;

        // The routine updates 'shown' while counting, but ref cannot be used in a coroutine: use the field instead
        bool isGold = ReferenceEquals(label, goldText);
        routine = StartCoroutine(CountRoutine(label, isGold, shown, target));
    }

    // A small red "-150" (spent) or green "+150" (earned) appears under the currency pill, drifts down a bit and fades out.
    private void ShowDelta(RectTransform pill, TextMeshProUGUI numberLabel, int delta)
    {
        if (pill == null || numberLabel == null || delta == 0) return;

        string text = delta > 0 ? "+" + delta : delta.ToString();
        TextMeshProUGUI label = NewText("Delta", root, text, 42f, delta > 0 ? GainColor : AccentColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        label.rectTransform.SetAsLastSibling(); // on top of the shop content

        // Right-aligned with the digits of the balance above (last digit under last digit).
        // The label lives in the shop root so layout groups and content do not hide it.
        Vector3[] pillCorners = new Vector3[4];
        pill.GetWorldCorners(pillCorners);
        Vector3 pillBottom = root.InverseTransformPoint(pillCorners[0]);

        Vector3[] numberCorners = new Vector3[4];
        numberLabel.rectTransform.GetWorldCorners(numberCorners);
        Vector3 numberRight = root.InverseTransformPoint(numberCorners[3]);

        label.alignment = TextAlignmentOptions.Right;
        label.rectTransform.pivot = new Vector2(1f, 0.5f); // pivot on the right edge, so position x = right edge of the digits
        label.rectTransform.sizeDelta = new Vector2(240f, 60f);

        Vector3 start = new Vector3(numberRight.x, pillBottom.y - DeltaGap - 30f, 0f);
        label.rectTransform.localPosition = start;

        StartCoroutine(DeltaRoutine(label, start));
    }

    private IEnumerator DeltaRoutine(TextMeshProUGUI label, Vector3 start)
    {
        Color color = label.color;
        yield return StartCoroutine(UiTween.Run(DeltaDuration, t =>
        {
            label.rectTransform.localPosition = start + new Vector3(0f, -DeltaDrift * t, 0f); // steady, calm drift
            color.a = 1f - Mathf.Clamp01((t - 0.5f) / 0.5f); // fully visible first half, fades out in the second half
            label.color = color;
        }, label));

        if (label != null) Destroy(label.gameObject);
    }

    private IEnumerator CountRoutine(TextMeshProUGUI label, bool isGold, int from, int to)
    {
        yield return StartCoroutine(UiTween.Run(CountDuration, t =>
        {
            int value = Mathf.RoundToInt(Mathf.Lerp(from, to, UiTween.EaseOutCubic(t)));
            label.text = value.ToString();
            if (isGold) shownGold = value; else shownGems = value;
        }));

        label.text = to.ToString();
        if (isGold) { shownGold = to; goldCountRoutine = null; }
        else { shownGems = to; gemsCountRoutine = null; }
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

        if (grantMissingGoldInEditor && Application.isEditor && data.inventory.gems < currentChest.gemPrice)
        {
            data.AddGems(currentChest.gemPrice - data.inventory.gems);
        }

        // Check BOTH currencies first, so nothing is deducted if one of them is missing
        bool enoughGold = data.inventory.gold >= currentChest.price;
        bool enoughGems = data.inventory.gems >= currentChest.gemPrice;
        if (!enoughGold || !enoughGems)
        {
            infoText.color = AccentColor;
            infoText.text = !enoughGold ? "Not enough gold" : "Not enough gems";
            StartShake(actionButton.GetComponent<RectTransform>(), 4f, 0.4f, 4);
            return;
        }

        data.SpendGold(currentChest.price);
        if (currentChest.gemPrice > 0) data.SpendGems(currentChest.gemPrice);

        // Remember the paid chest, so it is not lost if the player leaves before opening it
        data.inventory.pendingChest = currentChest.id;
        data.SaveInventory();

        RefreshGold();
        EnterBoughtState(true);
    }

    private void OnChestPressed()
    {
        if (state != ChestState.Bought) return;

        // The chest only opens with the key now: a tap just wiggles it
        StartShake(chestRect, 4f, 0.35f, 4);
    }

    // ------------------------------------------------------------------------------------------
    // Key: turn it in a circle to open the chest
    // ------------------------------------------------------------------------------------------

    private void BuildKeyUi()
    {
        // Catches the finger anywhere on the page, so the circle can be drawn "in the air"
        Image touch = NewImage("KeyTouch", chestArea, null, new Color(1f, 1f, 1f, 0f));
        keyTouch = touch.rectTransform;
        keyTouch.sizeDelta = new Vector2(4000f, 4000f);
        EventTrigger trigger = touch.gameObject.AddComponent<EventTrigger>();
        AddKeyTrigger(trigger, EventTriggerType.PointerDown, OnKeyDown);
        AddKeyTrigger(trigger, EventTriggerType.Drag, OnKeyDrag);
        AddKeyTrigger(trigger, EventTriggerType.PointerUp, OnKeyUp);

        // Perspective: this node sits in the keyhole and squeezes the key vertically, so it looks like it points into the chest
        keyPerspective = NewRect("KeyPerspective", chestArea);
        keyPerspective.sizeDelta = Vector2.zero;
        keyPerspective.anchoredPosition = LockCenter;

        // Everything below the keyhole is cut off: a key that is pushed in disappears into the lock
        keyClip = NewRect("KeyClip", keyPerspective);
        keyClip.pivot = new Vector2(0.5f, 0f);
        keyClip.sizeDelta = new Vector2(900f, 1000f);
        keyClip.anchoredPosition = Vector2.zero;
        keyClip.gameObject.AddComponent<RectMask2D>();

        keyRotator = NewRect("KeyRotator", keyClip);
        keyRotator.anchorMin = keyRotator.anchorMax = new Vector2(0.5f, 0f); // bottom edge of the clip = the keyhole
        keyRotator.anchoredPosition = Vector2.zero;
        keyRotator.sizeDelta = Vector2.zero;

        Sprite keySprite = LoadSprite("Shop/key");
        if (keySprite == null) Debug.LogWarning("ShopManager: Resources/Shop/key is missing.");
        keyImage = NewImage("Key", keyRotator, keySprite, Color.white);
        keyImage.preserveAspect = true;
        keyImage.raycastTarget = false;
        RectTransform keyRect = keyImage.rectTransform;
        keyRect.pivot = KeyPivot;
        keyRect.sizeDelta = new Vector2(KeyHeight * KeyAspect, KeyHeight);
        keyRect.anchoredPosition = Vector2.zero;
        UiKit.AddPictureShadow(keyImage.gameObject);

        HideKeyUi();
    }

    private static void AddKeyTrigger(EventTrigger trigger, EventTriggerType type, Action<PointerEventData> action)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(data => action((PointerEventData)data));
        trigger.triggers.Add(entry);
    }

    private void ShowKeyUi(bool animate)
    {
        if (keyBackRoutine != null) StopCoroutine(keyBackRoutine);
        keyAngle = 0f;
        keyTurnSum = 0f;
        keyGrabbed = false;

        keyTouch.gameObject.SetActive(true);
        keyPerspective.gameObject.SetActive(true);
        SetAlpha(keyImage, 1f);

        if (animate)
        {
            SetAlpha(keyImage, 0f); // no flash before the first frame of the flight
            keyImage.rectTransform.anchoredPosition = Vector2.zero;
            keyPerspective.localScale = new Vector3(1.6f, 1.6f, 1f);
            keyPerspective.anchoredPosition = LockCenter + new Vector2(0f, 240f);
            StartCoroutine(InsertKeyRoutine());
        }
        else
        {
            keyInserting = false;
            keyInsertTilt = 0f;
            keyPerspective.anchoredPosition = LockCenter;
            keyPerspective.localScale = new Vector3(1f, KeySquash, 1f);
            keyImage.rectTransform.anchoredPosition = new Vector2(0f, -KeyInsertDepth);
            ApplyKeyAngle();
        }
    }

    // 1. The key fades in and floats above the chest (big, in the middle of the page).
    // 2. It glides to the keyhole, gets smaller and tilts away from us (squeezed), and
    // 3. slides into the lock along its own axis: its tip and teeth disappear behind the keyhole.
    private IEnumerator InsertKeyRoutine()
    {
        keyInserting = true;
        Vector2 floatPosition = LockCenter + new Vector2(0f, 240f);
        const float FloatScale = 1.6f;

        // 1. Float in
        yield return StartCoroutine(UiTween.Run(0.6f, t =>
        {
            keyPerspective.localScale = new Vector3(FloatScale, FloatScale, 1f);
            keyPerspective.anchoredPosition = floatPosition + new Vector2(0f, Mathf.Sin(t * Mathf.PI * 2f) * 12f);
            keyInsertTilt = Mathf.Sin(t * Mathf.PI * 2f) * 4f;
            keyImage.rectTransform.anchoredPosition = Vector2.zero;
            SetAlpha(keyImage, Mathf.Clamp01(t * 2.5f));
            ApplyKeyAngle();
        }, keyImage));

        // 2 + 3. Into the lock
        yield return StartCoroutine(UiTween.Run(KeyInsertDuration, t =>
        {
            float e = UiTween.SmoothStep(Mathf.Clamp01(t / 0.65f)); // glide first ...
            float scale = Mathf.Lerp(FloatScale, 1f, e);
            keyPerspective.localScale = new Vector3(scale, scale * Mathf.Lerp(1f, KeySquash, e), 1f);
            keyPerspective.anchoredPosition = Vector2.Lerp(floatPosition, LockCenter, e);
            keyInsertTilt = Mathf.Lerp(0f, -10f, Mathf.Sin(e * Mathf.PI)); // a small lean on the way
            float slide = UiTween.SmoothStep(Mathf.Clamp01((t - 0.55f) / 0.45f)); // ... then push in
            keyImage.rectTransform.anchoredPosition = new Vector2(0f, -KeyInsertDepth * slide);
            ApplyKeyAngle();
        }, keyImage));

        keyPerspective.anchoredPosition = LockCenter;
        keyPerspective.localScale = new Vector3(1f, KeySquash, 1f);
        keyInsertTilt = 0f;
        keyImage.rectTransform.anchoredPosition = new Vector2(0f, -KeyInsertDepth);
        SetAlpha(keyImage, 1f);
        ApplyKeyAngle();
        keyInserting = false;
    }
    private void HideKeyUi()
    {
        if (keyBackRoutine != null) StopCoroutine(keyBackRoutine);
        keyGrabbed = false;
        keyInserting = false;
        if (keyTouch != null) keyTouch.gameObject.SetActive(false);
        if (keyPerspective != null) keyPerspective.gameObject.SetActive(false);
    }

    // The key turns around its own long axis, like a real key in a lock. Seen from the front that means:
    // it gets narrower (cos), is edge-on (very thin) after a quarter turn and mirrored after a half turn.
    private void ApplyKeyAngle()
    {
        float radians = keyAngle * Mathf.Deg2Rad;
        keyImage.rectTransform.localScale = new Vector3(Mathf.Cos(radians), 1f, 1f);
        float shade = Mathf.Lerp(1f, 0.72f, Mathf.Abs(Mathf.Sin(radians))); // darker while it is turned away
        Color c = keyImage.color;
        keyImage.color = new Color(shade, shade, shade, c.a);
        keyRotator.localRotation = Quaternion.Euler(0f, 0f, keyInsertTilt);
    }

    private void OnKeyDown(PointerEventData eventData)
    {
        keyGrabbed = false;
        if (state != ChestState.Bought || keyInserting) return;

        if (keyBackRoutine != null) StopCoroutine(keyBackRoutine);
        keyGrabbed = true;
        keyTurnSum = keyAngle; // continue where the key is
        lastKeyPoint = eventData.position;
        hasKeyHeading = false;
    }

    // The circle can be drawn anywhere: only how much the finger's direction keeps turning counts.
    // A full circle turns the direction by 360 degrees. A straight line turns it by 0.
    private void OnKeyDrag(PointerEventData eventData)
    {
        if (!keyGrabbed || state != ChestState.Bought || keyInserting) return;

        Vector2 step = eventData.position - lastKeyPoint;
        if (step.magnitude < KeyMinSegmentScreen * Screen.height) return; // ignore tiny wobbles
        lastKeyPoint = eventData.position;

        float heading = Mathf.Atan2(step.x, step.y) * Mathf.Rad2Deg; // 0 = up, clockwise
        if (hasKeyHeading)
        {
            keyTurnSum = Mathf.Clamp(keyTurnSum + Mathf.DeltaAngle(lastKeyHeading, heading), -360f, 360f);
            keyAngle = Mathf.Abs(keyTurnSum); // both directions work
            ApplyKeyAngle();
        }
        lastKeyHeading = heading;
        hasKeyHeading = true;

        if (keyAngle >= KeyTurnDone)
        {
            keyGrabbed = false;
            StartCoroutine(UnlockRoutine());
        }
    }

    private void OnKeyUp(PointerEventData eventData)
    {
        keyGrabbed = false;
        // Not turned all the way: the key turns back
        if (state == ChestState.Bought && keyAngle > 0f)
            keyBackRoutine = StartCoroutine(KeyBackRoutine());
    }

    private IEnumerator KeyBackRoutine()
    {
        float from = keyAngle;
        yield return StartCoroutine(UiTween.Run(0.15f + 0.3f * (from / 360f), t =>
        {
            keyAngle = Mathf.Lerp(from, 0f, UiTween.SmoothStep(t));
            ApplyKeyAngle();
        }, keyImage));
        keyAngle = 0f;
        keyTurnSum = 0f;
        ApplyKeyAngle();
    }

    // The circle is complete: the key finishes its turn, fades away and the chest opens
    private IEnumerator UnlockRoutine()
    {
        state = ChestState.Opening;
        keyTouch.gameObject.SetActive(false);
        keyAngle = 360f;
        ApplyKeyAngle();
        infoText.text = "";

        yield return new WaitForSeconds(0.15f);
        yield return StartCoroutine(UiTween.Run(0.3f, t => SetAlpha(keyImage, 1f - t), keyImage));
        HideKeyUi();

        yield return StartCoroutine(OpenRoutine());
    }

    private IEnumerator OpenRoutine()
    {
        state = ChestState.Opening;
        infoText.text = "";

        // Decide + save the reward right away, so it can never get lost mid-animation
        ShopStamp reward = PickReward(currentChest);
        lastReward = reward;
        GrantReward(reward);
        PrepareStamp(reward);

        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        chestRect.localRotation = Quaternion.identity;

        // 1. Chest shakes harder and harder
        yield return StartCoroutine(UiTween.Run(0.45f, t =>
        {
            float amplitude = Mathf.Lerp(4f, 12f, t);
            chestRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f * 5f) * amplitude);
            chestRect.localScale = Vector3.one * Mathf.Lerp(1f, 1.1f, t);
        }));
        chestRect.localRotation = Quaternion.identity;

        // 2. Chest opens: swap to the "open" image (if there is one) and let a light burst out
        Sprite openSprite = LoadSprite("Shop/" + currentChest.imageName + "-open");
        if (openSprite != null) chestImage.sprite = openSprite;

        // Golden light shines out of the opening: flashes up quickly, then settles to a calmer glow
        StartCoroutine(LightBurstRoutine());
        // The chest sinks back down to its normal spot while it opens (so the stamp animation starts from the usual layout)
        if (chestMoveRoutine != null) StopCoroutine(chestMoveRoutine);
        Coroutine moveDown = StartCoroutine(MoveChestTo(0f, 0.55f));

        yield return StartCoroutine(UiTween.Run(0.35f, t => chestRect.localScale = Vector3.one * (1.1f + 0.1f * Mathf.Sin(t * Mathf.PI))));
        chestRect.localScale = Vector3.one * 1.1f;
        yield return moveDown; // wait until the chest has arrived

        // The buttons get their spot now: vertically centred between the final stamp and the bottom bar.
        float buttonsMargin = ComputeButtonsMargin();

        // 3. Stamp appears in the chest and rises to the middle. The "Congrats" text pops up together with it.
        stampImage.gameObject.SetActive(true);
        StartCoroutine(PopCongratsText());

        // Position glides on its own (a bit longer than the scale), so there is no stop between the steps
        StartCoroutine(UiTween.Run(0.8f, t =>
        {
            float e = 1f - (1f - t) * (1f - t); // gentle ease-out
            stampRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-40f, StampRiseOffset, e));
        }));
        // The appearing (tiny + transparent -> clear) is now part of the SAME motion as the reveal below,
        // so the stamp never stops between "appear" and "grow".
        SetAlpha(stampImage, 1f); // Play() fades it in from transparent to this colour

        // 4. The reveal starts right away (no pause): exactly the same animation as the quest reward popup.
        //    The chest fades away, the light shines up strongest while the stamp swells and stays behind the stamp.
        StartCoroutine(UiTween.Run(0.5f, t =>
        {
            SetAlpha(chestImage, 1f - t);
            lightImage.rectTransform.anchoredPosition =
                new Vector2(0f, Mathf.Lerp(ChestOpeningY, StampRiseOffset, UiTween.SmoothStep(t)));
        }));
        if (ShowStampRevealLight)
        {
            StartCoroutine(UiTween.Run(StampReveal.Duration, t =>
            {
                float pulse = Mathf.Sin(t * Mathf.PI); // 0 -> 1 -> 0, in sync with the stamp swelling
                SetAlpha(lightImage, Mathf.Lerp(LightRestAlpha, 1f, pulse));
                lightImage.rectTransform.localScale = Vector3.one * (1f + 0.12f * pulse);
            }));
        }
        yield return StartCoroutine(StampReveal.Play(stampRect, stampImage, StampReveal.SpawnScale));
        chestImage.gameObject.SetActive(false);

        // 5. Offer the next step: two stacked buttons, same as in the quest popup
        state = ChestState.Opened;
        SetBackButtonVisible(false); // "Back to shop" below replaces it

        ShopStamp rewardToShow = lastReward;
        rewardButtons = RewardButtons.Create(
            detailView.transform, font,
            "See in album", () => SeeInAlbum(rewardToShow),
            "Back to shop", ShowGrid,
            buttonsMargin);
        yield return StartCoroutine(RewardButtons.PopIn(rewardButtons));
    }

    // The chest light: starts a little after the chest opens, then fades in and spreads out a bit slower than a hard flash
    private IEnumerator LightBurstRoutine()
    {
        yield return new WaitForSeconds(LightStartDelay);

        yield return StartCoroutine(UiTween.Run(LightBurstDuration, t =>
        {
            float flash = Mathf.Lerp(LightFlashAlpha, LightRestAlpha, UiTween.EaseOutCubic(t));
            float rise = Mathf.Clamp01(t * 3.5f); // fade-in over the first ~0.3 s
            SetAlpha(lightImage, flash * rise);
            lightImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, UiTween.EaseOutCubic(t)); // light spreads out
        }, lightImage));
    }

    // Replaces the chest name at the top with a two-line text that pops up (grows with a little spring):
    // "Congrats!" in the first line, "You got a new stamp!" in the second.
    private IEnumerator PopCongratsText()
    {
        nameText.enableAutoSizing = false; // fixed sizes for the two lines
        nameText.fontSize = 72f;
        nameText.color = CardColor; // light text on the dark overlay
        nameText.text = "<b>Congrats!</b>\n<size=60%>You got a new stamp!</size>";

        // Pivot in the middle, so it grows out of its centre (position stays where the name was)
        RectTransform r = nameText.rectTransform;
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(-80f, CongratsHeight);
        r.anchoredPosition = new Vector2(0f, -130f - CongratsHeight * 0.5f);
        r.localScale = Vector3.one * 0.6f;
        SetAlpha(nameText, 0f);

        yield return StartCoroutine(UiTween.Run(0.45f, t =>
        {
            r.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, UiTween.EaseOutBack(t));
            SetAlpha(nameText, TextColor.a * Mathf.Clamp01(t * 4f));
        }, nameText));
        if (nameText == null) yield break;
        r.localScale = Vector3.one;
    }

    // Distance from the bottom of the detail view (= top of the bottom bar) to the reward buttons, chosen so that the
    // gap above the buttons (to the final stamp) and below them (to the bottom bar) are equal.
    private float ComputeButtonsMargin()
    {
        Canvas.ForceUpdateCanvases();
        RectTransform detail = (RectTransform)detailView.transform;

        // Where the stamp comes to rest (in detail view space), and where its bottom edge will be after StampReveal
        float stampCenterY = detail.InverseTransformPoint(chestArea.TransformPoint(new Vector3(0f, StampRiseOffset, 0f))).y;
        float stampBottom = stampCenterY - stampRect.sizeDelta.y * StampReveal.FinalScale * 0.5f;

        float freeHeight = stampBottom - detail.rect.yMin;                    // between stamp and bottom bar
        float margin = (freeHeight - RewardButtons.TotalHeight) * 0.5f;       // same gap above and below the buttons
        // the light button hangs SecondaryDrop below the block, it must still keep MinButtonsMargin from the bottom bar
        return Mathf.Max(margin, MinButtonsMargin + RewardButtons.SecondaryDrop);
    }

    // Opens the album on the stamps tab, scrolled to the stamp that just came out of the chest
    private void SeeInAlbum(ShopStamp reward)
    {
        if (DataManager.Instance == null || reward == null) return;
        DataManager.Instance.OpenAlbumOnStamp(reward.colorHex, reward.path);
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
        data.AddStamp(reward.colorHex, reward.path, 1, DataManager.SourceLootBox); // ... and AddStamp saves both changes in one go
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

        stampRect.anchoredPosition = new Vector2(0f, -40f);
        stampRect.localScale = Vector3.one * 0.4f;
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
        yield return StartCoroutine(UiTween.Run(duration, t =>
        {
            float decay = 1f - t;
            target.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f * cycles) * amplitude * decay);
        }));
        target.localRotation = Quaternion.identity;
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
        image.sprite = UiSprites.Rounded();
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
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return glowSprite;
    }
}

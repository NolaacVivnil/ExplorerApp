using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The profile tab: shows the player's level, the XP bar and what the next level gives.
/// Built at runtime like the shop (no scene wiring, only the font), and styled like the shop:
/// white rounded cards, the two currency pills in the header, the same colours and font.
/// The numbers themselves come from <see cref="DataManager"/> (saved) and <see cref="LevelSystem"/> (rules);
/// the level circle and the level card are the shared widgets from <see cref="UiKit"/>.
/// </summary>
public class ProfileManager : MonoBehaviour
{
    // ---- Layout (canvas units, the canvas is 1080 x 1920) ----
    private const float HeaderHeight = 150f;
    private const float SideMargin = 40f;

    private const float BadgeTop = 190f;            // distance from the top of the page to the level circle
    private const float BadgeSize = 420f;           // pale outer circle
    private const float TitleTop = 650f;
    private const float SubtitleTop = 750f;
    private const float LevelCardTop = 880f;
    private const float LevelCardHeight = 270f;
    private const float RewardCardTop = 1190f;
    private const float RewardCardHeight = 250f;
    private const float RewardCardAlpha = 0.12f; // how visible the grey reward card is (0 = invisible)

    private const string DefaultSubtitle = "Keep exploring to level up!";

    [Header("Look & Feel")]
    [Tooltip("Font used for all profile texts (Rubik-SemiBold SDF like the rest of the app).")]
    [SerializeField] private TMP_FontAsset font;

    private RectTransform root;
    private LevelBadge badge;
    private LevelCard levelCard;
    private TextMeshProUGUI levelTitleText;
    private TextMeshProUGUI subtitleText;
    private TextMeshProUGUI rewardCaption;
    private TextMeshProUGUI rewardGoldText;
    private TextMeshProUGUI rewardGemsText;
    private TextMeshProUGUI goldText;
    private TextMeshProUGUI gemsText;


    // ------------------------------------------------------------------------------------------
    // Lifecycle
    // ------------------------------------------------------------------------------------------

    void Start()
    {
        GameObject canvasObj = GameObject.Find("Canvas");
        if (canvasObj == null)
        {
            Debug.LogError("ProfileManager: No Canvas found in the scene.");
            return;
        }

        BuildUi(canvasObj.transform);
        ShowState(Inventory().level, Inventory().xp);
        levelCard.SetBar(LevelCard.Fraction(Inventory().level, Inventory().xp));
        RefreshCurrencies();
    }

    // The saved data. Without a DataManager (scene started on its own) a fresh inventory is shown.
    private InventoryData fallbackInventory;
    private InventoryData Inventory()
    {
        if (DataManager.Instance != null) return DataManager.Instance.inventory;
        if (fallbackInventory == null) fallbackInventory = new InventoryData();
        return fallbackInventory;
    }

    // ------------------------------------------------------------------------------------------
    // UI construction
    // ------------------------------------------------------------------------------------------

    private void BuildUi(Transform canvas)
    {
        // Everything lives above the bottom menu (menu uses the lower 8% of the screen)
        root = UiKit.NewRect("ProfileRoot", canvas);
        root.anchorMin = new Vector2(0f, 0.08f);
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        PlaceAboveBackgroundBelowMenu(canvas);

        BuildHeader();

        badge = LevelBadge.Build(font, root, BadgeSize);
        badge.Root.anchorMin = badge.Root.anchorMax = new Vector2(0.5f, 1f);
        badge.Root.pivot = new Vector2(0.5f, 1f);
        badge.Root.anchoredPosition = new Vector2(0f, -BadgeTop);

        levelTitleText = UiKit.NewText(font, "LevelTitle", root, "Level 1", 76f, UiKit.TextColor, TextAlignmentOptions.Center);
        levelTitleText.fontStyle = FontStyles.Bold;
        UiKit.PlaceTop(levelTitleText.rectTransform, TitleTop, 100f, SideMargin);

        subtitleText = UiKit.NewText(font, "Subtitle", root, DefaultSubtitle, 40f, UiKit.Faded(UiKit.TextColor, 0.6f), TextAlignmentOptions.Center);
        UiKit.PlaceTop(subtitleText.rectTransform, SubtitleTop, 70f, SideMargin);

        levelCard = LevelCard.Build(font, root);
        UiKit.PlaceTop(levelCard.Root, LevelCardTop, LevelCardHeight, SideMargin);
        UiKit.AddCardShadow(levelCard.Root.gameObject); // only here, not on the level card of the quest-complete screen

        BuildRewardCard();
        UiKit.AddBackButton(root, "Album"); // last = drawn above everything
    }

    // Draw order in a Canvas = order of the children: above the scene background, but below the bottom menu.
    private void PlaceAboveBackgroundBelowMenu(Transform canvas)
    {
        MenuButton menu = canvas.GetComponentInChildren<MenuButton>(true);
        if (menu == null) return;

        Transform menuRoot = menu.transform;
        while (menuRoot.parent != null && menuRoot.parent != canvas) menuRoot = menuRoot.parent;
        if (menuRoot.parent == canvas) root.SetSiblingIndex(menuRoot.GetSiblingIndex());
    }

    private void BuildHeader()
    {
        RectTransform header = UiKit.NewRect("Header", root);
        header.anchorMin = new Vector2(0f, 1f);
        header.anchorMax = Vector2.one;
        header.pivot = new Vector2(0.5f, 1f);
        header.sizeDelta = new Vector2(0f, HeaderHeight);
        header.anchoredPosition = Vector2.zero;

        // no "Profile" heading any more: the round back button (top left) is added at the end of the build

        // Same two white pills as in the shop
        RectTransform currencies = UiKit.NewRect("Currencies", header);
        currencies.anchorMin = currencies.anchorMax = new Vector2(1f, 0.5f);
        currencies.pivot = new Vector2(1f, 0.5f);
        currencies.anchoredPosition = new Vector2(-UiKit.TopBarSide, -(UiKit.TopBarTop + UiKit.CurrencyPillHeight * 0.5f - HeaderHeight * 0.5f)); // top edge flush with the back button
        currencies.sizeDelta = new Vector2(0f, UiKit.CurrencyPillHeight);
        HorizontalLayoutGroup row = currencies.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 16f;
        row.childAlignment = TextAnchor.MiddleRight;
        row.childControlWidth = true;
        row.childControlHeight = false;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        ContentSizeFitter fitter = currencies.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        goldText = UiKit.BuildCurrencyPill(font, currencies, "Gold", "Shop/icon-coin");
        gemsText = UiKit.BuildCurrencyPill(font, currencies, "Gems", "Shop/icon-gem");
    }

    // Pale gold card: what the next level gives (gold + gems, as the same pills as in the header)
    private void BuildRewardCard()
    {
        RectTransform card = UiKit.NewRect("RewardCard", root);
        Image cardImage = card.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(cardImage);
        // see-through greyish card (the parchment shines through), no shadow: it is a hint, not a button
        cardImage.color = new Color(0.35f, 0.33f, 0.30f, RewardCardAlpha);
        cardImage.raycastTarget = false;
        UiKit.PlaceTop(card, RewardCardTop, RewardCardHeight, SideMargin);

        rewardCaption = UiKit.NewText(font, "Caption", card, "REWARD FOR LEVEL 2", 30f, UiKit.Faded(UiKit.TextColor, 0.6f), TextAlignmentOptions.Center);
        rewardCaption.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(rewardCaption.rectTransform, 0.03f, 0.64f, 0.97f, 0.92f);

        RectTransform row = UiKit.NewRect("Rewards", card);
        UiKit.SetAnchors(row, 0.03f, 0.1f, 0.97f, 0.62f);
        UiKit.BuildRewardPills(font, row, out rewardGoldText, out rewardGemsText);
    }

    // ------------------------------------------------------------------------------------------
    // Showing the state
    // ------------------------------------------------------------------------------------------

    // Writes all level texts for the given level and XP (the bar is moved separately, so it can animate)
    private void ShowState(int level, int xp)
    {
        int next = level + 1;

        badge.ShowNumber(level);
        levelTitleText.text = "Level " + level;
        levelCard.Show(level, xp);

        rewardCaption.text = "REWARD FOR LEVEL " + next;
        rewardGoldText.text = LevelSystem.GoldReward(next).ToString();
        rewardGemsText.text = LevelSystem.GemReward(next).ToString();
    }

    private void RefreshCurrencies()
    {
        goldText.text = Inventory().gold.ToString();
        gemsText.text = Inventory().gems.ToString();
    }
}

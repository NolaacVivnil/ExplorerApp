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
    private const float TestTop = 1480f;

    private const string DefaultSubtitle = "Keep exploring to level up!";

    [Header("Look & Feel")]
    [Tooltip("Font used for all profile texts (Rubik-SemiBold SDF like the rest of the app).")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Testing")]
    [Tooltip("Only in the Unity Editor: shows buttons that add XP, so the level-up can be tested without playing quests.")]
    [SerializeField] private bool showTestButtons = true;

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

    private bool busy;                 // an XP animation is running (test buttons wait)
    private Coroutine subtitleRoutine;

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
        if (showTestButtons && Application.isEditor) BuildTestButtons();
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

        TextMeshProUGUI title = UiKit.NewText(font, "Title", header, "Profile", 84f, UiKit.TextColor, TextAlignmentOptions.Left);
        UiKit.Stretch(title.rectTransform, 50f, 0f, 520f, 0f); // 50 from the left edge, same as the cards

        // Same two white pills as in the shop
        RectTransform currencies = UiKit.NewRect("Currencies", header);
        currencies.anchorMin = currencies.anchorMax = new Vector2(1f, 0.5f);
        currencies.pivot = new Vector2(1f, 0.5f);
        currencies.anchoredPosition = new Vector2(-40f, 0f);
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

    // Editor only: buttons that add XP, to try the level-up without finishing quests
    private void BuildTestButtons()
    {
        RectTransform label = UiKit.NewRect("TestLabel", root);
        TextMeshProUGUI text = UiKit.NewText(font, "Text", label, "TEST (editor only)", 28f, UiKit.Faded(UiKit.TextColor, 0.45f), TextAlignmentOptions.Center);
        UiKit.Stretch(text.rectTransform, 0f, 0f, 0f, 0f);
        UiKit.PlaceTop(label, TestTop, 44f, SideMargin);

        RectTransform row = UiKit.NewRect("TestButtons", root);
        UiKit.PlaceTop(row, TestTop + 56f, 110f, SideMargin);
        HorizontalLayoutGroup layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 24f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;

        BuildTestButton(row, "+50 XP", 50);
        BuildTestButton(row, "+250 XP", 250);
        BuildTestButton(row, "+1000 XP", 1000);
    }

    private void BuildTestButton(RectTransform parent, string label, int xp)
    {
        RectTransform rect = UiKit.NewRect("Test_" + xp, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(image);
        image.color = UiKit.GreenColor;
        UiKit.AddCardShadow(rect.gameObject);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => OnTestXp(xp));

        TextMeshProUGUI text = UiKit.NewText(font, "Text", rect, label, 38f, Color.white, TextAlignmentOptions.Center);
        text.fontStyle = FontStyles.Bold;
        UiKit.Stretch(text.rectTransform, 0f, 0f, 0f, 0f);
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

    // ------------------------------------------------------------------------------------------
    // Test: add XP (editor only) and show the level-up
    // ------------------------------------------------------------------------------------------

    private void OnTestXp(int amount)
    {
        if (busy) return;
        StartCoroutine(AddXpRoutine(amount));
    }

    private IEnumerator AddXpRoutine(int amount)
    {
        busy = true;

        InventoryData data = Inventory();
        int level = data.level;
        float from = LevelCard.Fraction(level, data.xp);

        XpResult result = default;
        if (DataManager.Instance != null) result = DataManager.Instance.AddXp(amount);

        // Every full level: fill the bar to the end, then start the next level with an empty bar
        for (int i = 0; i < result.levelsGained; i++)
        {
            yield return StartCoroutine(FillBar(level, from, 1f, 0.45f));
            level++;
            ShowState(level, 0);
            levelCard.SetBar(0f);
            StartCoroutine(PopBadge());
            from = 0f;
        }

        // Last part: up to the new XP of the current level
        ShowState(data.level, data.xp);
        levelCard.SetProgress(data.level, from, true); // the small numbers start at the old value and count up with the bar
        yield return StartCoroutine(FillBar(data.level, from, LevelCard.Fraction(data.level, data.xp), 0.45f));

        RefreshCurrencies();
        if (result.levelsGained > 0) ShowLevelUpMessage(result);

        busy = false;
    }

    private IEnumerator FillBar(int level, float from, float to, float duration)
    {
        yield return StartCoroutine(UiTween.Run(duration, t => levelCard.SetProgress(level, Mathf.Lerp(from, to, UiTween.SmoothStep(t)), true), levelCard.BarFill));
    }

    // The level circle grows a little and settles back: a small "pop"
    private IEnumerator PopBadge()
    {
        yield return StartCoroutine(UiTween.Run(0.5f, t =>
        {
            float pulse = Mathf.Sin(t * Mathf.PI);
            badge.Root.localScale = Vector3.one * (1f + 0.12f * pulse);
        }, badge.Root));
        badge.Root.localScale = Vector3.one;
    }

    private void ShowLevelUpMessage(XpResult result)
    {
        if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
        subtitleRoutine = StartCoroutine(LevelUpMessageRoutine(result));
    }

    private IEnumerator LevelUpMessageRoutine(XpResult result)
    {
        subtitleText.text = "Level up!  +" + result.gold + " gold, +" + result.gems + " gems";
        subtitleText.color = UiKit.GreenColor;
        subtitleText.fontStyle = FontStyles.Bold;

        yield return new WaitForSeconds(3.5f);

        subtitleText.text = DefaultSubtitle;
        subtitleText.color = UiKit.Faded(UiKit.TextColor, 0.6f);
        subtitleText.fontStyle = FontStyles.Normal;
    }
}

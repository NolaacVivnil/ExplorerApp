using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The full-screen page after the last task of a route. It tells a small story, one part after the other:
///
///   1. Confetti + check mark + "Quest accomplished!"
///   2. "+200 XP" and the level card: the bar fills, on a level-up "Reached Level N!" (+ gold / gems for the new level)
///   3. The chest page: "Claim rewards" button, the player opens the chest and gets the stamps
///      (the stamps come as the usual stamp pop-ups, one after the other)
///
/// Built at runtime like the shop and the profile (no scene wiring). The XP are already added and saved before this
/// screen opens (<see cref="DataManager.AddXp"/>), the screen only SHOWS what happened.
/// The reward itself is paid out by <c>onClaim</c> at the moment the chest opens.
/// </summary>
public class QuestCompleteScreen : MonoBehaviour
{
    // ---- Layout (canvas units, 1080 wide; measured from the top of the screen) ----
    private const float SideMargin = 40f;
    private const float BadgeSize = 440f;

    // Part 1: check mark + title sit in the middle of the screen ...
    private const float BadgeCenterStart = 830f;
    private const float TitleTopStart = 1050f;
    // ... then they move up and the badge gets smaller, to make room for the level
    private const float BadgeCenterEnd = 400f;
    private const float BadgeEndScale = 0.68f;
    private const float TitleTopEnd = 570f;
    private const float TitleHeight = 240f;
    private const float IntroTop = 830f;          // the fixed text above the XP
    private const float IntroHeight = 120f;
    // Part 2: "+200 XP" appears big in the middle, then gets smaller and moves up to its final place
    private const float XpTop = 925f;
    private const float XpHeight = 150f;
    private const float XpStartScale = 1.3f;
    private const float XpEndScale = 0.85f;      // final size (a bit smaller than the design size)
    private const float XpStartDrop = 0f;         // how far below its final place it starts
    private const float LevelCardTop = 1230f;
    private const float LevelCardHeight = 270f;
    private const float RewardGapBelowCard = 20f;   // the level-up card hangs right below the level card;
    private const float RewardCardHeight = 150f;
    private const float ButtonBottomMargin = 230f;

    // Chest page
    private const float ChestCaptionTop = 330f;
    private const float ChestSize = 640f;
    private const float ChestCenterY = 40f;        // from the middle of the screen, upwards
    private const float GlowSize = 1300f;
    private const string ChestSprite = "Shop/chest-wood";

    // Pauses between the parts (seconds), so the player can read / enjoy each one
    private const float PauseAfterConfetti = 1.5f;

    private static readonly Color PillColor = new Color32(0xE9, 0xE1, 0xD3, 255);
    private static readonly Color[] ConfettiColors =
    {
        new Color32(0x61, 0x8B, 0x25, 255), // green
        new Color32(0x9C, 0x1C, 0x2F, 255), // red
        new Color32(0x04, 0x8B, 0xA8, 255), // teal
        new Color32(0xE8, 0xB9, 0x3A, 255), // gold
    };

    // What to show
    private TMP_FontAsset font;
    private string placeName;
    private int levelBefore;
    private int xpBefore;
    private int xpGained;
    private XpResult result;
    private Action onClaim;
    private Action onClose;

    // Widgets
    private RectTransform root;
    private CanvasGroup rootGroup;
    private CanvasGroup stageGroup;          // part 1 + 2 (everything except the chest page)
    private LevelBadge badge;
    private CanvasGroup badgeGroup;
    private TextMeshProUGUI titleText;
    private CanvasGroup titleGroup;
    private CanvasGroup xpGroup;
    private RectTransform xpRect;
    private CanvasGroup introGroup;
    private TextMeshProUGUI xpAmountText;
    private bool continuePressed;
    private LevelCard levelCard;
    private CanvasGroup cardGroup;
    private CanvasGroup rewardGroup;
    private TextMeshProUGUI rewardGoldText;
    private TextMeshProUGUI rewardGemsText;
    private RectTransform confettiLayer;

    // Chest page (part 3)
    private CanvasGroup chestPageGroup;
    private CanvasGroup chestCaptionGroup;
    private RectTransform chestRect;
    private Image chestImage;
    private Image glowImage;
    private RectTransform chestButtons;
    private bool claiming;
    private RectTransform chestPage;
    private float extraHeight;     // how much taller the screen is than 1920 (0 on normal screens)
    private Image dimImage;
    private const int RayCount = 9;
    private static Sprite raySprite;

    // Gold / gems bar at the top (like in the shop), only visible while the player gets something
    private const float CurrencyBarTop = 70f;
    private CanvasGroup currencyGroup;
    private TextMeshProUGUI goldLabel;
    private TextMeshProUGUI gemsLabel;
    private TextMeshProUGUI goldDeltaLabel;
    private TextMeshProUGUI gemsDeltaLabel;
    private CanvasGroup goldDeltaGroup;
    private CanvasGroup gemsDeltaGroup;
    private bool currencyBusy;

    // Chest page: the amounts above the chest ("+63" with a coin, "+1" with a gem) while the icons fly out
    private const float AmountsOffset = 660f;   // above the middle of the screen
    private const float BurstIconSize = 110f;
    private CanvasGroup amountsGroup;
    private GameObject goldAmountItem;
    private GameObject gemsAmountItem;
    private TextMeshProUGUI goldAmountText;
    private TextMeshProUGUI gemsAmountText;

    /// <summary>Opens the screen on top of everything in <paramref name="canvas"/>.</summary>
    /// <param name="levelBefore">Level and XP the player had BEFORE the XP were added (the bar starts there).</param>
    /// <param name="xpGained">XP that were added for this quest.</param>
    /// <param name="result">What <see cref="DataManager.AddXp"/> returned: levels gained and gold / gems paid out.</param>
    /// <param name="onClaim">Called when the chest opens: pays out the quest reward (the stamp pop-ups start from there).</param>
    /// <param name="onClose">Called when everything is done and the screen closes.</param>
    public static void Show(Transform canvas, TMP_FontAsset font, string placeName, int levelBefore, int xpBefore,
        int xpGained, XpResult result, Action onClaim, Action onClose)
    {
        RectTransform rect = UiKit.NewRect("QuestCompleteScreen", canvas);
        UiKit.Stretch(rect, 0f, 0f, 0f, 0f);
        rect.SetAsLastSibling(); // above everything, also above the bottom menu

        QuestCompleteScreen screen = rect.gameObject.AddComponent<QuestCompleteScreen>();
        screen.font = font;
        screen.placeName = placeName;
        screen.levelBefore = levelBefore;
        screen.xpBefore = xpBefore;
        screen.xpGained = xpGained;
        screen.result = result;
        screen.onClaim = onClaim;
        screen.onClose = onClose;
        // The layout is designed for a 1920 high screen. Taller phones: the extra height is shared between the parts below the title
        Canvas.ForceUpdateCanvases();
        screen.extraHeight = Mathf.Max(0f, rect.rect.height - 1920f);
        screen.root = rect;
        screen.Build();
        screen.StartCoroutine(screen.Sequence());
    }

    // ------------------------------------------------------------------------------------------
    // Build
    // ------------------------------------------------------------------------------------------

    private void Build()
    {
        rootGroup = root.gameObject.AddComponent<CanvasGroup>();
        rootGroup.alpha = 0f;

        // Same parchment as the rest of the app; it also blocks taps on the page below
        Sprite parchment = Resources.Load<Sprite>("background-main");
        Image background = UiKit.NewImage("Background", root, parchment, parchment != null ? Color.white : UiKit.CardColor);
        UiKit.Stretch(background.rectTransform, 0f, 0f, 0f, 0f);

        // Same light white veil over the parchment as on every page (see AppBackground)
        Image veil = UiKit.NewImage("BackgroundVeil", root, null, new Color(1f, 1f, 1f, AppBackground.VeilAlpha));
        veil.raycastTarget = false;
        UiKit.Stretch(veil.rectTransform, 0f, 0f, 0f, 0f);

        // Parts 1 + 2 live in one container, so they can fade out together before the chest page
        RectTransform stage = UiKit.NewRect("Stage", root);
        UiKit.Stretch(stage, 0f, 0f, 0f, 0f);
        stageGroup = stage.gameObject.AddComponent<CanvasGroup>();

        badge = LevelBadge.Build(font, stage, BadgeSize);
        badge.ShowCheck();
        badge.Root.anchorMin = badge.Root.anchorMax = new Vector2(0.5f, 1f);
        badge.Root.pivot = new Vector2(0.5f, 0.5f);
        badge.Root.anchoredPosition = new Vector2(0f, -BadgeCenterStart);
        badgeGroup = Hidden(badge.Root);

        titleText = UiKit.NewText(font, "Title", stage, "<color=#" + ColorUtility.ToHtmlStringRGB(UiKit.GreenColor) + ">" + placeName + "</color>\ncompleted!", 64f, UiKit.TextColor, TextAlignmentOptions.Center);
        titleText.fontStyle = FontStyles.Bold;
        titleText.enableAutoSizing = true;   // never wraps into two lines: shrinks instead
        titleText.fontSizeMin = 30f;
        titleText.fontSizeMax = 64f;
        titleText.textWrappingMode = TextWrappingModes.Normal; // long route names: two lines, a bit smaller
        UiKit.PlaceTop(titleText.rectTransform, TitleTopStart, TitleHeight, SideMargin);
        titleGroup = Hidden(titleText.rectTransform);

        // Fixed text above the XP (its size never changes, it only fades in)
        TextMeshProUGUI intro = UiKit.NewText(font, "Intro", stage, "You gained", 50f, UiKit.Faded(UiKit.TextColor, 0.7f), TextAlignmentOptions.Center);
        intro.fontStyle = FontStyles.Normal; // not bold
        UiKit.PlaceTop(intro.rectTransform, IntroTop + extraHeight * 0.05f, IntroHeight, SideMargin);
        introGroup = Hidden(intro.rectTransform);

        BuildXp(stage);

        levelCard = LevelCard.Build(font, stage);
        UiKit.PlaceTop(levelCard.Root, LevelCardTop + extraHeight * 0.3f, LevelCardHeight, SideMargin);
        levelCard.Show(levelBefore, xpBefore);
        levelCard.SetRightText("+" + xpGained + " XP");
        levelCard.SetBar(LevelCard.Fraction(levelBefore, xpBefore));
        cardGroup = Hidden(levelCard.Root);

        BuildRewardCard(stage);
        BuildChestPage();
        BuildCurrencyBar();

        confettiLayer = UiKit.NewRect("Confetti", root); // last = in front of everything
        UiKit.Stretch(confettiLayer, 0f, 0f, 0f, 0f);
    }

    // Big green "+200 XP" with a small caption under it
    private void BuildXp(Transform parent)
    {
        // Pivot in the middle, so it grows and shrinks around its centre
        RectTransform xp = UiKit.NewRect("Xp", parent);
        xp.anchorMin = new Vector2(0f, 1f);
        xp.anchorMax = new Vector2(1f, 1f);
        xp.pivot = new Vector2(0.5f, 0.5f);
        xp.sizeDelta = new Vector2(-2f * SideMargin, XpHeight);
        xp.anchoredPosition = new Vector2(0f, -(XpTop + extraHeight * 0.15f + XpHeight * 0.5f));
        xpRect = xp;

        xpAmountText = UiKit.NewText(font, "Amount", xp, "+0 XP", 120f, UiKit.GreenColor, TextAlignmentOptions.Center);
        xpAmountText.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(xpAmountText.rectTransform, 0f, 0f, 1f, 1f);
        xpGroup = Hidden(xp);
    }

    // Pale gold card with the gold + gems for the new level (only shown after a level-up)
    private void BuildRewardCard(Transform parent)
    {
        RectTransform card = UiKit.NewRect("RewardCard", parent);
        Image cardImage = card.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(cardImage);
        cardImage.color = new Color(0.35f, 0.33f, 0.30f, 0.12f); // same soft grey as the reward card on the profile tab
        cardImage.raycastTarget = false;
        UiKit.PlaceTop(card, LevelCardTop + extraHeight * 0.3f + LevelCardHeight + RewardGapBelowCard, RewardCardHeight, SideMargin);

        TextMeshProUGUI caption = UiKit.NewText(font, "Caption", card, "LEVEL UP REWARD", 30f, UiKit.Faded(UiKit.TextColor, 0.6f), TextAlignmentOptions.Center);
        caption.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(caption.rectTransform, 0.03f, 0.62f, 0.97f, 0.92f);

        RectTransform row = UiKit.NewRect("Rewards", card);
        UiKit.SetAnchors(row, 0.03f, 0.08f, 0.97f, 0.6f);
        UiKit.BuildRewardPills(font, row, out rewardGoldText, out rewardGemsText);
        rewardGoldText.text = "+" + result.gold;
        rewardGemsText.text = "+" + result.gems;

        rewardGroup = Hidden(card);
    }

    // Part 3: "Your rewards are ready!", the closed chest (with a light behind it) and later the "Claim rewards" button
    private void BuildChestPage()
    {
        RectTransform page = UiKit.NewRect("ChestPage", root);
        chestPage = page;
        UiKit.Stretch(page, 0f, 0f, 0f, 0f);

        // Dark overlay (same colour as behind the stamps): fades in when the chest is opened
        Color dim = PopUpManager.ViewerBackgroundColor;
        dimImage = UiKit.NewImage("Dim", page, null, new Color(dim.r, dim.g, dim.b, 0f));
        UiKit.Stretch(dimImage.rectTransform, 0f, 0f, 0f, 0f);
        dimImage.raycastTarget = false;
        chestPageGroup = Hidden(page);
        chestPageGroup.blocksRaycasts = false; // only active once it is shown

        TextMeshProUGUI caption = UiKit.NewText(font, "Caption", page, "Your rewards are ready!", 84f, UiKit.TextColor, TextAlignmentOptions.Center);
        caption.fontStyle = FontStyles.Bold;
        UiKit.PlaceTop(caption.rectTransform, ChestCaptionTop, 110f, SideMargin);
        chestCaptionGroup = caption.gameObject.AddComponent<CanvasGroup>();

        // Golden light behind the chest (invisible until the chest opens)
        glowImage = UiKit.CenteredImage("Glow", page, UiSprites.Glow(), RewardLayout.LightColor, GlowSize);
        glowImage.raycastTarget = false;
        glowImage.rectTransform.anchoredPosition = new Vector2(0f, ChestCenterY);
        glowImage.color = new Color(RewardLayout.LightColor.r, RewardLayout.LightColor.g, RewardLayout.LightColor.b, 0f);

        Sprite sprite = UiKit.LoadSprite(ChestSprite);
        chestImage = UiKit.CenteredImage("Chest", page, sprite, sprite != null ? Color.white : UiKit.RewardCardColor, ChestSize);
        chestImage.preserveAspect = true;
        chestImage.raycastTarget = false;
        UiKit.AddPictureShadow(chestImage.gameObject); // follows the chest's fade-out and the closed / open picture
        chestRect = chestImage.rectTransform;
        chestRect.anchoredPosition = new Vector2(0f, ChestCenterY);

        BuildAmounts(page);
    }

    // The row above the chest: coin + "+63"  and  gem + "+1"
    private void BuildAmounts(RectTransform page)
    {
        RectTransform row = UiKit.NewRect("Amounts", page);
        row.anchorMin = row.anchorMax = new Vector2(0.5f, 0.5f);
        row.pivot = new Vector2(0.5f, 0.5f);
        row.sizeDelta = new Vector2(0f, 130f);
        row.anchoredPosition = new Vector2(0f, AmountsOffset);
        HorizontalLayoutGroup layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 90f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = row.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        amountsGroup = Hidden(row);

        goldAmountText = BuildAmountItem(row, "Gold", "Shop/icon-coin", out goldAmountItem);
        gemsAmountText = BuildAmountItem(row, "Gems", "Shop/icon-gem", out gemsAmountItem);
    }

    private TextMeshProUGUI BuildAmountItem(RectTransform row, string name, string iconResource, out GameObject item)
    {
        RectTransform rect = UiKit.NewRect(name, row);
        rect.sizeDelta = new Vector2(0f, 130f);
        HorizontalLayoutGroup layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 18f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        Image icon = UiKit.NewImage("Icon", rect, UiKit.LoadSprite(iconResource), Color.white);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.rectTransform.sizeDelta = new Vector2(BurstIconSize, BurstIconSize);
        LayoutElement iconSize = icon.gameObject.AddComponent<LayoutElement>();
        iconSize.preferredWidth = BurstIconSize;
        iconSize.preferredHeight = BurstIconSize;

        TextMeshProUGUI amount = UiKit.NewText(font, "Amount", rect, "+0", 110f, UiKit.CardColor, TextAlignmentOptions.Left);
        amount.fontStyle = FontStyles.Bold;
        amount.rectTransform.sizeDelta = new Vector2(0f, 130f);

        item = rect.gameObject;
        return amount;
    }

    // The two white pills at the top right (same look as in the shop). Invisible until the player gets gold / gems.
    private void BuildCurrencyBar()
    {
        RectTransform bar = UiKit.NewRect("Currencies", root);
        bar.anchorMin = bar.anchorMax = new Vector2(1f, 1f);
        bar.pivot = new Vector2(1f, 1f);
        bar.anchoredPosition = new Vector2(-UiKit.TopBarSide, -UiKit.TopBarTop); // same top edge as on the other pages
        bar.sizeDelta = new Vector2(0f, UiKit.CurrencyPillHeight);
        HorizontalLayoutGroup row = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 16f;
        row.childAlignment = TextAnchor.MiddleRight;
        row.childControlWidth = true;
        row.childControlHeight = false;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = false;
        ContentSizeFitter fitter = bar.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        goldLabel = UiKit.BuildCurrencyPill(font, bar, "Gold", "Shop/icon-coin");
        gemsLabel = UiKit.BuildCurrencyPill(font, bar, "Gems", "Shop/icon-gem");
        goldDeltaLabel = BuildDeltaLabel((RectTransform)goldLabel.transform.parent, out goldDeltaGroup);
        gemsDeltaLabel = BuildDeltaLabel((RectTransform)gemsLabel.transform.parent, out gemsDeltaGroup);

        currencyGroup = Hidden(bar);
    }

    // Green "+63" hanging below a pill (does not take part in the pill's layout)
    private TextMeshProUGUI BuildDeltaLabel(RectTransform pill, out CanvasGroup group)
    {
        TextMeshProUGUI label = UiKit.NewText(font, "Delta", pill, "+0", 44f, UiKit.GreenColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(240f, 60f);
        rect.anchoredPosition = new Vector2(0f, -6f);
        group = Hidden(rect);
        return label;
    }

    // Adds a CanvasGroup that starts invisible (so a part can fade in later)
    private static CanvasGroup Hidden(RectTransform rect)
    {
        CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        return group;
    }

    // ------------------------------------------------------------------------------------------
    // The story, part by part
    // ------------------------------------------------------------------------------------------

    private IEnumerator Sequence()
    {
        yield return StartCoroutine(Fade(rootGroup, 0.25f));

        // ---- Part 1: check mark, confetti and "Quest accomplished!" in the middle of the screen ----
        StartCoroutine(PopIn(badgeGroup, 0.5f, 0.55f));
        SpawnConfetti(90, BadgeOrigin(BadgeCenterStart));
        yield return new WaitForSeconds(0.45f);

        StartCoroutine(PopIn(titleGroup, 0.9f, 0.4f));
        yield return new WaitForSeconds(PauseAfterConfetti);

        // Both move up, the check mark gets smaller: this makes room for the level
        RectTransform titleRect = titleText.rectTransform;
        yield return StartCoroutine(UiTween.Run(0.8f, t =>
        {
            float e = UiTween.SmoothStep(t);
            badge.Root.anchoredPosition = new Vector2(0f, -Mathf.Lerp(BadgeCenterStart, BadgeCenterEnd, e));
            badge.Root.localScale = Vector3.one * Mathf.Lerp(1f, BadgeEndScale, e);
            titleRect.anchoredPosition = new Vector2(0f, -Mathf.Lerp(TitleTopStart, TitleTopEnd, e));
        }, badge.Root));
        yield return new WaitForSeconds(0.3f);

        // ---- Part 2a: the sentence fades in (own step, fixed size) ----
        yield return StartCoroutine(Fade(introGroup, 0.5f));
        yield return new WaitForSeconds(0.9f);

        // ---- Part 2b: "+200 XP" appears big and counts up ... ----
        Vector2 xpFinal = xpRect.anchoredPosition;
        Vector2 xpStart = xpFinal + new Vector2(0f, -XpStartDrop);
        xpRect.anchoredPosition = xpStart;
        xpRect.localScale = Vector3.one * XpStartScale;
        StartCoroutine(Fade(xpGroup, 0.3f));
        yield return StartCoroutine(UiTween.Run(1.0f, t =>
            xpAmountText.text = "+" + Mathf.RoundToInt(xpGained * UiTween.EaseOutCubic(t)) + " XP", xpAmountText));
        yield return new WaitForSeconds(0.35f);

        // ... then it gets a bit smaller and moves up to its place
        yield return StartCoroutine(UiTween.Run(0.6f, t =>
        {
            float e = UiTween.SmoothStep(t);
            xpRect.localScale = Vector3.one * Mathf.Lerp(XpStartScale, XpEndScale, e);
            xpRect.anchoredPosition = Vector2.Lerp(xpStart, xpFinal, e);
        }, xpRect));
        yield return new WaitForSeconds(0.2f);

        // ---- Part 2c: the level bar ----
        yield return StartCoroutine(PopIn(cardGroup, 0.95f, 0.35f));
        yield return new WaitForSeconds(0.3f);

        int level = levelBefore;
        float from = LevelCard.Fraction(levelBefore, xpBefore);

        // Every full level: fill to the end, then "Reached Level N!" and the next level starts with an empty bar
        for (int i = 0; i < result.levelsGained; i++)
        {
            yield return StartCoroutine(FillBar(level, from, 1f, 0.7f));

            level++;
            badge.ShowNumber(level);
            titleText.text = "Reached Level " + level + "!";
            levelCard.Show(level, 0);
            levelCard.SetRightText("New level!");
            levelCard.SetBar(0f);
            from = 0f;

            StartCoroutine(PopBadge());
            SpawnConfetti(40, BadgeOrigin(BadgeCenterEnd));
            yield return new WaitForSeconds(0.5f);
        }

        // The last part of the bar: up to the XP the player has now
        int xpNow = result.levelsGained > 0 ? ReadCurrentXp() : xpBefore + xpGained;
        // (the labels already show this level with the old XP; the small number counts up with the bar)
        levelCard.SetRightText(result.levelsGained > 0 ? "New level!" : "+" + xpGained + " XP");
        yield return StartCoroutine(FillBar(level, from, LevelCard.Fraction(level, xpNow), 0.7f));

        // On a level-up: what the new level paid out
        if (result.levelsGained > 0)
        {
            yield return new WaitForSeconds(0.2f);
            StartCoroutine(ShowCurrencyGain(result.gold, result.gems)); // gold + gems bar at the top counts up
            yield return StartCoroutine(PopIn(rewardGroup, 0.9f, 0.4f));
        }

        // The red "Continue" button: the player decides when to go on (time to read the level info)
        RectTransform continueButtons = RewardButtons.Create(stageGroup.transform, font, "Continue",
            () => continuePressed = true, null, null, ButtonBottomMargin);
        yield return StartCoroutine(RewardButtons.PopIn(continueButtons));
        while (!continuePressed) yield return null;

        // ---- Part 3: the chest page ----
        yield return StartCoroutine(UiTween.Run(0.4f, t => stageGroup.alpha = 1f - t, stageGroup));
        stageGroup.gameObject.SetActive(false);

        chestPageGroup.blocksRaycasts = true;
        StartCoroutine(Fade(chestPageGroup, 0.3f));
        StartCoroutine(PopChest());
        yield return new WaitForSeconds(0.5f);

        chestButtons = RewardButtons.Create(chestPageGroup.transform, font, "Claim rewards", OnClaimPressed, null, null, ButtonBottomMargin);
        yield return StartCoroutine(RewardButtons.PopIn(chestButtons));
    }

    // The XP inside the current level after all level-ups (the data manager has the final number)
    private static int ReadCurrentXp()
    {
        return DataManager.Instance != null ? DataManager.Instance.inventory.xp : 0;
    }

    // Middle of the level circle (centerFromTop = its distance from the top), relative to the middle of the screen (for the confetti)
    private Vector2 BadgeOrigin(float centerFromTop)
    {
        return new Vector2(0f, root.rect.height * 0.5f - centerFromTop);
    }

    // ------------------------------------------------------------------------------------------
    // Chest: "Claim rewards" -> shakes -> opens -> the stamps come
    // ------------------------------------------------------------------------------------------

    private void OnClaimPressed()
    {
        if (claiming) return;
        claiming = true;
        StartCoroutine(OpenChestRoutine());
    }

    private IEnumerator PopChest()
    {
        yield return StartCoroutine(UiTween.Run(0.55f, t =>
        {
            chestRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.5f, 1f, UiTween.EaseOutBack(t));
        }, chestRect));
        if (chestRect != null) chestRect.localScale = Vector3.one;
    }

    private IEnumerator OpenChestRoutine()
    {
        // The button and the caption go away, the player now only watches the chest
        Color dim = PopUpManager.ViewerBackgroundColor;
        StartCoroutine(UiTween.Run(0.45f, t => dimImage.color = new Color(dim.r, dim.g, dim.b, dim.a * t), dimImage)); // background darkens
        StartCoroutine(UiTween.Run(0.25f, t =>
        {
            chestCaptionGroup.alpha = 1f - t;
            if (chestButtons != null) chestButtons.localScale = Vector3.one * (1f - 0.2f * t);
        }, chestCaptionGroup));
        yield return new WaitForSeconds(0.25f);
        if (chestButtons != null) Destroy(chestButtons.gameObject);

        // 1. The chest shakes harder and harder
        yield return StartCoroutine(UiTween.Run(0.9f, t =>
        {
            float amplitude = Mathf.Lerp(4f, 12f, t);
            chestRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f * 8f) * amplitude);
            chestRect.localScale = Vector3.one * Mathf.Lerp(1f, 1.1f, t);
        }, chestRect));
        if (chestRect == null) yield break;
        chestRect.localRotation = Quaternion.identity;

        // 2. It opens: "open" image, light flashes out, confetti
        Sprite open = UiKit.LoadSprite(ChestSprite + "-open");
        if (open != null) chestImage.sprite = open;
        SpawnConfetti(70, new Vector2(0f, ChestCenterY + 80f));
        StartCoroutine(RaysRoutine(new Vector2(0f, ChestCenterY + 90f)));
        StartCoroutine(UiTween.Run(0.6f, t =>
        {
            float flash = Mathf.Lerp(1f, 0.85f, UiTween.EaseOutCubic(t));
            Color c = RewardLayout.LightColor;
            glowImage.color = new Color(c.r, c.g, c.b, flash * Mathf.Clamp01(t * 4f));
            glowImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, UiTween.EaseOutCubic(t));
        }, glowImage));
        yield return StartCoroutine(UiTween.Run(0.45f, t =>
        {
            chestRect.localScale = Vector3.one * (1.1f + 0.1f * Mathf.Sin(t * Mathf.PI));
        }, chestRect));
        if (chestRect == null) yield break;

        // 3a. Gold and gems come out of the chest first (random amount, paid out right now)
        int gold = LevelSystem.RollChestGold();
        int gems = LevelSystem.RollChestGems();
        if (DataManager.Instance != null)
        {
            DataManager.Instance.AddGold(gold);
            if (gems > 0) DataManager.Instance.AddGems(gems);
        }
        yield return StartCoroutine(PlayCurrencyBurst(gold, gems));
        if (chestRect == null) yield break;

        // 3b. Pay out the reward: from here the stamp pop-ups take over (they come on top of this screen)
        if (onClaim != null) onClaim();
        yield return null;
        bool popupsStarted = PopUpManager.Instance != null && PopUpManager.Instance.IsBusy;

        // The chest and its light fade away behind the first stamp
        yield return StartCoroutine(UiTween.Run(0.6f, t =>
        {
            chestImage.color = new Color(1f, 1f, 1f, 1f - t);
            Color c = RewardLayout.LightColor;
            glowImage.color = new Color(c.r, c.g, c.b, 0.85f * (1f - t));
        }, chestImage));
        if (chestRect == null) yield break;

        // 4. Wait until the player has seen the last stamp. Reward without stamps: short pause, then close.
        if (popupsStarted)
        {
            while (PopUpManager.Instance != null && PopUpManager.Instance.IsBusy) yield return null;
        }
        else
        {
            yield return new WaitForSeconds(1.2f);
        }

        Close();
    }

    // Light rays fan out upwards from the opening of the chest: they grow quickly, shine, and fade out
    private IEnumerator RaysRoutine(Vector2 origin)
    {
        Sprite sprite = GetRaySprite();
        Color c = RewardLayout.LightColor;
        List<RectTransform> rays = new List<RectTransform>();
        List<Image> images = new List<Image>();
        List<float> angles = new List<float>();

        for (int i = 0; i < RayCount; i++)
        {
            float angle = Mathf.Lerp(-72f, 72f, i / (float)(RayCount - 1)) + UnityEngine.Random.Range(-5f, 5f);
            Image ray = UiKit.NewImage("Ray", chestPage, sprite, new Color(c.r, c.g, c.b, 0f));
            ray.raycastTarget = false;
            RectTransform r = ray.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0f); // grows from its bottom end = the opening
            r.sizeDelta = new Vector2(UnityEngine.Random.Range(150f, 230f), UnityEngine.Random.Range(760f, 1000f));
            r.anchoredPosition = origin;
            r.localRotation = Quaternion.Euler(0f, 0f, -angle);
            r.SetSiblingIndex(chestRect.GetSiblingIndex()); // behind the chest, so they come OUT of it
            rays.Add(r);
            images.Add(ray);
            angles.Add(angle);
        }

        const float duration = 1.8f;
        yield return StartCoroutine(UiTween.Run(duration, t =>
        {
            float grow = UiTween.EaseOutCubic(Mathf.Clamp01(t / 0.3f));
            float alpha = Mathf.Clamp01(t / 0.12f) * (1f - UiTween.SmoothStep(Mathf.Clamp01((t - 0.35f) / 0.65f))) * 0.85f;
            for (int i = 0; i < rays.Count; i++)
            {
                if (rays[i] == null) continue;
                rays[i].localScale = new Vector3(Mathf.Lerp(0.5f, 1f, grow), Mathf.Lerp(0.2f, 1f, grow), 1f);
                rays[i].localRotation = Quaternion.Euler(0f, 0f, -angles[i] + Mathf.Sin(t * 3f + i) * 2f); // tiny sway
                images[i].color = new Color(c.r, c.g, c.b, alpha);
            }
        }, chestPage));

        foreach (RectTransform r in rays)
        {
            if (r != null) Destroy(r.gameObject);
        }
    }

    // A soft light wedge: narrow at the bottom, wider towards the top, fading out with the distance (made once)
    private static Sprite GetRaySprite()
    {
        if (raySprite != null) return raySprite;

        const int width = 64, height = 256;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float v = y / (height - 1f);
            float halfWidth = Mathf.Lerp(0.18f, 1f, v);          // wedge
            float fade = Mathf.Pow(1f - v, 1.3f);                  // fades out towards the top
            for (int x = 0; x < width; x++)
            {
                float dx = Mathf.Abs(x / (width - 1f) - 0.5f) * 2f; // 0 middle .. 1 edge
                float edge = Mathf.Clamp01(1f - dx / halfWidth);
                float a = Mathf.SmoothStep(0f, 1f, edge) * fade;
                pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        raySprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0f), 100f);
        return raySprite;
    }

    // Coins (and gems) fly out of the open chest, the amount counts up above them, then everything disappears.
    private IEnumerator PlayCurrencyBurst(int gold, int gems)
    {
        StartCoroutine(ShowCurrencyGain(gold, gems)); // the bar at the top counts up at the same time

        goldAmountItem.SetActive(gold > 0);
        gemsAmountItem.SetActive(gems > 0);
        goldAmountText.text = "+0";
        gemsAmountText.text = "+0";

        // Icons: all start at the opening of the chest and spread out in a fan above it
        Vector2 origin = new Vector2(0f, ChestCenterY + 90f);
        List<Image> icons = new List<Image>();
        int goldIcons = gold > 0 ? 6 : 0;
        int gemIcons = gems; // exactly as many gem icons as gems the player gets (0, 1 or 2): what you see is what you get
        Sprite coin = UiKit.LoadSprite("Shop/icon-coin");
        Sprite gem = UiKit.LoadSprite("Shop/icon-gem");
        for (int i = 0; i < goldIcons + gemIcons; i++)
        {
            Image icon = UiKit.NewImage("BurstIcon", chestPage, i < goldIcons ? coin : gem, new Color(1f, 1f, 1f, 0f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            icon.rectTransform.sizeDelta = new Vector2(BurstIconSize, BurstIconSize) * UnityEngine.Random.Range(0.7f, 1f);
            icons.Add(icon);

            float angle = UnityEngine.Random.Range(-70f, 70f) * Mathf.Deg2Rad;
            float distance = UnityEngine.Random.Range(230f, 470f);
            Vector2 target = origin + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * distance;
            StartCoroutine(FlyIcon(icon, UnityEngine.Random.Range(0f, 0.35f), origin, target, UnityEngine.Random.Range(0.7f, 0.95f)));
        }

        // The amounts above pop in and count up
        yield return new WaitForSeconds(0.3f);
        StartCoroutine(PopIn(amountsGroup, 0.8f, 0.35f));
        yield return StartCoroutine(UiTween.Run(1.0f, t =>
        {
            float e = UiTween.EaseOutCubic(t);
            goldAmountText.text = "+" + Mathf.RoundToInt(gold * e);
            gemsAmountText.text = "+" + Mathf.RoundToInt(gems * e);
        }, amountsGroup));
        yield return new WaitForSeconds(0.9f);

        // Icons and amounts disappear, then the stamps can come
        yield return StartCoroutine(UiTween.Run(0.4f, t =>
        {
            amountsGroup.alpha = 1f - t;
            foreach (Image icon in icons)
            {
                if (icon == null) continue;
                Color c = icon.color;
                icon.color = new Color(c.r, c.g, c.b, 1f - t);
                icon.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, t);
            }
        }, amountsGroup));
        foreach (Image icon in icons)
        {
            if (icon != null) Destroy(icon.gameObject);
        }
    }

    // One icon: waits a moment, then flies from the chest to its spot with a small pop (fast first, slower at the end)
    private IEnumerator FlyIcon(Image icon, float delay, Vector2 origin, Vector2 target, float duration)
    {
        icon.rectTransform.anchoredPosition = origin;
        yield return new WaitForSeconds(delay);
        yield return StartCoroutine(UiTween.Run(duration, t =>
        {
            float e = UiTween.EaseOutCubic(t);
            icon.rectTransform.anchoredPosition = Vector2.Lerp(origin, target, e);
            icon.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(0.3f, 1f, UiTween.EaseOutBack(t));
            icon.color = new Color(1f, 1f, 1f, Mathf.Clamp01(t * 6f));
        }, icon));
    }

    // ------------------------------------------------------------------------------------------
    // Gold / gems bar at the top: fades in, the numbers count up, "+63" hangs below, then it fades out again
    // ------------------------------------------------------------------------------------------

    private IEnumerator ShowCurrencyGain(int gold, int gems)
    {
        if (gold <= 0 && gems <= 0) yield break;
        while (currencyBusy) yield return null; // an earlier gain (level-up) is still showing
        currencyBusy = true;

        // The gold / gems are already paid out and saved: the bar starts at the old value and counts up to the real one
        DataManager data = DataManager.Instance;
        int goldNow = data != null ? data.inventory.gold : gold;
        int gemsNow = data != null ? data.inventory.gems : gems;
        int goldStart = Mathf.Max(0, goldNow - gold);
        int gemsStart = Mathf.Max(0, gemsNow - gems);

        // Only show what the player really gets: no gems this time -> no gem pill
        goldLabel.transform.parent.gameObject.SetActive(gold > 0);
        gemsLabel.transform.parent.gameObject.SetActive(gems > 0);

        goldLabel.text = goldStart.ToString();
        gemsLabel.text = gemsStart.ToString();
        goldDeltaLabel.text = "+" + gold;
        gemsDeltaLabel.text = "+" + gems;
        goldDeltaGroup.alpha = 0f;
        gemsDeltaGroup.alpha = 0f;

        yield return StartCoroutine(Fade(currencyGroup, 0.3f));

        // "+63" appears under the pill (only for what the player really gets) and the numbers run up
        if (gold > 0) StartCoroutine(Fade(goldDeltaGroup, 0.25f));
        if (gems > 0) StartCoroutine(Fade(gemsDeltaGroup, 0.25f));
        yield return StartCoroutine(UiTween.Run(0.9f, t =>
        {
            float e = UiTween.EaseOutCubic(t);
            goldLabel.text = Mathf.RoundToInt(Mathf.Lerp(goldStart, goldNow, e)).ToString();
            gemsLabel.text = Mathf.RoundToInt(Mathf.Lerp(gemsStart, gemsNow, e)).ToString();
        }, currencyGroup));
        yield return new WaitForSeconds(1.3f);

        yield return StartCoroutine(UiTween.Run(0.4f, t => currencyGroup.alpha = 1f - t, currencyGroup));
        currencyBusy = false;
    }

    private void Close()
    {
        Destroy(gameObject);
        if (onClose != null) onClose();
    }

    // ------------------------------------------------------------------------------------------
    // Small animations
    // ------------------------------------------------------------------------------------------

    private IEnumerator Fade(CanvasGroup group, float duration)
    {
        yield return StartCoroutine(UiTween.Run(duration, t => group.alpha = t, group));
    }

    // Fades in while growing from "from" to full size with a small spring
    private IEnumerator PopIn(CanvasGroup group, float from, float duration)
    {
        Transform target = group.transform;
        yield return StartCoroutine(UiTween.Run(duration, t =>
        {
            group.alpha = Mathf.Clamp01(t * 3f);
            target.localScale = Vector3.one * Mathf.LerpUnclamped(from, 1f, UiTween.EaseOutBack(t));
        }, group));
        if (group == null) yield break; // the screen was closed meanwhile (UiTween stops quietly, so we must check)
        group.alpha = 1f;
        target.localScale = Vector3.one;
    }

    private IEnumerator FillBar(int level, float from, float to, float duration)
    {
        // updateXpToGo = false: the green text on the right stays "+200 XP" / "New level!"
        yield return StartCoroutine(UiTween.Run(duration, t => levelCard.SetProgress(level, Mathf.Lerp(from, to, UiTween.SmoothStep(t)), false), levelCard.BarFill));
    }

    private IEnumerator PopBadge()
    {
        yield return StartCoroutine(UiTween.Run(0.5f, t =>
        {
            float pulse = Mathf.Sin(t * Mathf.PI);
            badge.Root.localScale = Vector3.one * BadgeEndScale * (1f + 0.15f * pulse);
        }, badge.Root));
        if (badge.Root != null) badge.Root.localScale = Vector3.one * BadgeEndScale;
    }

    // ------------------------------------------------------------------------------------------
    // Confetti: little coloured rectangles that fly out, fall down and fade out
    // ------------------------------------------------------------------------------------------

    private class Piece
    {
        public RectTransform rect;
        public Image image;
        public Vector2 position;
        public Vector2 velocity;
        public float rotation;
        public float spin;
        public float age;
        public float life;
        public Color color;
    }

    private readonly List<Piece> pieces = new List<Piece>();
    private const float Gravity = 1900f;     // canvas units per second, downwards
    private const float FadeTime = 0.6f;

    /// <param name="origin">Where the confetti starts, relative to the middle of the screen.</param>
    private void SpawnConfetti(int count, Vector2 origin)
    {
        for (int i = 0; i < count; i++)
        {
            Piece p = new Piece();
            p.rect = UiKit.NewRect("Piece", confettiLayer);
            p.rect.anchorMin = p.rect.anchorMax = new Vector2(0.5f, 0.5f);
            p.rect.sizeDelta = new Vector2(UnityEngine.Random.Range(14f, 22f), UnityEngine.Random.Range(26f, 40f));

            p.color = ConfettiColors[UnityEngine.Random.Range(0, ConfettiColors.Length)];
            p.image = p.rect.gameObject.AddComponent<Image>();
            p.image.color = p.color;
            p.image.raycastTarget = false;

            // Shoot out in a wide cone (mostly up and sideways), gravity pulls it down afterwards
            float angle = UnityEngine.Random.Range(-80f, 80f) * Mathf.Deg2Rad;
            float speed = UnityEngine.Random.Range(500f, 1500f);
            p.velocity = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * speed;
            p.position = origin;
            p.rotation = UnityEngine.Random.Range(0f, 360f);
            p.spin = UnityEngine.Random.Range(-500f, 500f);
            p.life = UnityEngine.Random.Range(2.4f, 3.4f);
            pieces.Add(p);
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = pieces.Count - 1; i >= 0; i--)
        {
            Piece p = pieces[i];
            p.age += dt;
            if (p.age >= p.life)
            {
                Destroy(p.rect.gameObject);
                pieces.RemoveAt(i);
                continue;
            }

            p.velocity.y -= Gravity * dt;
            p.velocity.x *= 1f - Mathf.Min(1f, 1.4f * dt); // air resistance sideways
            p.position += p.velocity * dt;
            p.rotation += p.spin * dt;

            p.rect.anchoredPosition = p.position;
            p.rect.localRotation = Quaternion.Euler(0f, 0f, p.rotation);

            float alpha = Mathf.Clamp01((p.life - p.age) / FadeTime);
            p.image.color = new Color(p.color.r, p.color.g, p.color.b, alpha);
        }
    }
}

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
    private const float TitleTopStart = 1085f;
    // ... then they move up and the badge gets smaller, to make room for the level
    private const float BadgeCenterEnd = 400f;
    private const float BadgeEndScale = 0.68f;
    private const float TitleTopEnd = 640f;
    private const float TitleHeight = 140f;
    // Part 2: "+200 XP" appears big in the middle, then gets smaller and moves up to its final place
    private const float XpTop = 880f;
    private const float XpHeight = 290f;
    private const float XpStartScale = 1.35f;
    private const float XpEndScale = 0.9f;      // final size (a bit smaller than the design size)
    private const float XpStartDrop = 0f;         // how far below its final place it starts
    private const float LevelCardTop = 1150f;
    private const float LevelCardHeight = 310f;
    private const float RewardCardTop = 1500f;
    private const float RewardCardHeight = 190f;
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

        titleText = UiKit.NewText(font, "Title", stage, "Route <color=#" + ColorUtility.ToHtmlStringRGB(UiKit.GreenColor) + ">" + placeName + "</color> completed!", 70f, UiKit.TextColor, TextAlignmentOptions.Center);
        titleText.fontStyle = FontStyles.Bold;
        titleText.enableAutoSizing = true;   // never wraps into two lines: shrinks instead
        titleText.fontSizeMin = 30f;
        titleText.fontSizeMax = 70f;
        titleText.textWrappingMode = TextWrappingModes.Normal; // long route names: two lines, a bit smaller
        UiKit.PlaceTop(titleText.rectTransform, TitleTopStart, TitleHeight, SideMargin);
        titleGroup = Hidden(titleText.rectTransform);

        BuildXp(stage);

        levelCard = LevelCard.Build(font, stage);
        UiKit.PlaceTop(levelCard.Root, LevelCardTop, LevelCardHeight, SideMargin);
        levelCard.Show(levelBefore, xpBefore);
        levelCard.SetRightText("+" + xpGained + " XP");
        levelCard.SetBar(LevelCard.Fraction(levelBefore, xpBefore));
        cardGroup = Hidden(levelCard.Root);

        BuildRewardCard(stage);
        BuildChestPage();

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
        xp.anchoredPosition = new Vector2(0f, -(XpTop + XpHeight * 0.5f));
        xpRect = xp;

        // Small line above the number
        TextMeshProUGUI gained = UiKit.NewText(font, "Gained", xp, "You explored the location and gained", 50f, UiKit.Faded(UiKit.TextColor, 0.7f), TextAlignmentOptions.Center);
        gained.enableAutoSizing = true; // the sentence is long: shrinks a little on narrow screens instead of wrapping
        gained.fontSizeMin = 30f;
        gained.fontSizeMax = 50f;
        gained.textWrappingMode = TextWrappingModes.NoWrap;
        gained.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(gained.rectTransform, 0f, 0.8f, 1f, 1f);

        xpAmountText = UiKit.NewText(font, "Amount", xp, "+0 XP", 170f, UiKit.GreenColor, TextAlignmentOptions.Center);
        xpAmountText.fontStyle = FontStyles.Bold;
        UiKit.SetAnchors(xpAmountText.rectTransform, 0f, 0f, 1f, 0.8f);
        xpGroup = Hidden(xp);
    }

    // Pale gold card with the gold + gems for the new level (only shown after a level-up)
    private void BuildRewardCard(Transform parent)
    {
        RectTransform card = UiKit.NewRect("RewardCard", parent);
        Image cardImage = card.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(cardImage);
        cardImage.color = UiKit.RewardCardColor;
        cardImage.raycastTarget = false;
        UiKit.PlaceTop(card, RewardCardTop, RewardCardHeight, SideMargin);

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
        UiKit.Stretch(page, 0f, 0f, 0f, 0f);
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
        chestRect = chestImage.rectTransform;
        chestRect.anchoredPosition = new Vector2(0f, ChestCenterY);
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

        // ---- Part 2: "+200 XP" appears big in the middle and counts up ... ----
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

        // ---- Part 2b: the level bar ----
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

        // 3. Pay out the reward: from here the stamp pop-ups take over (they come on top of this screen)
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

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// "Three dots" button at the top right of the route page. It opens a small menu with "Reset status";
/// that opens a confirmation window (grey background, like the chest) before anything is reset.
/// Built in code, like the other screens.
/// </summary>
public static class RouteResetMenu
{
    private const string ButtonName = "MenuButton";

    private const float ButtonSize = 150f;
    private const float ButtonRight = 50f;
    private const float ButtonBottomY = -200f;      // same height as the back button
    private const float DotSize = 11f;
    private const float DotSpacing = 22f;

    private const float MenuWidth = 520f;
    private const float MenuItemHeight = 130f;
    private const float MenuGap = 16f;

    private const float DialogWidth = 920f;
    private const float DialogPadding = 56f;
    private const float DialogSpacing = 30f;
    private const float DialogButtonHeight = 130f;
    private const float DimAlpha = 0.5f;

    private static readonly Color NoteColor = new Color32(0x6E, 0x66, 0x5E, 255);

    /// <param name="showNote">asked when the window opens: show the "no new rewards" note?</param>
    /// <param name="onConfirm">the player confirmed the reset</param>
    public static void Build(Transform canvas, TMP_FontAsset font, Func<bool> showNote, Action onConfirm)
    {
        if (canvas.Find(ButtonName) != null) return;

        // Round button, same look and position (mirrored) as the back button
        RectTransform button = UiKit.NewRect(ButtonName, canvas);
        button.anchorMin = button.anchorMax = new Vector2(1f, 1f);
        button.pivot = new Vector2(1f, 0f);
        button.anchoredPosition = new Vector2(-ButtonRight, ButtonBottomY);
        button.sizeDelta = new Vector2(ButtonSize, ButtonSize);
        Image disc = button.gameObject.AddComponent<Image>();
        disc.sprite = UiSprites.Disc();
        disc.color = UiKit.CardColor;
        UiKit.AddShadowBehind(button.gameObject, ButtonSize * 0.5f, false, PlaceDetailsManager.BackButtonShadow);

        for (int i = -1; i <= 1; i++)
        {
            Image dot = UiKit.CenteredImage("Dot", button, UiSprites.Disc(), UiKit.TextColor, DotSize);
            dot.raycastTarget = false;
            dot.rectTransform.anchoredPosition = new Vector2(0f, i * DotSpacing);
        }

        Button click = button.gameObject.AddComponent<Button>();
        click.targetGraphic = disc;
        click.transition = Selectable.Transition.None;
        click.onClick.AddListener(() => OpenMenu(canvas, font, button, showNote, onConfirm));
    }

    // ---------------------------------------------------------------------------------------- menu

    private static void OpenMenu(Transform canvas, TMP_FontAsset font, RectTransform button, Func<bool> showNote, Action onConfirm)
    {
        // Invisible full-screen layer: a tap anywhere else closes the menu
        Image blocker = UiKit.NewImage("MenuBlocker", canvas, null, new Color(0f, 0f, 0f, 0f));
        UiKit.Stretch(blocker.rectTransform, 0f, 0f, 0f, 0f);
        Button close = blocker.gameObject.AddComponent<Button>();
        close.transition = Selectable.Transition.None;
        close.onClick.AddListener(() => UnityEngine.Object.Destroy(blocker.gameObject));

        RectTransform menu = UiKit.NewRect("Menu", blocker.transform);
        menu.anchorMin = menu.anchorMax = new Vector2(1f, 1f);
        menu.pivot = new Vector2(1f, 1f);
        menu.anchoredPosition = new Vector2(-ButtonRight, ButtonBottomY - MenuGap);
        menu.sizeDelta = new Vector2(MenuWidth, MenuItemHeight);
        Image card = menu.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(card);
        card.color = UiKit.CardColor;
        UiKit.AddCardShadow(menu.gameObject);

        Button item = menu.gameObject.AddComponent<Button>();
        item.targetGraphic = card;
        item.transition = Selectable.Transition.None;
        item.onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(blocker.gameObject);
            OpenDialog(canvas, font, showNote != null && showNote(), onConfirm);
        });

        TextMeshProUGUI label = UiKit.NewText(font, "Label", menu, "Reset status", 46f, UiKit.TextColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
        UiKit.Stretch(label.rectTransform, 20f, 0f, 20f, 0f);
    }

    // ---------------------------------------------------------------------------------------- dialog

    private static void OpenDialog(Transform canvas, TMP_FontAsset font, bool showNote, Action onConfirm)
    {
        // Dark background (blocks everything behind it); a tap on it = cancel
        Color dim = PopUpManager.ViewerBackgroundColor;
        Image background = UiKit.NewImage("ResetDialog", canvas, null, new Color(dim.r, dim.g, dim.b, DimAlpha));
        UiKit.Stretch(background.rectTransform, 0f, 0f, 0f, 0f);
        background.transform.SetAsLastSibling();
        Button cancelByBackground = background.gameObject.AddComponent<Button>();
        cancelByBackground.transition = Selectable.Transition.None;
        cancelByBackground.onClick.AddListener(() => UnityEngine.Object.Destroy(background.gameObject));

        // White card, as high as its content
        RectTransform card = UiKit.NewRect("Card", background.transform);
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
        card.pivot = new Vector2(0.5f, 0.5f);
        card.sizeDelta = new Vector2(DialogWidth, 400f);
        Image cardImage = card.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(cardImage);
        cardImage.color = UiKit.CardColor;
        UiKit.AddCardShadow(card.gameObject);
        Button swallow = card.gameObject.AddComponent<Button>(); // a tap on the card itself must not cancel
        swallow.transition = Selectable.Transition.None;

        VerticalLayoutGroup list = card.gameObject.AddComponent<VerticalLayoutGroup>();
        list.padding = new RectOffset((int)DialogPadding, (int)DialogPadding, (int)DialogPadding, (int)DialogPadding);
        list.spacing = DialogSpacing;
        list.childAlignment = TextAnchor.UpperCenter;
        list.childControlWidth = true;
        list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        ContentSizeFitter fitter = card.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TextMeshProUGUI title = AddText(font, card, "Title", "Do you want to reset your progress for this route?", 52f, UiKit.TextColor, FontStyles.Bold);
        AddText(font, card, "Body", "You have to start this route all over again. However, you will keep your stamps and the rewards you've gotten.",
            40f, UiKit.TextColor, FontStyles.Normal);
        if (showNote)
        {
            AddText(font, card, "Note", "(Note: if you already completed this route once, you won't receive any new rewards at the end.)",
                34f, NoteColor, FontStyles.Italic);
        }

        // Buttons below the text, with some extra space above
        AddSpace(card, 10f);
        AddButton(font, card, "Reset progress", UiKit.RedColor, UiKit.CardColor, () =>
        {
            UnityEngine.Object.Destroy(background.gameObject);
            if (onConfirm != null) onConfirm();
        });
        AddButton(font, card, "Cancel", UiKit.TrackColor, UiKit.TextColor, () => UnityEngine.Object.Destroy(background.gameObject));

        title.alignment = TextAlignmentOptions.Center;
    }

    private static TextMeshProUGUI AddText(TMP_FontAsset font, Transform parent, string name, string text, float size, Color color, FontStyles style)
    {
        TextMeshProUGUI label = UiKit.NewText(font, name, parent, text, size, color, TextAlignmentOptions.Center);
        label.fontStyle = style;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    private static void AddSpace(Transform parent, float height)
    {
        RectTransform space = UiKit.NewRect("Space", parent);
        LayoutElement element = space.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = height;
        element.minHeight = height;
    }

    private static void AddButton(TMP_FontAsset font, Transform parent, string text, Color fill, Color textColor, Action onClick)
    {
        RectTransform rect = UiKit.NewRect(text, parent);
        LayoutElement element = rect.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = DialogButtonHeight;
        element.minHeight = DialogButtonHeight;
        Image image = rect.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(image);
        image.color = fill;
        UiKit.AddCardShadow(rect.gameObject);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => onClick());

        TextMeshProUGUI label = UiKit.NewText(font, "Text", rect, text, 46f, textColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
        UiKit.Stretch(label.rectTransform, 20f, 0f, 20f, 0f);
    }
}

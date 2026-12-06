using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The quiz page, built in code like the other screens: parchment background, black questions,
/// white round answer tiles. A tapped answer turns grey (we do not know yet if it is right);
/// only "Submit" shows green (right) or red (wrong).
/// A right answer stays green and locked, a wrong one stays red and cannot be chosen again.
/// </summary>
public static class QuizScreen
{
    private const float SideMargin = 50f;
    private const float CardAlpha = 0.5f;          // how white / see-through the card behind a question is
    private const float CardPadding = 40f;
    private const float TopSpace = 250f;           // room for the back button
    private const float BottomSpace = 200f;
    private const float TitleSize = 110f;
    private const float QuestionSize = 50f;
    private const float AnswerSize = 44f;
    private const float AnswerHeight = 125f;
    private const float AnswerSpacing = 24f;
    private const float QuestionGap = 50f;         // extra space before the next question
    private const float SubmitHeight = 130f;       // same as the "Start" button of the route page
    private const float SubmitFontSize = 52f;
    private const float CloseDelay = 1.0f;         // time to see the green answers before the quiz closes

    private static readonly Color SelectedColor = BoarTrail.DoneGrey;

    private class Answer
    {
        public string text;
        public bool correct;
        public Button button;
        public Image image;
        public TMP_Text label;
    }

    private class Question
    {
        public List<Answer> answers = new List<Answer>();
        public Answer selected;
        public bool solved;
    }

    /// <summary>Returns the root object. onDone(true) = everything answered right, onDone(false) = left with the back button.</summary>
    public static GameObject Show(Transform canvas, TMP_FontAsset font, MonoBehaviour host, List<QuizQuestion> questions,
        Action<bool> onDone, Action<string> toast)
    {
        RectTransform root = UiKit.NewRect("QuizScreen", canvas);
        UiKit.Stretch(root, 0f, 0f, 0f, 0f);
        root.SetAsLastSibling();

        // Background like on the other pages: parchment + light white veil (also blocks the page behind)
        Image background = UiKit.NewImage("Background", root, Resources.Load<Sprite>("background-main"), Color.white);
        UiKit.Stretch(background.rectTransform, 0f, 0f, 0f, 0f);
        Image veil = UiKit.NewImage("Veil", root, null, new Color(1f, 1f, 1f, AppBackground.VeilAlpha));
        UiKit.Stretch(veil.rectTransform, 0f, 0f, 0f, 0f);
        veil.raycastTarget = false;

        // Scrollable content
        RectTransform scroll = UiKit.NewRect("Scroll", root);
        UiKit.Stretch(scroll, 0f, 0f, 0f, 0f);
        scroll.gameObject.AddComponent<RectMask2D>();
        ScrollRect scrollRect = scroll.gameObject.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.movementType = ScrollRect.MovementType.Elastic;

        RectTransform content = UiKit.NewRect("Content", scroll);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup list = content.gameObject.AddComponent<VerticalLayoutGroup>();
        list.padding = new RectOffset((int)SideMargin, (int)SideMargin, (int)TopSpace, (int)BottomSpace);
        list.spacing = AnswerSpacing;
        list.childAlignment = TextAnchor.UpperCenter;
        list.childControlWidth = true;
        list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scrollRect.viewport = scroll;
        scrollRect.content = content;

        AddText(font, content, "Title", "Quiz", TitleSize, FontStyles.Normal, TextAlignmentOptions.Center);

        List<Question> states = new List<Question>();
        bool first = true;
        foreach (QuizQuestion data in questions)
        {
            if (!first) AddSpace(content, QuestionGap - AnswerSpacing);
            first = false;

            // One light, see-through card per question: the question and its answers inside
            RectTransform card = UiKit.NewRect("QuestionCard", content);
            Image cardImage = card.gameObject.AddComponent<Image>();
            UiKit.MakeRounded(cardImage);
            cardImage.color = new Color(1f, 1f, 1f, CardAlpha);
            cardImage.raycastTarget = false;
            VerticalLayoutGroup cardList = card.gameObject.AddComponent<VerticalLayoutGroup>();
            cardList.padding = new RectOffset((int)CardPadding, (int)CardPadding, (int)CardPadding, (int)CardPadding);
            cardList.spacing = AnswerSpacing;
            cardList.childAlignment = TextAnchor.UpperCenter;
            cardList.childControlWidth = true;
            cardList.childControlHeight = true;
            cardList.childForceExpandWidth = true;
            cardList.childForceExpandHeight = false;

            AddText(font, card, "Question", data.question, QuestionSize, FontStyles.Normal, TextAlignmentOptions.Left);

            Question state = new Question();
            states.Add(state);

            // random order; the right one is marked in the data (correctIndex, 0 = first answer)
            List<int> order = new List<int>();
            for (int i = 0; i < data.answers.Count; i++) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int swap = UnityEngine.Random.Range(0, i + 1);
                int temp = order[i]; order[i] = order[swap]; order[swap] = temp;
            }
            int correctIndex = Mathf.Clamp(data.correctIndex, 0, data.answers.Count - 1);

            foreach (int index in order)
            {
                Answer answer = new Answer { text = data.answers[index], correct = index == correctIndex };
                BuildAnswer(font, card, answer);
                state.answers.Add(answer);
                Question captured = state;
                Answer capturedAnswer = answer;
                answer.button.onClick.AddListener(() => Select(captured, capturedAnswer));
            }
        }

        AddSpace(content, 30f);

        // Submit: flat, same size and text as the "Start" button on the route page
        RectTransform submit = UiKit.NewRect("SubmitButton", content);
        LayoutElement submitSize = submit.gameObject.AddComponent<LayoutElement>();
        submitSize.preferredHeight = SubmitHeight;
        submitSize.minHeight = SubmitHeight;
        Image submitImage = submit.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(submitImage);
        submitImage.color = UiKit.GreenColor;
        UiKit.AddCardShadow(submit.gameObject);
        Button submitButton = submit.gameObject.AddComponent<Button>();
        submitButton.targetGraphic = submitImage;
        submitButton.transition = Selectable.Transition.None;
        TextMeshProUGUI submitLabel = UiKit.NewText(font, "Text", submit, "Submit", SubmitFontSize, UiKit.CardColor, TextAlignmentOptions.Center);
        submitLabel.fontStyle = FontStyles.Bold;
        submitLabel.raycastTarget = false;
        UiKit.Stretch(submitLabel.rectTransform, 20f, 0f, 20f, 0f);

        // Back button (same as on the other pages)
        RectTransform back = UiKit.NewRect("BackButton", root);
        back.anchorMin = back.anchorMax = new Vector2(0f, 1f);
        back.pivot = new Vector2(0f, 0f);
        back.anchoredPosition = new Vector2(50f, -200f);
        back.sizeDelta = new Vector2(150f, 150f);
        Image backDisc = back.gameObject.AddComponent<Image>();
        backDisc.sprite = UiSprites.Disc();
        backDisc.color = UiKit.CardColor;
        UiKit.AddShadowBehind(back.gameObject, 75f, false, PlaceDetailsManager.BackButtonShadow);
        Button backButton = back.gameObject.AddComponent<Button>();
        backButton.targetGraphic = backDisc;
        backButton.transition = Selectable.Transition.None;
        Image backIcon = UiKit.CenteredImage("Icon", back, UiSprites.Chevron(), UiKit.TextColor, 70f);
        backIcon.raycastTarget = false;

        GameObject rootObject = root.gameObject;
        backButton.onClick.AddListener(() =>
        {
            UnityEngine.Object.Destroy(rootObject);
            if (onDone != null) onDone(false);
        });

        bool finished = false;
        submitButton.onClick.AddListener(() =>
        {
            if (finished) return;

            foreach (Question q in states)
            {
                if (!q.solved && q.selected == null)
                {
                    if (toast != null) toast("Select an answer for every question");
                    return;
                }
            }

            // Only now the answers show right / wrong
            bool allRight = true;
            foreach (Question q in states)
            {
                if (q.solved) continue;
                if (q.selected.correct)
                {
                    Paint(q.selected, UiKit.GreenColor);
                    q.solved = true;
                    foreach (Answer a in q.answers) a.button.interactable = false;
                }
                else
                {
                    Paint(q.selected, UiKit.RedColor);
                    q.selected.button.interactable = false; // cannot be chosen again
                    q.selected = null;
                    allRight = false;
                }
            }

            if (allRight)
            {
                finished = true;
                host.StartCoroutine(CloseAfterDelay(rootObject, onDone));
            }
        });

        return rootObject;
    }

    private static IEnumerator CloseAfterDelay(GameObject root, Action<bool> onDone)
    {
        yield return new WaitForSecondsRealtime(CloseDelay);
        if (root != null) UnityEngine.Object.Destroy(root);
        if (onDone != null) onDone(true);
    }

    // A tap: this answer turns grey, the other open ones go back to white
    private static void Select(Question question, Answer answer)
    {
        if (question.solved || !answer.button.interactable) return;
        foreach (Answer other in question.answers)
        {
            if (!other.button.interactable) continue; // wrong answers from before stay red
            other.image.color = UiKit.CardColor;
            other.label.color = UiKit.TextColor;
        }
        Paint(answer, SelectedColor);
        question.selected = answer;
    }

    private static void Paint(Answer answer, Color fill)
    {
        answer.image.color = fill;
        answer.label.color = UiKit.CardColor;
    }

    private static void BuildAnswer(TMP_FontAsset font, Transform parent, Answer answer)
    {
        RectTransform tile = UiKit.NewRect("Answer", parent);
        LayoutElement size = tile.gameObject.AddComponent<LayoutElement>();
        size.preferredHeight = AnswerHeight;
        size.minHeight = AnswerHeight;
        answer.image = tile.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(answer.image);
        answer.image.color = UiKit.CardColor;
        UiKit.AddCardShadow(tile.gameObject);
        answer.button = tile.gameObject.AddComponent<Button>();
        answer.button.targetGraphic = answer.image;
        answer.button.transition = Selectable.Transition.None;

        TextMeshProUGUI label = UiKit.NewText(font, "Text", tile, answer.text, AnswerSize, UiKit.TextColor, TextAlignmentOptions.MidlineLeft);
        label.fontStyle = FontStyles.Normal;
        label.raycastTarget = false;
        label.enableAutoSizing = true;
        label.fontSizeMax = AnswerSize;
        label.fontSizeMin = 28f;
        UiKit.Stretch(label.rectTransform, 45f, 8f, 45f, 8f);
        answer.label = label;
    }

    private static void AddText(TMP_FontAsset font, Transform parent, string name, string text, float size, FontStyles style, TextAlignmentOptions align)
    {
        TextMeshProUGUI label = UiKit.NewText(font, name, parent, text, size, UiKit.TextColor, align);
        label.fontStyle = style;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.Normal;
    }

    private static void AddSpace(Transform parent, float height)
    {
        RectTransform space = UiKit.NewRect("Space", parent);
        LayoutElement element = space.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = height;
        element.minHeight = height;
    }
}

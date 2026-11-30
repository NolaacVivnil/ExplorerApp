using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;
using System.Collections.Generic;
using System.Collections;

public class PopUpManager : MonoBehaviour
{
    public static PopUpManager Instance { get; private set; }

    [Header("Prefab References")]
    [Tooltip("The main reward popup container prefab.")]
    [SerializeField] private GameObject rewardPopUpPrefab;

    [Tooltip("The stamp prefab that goes inside the reward popup.")]
    [SerializeField] private GameObject stampPrefab;

    [Tooltip("The quiz popup prefab shown by OpenQuizPopUp().")]
    [SerializeField] private GameObject quizPopUpPrefab;

    [Header("UI Settings")]
    [Tooltip("Optional: Default Canvas fallback. If left empty, it will automatically search for any active Canvas in the current scene.")]
    [SerializeField] private Canvas defaultCanvas;

    // Queue structure to hold pending popup requests
    private struct PopupRequest
    {
        public string colorHex;
        public string path;

        public PopupRequest(string colorHex, string path)
        {
            this.colorHex = colorHex;
            this.path = path;
        }
    }

    private Queue<PopupRequest> popupQueue = new Queue<PopupRequest>();
    private bool isShowingPopup = false;
    private GameObject activeQuizPopUp;

    private static readonly Color SelectedAnswerColor = new Color32(0x61, 0x8B, 0x25, 0xFF);
    private static readonly Color WrongAnswerColor = new Color32(0x9C, 0x1C, 0x2F, 0xFF);
    private static readonly Color UnselectedAnswerColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);
    private static readonly Color SelectedAnswerTextColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);
    private static readonly Color UnselectedAnswerTextColor = new Color32(0x14, 0x11, 0x09, 0xFF);

    private sealed class QuizAnswerData
    {
        public string Text;
        public bool IsCorrect;

        public QuizAnswerData(string text, bool isCorrect)
        {
            Text = text;
            IsCorrect = isCorrect;
        }
    }

    private sealed class QuizAnswerUI
    {
        public Button Button;
        public Image Image;
        public TMP_Text Text;
        public bool IsCorrect;
    }

    private sealed class QuizQuestionUI
    {
        public QuizAnswerUI[] Answers;
        public QuizAnswerUI SelectedAnswer;
    }

    private void Awake()
    {
        // Implement Singleton pattern to keep this manager alive between scenes
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    public void StampPopUp(string colorHex, string path)
    {
        PopupRequest request = new PopupRequest(colorHex, path);

        if (isShowingPopup)
        {
            // If a popup is currently active, add this request to the queue
            popupQueue.Enqueue(request);
        }
        else
        {
            // Otherwise, show it immediately
            StartCoroutine(ShowPopupRoutine(request));
        }
    }

    private IEnumerator ShowPopupRoutine(PopupRequest request)
    {
        isShowingPopup = true;

        if (rewardPopUpPrefab == null || stampPrefab == null)
        {
            Debug.LogError("PopUpManager: Missing rewardPopUpPrefab or stampPrefab reference!");
            isShowingPopup = false;
            yield break;
        }

        // Dynamically find a Canvas in the current scene every time a popup is shown
        Canvas targetCanvas = defaultCanvas;
        if (targetCanvas == null)
        {
            GameObject canvasObj = GameObject.Find("Canvas");
            if (canvasObj != null)
            {
                targetCanvas = canvasObj.GetComponent<Canvas>();
            }
        }

        if (targetCanvas == null)
        {
            Debug.LogError("PopUpManager: No active Canvas found in the current scene! Popups require a Canvas to render correctly.");
            isShowingPopup = false;
            yield break;
        }

        // 1. Instantiate RewardPopUpPrefab inside the active Canvas (setting worldPositionStays to false)
        GameObject rewardPopUp = Instantiate(rewardPopUpPrefab, targetCanvas.transform, false);

        // 2. Instantiate StampPrefab into it as the first child and set anchors to 0.5
        GameObject stamp = Instantiate(stampPrefab, rewardPopUp.transform, false);
        stamp.transform.SetAsFirstSibling();

        RectTransform stampRect = stamp.GetComponent<RectTransform>();
        if (stampRect != null)
        {
            stampRect.anchorMin = new Vector2(0.5f, 0.5f);
            stampRect.anchorMax = new Vector2(0.5f, 0.5f);
            stampRect.anchoredPosition = Vector2.zero;
        }

        // 3. Update HTML color (without #) on the stamp's Image component
        Image stampImage = stamp.GetComponent<Image>();
        if (stampImage != null && ColorUtility.TryParseHtmlString("#" + request.colorHex, out Color newColor))
        {
            stampImage.color = newColor;
        }
        else
        {
            Debug.LogWarning("PopUpManager: Invalid HTML color string or missing Image component on StampPrefab.");
        }

        // 4. Update sprite from "Stamps/" + path using Resources.Load
        if (stampImage != null)
        {
            Sprite loadedSprite = Resources.Load<Sprite>("Stamps/" + request.path);
            if (loadedSprite != null)
            {
                stampImage.sprite = loadedSprite;
            }
            else
            {
                Debug.LogWarning("PopUpManager: Failed to load sprite at Resources path: Stamps/" + request.path);
            }
        }

        // 5. Find and hide the "Click" child initially
        Transform clickTransform = rewardPopUp.transform.Find("Click");
        if (clickTransform != null)
        {
            clickTransform.gameObject.SetActive(false);
        }
        else
        {
            Debug.LogWarning("PopUpManager: Child named 'Click' not found inside RewardPopUpPrefab.");
        }

        // 6. Attach button callback to destroy RewardPopUpPrefab when clicked
        Button rewardButton = rewardPopUp.GetComponent<Button>();
        if (rewardButton != null)
        {
            rewardButton.onClick.AddListener(() =>
            {
                if (rewardPopUp != null)
                {
                    Destroy(rewardPopUp);
                }
            });
        }
        else
        {
            Debug.LogWarning("PopUpManager: RewardPopUpPrefab is missing a Button component.");
        }

        // 7. Start the stamp scale animation sequence
        yield return StartCoroutine(AnimateStampSequence(stamp.transform, clickTransform));

        // Wait until the user clicks the button and destroys the current popup
        while (rewardPopUp != null)
        {
            yield return null;
        }

        // 8. Check if there are more popups waiting in the queue
        if (popupQueue.Count > 0)
        {
            PopupRequest nextRequest = popupQueue.Dequeue();
            StartCoroutine(ShowPopupRoutine(nextRequest));
        }
        else
        {
            isShowingPopup = false;
        }
    }

    /// <summary>
    /// Opens the quiz popup. The callback receives true when both answers are correct,
    /// or false if the popup could not be opened/initialized.
    ///
    /// The first answer supplied for each question is treated as the correct answer.
    /// </summary>
    public void OpenQuizPopUp(
        string question1,
        string question1Answer1,
        string question1Answer2,
        string question1Answer3,
        string question1Answer4,
        string question2,
        string question2Answer1,
        string question2Answer2,
        string question2Answer3,
        string question2Answer4,
        Action<bool> onComplete)
    {
        if (activeQuizPopUp != null)
        {
            Debug.LogWarning("PopUpManager: A quiz popup is already open. Only one quiz popup can be active at a time.");
            onComplete?.Invoke(false);
            return;
        }

        if (quizPopUpPrefab == null)
        {
            Debug.LogError("PopUpManager: QuizPopUpPrefab is not assigned in the Inspector.");
            onComplete?.Invoke(false);
            return;
        }

        Canvas targetCanvas = GetTargetCanvas();
        if (targetCanvas == null)
        {
            Debug.LogError("PopUpManager: No active Canvas found. QuizPopUpPrefab requires a Canvas to render correctly.");
            onComplete?.Invoke(false);
            return;
        }

        GameObject quizPopUp = Instantiate(quizPopUpPrefab, targetCanvas.transform, false);
        activeQuizPopUp = quizPopUp;

        Transform content = quizPopUp.transform.Find("Scroll View/Viewport/Content");
        if (content == null)
        {
            FailQuizInitialization(quizPopUp, onComplete,
                "PopUpManager: Could not find 'Scroll View/Viewport/Content' in QuizPopUpPrefab.");
            return;
        }

        // Resolve all controls by their explicit GameObject names.
        Transform titleTransform = content.Find("Title");
        TMP_Text titleText = titleTransform != null ? titleTransform.GetComponent<TMP_Text>() : null;
        Transform submitTransform = content.Find("SubmitButton");
        Button submitButton = submitTransform != null ? submitTransform.GetComponent<Button>() : null;
        Image submitImage = submitTransform != null ? submitTransform.GetComponent<Image>() : null;
        Transform submitTextTransform = submitTransform != null ? submitTransform.Find("Text (TMP)") : null;
        TMP_Text submitText = submitTextTransform != null ? submitTextTransform.GetComponent<TMP_Text>() : null;
        
        if (titleText == null || submitButton == null || submitImage == null || submitText == null)
        {
            FailQuizInitialization(quizPopUp, onComplete,
                "PopUpManager: QuizPopUpPrefab must contain Content/Title (TMP) and " +
                "Content/SubmitButton (Button + Image) with a child named Text (TMP).");
            return;
        }

        QuizQuestionUI questionUI1;
        QuizQuestionUI questionUI2;

        if (!TryBuildQuestionUI(
                content,
                "Question1",
                question1,
                new[] { question1Answer1, question1Answer2, question1Answer3, question1Answer4 },
                out questionUI1) ||
            !TryBuildQuestionUI(
                content,
                "Question2",
                question2,
                new[] { question2Answer1, question2Answer2, question2Answer3, question2Answer4 },
                out questionUI2))
        {
            FailQuizInitialization(quizPopUp, onComplete,
                "PopUpManager: QuizPopUpPrefab is missing one or more required named question/answer objects or components.");
            return;
        }

        AttachAnswerListeners(questionUI1);
        AttachAnswerListeners(questionUI2);

        bool completed = false;
        submitButton.onClick.AddListener(() =>
        {
            if (completed || quizPopUp == null)
                return;

            if (questionUI1.SelectedAnswer == null || questionUI2.SelectedAnswer == null)
            {
                ShowToast("Select an answer for both questions");
                return;
            }

            bool question1Correct = questionUI1.SelectedAnswer.IsCorrect;
            bool question2Correct = questionUI2.SelectedAnswer.IsCorrect;

            if (question1Correct && question2Correct)
            {
                completed = true;
                activeQuizPopUp = null;
                Destroy(quizPopUp);
                onComplete?.Invoke(true);
                return;
            }

            // Disable and deselect only the incorrectly selected answers.
            if (!question1Correct)
                DisableAndDeselectWrongAnswer(questionUI1);

            if (!question2Correct)
                DisableAndDeselectWrongAnswer(questionUI2);
        });
    }

    private Canvas GetTargetCanvas()
    {
        Canvas targetCanvas = defaultCanvas;
        if (targetCanvas == null)
        {
            GameObject canvasObject = GameObject.Find("Canvas");
            if (canvasObject != null)
                targetCanvas = canvasObject.GetComponent<Canvas>();
        }

        return targetCanvas;
    }

    private bool TryBuildQuestionUI(
        Transform content,
        string questionObjectName,
        string questionText,
        string[] answerTexts,
        out QuizQuestionUI questionUI)
    {
        questionUI = null;

        Transform questionTransform = content.Find(questionObjectName);
        if (questionTransform == null)
        {
            Debug.LogError("PopUpManager: Could not find question object named '" + questionObjectName + "'.");
            return false;
        }

        Transform questionTextTransform = questionTransform.Find("QuestionText");
        TMP_Text questionTextComponent = questionTextTransform != null
            ? questionTextTransform.GetComponent<TMP_Text>()
            : null;

        if (questionTextComponent == null)
        {
            Debug.LogError("PopUpManager: '" + questionObjectName + "/QuestionText' must have a TMP text component.");
            return false;
        }

        questionTextComponent.text = questionText;

        List<QuizAnswerData> shuffledAnswers = new List<QuizAnswerData>
        {
            new QuizAnswerData(answerTexts[0], true),
            new QuizAnswerData(answerTexts[1], false),
            new QuizAnswerData(answerTexts[2], false),
            new QuizAnswerData(answerTexts[3], false)
        };
        ShuffleAnswers(shuffledAnswers);

        questionUI = new QuizQuestionUI
        {
            Answers = new QuizAnswerUI[4],
            SelectedAnswer = null
        };

        for (int i = 0; i < questionUI.Answers.Length; i++)
        {
            string answerObjectName = "Answer" + (i + 1);
            Transform answerTransform = questionTransform.Find(answerObjectName);
            if (answerTransform == null)
            {
                Debug.LogError("PopUpManager: Could not find '" + questionObjectName + "/" + answerObjectName + "'.");
                return false;
            }

            Button answerButton = answerTransform.GetComponent<Button>();
            Image answerImage = answerTransform.GetComponent<Image>();
            Transform answerTextTransform = answerTransform.Find("Text (TMP)");
            TMP_Text answerText = answerTextTransform != null
                ? answerTextTransform.GetComponent<TMP_Text>()
                : null;

            if (answerButton == null || answerImage == null || answerText == null)
            {
                Debug.LogError("PopUpManager: '" + questionObjectName + "/" + answerObjectName +
                    "' must have Button and Image components and a child named Text with a TMP component.");
                return false;
            }

            answerText.text = shuffledAnswers[i].Text;
            answerButton.interactable = true;
            answerButton.transition = Selectable.Transition.None;
            answerButton.targetGraphic = answerImage;
            answerImage.color = UnselectedAnswerColor;

            questionUI.Answers[i] = new QuizAnswerUI
            {
                Button = answerButton,
                Image = answerImage,
                Text = answerText,
                IsCorrect = shuffledAnswers[i].IsCorrect
            };
        }

        return true;
    }

    private static void ShuffleAnswers(List<QuizAnswerData> answers)
    {
        // Fisher-Yates shuffle; the IsCorrect flag moves with its answer text.
        for (int i = answers.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            QuizAnswerData temp = answers[i];
            answers[i] = answers[swapIndex];
            answers[swapIndex] = temp;
        }
    }

    private void AttachAnswerListeners(QuizQuestionUI questionUI)
    {
        foreach (QuizAnswerUI answer in questionUI.Answers)
        {
            QuizAnswerUI capturedAnswer = answer;
            capturedAnswer.Button.onClick.AddListener(() => SelectQuizAnswer(questionUI, capturedAnswer));
        }
    }

    private void SelectQuizAnswer(QuizQuestionUI questionUI, QuizAnswerUI selectedAnswer)
    {
        if (selectedAnswer == null || !selectedAnswer.Button.interactable)
            return;

        // Set every answer in this question to the unselected state, then select one.
        foreach (QuizAnswerUI answer in questionUI.Answers)
        {
            if (answer.Button.interactable) {
                answer.Image.color = UnselectedAnswerColor;
                answer.Text.color = UnselectedAnswerTextColor;
            }
        }

        selectedAnswer.Image.color = SelectedAnswerColor;
        selectedAnswer.Text.color = SelectedAnswerTextColor;
        questionUI.SelectedAnswer = selectedAnswer;
    }

    private void DisableAndDeselectWrongAnswer(QuizQuestionUI questionUI)
    {
        QuizAnswerUI wrongAnswer = questionUI.SelectedAnswer;
        if (wrongAnswer == null)
            return;

        // Mark the submitted incorrect answer as unavailable and visually distinct.
        wrongAnswer.Image.color = WrongAnswerColor;
        wrongAnswer.Text.color = SelectedAnswerTextColor;
        wrongAnswer.Button.interactable = false;
        questionUI.SelectedAnswer = null;
    }

    private void FailQuizInitialization(GameObject quizPopUp, Action<bool> onComplete, string errorMessage)
    {
        Debug.LogError(errorMessage);

        if (activeQuizPopUp == quizPopUp)
            activeQuizPopUp = null;

        Destroy(quizPopUp);
        onComplete?.Invoke(false);
    }

    private IEnumerator AnimateStampSequence(Transform stampTransform, Transform clickTransform)
    {
        if (stampTransform == null) yield break;

        // Show StampPrefab with scale 1
        stampTransform.localScale = Vector3.one;

        // Gradually scale up to scale 3 over 0.3 seconds
        float durationUp = 0.3f;
        float elapsed = 0f;
        while (elapsed < durationUp)
        {
            if (stampTransform == null) yield break;
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / durationUp);
            float currentScale = Mathf.Lerp(1f, 3f, t);
            stampTransform.localScale = new Vector3(currentScale, currentScale, 1f);
            yield return null;
        }
        if (stampTransform != null) stampTransform.localScale = new Vector3(3f, 3f, 1f);

        // Scale back down to scale 2 over 0.2 seconds
        float durationDown = 0.8f;
        elapsed = 0f;
        while (elapsed < durationDown)
        {
            if (stampTransform == null) yield break;
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / durationDown);
            float currentScale = Mathf.Lerp(3f, 2f, t);
            stampTransform.localScale = new Vector3(currentScale, currentScale, 1f);
            yield return null;
        }
        if (stampTransform != null) stampTransform.localScale = new Vector3(2f, 2f, 1f);

        // Give it a little pause (0.2 seconds)
        yield return new WaitForSeconds(0.3f);

        // Enable RewardPopUpPrefab child called "Click"
        if (clickTransform != null)
        {
            clickTransform.gameObject.SetActive(true);
        }
    }

    private void ShowToast(string message)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            AndroidJavaClass unityPlayerClass = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            AndroidJavaObject activity = unityPlayerClass.GetStatic<AndroidJavaObject>("currentActivity");

            AndroidJavaClass toastClass = new AndroidJavaClass("android.widget.Toast");
            
            activity.Call("runOnUiThread", new AndroidJavaRunnable(() => {
                AndroidJavaObject toastObject = toastClass.CallStatic<AndroidJavaObject>(
                    "makeText", 
                    activity, 
                    message, 
                    toastClass.GetStatic<int>("LENGTH_SHORT")
                );
                toastObject.Call("show");
            }));
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Failed to show Android Toast: " + e.Message);
        }
#else
        Debug.Log("Toast Notification: " + message);
#endif
    }

    private void UpdateCircleColor(GameObject taskObj, bool isCompleted)
    {
        Image taskImage = taskObj.GetComponent<Image>();
        if (taskImage != null)
        {
            string hexColor = isCompleted ? "#618B25" : "#9C1C2F";
            if (ColorUtility.TryParseHtmlString(hexColor, out Color color))
            {
                taskImage.color = color;
            }
        }
    }
}
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.IO;
using System.Collections.Generic;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine.EventSystems;
using System.Linq;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PlaceStartManager : MonoBehaviour
{
    // Task text mapping placed at the top of the script
    private readonly Dictionary<string, string> taskTextMapping = new Dictionary<string, string>()
    {
        { "arrive", "Physically arrive!" },
        { "photo", "Take a photo!" },
        { "quiz", "Take a quiz!" },
        { "reward", "Complete this route and claim rewards" }
    };

    private readonly Dictionary<string, string> taskIconMapping = new Dictionary<string, string>()
    {
        { "arrive", "icon-arrive" },
        { "photo", "icon-camera" },
        { "quiz", "icon-quiz" },
        { "reward", "icon-reward" }
    };

    [Header("UI References")]
    public TMP_Text nameText;
    public Image placeImage;                  // Reference to the main place Image component
    public Transform contentContainer;        // Content GameObject of the ScrollView
    public GameObject taskPrefab;             // Task prefab to instantiate
    public GameObject mapsLinkPrefab;         // Maps link prefab to instantiate as a child for "arrive" task
    public GameObject taskPopUpPrefab;        // Task pop-up prefab to instantiate on button click

    private const float DefaultExtraSpacing = 150f;

    private PlaceData currentPlace;
    private List<string> activeTaskKeys = new List<string>();
    private static GameObject currentActivePopup; // Tracks the currently open popup to ensure only one exists at a time
    private List<GameObject> instantiatedTaskObjects = new List<GameObject>();
    private GameObject activePopupTaskObject;
    private string activePopupTaskKey;

    void Start()
    {
        LoadDetails();
    }

    void Update()
    {
        // Close popup if there is a click/touch outside of the popup using the new Input System (or fallback)
        bool clickedOrTouched = false;

#if ENABLE_INPUT_SYSTEM
        if ((Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) ||
            (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame))
        {
            clickedOrTouched = true;
        }
#else
        if (Input.GetMouseButtonDown(0) || (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began))
        {
            clickedOrTouched = true;
        }
#endif

        if (currentActivePopup != null && clickedOrTouched)
        {
            // Check if the click/touch was outside the popup UI
            if (!IsPointerOverGameObjectUI(currentActivePopup))
            {
                Debug.Log("PlaceStartManager: press outside the task popup -> closing it.");
                CloseActivePopup();
            }
        }
    }

    private bool IsPointerOverGameObjectUI(GameObject targetObj)
    {
        // Collect every pointer position that could belong to this press.
        // (In the Device Simulator the press arrives as a touch, but the mouse position can be stale/different,
        //  so we must not rely on the mouse alone - otherwise a press ON the popup counts as "outside".)
        List<Vector2> pointerPositions = new List<Vector2>();

#if ENABLE_INPUT_SYSTEM
        if (Pointer.current != null)
        {
            pointerPositions.Add(Pointer.current.position.ReadValue()); // last used pointer (mouse OR touch)
        }
        if (Mouse.current != null)
        {
            pointerPositions.Add(Mouse.current.position.ReadValue());
        }
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
        {
            pointerPositions.Add(Touchscreen.current.primaryTouch.position.ReadValue());
        }
#else
        if (Input.touchCount > 0)
        {
            pointerPositions.Add(Input.GetTouch(0).position);
        }
        pointerPositions.Add(Input.mousePosition);
#endif

        List<RaycastResult> results = new List<RaycastResult>();
        foreach (Vector2 pointerPos in pointerPositions)
        {
            PointerEventData eventDataCurrentPosition = new PointerEventData(EventSystem.current);
            eventDataCurrentPosition.position = pointerPos;

            results.Clear();
            EventSystem.current.RaycastAll(eventDataCurrentPosition, results);

            foreach (RaycastResult result in results)
            {
                // Check if the hit object is part of the target popup object hierarchy
                if (result.gameObject == targetObj || result.gameObject.transform.IsChildOf(targetObj.transform))
                {
                    return true;
                }
            }
        }
        return false;
    }

    void LoadDetails()
    {
        if (DataManager.Instance == null)
        {
            Debug.LogError("DataManager not found!");
            return;
        }

        if (LocationManager.Instance == null)
        {
            Debug.LogError("LocationManager not found!");
            return;
        }

        string placeId = DataManager.Instance.selectedPlaceId;
        currentPlace = DataManager.Instance.placeDatabase.places.Find(p => p.id == placeId);

        if (currentPlace == null)
        {
            Debug.LogError("Place data not found for ID: " + placeId);
            return;
        }

        // 1. Update NameText according to currentPlace.name
        if (nameText != null)
        {
            nameText.text = currentPlace.name;
        }

        // 2. Update Image according to currentPlace.image (16:9 crop/fill handling)
        if (placeImage != null && currentPlace != null)
        {
            string imageName = PlaceImages.ResolveName(currentPlace.image); // placeholder if none / missing
            Sprite loadedSprite = Resources.Load<Sprite>("Images/" + imageName);

            if (loadedSprite != null)
            {
                placeImage.sprite = loadedSprite;
                placeImage.preserveAspect = false; // Fill container, cropping original as needed
            }
            else
            {
                Debug.LogWarning($"Could not load image from Resources/Images/{imageName}");
            }
        }

        // Header: picture on top with the white name on it (like the category pages), back button at the top
        StyleHeader();

        // 3. Populate ScrollView Content with tasks
        PopulateTasks();
    }

    private const float HeaderTitleMaxSize = 66f;
    private const float HeaderTitleMargin = 50f;

    private void StyleHeader()
    {
        if (nameText == null || placeImage == null || placeImage.sprite == null) return;
        Transform canvas = nameText.canvas.rootCanvas.transform;
        Transform header = nameText.transform.parent; // HeaderContainer: old small picture + name

        // Back button: exactly where it is on the place details page (top left), with the stronger shadow
        Transform back = canvas.Find("BackButton");
        if (back != null)
        {
            RectTransform backRect = (RectTransform)back;
            backRect.anchorMin = backRect.anchorMax = new Vector2(0f, 1f);
            backRect.pivot = new Vector2(0f, 0f);
            backRect.anchoredPosition = new Vector2(50f, -200f);
            backRect.sizeDelta = new Vector2(150f, 150f);
            UiKit.AddShadowBehind(back.gameObject, 75f, false, PlaceDetailsManager.BackButtonShadow);
        }

        // The banner is as high as the space above the list
        Transform scroll = canvas.Find("Scroll View");
        float height = scroll != null ? -((RectTransform)scroll).offsetMax.y : 0f;
        if (height < 200f) height = 524f;

        RectTransform banner = UiKit.NewRect("HeroBanner", canvas);
        banner.SetSiblingIndex(header.GetSiblingIndex()); // behind the list and the back button
        banner.anchorMin = new Vector2(0f, 1f);
        banner.anchorMax = new Vector2(1f, 1f);
        banner.pivot = new Vector2(0.5f, 1f);
        banner.anchoredPosition = Vector2.zero;
        banner.sizeDelta = new Vector2(0f, height);
        banner.gameObject.AddComponent<RectMask2D>(); // what overflows is cut off

        // Picture fills the banner without distortion (the overflow is cropped)
        Sprite sprite = placeImage.sprite;
        Image picture = UiKit.NewImage("Picture", banner, sprite, Color.white);
        picture.raycastTarget = false;
        UiKit.SetAnchors(picture.rectTransform, 0f, 0f, 1f, 1f);
        AspectRatioFitter fit = picture.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = sprite.rect.width / sprite.rect.height;

        // Dark fade at the bottom so the white text can be read
        Image fade = UiKit.NewImage("Fade", banner, UiKit.FadeDownSprite(), new Color(0f, 0f, 0f, 0.8f));
        fade.raycastTarget = false;
        RectTransform fadeRect = fade.rectTransform;
        fadeRect.anchorMin = new Vector2(0f, 0f);
        fadeRect.anchorMax = new Vector2(1f, 0f);
        fadeRect.pivot = new Vector2(0.5f, 0.5f);
        fadeRect.sizeDelta = new Vector2(0f, height * 0.65f);
        fadeRect.anchoredPosition = new Vector2(0f, height * 0.65f * 0.5f);
        fadeRect.localScale = new Vector3(1f, -1f, 1f); // the sprite is dark at the top: flipped = dark at the bottom

        // The name moves from the old header onto the banner: white, bottom left
        RectTransform nameRect = nameText.rectTransform;
        nameRect.SetParent(banner, false);
        nameRect.anchorMin = new Vector2(0f, 0f);
        nameRect.anchorMax = new Vector2(1f, 0f);
        nameRect.pivot = new Vector2(0.5f, 0f);
        nameRect.sizeDelta = new Vector2(-2f * HeaderTitleMargin, 220f);
        nameRect.anchoredPosition = new Vector2(0f, 40f);
        nameText.alignment = TextAlignmentOptions.BottomLeft;
        nameText.color = Color.white;
        nameText.fontStyle = FontStyles.Bold;
        nameText.enableAutoSizing = true;
        nameText.fontSizeMax = HeaderTitleMaxSize;
        nameText.fontSizeMin = 40f;

        // Soft shadow of the banner onto the page below it
        Image edge = UiKit.NewImage("HeroShadow", canvas, UiKit.FadeDownSprite(), new Color(0f, 0f, 0f, 0.2f));
        edge.raycastTarget = false;
        edge.rectTransform.SetSiblingIndex(banner.GetSiblingIndex() + 1);
        edge.rectTransform.anchorMin = new Vector2(0f, 1f);
        edge.rectTransform.anchorMax = new Vector2(1f, 1f);
        edge.rectTransform.pivot = new Vector2(0.5f, 1f);
        edge.rectTransform.sizeDelta = new Vector2(0f, 40f);
        edge.rectTransform.anchoredPosition = new Vector2(0f, -height);

        placeImage.enabled = false;
        header.gameObject.SetActive(false); // old small picture + name container is replaced by the banner
    }

    void PopulateTasks()
    {
        if (contentContainer == null || taskPrefab == null || currentPlace == null || currentPlace.tasks == null)
            return;

        // Delete all children of Content
        foreach (Transform child in contentContainer)
        {
            Destroy(child.gameObject);
        }

        activeTaskKeys.Clear();
        instantiatedTaskObjects.Clear();

        // 1. Determine which tasks actually exist in JSON and build active ordered key list
        if (currentPlace.tasks.arrive != null)
        {
            activeTaskKeys.Add("arrive");
        }

        if (currentPlace.tasks.photo != null && currentPlace.tasks.photo.path != null)
        {
            activeTaskKeys.Add("photo");
        }

        if (currentPlace.tasks.quiz != null && currentPlace.tasks.quiz.questions != null && currentPlace.tasks.quiz.questions.Count > 0)
        {
            activeTaskKeys.Add("quiz");
        }

        if (currentPlace.tasks.reward != null && currentPlace.tasks.reward.reward != null)
        {
            activeTaskKeys.Add("reward");
        }

        // 2. Instantiate and setup task UI items in sequential order
        for (int i = 0; i < activeTaskKeys.Count; i++)
        {
            string taskKey = activeTaskKeys[i];
            bool initialCompletedState = GetTaskCompletedState(taskKey);
            bool isFirstTask = (i == 0);
            bool isLastTask = (i == activeTaskKeys.Count - 1);

            CreateTaskItem(taskKey, initialCompletedState, isFirstTask, isLastTask, (val) => {
                SetTaskCompletedState(taskKey, val);
            });
        }

        StartCoroutine(BuildTrails());
    }

    // ---- Boar tracks between the steps: appear (one by one) once the step before them is completed ----

    private readonly List<BoarTrail> trails = new List<BoarTrail>();

    // trails[i] connects task i and task i + 1 and belongs to task i
    private IEnumerator BuildTrails()
    {
        yield return null; // wait for the layout so the circles have their real positions
        if (contentContainer == null) yield break;
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)contentContainer);

        // the old black line (LineRenderer) is replaced by the tracks
        ConnectWavyPath oldPath = FindFirstObjectByType<ConnectWavyPath>();
        if (oldPath != null)
        {
            LineRenderer oldLine = oldPath.GetComponent<LineRenderer>();
            if (oldLine != null) oldLine.enabled = false;
            oldPath.enabled = false;
        }

        foreach (BoarTrail old in trails) if (old != null) Destroy(old.gameObject);
        trails.Clear();

        for (int i = 0; i < instantiatedTaskObjects.Count - 1; i++)
        {
            BoarTrail trail = BoarTrail.Create(contentContainer, (RectTransform)instantiatedTaskObjects[i].transform,
                (RectTransform)instantiatedTaskObjects[i + 1].transform);
            if (trail == null) yield break; // picture missing (warning already logged)

            trail.transform.SetAsFirstSibling(); // behind the circles
            trails.Add(trail);
        }

        RefreshTrails(false); // already completed steps: tracks are simply there
    }

    // Shows the trail after every completed step (animated for a step that was just completed)
    private void RefreshTrails(bool animate)
    {
        for (int i = 0; i < trails.Count && i < activeTaskKeys.Count; i++)
        {
            if (trails[i] == null) continue;
            if (GetTaskCompletedState(activeTaskKeys[i])) trails[i].Show(animate);
            else trails[i].Hide();
        }
    }

    private bool GetTaskCompletedState(string taskKey)
    {
        if (currentPlace == null || currentPlace.tasks == null) return false;

        switch (taskKey)
        {
            case "arrive":
                return currentPlace.tasks.arrive != null && currentPlace.tasks.arrive.completed;
            case "photo":
                return currentPlace.tasks.photo != null && currentPlace.tasks.photo.completed;
            case "quiz":
                return currentPlace.tasks.quiz != null && currentPlace.tasks.quiz.completed;
            case "reward":
                return currentPlace.tasks.reward != null && currentPlace.tasks.reward.completed;
            default:
                return false;
        }
    }

    private void SetTaskCompletedState(string taskKey, bool completed)
    {
        if (currentPlace == null || currentPlace.tasks == null) return;

        switch (taskKey)
        {
            case "arrive":
                if (currentPlace.tasks.arrive != null) currentPlace.tasks.arrive.completed = completed;
                break;
            case "photo":
                if (currentPlace.tasks.photo != null) currentPlace.tasks.photo.completed = completed;
                break;
            case "quiz":
                if (currentPlace.tasks.quiz != null) currentPlace.tasks.quiz.completed = completed;
                break;
            case "reward":
                if (currentPlace.tasks.reward != null) currentPlace.tasks.reward.completed = completed;
                break;
        }
    }

    private void CreateTaskItem(string taskKey, bool initialCompletedState, bool isFirstTask, bool isLastTask, System.Action<bool> onToggleCompleted)
    {
        if (!taskTextMapping.ContainsKey(taskKey)) return;

        GameObject taskObj = Instantiate(taskPrefab, contentContainer);
        instantiatedTaskObjects.Add(taskObj);
        bool currentCompleted = initialCompletedState;

        // Set child Image to corresponding icon sprite based on task type from /Icons folder
        if (taskObj.transform.childCount > 0)
        {
            Transform childTransform = taskObj.transform.GetChild(0);
            Image childImage = childTransform.GetComponent<Image>();
            if (childImage != null)
            {
                string iconName;
                if (taskIconMapping.TryGetValue(taskKey, out iconName))
                {
                    Sprite iconSprite = Resources.Load<Sprite>("Icons/" + iconName);
                    if (iconSprite != null)
                    {
                        childImage.sprite = iconSprite;
                    }
                    else
                    {
                        Debug.LogWarning($"Could not load icon sprite from Resources/Icons/{iconName}");
                    }
                }
            }
        }

        // Update initial Image color of TaskPrefab directly
        UpdateCircleColor(taskObj, currentCompleted);

        // Apply standard extra spacing uniformly across all tasks.
        SetAutoCustomSpacing(taskObj, DefaultExtraSpacing);

        // Soft shadow under the circle (after the spacing: the shadow object is inserted right before the circle,
        // the spacer stays directly behind the circle)
        UiKit.AddShadowBehind(taskObj, ((RectTransform)taskObj.transform).sizeDelta.x * 0.5f, true);

        // Instantiate MapsLinkPrefab as a child of the taskPrefab if it's the "arrive" task
        if (taskKey == "arrive" && mapsLinkPrefab != null)
        {
            GameObject mapsLinkObj = Instantiate(mapsLinkPrefab, taskObj.transform);
            UiKit.AddShadowBehind(mapsLinkObj, Mathf.Max(20f, ((RectTransform)mapsLinkObj.transform).sizeDelta.x * 0.5f));
            Button mapsButton = mapsLinkObj.GetComponent<Button>();

            if (mapsButton != null)
            {
                mapsButton.onClick.RemoveAllListeners();
                mapsButton.onClick.AddListener(() =>
                {
                    if (!string.IsNullOrEmpty(currentPlace.link))
                    {
                        Application.OpenURL(currentPlace.link);
                    }
                });
            }
            else
                Debug.LogWarning("MapsLinkPrefab does not have a Button component attached directly.");
        }

        // Add listener to TaskPrefab button property
        Button taskButton = taskObj.GetComponent<Button>();
        if (taskButton == null)
        {
            taskButton = taskObj.GetComponentInChildren<Button>();
        }

        if (taskButton != null)
        {
            taskButton.interactable = true;

            taskButton.onClick.RemoveAllListeners();
            taskButton.onClick.AddListener(() =>
            {
                // Close any existing open popup first (ensures only one popup stays open)
                if (currentActivePopup != null)
                {
                    CloseActivePopup();
                }

                // Spawn TaskPopUpPrefab into the ScrollView's parent Canvas as the topmost gameobject
                if (taskPopUpPrefab != null)
                {
                    Canvas parentCanvas = contentContainer.GetComponentInParent<Canvas>();
                    Transform canvasTransform = parentCanvas != null ? parentCanvas.transform : null;
                    
                    if (canvasTransform == null)
                    {
                        Debug.LogError("Could not find a Canvas for TaskPopUpPrefab.");
                        return;
                    }

                    GameObject popupObj = Instantiate(taskPopUpPrefab, canvasTransform);
                    RectTransform popupRect = popupObj.GetComponent<RectTransform>();
                    if (popupRect != null)
                    {
                        popupRect.anchorMin = new Vector2(0.5f, 0.5f);
                        popupRect.anchorMax = new Vector2(0.5f, 0.5f);
                        popupRect.pivot = new Vector2(0.5f, 0.5f);
                        popupRect.sizeDelta = new Vector2(800f, 250f);
                        popupRect.anchoredPosition = Vector2.zero;
                        popupRect.localRotation = Quaternion.identity;
                    }

                    popupObj.transform.SetAsLastSibling();
                    currentActivePopup = popupObj;
                    activePopupTaskObject = taskObj;
                    activePopupTaskKey = taskKey;

                    // Position the first task's popup upwards (north) instead of using leading spacing.
                    if (isFirstTask)
                    {
                        PositionPopupForFirstTask(taskObj, popupObj);
                    }
                    else
                    {
                        // Middle tasks and the last task calculate and add extra spacing to the last task prefab.
                        StartCoroutine(CalculateExtraSpacingForLastTaskNextFrame(taskObj, popupObj));
                    }

                    // Wait for the popup/layout to settle, then align in viewport-local coordinates
                    StartCoroutine(ScrollToAlignTaskAndPopupNextFrame(taskObj, popupObj));

                    // Update Text according to dictionary
                    TMP_Text popupText = popupObj.GetComponentInChildren<TMP_Text>();
                    if (popupText != null)
                    {
                        popupText.text = taskTextMapping[taskKey];

                        // The reward text is long: let it shrink to fit the button instead of overflowing
                        if (taskKey == "reward")
                        {
                            // The title box of the prefab fills the whole bubble, so the 2nd line ran under the green
                            // "(click to complete)" button. Limit it to the free area above that button.
                            RectTransform titleRect = popupText.rectTransform;
                            titleRect.anchorMin = new Vector2(0f, 1f);
                            titleRect.anchorMax = new Vector2(1f, 1f);
                            titleRect.pivot = new Vector2(0.5f, 1f);
                            titleRect.sizeDelta = new Vector2(-70f, 105f);
                            titleRect.anchoredPosition = new Vector2(0f, -12f);

                            popupText.fontSizeMax = popupText.fontSize;
                            popupText.fontSizeMin = 18f;
                            popupText.enableAutoSizing = true;
                        }
                    }

                    // Get popup button
                    Button popupButton = popupObj.GetComponent<Button>();
                    if (popupButton == null)
                    {
                        popupButton = popupObj.GetComponentInChildren<Button>();
                    }

                    if (popupButton != null)
                    {
                        // Disable Button ONLY if task is completed
                        popupButton.interactable = !currentCompleted;

                        // Update button text to COMPLETED if already completed
                        TMP_Text btnText = popupButton.GetComponentInChildren<TMP_Text>();
                        if (btnText != null && currentCompleted)
                        {
                            btnText.text = "COMPLETED";
                        }

                        Image btnImage = null;
                        foreach (Transform child in popupObj.transform) {
                            Image img = child.GetComponent<Image>();
                            if (img != null) {
                                btnImage = img;
                                break;
                            }
                        }
                        if (btnImage != null && currentCompleted && ColorUtility.TryParseHtmlString("#9C1C2F", out Color parsedColor))
                        {
                            btnImage.color = parsedColor;
                        }

                        popupButton.onClick.RemoveAllListeners();
                        popupButton.onClick.AddListener(() =>
                        {
                            if (!IsPreviousTaskCompleted(taskKey))
                            {
                                string warningMsg = "Please complete the previous task first!";
                                Debug.LogWarning(warningMsg);
                                ShowToast(warningMsg);
                                return;
                            }

                            bool conditionPassed = false;
                            switch (taskKey)
                            {
                                case "arrive":
                                    conditionPassed = CheckArriveTask();
                                    break;
                                case "photo":
                                {
                                    ClosePopup(popupObj);
                                    CheckPhotoTask(currentPlace.id, photoTaken =>
                                    {
                                        if (!photoTaken)
                                        {
                                            Debug.LogWarning("Photo was not completed. The task remains incomplete.");
                                            return;
                                        }

                                        currentCompleted = true;
                                        onToggleCompleted(currentCompleted);
                                        UpdateCircleColor(taskObj, currentCompleted);

                                        if (DataManager.Instance != null)
                                        {
                                            DataManager.Instance.SaveData();
                                        }
                                    });
                                    return;
                                }                                    
                                case "quiz":
                                {
                                    List<string> allStrings = currentPlace.tasks.quiz.questions
                                        .SelectMany(q => q.answers.Prepend(q.question))
                                        .ToList();

                                    ClosePopup(popupObj);

                                    CheckQuizTask(allStrings, quizPassed =>
                                    {
                                        if (!quizPassed)
                                        {
                                            Debug.LogWarning("Quiz was not completed. The task remains incomplete.");
                                            return;
                                        }

                                        currentCompleted = true;
                                        onToggleCompleted(currentCompleted);
                                        UpdateCircleColor(taskObj, currentCompleted);

                                        if (DataManager.Instance != null)
                                        {
                                            DataManager.Instance.SaveData();
                                        }
                                    });
                                    return;
                                }
                                case "reward":
                                    conditionPassed = true;
                                    break;
                                default:
                                    conditionPassed = true;
                                    break;
                            }

                            if (!conditionPassed)
                            {
                                Debug.LogWarning($"Task condition check failed for task: {taskKey}");
                                return;
                            }

                            currentCompleted = true;

                            if (taskKey == "reward")
                            {
                                if (DataManager.Instance != null && currentPlace.tasks.reward != null)
                                {
                                    // XP now; the reward itself is paid out when the player opens the chest on the quest screen
                                    FinishQuest();
                                }
                            }

                            onToggleCompleted(currentCompleted);
                            UpdateCircleColor(taskObj, currentCompleted);
                            popupButton.interactable = false;

                            if (btnText != null)
                            {
                                btnText.text = "COMPLETED";
                            }

                            if (DataManager.Instance != null)
                            {
                                DataManager.Instance.SaveData();
                            }

                            ClosePopup(popupObj);
                        });
                    }
                }
            });
        }
    }

    // After the last stamp the player goes back to the place list. Set to false to stay on this page instead.
    private const bool GoBackAfterQuestComplete = true;

    // TEMPORARY (to look at the full stamp pictures): EVERY quest pays out exactly these two stamps,
    // whatever places.json (or the saved copy of it) says. Set to "" to use the real rewards again.
    private const string TestRewardOverride = "stamp:FFFFFF:stamp-1:1;stamp:FFFFFF:stamp-2:1";

    /// <summary>
    /// Called when the player completes the last task: the player gets the XP (and maybe a level-up) and the
    /// "Quest accomplished" screen opens. The reward itself is paid out when the chest on that screen opens.
    /// </summary>
    private void FinishQuest()
    {
        DataManager data = DataManager.Instance;
        int xp = currentPlace.tasks.reward.xp > 0 ? currentPlace.tasks.reward.xp : LevelSystem.DefaultQuestXp;
        string rewardString = currentPlace.tasks.reward.reward;
        if (!string.IsNullOrEmpty(TestRewardOverride)) rewardString = TestRewardOverride;

        // Remember the state BEFORE, so the screen can animate the bar from there
        int levelBefore = data.inventory.level;
        int xpBefore = data.inventory.xp;
        XpResult result = data.AddXp(xp);

        Canvas canvas = contentContainer != null ? contentContainer.GetComponentInParent<Canvas>() : null;
        if (canvas == null)
        {
            // No screen possible: pay out the reward directly, so nothing gets lost
            data.ClaimReward(rewardString);
            return;
        }

        TMP_FontAsset font = nameText != null ? nameText.font : null;
        string placeName = currentPlace != null ? currentPlace.name : "";

        QuestCompleteScreen.Show(canvas.rootCanvas.transform, font, placeName, levelBefore, xpBefore, xp, result,
            () => data.ClaimReward(rewardString),   // chest opens -> reward (and the stamp popups)
            () =>                                   // everything seen -> back to the place list
            {
                if (GoBackAfterQuestComplete && DataManager.Instance != null) DataManager.Instance.GoBack();
            });
    }

    private void CloseActivePopup()
    {
        if (currentActivePopup != null)
        {
            ClosePopup(currentActivePopup);
        }
        else
        {
            ResetPopupSpecificSpacing();
        }
    }

    private void ClosePopup(GameObject popupObj)
    {
        if (popupObj == null)
            return;

        if (popupObj == currentActivePopup)
        {
            ResetPopupSpecificSpacing();
            currentActivePopup = null;
        }

        Destroy(popupObj);
    }

    private void ResetPopupSpecificSpacing()
    {
        // Restore the last task to its normal spacing when any non-first task popup closes.
        if (activeTaskKeys.Count > 0)
        {
            GameObject lastTask = instantiatedTaskObjects[instantiatedTaskObjects.Count - 1];
            // SetAutoCustomSpacing(lastTask, DefaultExtraSpacing);
        }

        activePopupTaskObject = null;
        activePopupTaskKey = null;

        if (contentContainer != null)
        {
            RectTransform contentRect = contentContainer as RectTransform;
            if (contentRect != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.MarkLayoutForRebuild(contentRect);
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
                Canvas.ForceUpdateCanvases();
            }
        }
    }

    private void PositionPopupForFirstTask(GameObject firstTask, GameObject popupObj)
    {
        if (firstTask == null || popupObj == null || contentContainer == null)
            return;

        ScrollRect scrollRect = contentContainer.GetComponentInParent<ScrollRect>();
        RectTransform contentRect = contentContainer as RectTransform;
        RectTransform viewportRect = scrollRect != null ? scrollRect.viewport : null;
        Canvas parentCanvas = contentContainer.GetComponentInParent<Canvas>();
        RectTransform canvasRect = parentCanvas != null ? parentCanvas.transform as RectTransform : null;
        RectTransform firstTaskRect = firstTask.GetComponent<RectTransform>();
        RectTransform popupRect = popupObj.GetComponent<RectTransform>();

        if (contentRect == null || viewportRect == null || canvasRect == null ||
            firstTaskRect == null || popupRect == null)
        {
            Debug.LogError("Cannot position popup for first task: required UI references are missing.");
            return;
        }

        scrollRect.StopMovement();
        scrollRect.verticalNormalizedPosition = 1f;
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();

        Vector3[] taskCorners = new Vector3[4];
        Vector3[] popupCorners = new Vector3[4];
        firstTaskRect.GetWorldCorners(taskCorners);
        popupRect.GetWorldCorners(popupCorners);

        float taskBottomY = viewportRect.InverseTransformPoint(taskCorners[0]).y;
        float popupTopY = viewportRect.InverseTransformPoint(popupCorners[1]).y;

        float separationViewport = Mathf.Max(0f, taskBottomY - popupTopY);

        Vector3 separationWorld =
            viewportRect.TransformVector(new Vector3(0f, separationViewport, 0f));
        Vector3 canvasLocalOffset = canvasRect.InverseTransformVector(separationWorld);
        float popupOffset = Mathf.Abs(canvasLocalOffset.y);

        // Move TaskPopUpPrefab upwards (north) by the calculated pixel offset
        popupRect.anchoredPosition = new Vector2(0f, popupOffset);

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();
    }

    private void SetAutoCustomSpacing(GameObject taskObj, float spacingValue)
    {
        if (taskObj == null) return;

        AutoCustomSpacing autoSpacing = taskObj.GetComponent<AutoCustomSpacing>();
        if (autoSpacing == null)
        {
            Debug.LogWarning("AutoCustomSpacing component is missing on " + taskObj.name);
            return;
        }

        autoSpacing.extraSpacing = Mathf.Max(0f, spacingValue);
        autoSpacing.UpdateSpacer();

        Transform parent = taskObj.transform.parent;
        Transform spacer = null;
        int spacerIndex = taskObj.transform.GetSiblingIndex() + 1;

        if (parent != null && spacerIndex < parent.childCount)
        {
            Transform candidate = parent.GetChild(spacerIndex);
            if (candidate.name == "AUTO_SPACER_ELEMENT")
                spacer = candidate;
        }

        if (spacer != null)
        {
            LayoutElement spacerLayout = spacer.GetComponent<LayoutElement>();
            if (spacerLayout == null)
                spacerLayout = spacer.gameObject.AddComponent<LayoutElement>();

            spacerLayout.ignoreLayout = false;
            spacerLayout.minHeight = 0f;
            spacerLayout.preferredHeight = Mathf.Max(0f, spacingValue);
            spacerLayout.flexibleHeight = 0f;

            RectTransform spacerRect = spacer as RectTransform;
            if (spacerRect != null)
              spacerRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(0f, spacingValue));
        }
        else
        {
            Debug.LogWarning("Could not find AUTO_SPACER_ELEMENT immediately after " + taskObj.name);
        }
    }

    private IEnumerator CalculateExtraSpacingForLastTaskNextFrame(GameObject clickedTaskObj, GameObject popupObj)
    {
        yield return null;
        yield return new WaitForEndOfFrame();

        if (popupObj == null || currentActivePopup != popupObj ||
            instantiatedTaskObjects.Count == 0 || activeTaskKeys.Count == 0 ||
            taskPopUpPrefab == null || contentContainer == null || clickedTaskObj == null)
            yield break;

        ScrollRect scrollRect = contentContainer.GetComponentInParent<ScrollRect>();
        RectTransform contentRect = contentContainer as RectTransform;
        RectTransform viewportRect = scrollRect != null ? scrollRect.viewport : null;
        Canvas canvas = contentContainer.GetComponentInParent<Canvas>();
        RectTransform canvasRect = canvas != null ? canvas.transform as RectTransform : null;

        int lastIndex = instantiatedTaskObjects.Count - 1;
        GameObject lastTask = instantiatedTaskObjects[lastIndex];
        RectTransform lastTaskRect = lastTask != null ? lastTask.GetComponent<RectTransform>() : null;
        RectTransform clickedTaskRect = clickedTaskObj.GetComponent<RectTransform>();

        if (scrollRect == null || contentRect == null || viewportRect == null ||
            canvasRect == null || lastTaskRect == null || clickedTaskRect == null || canvas == null)
        {
            Debug.LogError("Cannot calculate extra spacing: check ScrollRect, Content, Viewport, Canvas and prefab references.");
            yield break;
        }

        scrollRect.StopMovement();
        scrollRect.verticalNormalizedPosition = 1f;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.MarkLayoutForRebuild(contentRect);
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();

        float baseSpacing = DefaultExtraSpacing;
        SetAutoCustomSpacing(lastTask, baseSpacing);

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();

        if (popupObj == null || currentActivePopup != popupObj)
            yield break;

        // 1. Take current TaskPrefab bottom edge in screen coordinates
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector3[] taskCorners = new Vector3[4];
        clickedTaskRect.GetWorldCorners(taskCorners);
        
        float taskBottomScreenY = float.MaxValue;
        foreach (var corner in taskCorners)
        {
            Vector2 screenPt = RectTransformUtility.WorldToScreenPoint(cam, corner);
            if (screenPt.y < taskBottomScreenY)
            {
                taskBottomScreenY = screenPt.y;
            }
        }

        // 2. Calculate how much it should move up (value moveUp) if TaskPopUpPrefab spawns in the middle of the screen and has height 250
        float middleScreenY = Screen.height * 0.5f;
        float popupDimension = 250f;
        float popupTopScreenY = middleScreenY + (popupDimension * 0.5f);
        float moveUpScreen = Mathf.Max(0f, popupTopScreenY - taskBottomScreenY);

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, middleScreenY);
        Vector2 screenTarget = new Vector2(Screen.width * 0.5f, middleScreenY + moveUpScreen);

        Vector3 worldCenter, worldTarget;
        RectTransformUtility.ScreenPointToWorldPointInRectangle(contentRect, screenCenter, cam, out worldCenter);
        RectTransformUtility.ScreenPointToWorldPointInRectangle(contentRect, screenTarget, cam, out worldTarget);

        Vector2 localCenter = contentRect.InverseTransformPoint(worldCenter);
        Vector2 localTarget = contentRect.InverseTransformPoint(worldTarget);
        float moveUp = Mathf.Abs(localTarget.y - localCenter.y);

        // 3. Take current value of the last TaskPrefab element in content and add moveUp to it
        AutoCustomSpacing lastAutoSpacing = lastTask.GetComponent<AutoCustomSpacing>();
        float currentLastSpacing = lastAutoSpacing != null ? lastAutoSpacing.extraSpacing : baseSpacing;
        float finalSpacing = currentLastSpacing + moveUp;

        // 4. In case the content is smaller than parent Viewport, add accordingly more extraSpacing
        Bounds initialBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewportRect, contentRect);
        float viewportHeight = viewportRect.rect.height;
        float contentHeight = initialBounds.size.y;
        if (contentHeight < viewportHeight)
        {
            float deficit = viewportHeight - contentHeight;
            finalSpacing += 2*deficit;
        }

        if (popupObj == null || currentActivePopup != popupObj)
            yield break;

        SetAutoCustomSpacing(lastTask, finalSpacing);

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.MarkLayoutForRebuild(contentRect);
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();
    }

    private IEnumerator ScrollToAlignTaskAndPopupNextFrame(GameObject taskObj, GameObject popupObj)
    {
        yield return null;
        yield return new WaitForEndOfFrame();

        if (taskObj == null || popupObj == null ||
            currentActivePopup != popupObj || contentContainer == null)
            yield break;

        ScrollRect scrollRect = contentContainer.GetComponentInParent<ScrollRect>();
        RectTransform contentRect = contentContainer as RectTransform;
        RectTransform viewportRect = scrollRect != null ? scrollRect.viewport : null;
        RectTransform taskRect = taskObj.GetComponent<RectTransform>();
        RectTransform popupRect = popupObj.GetComponent<RectTransform>();

        if (scrollRect == null || contentRect == null || viewportRect == null ||
            taskRect == null || popupRect == null)
        {
            Debug.LogError("Cannot align task and popup: required UI references are missing.");
            yield break;
        }

        scrollRect.StopMovement();
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();

        Vector3[] taskCorners = new Vector3[4];
        Vector3[] popupCorners = new Vector3[4];
        taskRect.GetWorldCorners(taskCorners);
        popupRect.GetWorldCorners(popupCorners);

        float taskBottomY = float.MaxValue;
        foreach (var corner in taskCorners)
        {
            float localY = viewportRect.InverseTransformPoint(corner).y;
            if (localY < taskBottomY) taskBottomY = localY;
        }

        float popupTopY = float.MinValue;
        foreach (var corner in popupCorners)
        {
            float localY = viewportRect.InverseTransformPoint(corner).y;
            if (localY > popupTopY) popupTopY = localY;
        }

        float requiredMovement = popupTopY - taskBottomY;

        Bounds contentBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(
            viewportRect, contentRect);
        float maxScroll = Mathf.Max(0f, contentBounds.size.y - viewportRect.rect.height);

        if (maxScroll <= 0.01f)
        {
            yield break;
        }

        float targetNormalized = scrollRect.verticalNormalizedPosition -
                                 (requiredMovement / maxScroll);
        scrollRect.verticalNormalizedPosition = Mathf.Clamp01(targetNormalized);

        Canvas.ForceUpdateCanvases();
        yield return null;

        taskRect.GetWorldCorners(taskCorners);
        taskBottomY = float.MaxValue;
        foreach (var corner in taskCorners)
        {
            float localY = viewportRect.InverseTransformPoint(corner).y;
            if (localY < taskBottomY) taskBottomY = localY;
        }

        float correction = popupTopY - taskBottomY;

        if (Mathf.Abs(correction) > 0.5f)
        {
            float correctedNormalized = scrollRect.verticalNormalizedPosition -
                                        (correction / maxScroll);
            scrollRect.verticalNormalizedPosition = Mathf.Clamp01(correctedNormalized);
            Canvas.ForceUpdateCanvases();
        }

        scrollRect.StopMovement();
    }

    private bool IsPreviousTaskCompleted(string taskKey)
    {
        int currentIndex = activeTaskKeys.IndexOf(taskKey);
        
        if (currentIndex <= 0)
        {
            return true;
        }

        string previousTaskKey = activeTaskKeys[currentIndex - 1];
        return GetTaskCompletedState(previousTaskKey);
    }

    private bool CheckArriveTask()
    {
        Debug.Log("Checking Arrive Task condition...");
        bool isInRange = LocationManager.Instance.IsPlaceNearby(currentPlace.lat, currentPlace.lon, 200f);
        if (!isInRange)
            ShowToast("Out of range! Move closer, then try again!");
        return true; // TODO isInRange;
    }

    private void CheckPhotoTask(string placeName, System.Action<bool> onComplete)
    {
        Debug.Log("Checking Photo Task condition...");

        if (PopUpManager.Instance == null)
        {
            Debug.LogError("PlaceStartManager: PopUpManager.Instance was not found in the scene.");
            onComplete?.Invoke(false);
            return;
        }

        PopUpManager.Instance.OpenPhotoPopUp(placeName, onComplete);
    }

    private void CheckQuizTask(List<string> allStrings, System.Action<bool> onComplete)
    {
        Debug.Log("Checking Quiz Task condition...");

        if (allStrings == null || allStrings.Count != 10)
        {
            Debug.LogError(
                "PlaceStartManager: The quiz popup requires exactly 2 questions with 4 answers each " +
                "(10 strings total). Found " + (allStrings == null ? 0 : allStrings.Count) + " strings.");
            onComplete?.Invoke(false);
            return;
        }

        if (PopUpManager.Instance == null)
        {
            Debug.LogError("PlaceStartManager: PopUpManager.Instance was not found in the scene.");
            onComplete?.Invoke(false);
            return;
        }

        PopUpManager.Instance.OpenQuizPopUp(
            allStrings[0], // Question 1
            allStrings[1], // Question 1, correct answer
            allStrings[2], // Question 1, incorrect answer
            allStrings[3], // Question 1, incorrect answer
            allStrings[4], // Question 1, incorrect answer
            allStrings[5], // Question 2
            allStrings[6], // Question 2, correct answer
            allStrings[7], // Question 2, incorrect answer
            allStrings[8], // Question 2, incorrect answer
            allStrings[9], // Question 2, incorrect answer
            onComplete);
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

        RefreshTrails(true); // a step was just completed: let the boar walk to the next one (does nothing while the page is being built)
    }
}
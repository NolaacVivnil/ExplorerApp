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
        { "reward", "Complete and claim rewards" }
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

        // Three-dots menu at the top right: "Reset status"
        if (nameText != null)
        {
            RouteResetMenu.Build(nameText.canvas.rootCanvas.transform, nameText.font,
                () => currentPlace != null && (currentPlace.rewardsClaimed || currentPlace.completed), ResetRoute);
        }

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
        Image fade = UiKit.NewImage("Fade", banner, UiKit.FadeDownSprite(), new Color(0f, 0f, 0f, 0.95f)); // strong enough for the white name
        fade.raycastTarget = false;
        RectTransform fadeRect = fade.rectTransform;
        fadeRect.anchorMin = new Vector2(0f, 0f);
        fadeRect.anchorMax = new Vector2(1f, 0f);
        fadeRect.pivot = new Vector2(0.5f, 0.5f);
        fadeRect.sizeDelta = new Vector2(0f, height * 0.85f);
        fadeRect.anchoredPosition = new Vector2(0f, height * 0.85f * 0.5f);
        fadeRect.localScale = new Vector3(1f, -1f, 1f); // the sprite is dark at the top: flipped = dark at the bottom

        // The name moves from the old header onto the banner: white, bottom left
        RectTransform nameRect = nameText.rectTransform;
        nameRect.SetParent(banner, false);
        nameRect.anchorMin = new Vector2(0f, 0f);
        nameRect.anchorMax = new Vector2(1f, 0f);
        nameRect.pivot = new Vector2(0.5f, 0f);
        nameRect.sizeDelta = new Vector2(-2f * HeaderTitleMargin, 220f);
        nameRect.anchoredPosition = new Vector2(0f, 40f + 56f); // above the progress line

        // "2 of 4 done" under the name
        progressLabel = UiKit.NewText(nameText.font, "ProgressLabel", banner, "", 38f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.BottomLeft);
        progressLabel.raycastTarget = false;
        RectTransform progressRect = progressLabel.rectTransform;
        progressRect.anchorMin = new Vector2(0f, 0f);
        progressRect.anchorMax = new Vector2(1f, 0f);
        progressRect.pivot = new Vector2(0.5f, 0f);
        progressRect.sizeDelta = new Vector2(-2f * HeaderTitleMargin, 56f);
        progressRect.anchoredPosition = new Vector2(0f, 40f);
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

        // room below the last step: it must not hide behind the bottom navigation
        VerticalLayoutGroup listLayout = contentContainer.GetComponent<VerticalLayoutGroup>();
        if (listLayout != null && listLayout.padding.bottom < ListBottomSpace)
            listLayout.padding = new RectOffset(listLayout.padding.left, listLayout.padding.right, listLayout.padding.top, (int)ListBottomSpace);

        // a little air between the picture and the first circle (plus room for the info banner if everything is done)
        RefreshTaskStates();
        bool allDone = activeTaskKeys.Count > 0 && CurrentTaskIndex() >= activeTaskKeys.Count;
        float topSpace = ListTopSpace + (allDone ? InfoBannerHeight + InfoBannerGap : 0f);
        if (listLayout != null && listLayout.padding.top < topSpace)
        {
            int oldTop = listLayout.padding.top;
            listLayout.padding = new RectOffset(listLayout.padding.left, listLayout.padding.right, (int)topSpace, listLayout.padding.bottom);

            // The sine wave is calculated from the distance to the top (padding included): more padding would shift the
            // wave and the circles would sit left / right differently than before. So the phase is moved back by exactly
            // that distance: every circle stays on its old left / right position, just further down.
            SineWaveVerticalLayout wave = listLayout as SineWaveVerticalLayout;
            if (wave != null)
                wave.phaseOffset -= (listLayout.padding.top - oldTop) * wave.frequency;
        }
        if (allDone)
            AddCompletedInfoBanner();
        StartCoroutine(BuildTrails());
    }

    private const float ListTopSpace = 70f;
    private const float InfoBannerHeight = 110f;
    private const float InfoBannerGap = 50f;        // space between the info banner and the first circle
    private const float InfoBannerSideMargin = 50f;

    // Everything done: a slightly red info banner at the top of the list
    private void AddCompletedInfoBanner()
    {
        // The list is a SineWaveVerticalLayout: every normal child would be moved along the wave AND the first child decides
        // how wide the wave may be. So the banner is NOT a layout child (ignoreLayout); the room for it is reserved
        // through the top padding of the list (see PopulateTasks).
        RectTransform card = UiKit.NewRect("CompletedInfo", contentContainer);
        card.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        card.anchorMin = new Vector2(0f, 1f);
        card.anchorMax = new Vector2(1f, 1f);
        card.pivot = new Vector2(0.5f, 1f);
        card.offsetMin = new Vector2(InfoBannerSideMargin, -(ListTopSpace + InfoBannerHeight));
        card.offsetMax = new Vector2(-InfoBannerSideMargin, -ListTopSpace);
        Image background = card.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(background);
        background.pixelsPerUnitMultiplier = 48f / 36f; // corner radius 36
        background.color = new Color(UiKit.RedColor.r, UiKit.RedColor.g, UiKit.RedColor.b, 0.16f);
        background.raycastTarget = false;

        TextMeshProUGUI text = UiKit.NewText(nameText != null ? nameText.font : null, "Text", card,
            "You already completed this route", 38f, UiKit.RedColor, TextAlignmentOptions.Center);
        text.fontStyle = FontStyles.Bold;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.enableAutoSizing = true;
        text.fontSizeMax = 38f;
        text.fontSizeMin = 26f;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(20f, 0f);
        text.rectTransform.offsetMax = new Vector2(-20f, 0f);
    }

    private const float ListBottomSpace = 260f;

    // ---- Boar tracks between the steps: appear (one by one) once the step before them is completed ----

    private readonly List<BoarTrail> trails = new List<BoarTrail>();
    private readonly HashSet<int> doneTrails = new HashSet<int>(); // trails that already belong to a completed step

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
        doneTrails.Clear();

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
        // The whole way is always there, but only the walked part is in full colour:
        // done step -> full, the way from the current step to the next -> half, everything further -> faint
        int current = CurrentTaskIndex();
        for (int i = 0; i < trails.Count && i < activeTaskKeys.Count; i++)
        {
            if (trails[i] == null) continue;
            bool done = GetTaskCompletedState(activeTaskKeys[i]);

            if (done)
            {
                // Way from the finished step i to step i+1. Only there once step i is done.
                // Leads to the current step = brown; to a step that is done as well = walked (green with veil).
                bool walked = i + 1 < activeTaskKeys.Count && GetTaskCompletedState(activeTaskKeys[i + 1]);
                trails[i].SetDone(walked);
                if (!doneTrails.Contains(i))
                {
                    doneTrails.Add(i);
                    trails[i].Show(animate);
                }
            }
            else
            {
                // the way to a step that cannot be started yet is not shown at all
                trails[i].Hide();
                doneTrails.Remove(i);
            }
        }
    }

    private const float TrailNextStrength = 0.45f;
    private const float TrailFarStrength = 0.18f;

    // Index of the first step that is not done yet (= the "current" one); Count if everything is done
    private int CurrentTaskIndex()
    {
        for (int i = 0; i < activeTaskKeys.Count; i++)
            if (!GetTaskCompletedState(activeTaskKeys[i])) return i;
        return activeTaskKeys.Count;
    }

    // ---- Look of the step circles: done = greyed + check badge, current (only one) = green, upcoming = light ----

    private static readonly Color DoneCircleColor = BoarTrail.DoneGreen; // same bright green + white veil as the tracks
    private static readonly Color UpcomingCircleColor = new Color32(0xE6, 0xDE, 0xD3, 255);
    private static readonly Color UpcomingIconColor = new Color(0.08f, 0.07f, 0.06f, 0.45f);
    private const float DoneBadgeSize = 76f; // same size as the check on the place cards
    private TMP_Text progressLabel; // "2 of 4 done" in the banner

    private void RefreshTaskStates()
    {
        int current = CurrentTaskIndex();
        int doneCount = 0;
        for (int i = 0; i < instantiatedTaskObjects.Count && i < activeTaskKeys.Count; i++)
        {
            GameObject obj = instantiatedTaskObjects[i];
            if (obj == null) continue;

            bool done = GetTaskCompletedState(activeTaskKeys[i]);
            bool isCurrent = i == current;
            if (done) doneCount++;

            // Steps that cannot be started yet are not tappable (a disabled component also keeps the circle colour untouched)
            Button circleButton = obj.GetComponent<Button>();
            if (circleButton != null) circleButton.enabled = done || isCurrent;

            Image circle = obj.GetComponent<Image>();
            if (circle != null) circle.color = done ? DoneCircleColor : (isCurrent ? UiKit.GreenColor : UpcomingCircleColor);

            if (obj.transform.childCount > 0)
            {
                Image icon = obj.transform.GetChild(0).GetComponent<Image>();
                if (icon != null) icon.color = (done || isCurrent) ? Color.white : UpcomingIconColor;
            }

            Transform badge = obj.transform.Find("DoneBadge");
            if (badge != null) badge.gameObject.SetActive(done);
        }

        if (progressLabel != null)
            progressLabel.text = doneCount + " of " + activeTaskKeys.Count + " done";
    }

    // Small green disc with a white check at the top right of the circle (the same check as on the place cards)
    private static void AddDoneBadge(GameObject taskObj)
    {
        RectTransform root = UiKit.NewRect("DoneBadge", taskObj.transform);
        root.anchorMin = root.anchorMax = new Vector2(1f, 1f);
        root.pivot = new Vector2(0.5f, 0.5f);
        float radius = ((RectTransform)taskObj.transform).sizeDelta.x * 0.5f;
        float inset = radius * (1f - 0.7071f); // the point on the circle at 45 degrees, seen from the corner of its square
        root.anchoredPosition = new Vector2(-inset, -inset);
        root.sizeDelta = new Vector2(DoneBadgeSize, DoneBadgeSize);

        Image disc = UiKit.CenteredImage("Disc", root, UiSprites.Disc(), UiKit.GreenColor, DoneBadgeSize);
        UiKit.CenteredImage("Check", root, UiSprites.Check(), Color.white, DoneBadgeSize * 0.62f);
        UiKit.AddCardShadow(disc.gameObject);
        foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false; // the circle stays tappable
    }

    // "Open in Maps": small white pill next to the first step (replaces the round blue compass button)
    private void AddMapsChip(GameObject taskObj)
    {
        TMP_FontAsset font = nameText != null ? nameText.font : null;
        const float height = 116f;

        RectTransform chip = UiKit.NewRect("MapsChip", taskObj.transform);
        chip.anchorMin = chip.anchorMax = new Vector2(1f, 0.5f);
        chip.pivot = new Vector2(0f, 0.5f);
        chip.anchoredPosition = new Vector2(30f, 0f);
        chip.sizeDelta = new Vector2(0f, height);

        Image background = chip.gameObject.AddComponent<Image>();
        UiKit.MakeRounded(background);
        background.pixelsPerUnitMultiplier = 48f / (height / 2f); // pill
        background.color = Color.white;
        UiKit.AddCardShadow(chip.gameObject);

        HorizontalLayoutGroup layout = chip.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(52, 52, 0, 0);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = chip.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

        TextMeshProUGUI label = UiKit.NewText(font, "Text", chip, "Open in Maps", 54f, UiKit.TextColor, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;

        Button button = chip.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() =>
        {
            if (currentPlace != null && !string.IsNullOrEmpty(currentPlace.link))
                Application.OpenURL(currentPlace.link);
        });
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
                    // Own hand-drawn icon first: Resources/Icons/step-arrive.png, step-photo.png, step-quiz.png, step-reward.png
                    // (white drawing, transparent background). Not there yet -> the old icon.
                    Sprite iconSprite = Resources.Load<Sprite>("Icons/step-" + taskKey);
                    if (iconSprite == null) iconSprite = Resources.Load<Sprite>("Icons/" + iconName);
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

        // Check badge (shown for done steps) and the Maps chip at the first step
        AddDoneBadge(taskObj);
        if (taskKey == "arrive") AddMapsChip(taskObj);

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

                    // Darken the page behind the bubble (like behind the chest): fades in, is removed together with the popup
                    Color dimBase = PopUpManager.ViewerBackgroundColor;
                    Image popupDim = UiKit.NewImage("PopupDim", canvasTransform, null, new Color(dimBase.r, dimBase.g, dimBase.b, 0f));
                    UiKit.Stretch(popupDim.rectTransform, 0f, 0f, 0f, 0f);
                    popupDim.raycastTarget = false;
                    popupDim.transform.SetAsLastSibling();
                    StartCoroutine(UiTween.Run(0.3f, t => popupDim.color = new Color(dimBase.r, dimBase.g, dimBase.b, PopupDimAlpha * t), popupDim));

                    GameObject popupObj = Instantiate(taskPopUpPrefab, canvasTransform);
                    popupObj.AddComponent<DestroyWithPopup>().other = popupDim.gameObject;
                    RectTransform popupRect = popupObj.GetComponent<RectTransform>();
                    if (popupRect != null)
                    {
                        popupRect.anchorMin = new Vector2(0.5f, 0.5f);
                        popupRect.anchorMax = new Vector2(0.5f, 0.5f);
                        popupRect.pivot = new Vector2(0.5f, 0.5f);
                        popupRect.sizeDelta = new Vector2(PopupWidth, PopupHeight);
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
                        popupText.alignment = TextAlignmentOptions.Center; // centred in the free area above the button = equal gap top and bottom
                        popupText.margin = Vector4.zero; // the prefab title box was shifted 35px to the right
                        popupText.fontStyle = FontStyles.Bold;
                        RectTransform baseTitleRect = popupText.rectTransform;
                        baseTitleRect.anchorMin = new Vector2(0f, 1f);
                        baseTitleRect.anchorMax = new Vector2(1f, 1f);
                        baseTitleRect.pivot = new Vector2(0.5f, 1f);
                        baseTitleRect.sizeDelta = new Vector2(-60f, PopupHeight - 40f - PopupButtonHeight);
                        baseTitleRect.anchoredPosition = Vector2.zero;

                        // The reward text is long: let it shrink to fit the button instead of overflowing
                        if (taskKey == "reward")
                        {
                            // The title box of the prefab fills the whole bubble, so the 2nd line ran under the green
                            // "(click to complete)" button. Limit it to the free area above that button.
                            RectTransform titleRect = popupText.rectTransform;
                            titleRect.anchorMin = new Vector2(0f, 1f);
                            titleRect.anchorMax = new Vector2(1f, 1f);
                            titleRect.pivot = new Vector2(0.5f, 1f);
                            titleRect.sizeDelta = new Vector2(-60f, PopupHeight - 40f - PopupButtonHeight);
                            titleRect.anchoredPosition = Vector2.zero; // same centred box as the other steps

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
                        if (btnText != null)
                        {
                            btnText.text = currentCompleted ? "Completed" : "Complete";
                        }

                        Image btnImage = null;
                        foreach (Transform child in popupObj.transform) {
                            Image img = child.GetComponent<Image>();
                            if (img != null) {
                                btnImage = img;
                                break;
                            }
                        }
                        if (btnImage != null && currentCompleted) // completed: grey button
                        {
                            btnImage.color = CompletedButtonColor;
                        }

                        // Same look as the shop "Buy" button: rounded, bold light text, soft shadow, below the text with space
                        if (btnImage != null && popupButton.transform != popupObj.transform)
                        {
                            UiKit.MakeRounded(btnImage);
                            UiKit.AddCardShadow(btnImage.gameObject);
                            RectTransform btnRect = btnImage.rectTransform;
                            btnRect.anchorMin = new Vector2(0f, 0f);
                            btnRect.anchorMax = new Vector2(1f, 0f);
                            btnRect.pivot = new Vector2(0.5f, 0f);
                            btnRect.sizeDelta = new Vector2(-80f, PopupButtonHeight);
                            btnRect.anchoredPosition = new Vector2(0f, 40f);
                        }
                        if (btnText != null)
                        {
                            btnText.fontSize = 46f;
                            btnText.enableAutoSizing = false;
                            btnText.fontStyle = FontStyles.Bold;
                            btnText.color = UiKit.CardColor;
                            btnText.alignment = TextAlignmentOptions.Center;
                            btnText.margin = Vector4.zero;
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
                                    List<QuizQuestion> quizQuestions = currentPlace.tasks.quiz.questions;

                                    ClosePopup(popupObj);

                                    CheckQuizTask(quizQuestions, quizPassed =>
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
                                btnText.text = "Completed";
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

        // Route was reset and played again: the rewards were already paid out the first time
        if (currentPlace.rewardsClaimed)
        {
            ShowToast("You already received the rewards for this route.");
            if (GoBackAfterQuestComplete) data.GoBack();
            return;
        }
        // (rewardsClaimed is set when the reward is really paid out, see PayOutReward - not already here)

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
            PayOutReward(data, rewardString);
            return;
        }

        TMP_FontAsset font = nameText != null ? nameText.font : null;
        string placeName = currentPlace != null ? currentPlace.name : "";

        QuestCompleteScreen.Show(canvas.rootCanvas.transform, font, placeName, levelBefore, xpBefore, xp, result,
            () => PayOutReward(data, rewardString),   // chest opens -> reward (and the stamp popups)
            () =>                                   // everything seen -> back to the place list
            {
                if (GoBackAfterQuestComplete && DataManager.Instance != null) DataManager.Instance.GoBack();
            });
    }

    // The reward (stamps, gold ...) is paid out - ONLY NOW the route counts as "rewards received".
    private void PayOutReward(DataManager data, string rewardString)
    {
        data.ClaimReward(rewardString, "Reward for " + currentPlace.name);
        currentPlace.rewardsClaimed = true;
        data.SaveData();
    }

    // Confirmed in the reset window: all steps open again; stamps, XP and rewards stay. Reloads the page.
    private void ResetRoute()
    {
        if (currentPlace == null || currentPlace.tasks == null || DataManager.Instance == null) return;

        if (currentPlace.tasks.arrive != null) currentPlace.tasks.arrive.completed = false;
        if (currentPlace.tasks.photo != null) currentPlace.tasks.photo.completed = false;
        if (currentPlace.tasks.quiz != null) currentPlace.tasks.quiz.completed = false;
        if (currentPlace.tasks.reward != null) currentPlace.tasks.reward.completed = false;
        DataManager.Instance.SaveData();

        CloseActivePopup();
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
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
        float savedScrollY = contentRect.anchoredPosition.y; // measured from the top below, then back here (no jump)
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

        float separationViewport = Mathf.Max(0f, taskBottomY - PopupGap - popupTopY);

        Vector3 separationWorld =
            viewportRect.TransformVector(new Vector3(0f, separationViewport, 0f));
        Vector3 canvasLocalOffset = canvasRect.InverseTransformVector(separationWorld);
        float popupOffset = Mathf.Abs(canvasLocalOffset.y);

        // Move TaskPopUpPrefab upwards (north) by the calculated pixel offset
        popupRect.anchoredPosition = new Vector2(0f, popupOffset);

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        Canvas.ForceUpdateCanvases();

        // back to where the page was: it scrolls smoothly afterwards (ScrollToAlignTaskAndPopupNextFrame)
        contentRect.anchoredPosition = new Vector2(contentRect.anchoredPosition.x, savedScrollY);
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
        float savedScrollY = contentRect.anchoredPosition.y; // measured from the top below, then back here (no jump)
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
        float popupDimension = PopupHeight;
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

        // back to where the page was (the measuring above needed the top): the next coroutine scrolls smoothly
        contentRect.anchoredPosition = new Vector2(contentRect.anchoredPosition.x, savedScrollY);
    }

    private const float ScrollDuration = 0.45f;
    private const float PopupWidth = 900f;
    private const float PopupButtonHeight = 130f;
    private const float PopupDimAlpha = 0.5f;  // how dark the page gets behind the bubble
    private const float PopupHeight = 360f;   // was 250: more room between the text and the button
    private const float PopupGap = 40f;       // space between the step circle and the bubble
    private static readonly Color CompletedButtonColor = BoarTrail.DoneGrey; // grey "Completed" button (one grey for everything done)

    private IEnumerator SmoothScroll(ScrollRect scrollRect, float target)
    {
        scrollRect.StopMovement();
        float start = scrollRect.verticalNormalizedPosition;
        for (float time = 0f; time < ScrollDuration; time += Time.unscaledDeltaTime)
        {
            if (scrollRect == null) yield break;
            scrollRect.verticalNormalizedPosition = Mathf.Lerp(start, target, Mathf.SmoothStep(0f, 1f, time / ScrollDuration));
            yield return null;
        }
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = target;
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

        float requiredMovement = popupTopY + PopupGap - taskBottomY;

        Bounds contentBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(
            viewportRect, contentRect);
        float maxScroll = Mathf.Max(0f, contentBounds.size.y - viewportRect.rect.height);

        if (maxScroll <= 0.01f)
        {
            yield break;
        }

        float targetNormalized = scrollRect.verticalNormalizedPosition -
                                 (requiredMovement / maxScroll);
        yield return SmoothScroll(scrollRect, Mathf.Clamp01(targetNormalized)); // glide instead of jumping

        Canvas.ForceUpdateCanvases();
        yield return null;

        taskRect.GetWorldCorners(taskCorners);
        taskBottomY = float.MaxValue;
        foreach (var corner in taskCorners)
        {
            float localY = viewportRect.InverseTransformPoint(corner).y;
            if (localY < taskBottomY) taskBottomY = localY;
        }

        float correction = popupTopY + PopupGap - taskBottomY;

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

    private void CheckQuizTask(List<QuizQuestion> questions, System.Action<bool> onComplete)
    {
        Debug.Log("Checking Quiz Task condition...");

        if (questions == null || questions.Count == 0 || questions.Exists(q => q.answers == null || q.answers.Count < 2))
        {
            Debug.LogError("PlaceStartManager: The quiz needs at least one question with at least 2 answers.");
            onComplete?.Invoke(false);
            return;
        }

        if (PopUpManager.Instance == null)
        {
            Debug.LogError("PlaceStartManager: PopUpManager.Instance was not found in the scene.");
            onComplete?.Invoke(false);
            return;
        }

        PopUpManager.Instance.OpenQuizPopUp(questions, onComplete);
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

    // Called after every change of a step: the colours depend on ALL steps (the current one moves on), so everything is refreshed
    private void UpdateCircleColor(GameObject taskObj, bool isCompleted)
    {
        RefreshTaskStates();

        RefreshTrails(true); // a step was just completed: the way to the next one becomes visible (does nothing while the page is being built)
    }
}

// Removes a second object (the dark background) when the popup it belongs to is destroyed.
public class DestroyWithPopup : MonoBehaviour
{
    public GameObject other;
    private void OnDestroy() { if (other != null) Destroy(other); }
}

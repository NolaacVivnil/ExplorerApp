using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;

public class PopUpManager : MonoBehaviour
{
    public static PopUpManager Instance { get; private set; }

    [Header("Prefab References")]
    [Tooltip("The main reward popup container prefab.")]
    [SerializeField] private GameObject PopUpPrefab;

    [Tooltip("The stamp prefab that goes inside the reward popup.")]
    [SerializeField] private GameObject stampPrefab;

    [Tooltip("The photo prefab (RawImage or Image) that ShowPhoto() animates inside the popup.")]
    [SerializeField] private GameObject photoPrefab;

    [Tooltip("The quiz popup prefab shown by OpenQuizPopUp().")]
    [SerializeField] private GameObject quizPopUpPrefab;

    [Tooltip("The photo review popup prefab shown by OpenPhotoPopUp().")]
    [SerializeField] private GameObject photoPopUpPrefab;

    [Tooltip("Selectable stamp entry (Button + Image) listed in the photo popup.")]
    [SerializeField] private GameObject stampSelectorPrefab;

    [Tooltip("Roll dragged down to apply a stamp to the photo. Anchors (0.5, 0.5), pivot (0.5, 0).")]
    [SerializeField] private GameObject stampRollPrefab;

    [Header("Photo Settings")]
    [Tooltip("Maximum dimension used when loading the captured photo, before cropping to 1080x1920.")]
    [SerializeField, Min(1920)] private int photoLoadMaxSize = 2560;

    [Header("UI Settings")]
    [Tooltip("Optional: Default Canvas fallback. If left empty, it will automatically search for any active Canvas in the current scene.")]
    [SerializeField] private Canvas defaultCanvas;

    private enum PopupType
    {
        StampReward, // StampPopUp()
        ShowStamp,   // ShowStamp()
        ShowPhoto    // ShowPhoto()
    }

    // Queue structure to hold pending popup requests.
    // Only the fields that apply to the request's type are set.
    private struct PopupRequest
    {
        public PopupType type;
        public string colorHex;  // StampReward, ShowStamp
        public string path;      // StampReward, ShowStamp: sprite name under Resources/Stamps/
        public string placeId;   // ShowPhoto
        public string photoPath; // ShowPhoto: full path of the jpg

        public static PopupRequest StampReward(string colorHex, string path)
        {
            return new PopupRequest { type = PopupType.StampReward, colorHex = colorHex, path = path };
        }

        public static PopupRequest Stamp(string colorHex, string path)
        {
            return new PopupRequest { type = PopupType.ShowStamp, colorHex = colorHex, path = path };
        }

        public static PopupRequest Photo(string placeId, string photoPath)
        {
            return new PopupRequest { type = PopupType.ShowPhoto, placeId = placeId, photoPath = photoPath };
        }
    }

    private Queue<PopupRequest> popupQueue = new Queue<PopupRequest>();
    private bool isShowingPopup = false;

    /// <summary>True while a popup is open or more popups are waiting in the queue.</summary>
    public bool IsBusy { get { return isShowingPopup || popupQueue.Count > 0; } }
    private GameObject activeQuizPopUp;

    private const int PhotoWidth = 1080;
    private const int PhotoHeight = 1920;
    private const int StampPhotoSize = 300;
    private const int PhotoJpegQuality = 95;
    // Dark overlay behind stamps/photos. Public, so the shop uses exactly the same one when a chest is opened.
    public static readonly Color ViewerBackgroundColor = new Color32(0x14, 0x11, 0x0F, 0xEF);
    private static readonly Color SelectedStampColor = new Color32(0x7F, 0x7F, 0x7F, 0x7F);

    private sealed class StampChoice
    {
        public readonly string Color;
        public readonly string Path;

        public StampChoice(string color, string path)
        {
            Color = color;
            Path = path;
        }
    }

    // Photo popup state.
    private GameObject activePhotoPopUp;
    private RawImage activePhotoImage;
    private Button activePhotoSubmitButton;
    private Action<bool> activePhotoOnComplete;
    private Texture2D activePhotoTexture;
    private string activePhotoPlaceName;
    private StampChoice selectedStamp;
    private StampChoice placedStamp;
    private Image placedStampImage;
    private Vector2 placedStampCenter; // In photo pixels.
    private bool placedStampRotated; // True if the placed stamp is upside down.
    private bool isStampPlaced;      // True once the stamp has been fully rolled on.
    private GameObject activeStampRoll;
    private RectTransform activeStampMask; // Crops the stamp while it is being rolled on.
    private Button activePhotoRotateButton;
    private bool isTakingPhoto;

    /// <summary>
    /// Absolute path of the most recently submitted photo. On Android this is in the
    /// app's private internal files directory. Read this after onComplete(true).
    /// </summary>
    public string LastSubmittedPhotoPath { get; private set; }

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
        EnqueuePopup(PopupRequest.StampReward(colorHex, path));
    }

    private void EnqueuePopup(PopupRequest request)
    {
        popupQueue.Enqueue(request);

        // If a popup is currently active, the running queue will pick this request up.
        if (!isShowingPopup)
        {
            isShowingPopup = true;
            StartCoroutine(ProcessPopupQueue());
        }
    }

    // Shows queued popups one at a time. A request that fails does not block the ones behind it.
    private IEnumerator ProcessPopupQueue()
    {
        while (popupQueue.Count > 0)
        {
            yield return StartCoroutine(ShowPopupRoutine(popupQueue.Dequeue()));
        }

        if (rewardDim != null) Destroy(rewardDim); // last stamp is closed: remove the shared overlay
        isShowingPopup = false;
    }

    private IEnumerator ShowPopupRoutine(PopupRequest request)
    {
        bool isPhoto = request.type == PopupType.ShowPhoto;
        GameObject contentPrefab = isPhoto ? photoPrefab : stampPrefab;

        if (PopUpPrefab == null || contentPrefab == null)
        {
            Debug.LogError("PopUpManager: Missing PopUpPrefab or " +
                (isPhoto ? "photoPrefab" : "stampPrefab") + " reference!");
            yield break;
        }

        // Dynamically find a Canvas in the current scene every time a popup is shown
        Canvas targetCanvas = GetTargetCanvas();
        if (targetCanvas == null)
        {
            Debug.LogError("PopUpManager: No active Canvas found in the current scene! Popups require a Canvas to render correctly.");
            yield break;
        }

        // Load the photo first, so no empty popup appears if the file cannot be read.
        Texture2D photoTexture = null;
        if (isPhoto)
        {
            photoTexture = LoadPhotoTexture(request.photoPath);
            if (photoTexture == null)
                yield break;
        }

        GameObject PopUp = Instantiate(PopUpPrefab, targetCanvas.transform, false);

        // Style the popup before adding the content, so the "Text" search only sees the popup's own children.
        if (request.type != PopupType.StampReward)
        {
            ApplyViewerBackground(PopUp);
            SetPopupText(PopUp.transform, isPhoto ? GetPlaceName(request.placeId) : string.Empty);
        }

        if (isPhoto)
        {
            Transform shareButtonTransform = PopUp.transform.Find("ShareButton");
            if (shareButtonTransform != null)
            {
                shareButtonTransform.gameObject.SetActive(true);
                Button shareButton = shareButtonTransform.GetComponent<Button>();
                if (shareButton != null)
                {
                    shareButton.onClick.AddListener(() => TriggerAndroidShare(request.photoPath));
                }
            }
        }

        GameObject content = Instantiate(contentPrefab, PopUp.transform, false);
        content.transform.SetAsFirstSibling();

        RectTransform contentRect = content.GetComponent<RectTransform>();
        if (contentRect != null)
        {
            contentRect.anchorMin = new Vector2(0.5f, 0.5f);
            contentRect.anchorMax = new Vector2(0.5f, 0.5f);
            contentRect.anchoredPosition = Vector2.zero;
        }

        Sprite photoSprite = null; // Created only if photoPrefab uses an Image.
        if (isPhoto)
            photoSprite = ApplyPhoto(content, photoTexture);
        else
            ApplyStampAppearance(content, request.colorHex, request.path);

        Transform clickTransform = PopUp.transform.Find("Click");
        if (clickTransform != null)
        {
            clickTransform.gameObject.SetActive(false);
        }
        else
        {
            Debug.LogWarning("PopUpManager: Child named 'Click' not found inside RewardPopUpPrefab.");
        }

        Button rewardButton = PopUp.GetComponent<Button>();
        if (rewardButton != null)
        {
            rewardButton.onClick.AddListener(() =>
            {
                if (PopUp != null)
                {
                    Destroy(PopUp);
                }
            });
        }
        else
        {
            Debug.LogWarning("PopUpManager: RewardPopUpPrefab is missing a Button component.");
        }

        if (request.type == PopupType.StampReward)
        {
            // New stamp: the same page as after opening a chest in the shop
            // (dark overlay, "Congrats!" on top, golden light, same stamp reveal, same buttons).
            yield return StartCoroutine(PlayStampRewardPage(PopUp, content, request));
        }
        else if (request.type == PopupType.ShowStamp)
        {
            // Stamp in the album: the same stamp animation as the reward page, just without the light
            yield return StartCoroutine(StampReveal.Play(content.transform, content.GetComponent<Image>(), StampReveal.SpawnScale));
            if (clickTransform != null) clickTransform.gameObject.SetActive(true);
        }
        else
        {
            // Photo viewer keeps its own animation.
            yield return StartCoroutine(AnimateStampSequence(content.transform, clickTransform));
        }

        while (PopUp != null)
        {
            yield return null;
        }

        // Runtime-created textures and sprites are not freed with the GameObject.
        if (photoSprite != null)
            Destroy(photoSprite);
        if (photoTexture != null)
            Destroy(photoTexture);
    }

    // The "new stamp" page for a quest reward. Looks and moves like the chest page in the shop:
    //  - the old background image is replaced by the dark overlay (same as behind a stamp in the album)
    //  - "Congrats! / You got a new stamp!" pops up at the top (replaces "NEW STAMP UNLOCKED!")
    //  - a golden light shines behind the stamp and pulses while the stamp swells
    //  - the stamp rests where it rests in the shop, then the two buttons appear where they are in the shop
    private IEnumerator PlayStampRewardPage(GameObject popUp, GameObject content, PopupRequest request)
    {
        Canvas.ForceUpdateCanvases();
        RectTransform popRect = (RectTransform)popUp.transform;
        RectTransform stampRect = content.GetComponent<RectTransform>();
        float screenHeight = popRect.rect.height;

        // While the stamp is still appearing a tap must not close the popup (the popup itself is a button).
        // Otherwise a player who keeps tapping (e.g. on the chest before) skips the whole reveal. ShowRewardButtons turns it on again.
        Button popUpButton = popUp.GetComponent<Button>();
        if (popUpButton != null) popUpButton.interactable = false;

        // 1. Stamp at the same place as on the shop page
        stampRect.anchoredPosition = new Vector2(0f, RewardLayout.StampCenterY(screenHeight) - screenHeight * 0.5f);

        // 2. Dark overlay instead of the old background image (fades in)
        // The dark overlay is NOT part of the single popup: it lives behind the whole chain of stamps, fades in only once
        // and stays until the last stamp is closed. So it cannot flash bright between two stamps.
        Image background = popUp.GetComponent<Image>();
        if (background != null)
        {
            background.sprite = null;
            background.color = new Color(0f, 0f, 0f, 0f); // invisible, but still catches taps outside the buttons
        }
        EnsureRewardDim(popUp);

        // 3. Golden light behind the stamp (drawn below the stamp, above the overlay)
        GameObject lightObject = new GameObject("Light", typeof(RectTransform), typeof(Image));
        lightObject.layer = LayerMask.NameToLayer("UI");
        RectTransform lightRect = lightObject.GetComponent<RectTransform>();
        lightRect.SetParent(popUp.transform, false);
        lightRect.anchorMin = lightRect.anchorMax = new Vector2(0.5f, 0.5f);
        lightRect.sizeDelta = new Vector2(RewardLayout.LightSize, RewardLayout.LightSize);
        lightRect.anchoredPosition = stampRect.anchoredPosition;
        Image light = lightObject.GetComponent<Image>();
        light.sprite = UiSprites.Glow();
        light.raycastTarget = false;
        Color lightColor = RewardLayout.LightColor;
        light.color = new Color(lightColor.r, lightColor.g, lightColor.b, 0f);
        lightObject.transform.SetAsFirstSibling();

        // The light reads the REAL stamp size every frame, so its peak is exactly the stamp's peak:
        // 0 while the stamp is small/final, 1 at the biggest swell (same idea as binding a UI value to a state in Compose).
        // Phase 1 (stamp grows to its peak): the light spreads from small to full size and gets brighter.
        // Phase 2 (stamp settles): the light keeps its full size and only calms down to the resting brightness.
        // The light comes FIRST: it starts spreading right away, the stamp only appears LightLead seconds later.
        // (Like in other loot boxes: light first, then the reward.) The timeline of the light covers lead + stamp reveal.
        const float StartLightScale = 0.25f;
        float lead = RewardLayout.LightLead;
        float total = lead + StampReveal.Duration;
        float peakAbs = lead + StampReveal.PeakTimeFor(StampReveal.SpawnScale) * StampReveal.Duration; // moment the stamp is biggest, in seconds
        content.SetActive(false); // hidden until the light has built up

        StartCoroutine(UiTween.Run(total, t =>
        {
            float seconds = t * total;
            // 0 -> 1 exactly when the stamp is biggest, then stays 1 (the light never shrinks)
            float spread = Mathf.Clamp01(seconds / peakAbs);
            float size = Mathf.Lerp(StartLightScale, 1f, UiTween.SmoothStep(spread));

            float alpha;
            if (seconds <= peakAbs)
            {
                alpha = UiTween.SmoothStep(spread); // brighter while spreading
            }
            else
            {
                float after = Mathf.Clamp01((seconds - peakAbs) / (total - peakAbs));
                alpha = Mathf.Lerp(1f, RewardLayout.LightRestAlpha, UiTween.SmoothStep(after)); // calm down to resting brightness
            }
            light.color = new Color(lightColor.r, lightColor.g, lightColor.b, alpha);
            lightRect.localScale = Vector3.one * size;
        }, lightObject));

        yield return new WaitForSeconds(lead);
        if (popUp == null) yield break;
        content.SetActive(true);

        // 4. "Congrats!" instead of "NEW STAMP UNLOCKED!" (appears together with the stamp)
        StartCoroutine(PopCongratsTitle(popUp));

        // 5. Same stamp reveal as the chest
        yield return StartCoroutine(StampReveal.Play(content.transform, content.GetComponent<Image>(), StampReveal.SpawnScale));

        if (popUp != null)
        {
            ShowRewardButtons(popUp, request, RewardLayout.ButtonsMargin(screenHeight, stampRect.rect.height));
        }
    }

    private GameObject rewardDim; // shared dark overlay behind a chain of stamp reward popups

    // Creates the shared overlay right behind the given popup (only if it does not exist yet) and fades it in.
    private void EnsureRewardDim(GameObject popUp)
    {
        if (rewardDim != null) return; // a previous stamp of this chain already made it: stay dark, no new fade

        rewardDim = new GameObject("RewardDim", typeof(RectTransform), typeof(Image));
        rewardDim.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = rewardDim.GetComponent<RectTransform>();
        rect.SetParent(popUp.transform.parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.SetSiblingIndex(popUp.transform.GetSiblingIndex()); // directly below the popup

        Image image = rewardDim.GetComponent<Image>();
        image.raycastTarget = false;
        Color dim = ViewerBackgroundColor;
        image.color = new Color(dim.r, dim.g, dim.b, 0f);
        StartCoroutine(UiTween.Run(0.35f, t => image.color = new Color(dim.r, dim.g, dim.b, dim.a * t), rewardDim));
    }

    // Replaces the popup's title with the two-line "Congrats!" text of the shop page; it grows in with a little spring.
    private IEnumerator PopCongratsTitle(GameObject popUp)
    {
        Transform textTransform = FindDescendant(popUp.transform, "Text");
        TMP_Text title = textTransform != null ? textTransform.GetComponentInChildren<TMP_Text>(true) : null;
        if (title == null)
        {
            Debug.LogWarning("PopUpManager: No child named 'Text' with a TMP component found in PopUpPrefab.");
            yield break;
        }

        title.enableAutoSizing = false;
        title.fontSize = 72f;
        title.alignment = TextAlignmentOptions.Center;
        title.text = "<b>Congrats!</b>\n<size=60%>You got a new stamp!</size>";

        // Same spot as in the shop: below the header area, centred in its own box so it grows out of its middle
        RectTransform r = title.rectTransform;
        r.anchorMin = new Vector2(0f, 1f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(-80f, RewardLayout.CongratsHeight);
        r.anchoredPosition = new Vector2(0f, -(RewardLayout.HeaderHeight + RewardLayout.CongratsTop + RewardLayout.CongratsHeight * 0.5f));
        r.localScale = Vector3.one * 0.6f;

        Color textColor = RewardLayout.TextColor;
        title.color = new Color(textColor.r, textColor.g, textColor.b, 0f);

        yield return StartCoroutine(UiTween.Run(0.45f, t =>
        {
            r.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, UiTween.EaseOutBack(t));
            title.color = new Color(textColor.r, textColor.g, textColor.b, Mathf.Clamp01(t * 4f));
        }, title));
        if (title == null) yield break; // popup was closed meanwhile: UiTween stops quietly, so nothing may be touched after it
        r.localScale = Vector3.one;
    }

    // Buttons under a new stamp: "See in album" (opens the album on this stamp) and "Continue" (closes the popup).
    // Tapping outside the buttons still closes the popup, because the popup itself is a Button.
    private void ShowRewardButtons(GameObject popUp, PopupRequest request, float bottomMargin)
    {
        // Reuse the popup's own font, so the buttons look like the rest of the popup.
        TMP_Text anyText = popUp.GetComponentInChildren<TMP_Text>(true);
        TMP_FontAsset font = anyText != null ? anyText.font : null;

        string colorHex = request.colorHex;
        string path = request.path;

        Action closePopup = () =>
        {
            if (popUp != null)
            {
                Destroy(popUp);
            }
        };

        // More stamps from the same reward are queued behind this one: only offer "Next" here.
        // "See in album" shows up on the last stamp, so the player is not pulled away from the rest.
        bool moreStampsFollow = popupQueue.Count > 0;

        RectTransform buttons;
        if (moreStampsFollow)
        {
            // A single button sits where the red "See in album" button would be (the block is shorter, so lift it)
            buttons = RewardButtons.Create(popUp.transform, font, "Next", closePopup, null, null,
                bottomMargin + RewardButtons.TotalHeight - RewardButtons.PrimaryButtonHeight);
        }
        else
        {
            buttons = RewardButtons.Create(
                popUp.transform, font,
                "See in album",
                () =>
                {
                    if (DataManager.Instance != null)
                    {
                        DataManager.Instance.OpenAlbumOnStamp(colorHex, path);
                    }
                },
                "Continue", closePopup,
                bottomMargin);
        }

        StartCoroutine(RewardButtons.PopIn(buttons));

        // Reveal is over: tapping next to the buttons closes the popup again
        Button popUpButton = popUp.GetComponent<Button>();
        if (popUpButton != null) popUpButton.interactable = true;
    }

    /// <summary>
    /// Shows a saved photo with the name of its place. photoPath is the full path of the jpg.
    /// </summary>
    public void ShowPhoto(string placeid, string photoPath)
    {
        EnqueuePopup(PopupRequest.Photo(placeid, photoPath));
    }

    /// <summary>
    /// Shows a stamp on a dimmed background, without any text.
    /// </summary>
    public void ShowStamp(string colorHex, string path)
    {
        EnqueuePopup(PopupRequest.Stamp(colorHex, path));
    }

    private void ApplyStampAppearance(GameObject stamp, string colorHex, string path)
    {
        Image stampImage = stamp.GetComponent<Image>();
        if (stampImage != null && ColorUtility.TryParseHtmlString("#" + colorHex, out Color newColor))
        {
            stampImage.color = newColor;
        }
        else
        {
            Debug.LogWarning("PopUpManager: Invalid HTML color string or missing Image component on StampPrefab.");
        }

        if (stampImage != null)
        {
            Sprite loadedSprite = Resources.Load<Sprite>("Stamps/" + path);
            if (loadedSprite != null)
            {
                stampImage.sprite = loadedSprite;
            }
            else
            {
                Debug.LogWarning("PopUpManager: Failed to load sprite at Resources path: Stamps/" + path);
            }
        }
    }

    // Removes the popup's background sprite and replaces it with a half transparent color.
    private static void ApplyViewerBackground(GameObject popUp)
    {
        Image background = popUp.GetComponent<Image>();
        if (background == null)
        {
            Debug.LogWarning("PopUpManager: PopUpPrefab is missing an Image component.");
            return;
        }

        background.sprite = null;
        background.color = ViewerBackgroundColor;
    }

    private static void SetPopupText(Transform popUp, string value)
    {
        Transform textTransform = FindDescendant(popUp, "Text");
        TMP_Text text = textTransform != null ? textTransform.GetComponentInChildren<TMP_Text>(true) : null;
        if (text == null)
        {
            Debug.LogWarning("PopUpManager: No child named 'Text' with a TMP component found in PopUpPrefab.");
            return;
        }

        text.text = value;
    }

    // Breadth-first search, so the shallowest match wins.
    private static Transform FindDescendant(Transform root, string name)
    {
        Queue<Transform> pending = new Queue<Transform>();
        pending.Enqueue(root);

        while (pending.Count > 0)
        {
            foreach (Transform child in pending.Dequeue())
            {
                if (child.name == name)
                    return child;

                pending.Enqueue(child);
            }
        }

        return null;
    }

    private static string GetPlaceName(string placeId)
    {
        if (DataManager.Instance == null)
        {
            Debug.LogError("PopUpManager: DataManager.Instance is missing.");
            return string.Empty;
        }

        foreach (var place in DataManager.Instance.placeDatabase.places)
        {
            if (place.id == placeId)
                return place.name;
        }

        Debug.LogWarning("PopUpManager: No place found with id: " + placeId);
        return string.Empty;
    }

    // Returns null if the file is missing or cannot be decoded.
    private Texture2D LoadPhotoTexture(string photoPath)
    {
        Texture2D texture = null;
        try
        {
            byte[] bytes = File.ReadAllBytes(photoPath);
            texture = new Texture2D(2, 2, TextureFormat.RGB24, false);

            // LoadImage resizes the texture. The pixels are never read back, so mark it non-readable.
            if (!texture.LoadImage(bytes, true))
                throw new IOException("Could not decode image.");

            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }
        catch (Exception exception)
        {
            Debug.LogError("PopUpManager: Failed to load photo at '" + photoPath + "'. " + exception);
            ShowToast("Could not load the photo");

            if (texture != null)
                Destroy(texture);
            return null;
        }
    }

    // Assigns the photo to photoPrefab. Returns the sprite if one had to be created, otherwise null.
    private static Sprite ApplyPhoto(GameObject photo, Texture2D texture)
    {
        RawImage rawImage = photo.GetComponentInChildren<RawImage>(true);
        if (rawImage != null)
        {
            rawImage.texture = texture;
            rawImage.uvRect = new Rect(0f, 0f, 1f, 1f);
            FitPhotoToAspectRatio(rawImage, (float)texture.width / texture.height);
            return null;
        }

        Image image = photo.GetComponent<Image>();
        if (image == null)
        {
            Debug.LogError("PopUpManager: photoPrefab requires a RawImage or Image component.");
            return null;
        }

        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        image.sprite = sprite;
        image.preserveAspect = true;
        return sprite;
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

    /// <summary>
    /// Takes a photo, converts it to an upright-framed 1080x1920 image and shows it in
    /// PhotoPopUpPrefab, where the user can optionally place one stamp on it by tapping the photo
    /// and dragging StampRollPrefab down. A partly rolled stamp is not saved or consumed.
    /// On submit, the result is saved as placeName + ".jpg" in the app's private directory.
    /// onComplete receives true after a successful save, or false if the capture is
    /// cancelled or the popup cannot be opened.
    /// </summary>
    public void OpenPhotoPopUp(string placeName, Action<bool> onComplete)
    {
        if (isTakingPhoto || activePhotoPopUp != null)
        {
            Debug.LogWarning("PopUpManager: A photo popup/capture is already active.");
            onComplete?.Invoke(false);
            return;
        }

        // Clears leftovers if a previous popup was destroyed externally (e.g. by a scene change).
        ResetPhotoState();

        // Validate before opening the camera, so the user never takes a photo that cannot be saved.
        if (string.IsNullOrWhiteSpace(placeName) || placeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            Debug.LogError("PopUpManager: placeName is empty or not a valid file name: '" + placeName + "'");
            onComplete?.Invoke(false);
            return;
        }

        if (photoPopUpPrefab == null || stampSelectorPrefab == null || stampPrefab == null ||
            stampRollPrefab == null)
        {
            Debug.LogError("PopUpManager: Assign photoPopUpPrefab, stampSelectorPrefab, stampPrefab " +
                "and stampRollPrefab in the Inspector.");
            onComplete?.Invoke(false);
            return;
        }

        if (DataManager.Instance == null)
        {
            Debug.LogError("PopUpManager: DataManager.Instance is missing.");
            onComplete?.Invoke(false);
            return;
        }

        if (GetTargetCanvas() == null)
        {
            Debug.LogError("PopUpManager: No active Canvas found. PhotoPopUpPrefab requires a Canvas.");
            onComplete?.Invoke(false);
            return;
        }

        if (!NativeCamera.DeviceHasCamera())
        {
            Debug.LogError("PopUpManager: This device does not have a camera.");
            onComplete?.Invoke(false);
            return;
        }

        if (NativeCamera.IsCameraBusy())
        {
            ShowToast("The camera is already in use");
            onComplete?.Invoke(false);
            return;
        }

        activePhotoPlaceName = placeName;
        activePhotoOnComplete = onComplete;
        isTakingPhoto = true;

        try
        {
            NativeCamera.TakePicture(OnPhotoCaptured, photoLoadMaxSize);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            ShowToast("Could not open the camera");
            CompletePhotoFlow(false);
        }
    }

    private void OnPhotoCaptured(string imagePath)
    {
        isTakingPhoto = false;

        // Null/empty means the user cancelled or permission was not granted.
        if (string.IsNullOrEmpty(imagePath))
        {
            CompletePhotoFlow(false);
            return;
        }

        Texture2D source = null;
        try
        {
            // NativeCamera applies the EXIF orientation while loading.
            // The texture must stay readable so that its pixels can be processed.
            source = NativeCamera.LoadImageAtPath(imagePath, photoLoadMaxSize,
                markTextureNonReadable: false, generateMipmaps: false);

            if (source == null)
                throw new IOException("NativeCamera could not load image: " + imagePath);

            activePhotoTexture = CreatePortraitPhoto(source);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            ShowToast("Could not load the captured photo");
            CompletePhotoFlow(false);
            return;
        }
        finally
        {
            if (source != null)
                Destroy(source);
        }

        CreatePhotoPopup();
    }

    /// <summary>
    /// Rotates landscape images by 90 degrees, center-crops to 9:16 and resamples to 1080x1920.
    /// </summary>
    private static Texture2D CreatePortraitPhoto(Texture2D source)
    {
        int sourceWidth = source.width;
        int sourceHeight = source.height;
        Color32[] sourcePixels = source.GetPixels32();

        bool rotate = sourceWidth > sourceHeight;
        float width = rotate ? sourceHeight : sourceWidth;
        float height = rotate ? sourceWidth : sourceHeight;

        // Largest centered 9:16 area of the (rotated) image.
        float targetAspect = (float)PhotoWidth / PhotoHeight;
        float cropWidth = width;
        float cropHeight = height;
        if (width / height > targetAspect)
            cropWidth = height * targetAspect;
        else
            cropHeight = width / targetAspect;

        float cropX = (width - cropWidth) * 0.5f;
        float cropY = (height - cropHeight) * 0.5f;

        Color32[] result = new Color32[PhotoWidth * PhotoHeight];
        for (int y = 0; y < PhotoHeight; y++)
        {
            float v = cropY + (y + 0.5f) * cropHeight / PhotoHeight;
            for (int x = 0; x < PhotoWidth; x++)
            {
                float u = cropX + (x + 0.5f) * cropWidth / PhotoWidth;

                // Pixel rows run bottom to top. This mapping rotates 90 degrees clockwise.
                float sampleX = rotate ? sourceWidth - v : u;
                float sampleY = rotate ? u : v;

                result[y * PhotoWidth + x] =
                    SampleBilinear(sourcePixels, sourceWidth, sourceHeight, sampleX, sampleY);
            }
        }

        Texture2D photo = new Texture2D(PhotoWidth, PhotoHeight, TextureFormat.RGB24, false);
        photo.wrapMode = TextureWrapMode.Clamp;
        photo.SetPixels32(result);
        photo.Apply();
        return photo;
    }

    // x and y are continuous pixel coordinates: the center of the first pixel is at 0.5.
    private static Color32 SampleBilinear(Color32[] pixels, int width, int height, float x, float y)
    {
        x = Mathf.Clamp(x - 0.5f, 0f, width - 1);
        y = Mathf.Clamp(y - 0.5f, 0f, height - 1);

        int x0 = (int)x;
        int y0 = (int)y;
        int x1 = Mathf.Min(x0 + 1, width - 1);
        int y1 = Mathf.Min(y0 + 1, height - 1);
        float tx = x - x0;
        float ty = y - y0;

        Color32 bottom = Color32.Lerp(pixels[y0 * width + x0], pixels[y0 * width + x1], tx);
        Color32 top = Color32.Lerp(pixels[y1 * width + x0], pixels[y1 * width + x1], tx);
        return Color32.Lerp(bottom, top, ty);
    }

    private void CreatePhotoPopup()
    {
        Canvas targetCanvas = GetTargetCanvas();
        if (targetCanvas == null)
        {
            Debug.LogError("PopUpManager: No active Canvas found when displaying the captured photo.");
            CompletePhotoFlow(false);
            return;
        }

        activePhotoPopUp = Instantiate(photoPopUpPrefab, targetCanvas.transform, false);
        Transform root = activePhotoPopUp.transform;

        Transform photoTransform = root.Find("Photo");
        Transform submitTransform = root.Find("SubmitButton");
        Transform backTransform = root.Find("BackButton");
        Transform rotateTransform = root.Find("RotateButton");
        Transform content = root.Find("Scroll View/Viewport/Content");

        activePhotoImage = photoTransform != null ? photoTransform.GetComponent<RawImage>() : null;
        activePhotoSubmitButton = submitTransform != null ? submitTransform.GetComponent<Button>() : null;
        Button backButton = backTransform != null ? backTransform.GetComponent<Button>() : null;
        Button rotateButton = rotateTransform != null ? rotateTransform.GetComponent<Button>() : null;

        if (activePhotoImage == null || activePhotoSubmitButton == null || backButton == null ||
            rotateButton == null || content == null)
        {
            Debug.LogError("PopUpManager: PhotoPopUpPrefab must contain Photo (RawImage), SubmitButton, " +
                "BackButton and RotateButton (all with Button components), and Scroll View/Viewport/Content.");
            CompletePhotoFlow(false);
            return;
        }

        activePhotoRotateButton = rotateButton;

        activePhotoImage.texture = activePhotoTexture;
        activePhotoImage.uvRect = new Rect(0f, 0f, 1f, 1f);
        activePhotoImage.color = Color.white;
        activePhotoImage.raycastTarget = true;
        FitPhotoToAspectRatio(activePhotoImage, (float)PhotoWidth / PhotoHeight);

        // Clip a stamp placed near an edge, so the preview matches the saved image.
        if (activePhotoImage.GetComponent<RectMask2D>() == null)
            activePhotoImage.gameObject.AddComponent<RectMask2D>();

        EventTrigger trigger = activePhotoImage.GetComponent<EventTrigger>();
        if (trigger == null)
            trigger = activePhotoImage.gameObject.AddComponent<EventTrigger>();

        EventTrigger.Entry clickEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        clickEntry.callback.AddListener(data => OnPhotoClicked((PointerEventData)data));
        trigger.triggers.Add(clickEntry);

        PopulateStampSelectors(content);

        activePhotoSubmitButton.onClick.AddListener(SubmitPhoto);
        backButton.onClick.AddListener(() => CompletePhotoFlow(false));
        rotateButton.onClick.AddListener(RotatePhoto180);
    }

    // Shrinks Photo to the largest rectangle of the given aspect inside its designed area, to avoid stretching.
    private static void FitPhotoToAspectRatio(RawImage photo, float aspect)
    {
        AspectRatioFitter fitter = photo.GetComponent<AspectRatioFitter>();
        if (fitter != null)
        {
            fitter.aspectRatio = aspect;
            return;
        }

        Canvas.ForceUpdateCanvases();
        RectTransform rectTransform = photo.rectTransform;
        Vector2 size = rectTransform.rect.size;
        if (size.x <= 0f || size.y <= 0f)
            return;

        if (size.x / size.y > aspect)
            rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.y * aspect);
        else
            rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.x / aspect);
    }

    private void PopulateStampSelectors(Transform content)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            // Destroy() is deferred, so detach now to remove the child from the layout immediately.
            GameObject child = content.GetChild(i).gameObject;
            child.SetActive(false);
            child.transform.SetParent(null, false);
            Destroy(child);
        }

        List<Image> selectorImages = new List<Image>();

        foreach (var stamp in DataManager.Instance.inventory.stamps)
        {
            // Copy the values so they stay valid even if DataManager modifies the inventory.
            StampChoice choice = new StampChoice(stamp.color, stamp.path);

            for (int i = 0; i < stamp.amount; i++)
            {
                GameObject selector = Instantiate(stampSelectorPrefab, content, false);
                Button button = selector.GetComponent<Button>();
                Image background = selector.GetComponent<Image>();

                if (button == null || background == null)
                {
                    Debug.LogError("PopUpManager: StampSelectorPrefab requires Button and Image components.");
                    Destroy(selector);
                    return;
                }

                RectTransform stampRect = CreateStampImage(choice, selector.transform).rectTransform;
                stampRect.anchorMin = stampRect.anchorMax = stampRect.pivot = new Vector2(0.5f, 0.5f);
                stampRect.anchoredPosition = Vector2.zero;
                stampRect.sizeDelta = new Vector2(StampPhotoSize, StampPhotoSize);

                // No Button tint, so the Image shows exactly the colors set here.
                button.transition = Selectable.Transition.None;
                background.color = Color.clear;
                selectorImages.Add(background);

                button.onClick.AddListener(() =>
                {
                    foreach (Image image in selectorImages)
                        image.color = Color.clear;

                    background.color = SelectedStampColor;
                    selectedStamp = choice;
                    RemovePlacedStamp();
                });
            }
        }
    }

    // Instantiates StampPrefab with the stamp's color and sprite.
    // Without photoCenter, the caller sets its layout. With photoCenter (in photo pixels), parent must be
    // the photo's RectTransform: the stamp starts hidden at that position and StampRollPrefab is shown
    // to roll it on. Returns null if the roll cannot be set up.
    private Image CreateStampImage(StampChoice choice, Transform parent, Vector2? photoCenter = null)
    {
        GameObject stampObject = Instantiate(stampPrefab, parent, false);
        stampObject.transform.localScale = Vector3.one;

        Image image = stampObject.GetComponent<Image>();
        if (image == null)
        {
            Debug.LogError("PopUpManager: StampPrefab is missing an Image component.");
            image = stampObject.AddComponent<Image>();
        }

        // Also accept colors stored without '#', which is the format StampPopUp() receives.
        if (ColorUtility.TryParseHtmlString(choice.Color, out Color parsedColor) ||
            ColorUtility.TryParseHtmlString("#" + choice.Color, out parsedColor))
            image.color = parsedColor;
        else
            Debug.LogWarning("PopUpManager: Invalid stamp color: " + choice.Color);

        Sprite sprite = Resources.Load<Sprite>("Stamps/" + choice.Path);
        if (sprite != null)
            image.sprite = sprite;
        else
            Debug.LogWarning("PopUpManager: Failed to load sprite at Resources path: Stamps/" + choice.Path);

        // Clicks go to the selector button or the photo underneath.
        image.raycastTarget = false;

        if (photoCenter.HasValue && !BeginStampRoll(image, (RectTransform)parent, photoCenter.Value))
        {
            Destroy(stampObject);
            return null;
        }

        return image;
    }

    // Hides the stamp behind a zero-height mask and places StampRollPrefab on the stamp's top edge.
    // Dragging the roll down reveals the stamp from the top by the distance the roll has travelled.
    private bool BeginStampRoll(Image stampImage, RectTransform photoRect, Vector2 center)
    {
        // The roll is a child of the popup root, so the photo's RectMask2D does not clip it.
        RectTransform rollParent = activePhotoPopUp.transform as RectTransform;
        GameObject roll = rollParent != null ? Instantiate(stampRollPrefab, rollParent, false) : null;
        RectTransform rollRect = roll != null ? roll.transform as RectTransform : null;
        if (rollRect == null)
        {
            Debug.LogError("PopUpManager: PhotoPopUpPrefab and StampRollPrefab require a RectTransform.");
            if (roll != null)
                Destroy(roll);
            return false;
        }

        if (!Array.Exists(roll.GetComponentsInChildren<Graphic>(), graphic => graphic.raycastTarget))
        {
            Debug.LogError("PopUpManager: StampRollPrefab needs a Graphic with Raycast Target enabled to be dragged.");
            Destroy(roll);
            return false;
        }

        // Stamp top and bottom centers, converted to the roll parent's local space.
        Vector2 halfHeight = new Vector2(0f, StampPhotoSize * 0.5f);
        Vector2 top = PhotoPixelToLocal(photoRect, center + halfHeight, rollParent);
        Vector2 bottom = PhotoPixelToLocal(photoRect, center - halfHeight, rollParent);
        float travel = top.y - bottom.y;

        // With anchors at 0.5, anchoredPosition is measured from the center of the parent's rect.
        Vector2 startPosition = top - rollParent.rect.center;
        rollRect.anchoredPosition = startPosition;
        rollRect.SetAsLastSibling();

        // The mask covers only the revealed part of the stamp.
        GameObject maskObject = new GameObject("StampReveal", typeof(RectTransform), typeof(RectMask2D));
        RectTransform maskRect = (RectTransform)maskObject.transform;
        maskRect.SetParent(photoRect, false);
        SetRevealArea(maskRect, center, 0f);

        // The stamp keeps its full size and hangs from the mask's top edge, so growing the mask
        // uncovers it without stretching it.
        RectTransform stampRect = stampImage.rectTransform;
        stampRect.SetParent(maskRect, false);
        stampRect.anchorMin = stampRect.anchorMax = stampRect.pivot = new Vector2(0.5f, 1f);
        stampRect.anchoredPosition = Vector2.zero;
        stampRect.sizeDelta = new Vector2(
            photoRect.rect.width * StampPhotoSize / PhotoWidth,
            photoRect.rect.height * StampPhotoSize / PhotoHeight);

        activeStampRoll = roll;
        activeStampMask = maskRect;
        if (activePhotoRotateButton != null)
            activePhotoRotateButton.interactable = false;

        float progress = 0f;
        float grabProgress = 0f;
        float grabY = 0f;
        int? grabPointerId = null;

        EventTrigger trigger = roll.GetComponent<EventTrigger>();
        if (trigger == null)
            trigger = roll.AddComponent<EventTrigger>();

        AddTrigger(trigger, EventTriggerType.PointerDown, eventData =>
        {
            if (grabPointerId.HasValue || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rollParent, eventData.position, eventData.pressEventCamera, out Vector2 point))
                return;

            grabPointerId = eventData.pointerId;
            grabY = point.y;
            grabProgress = progress; // Lets the user lift the finger and continue later.
        });

        AddTrigger(trigger, EventTriggerType.PointerUp, eventData =>
        {
            if (grabPointerId == eventData.pointerId)
                grabPointerId = null;
        });

        AddTrigger(trigger, EventTriggerType.Drag, eventData =>
        {
            if (activeStampRoll != roll || grabPointerId != eventData.pointerId ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rollParent, eventData.position, eventData.pressEventCamera, out Vector2 point))
                return;

            // The roll moves only downwards: dragging back up does not hide the stamp again.
            progress = Mathf.Max(progress, Mathf.Clamp01(grabProgress + (grabY - point.y) / travel));
            rollRect.anchoredPosition = startPosition + Vector2.down * (travel * progress);
            SetRevealArea(maskRect, center, progress);

            if (progress >= 1f)
                CompleteStampRoll();
        });

        return true;
    }

    private static void AddTrigger(EventTrigger trigger, EventTriggerType type, Action<PointerEventData> action)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(data => action((PointerEventData)data));
        trigger.triggers.Add(entry);
    }

    // Converts a position in photo pixels (origin at the bottom left) to the target's local space.
    private static Vector2 PhotoPixelToLocal(RectTransform photoRect, Vector2 pixel, RectTransform target)
    {
        Rect rect = photoRect.rect;
        Vector3 photoLocal = new Vector3(
            rect.xMin + pixel.x / PhotoWidth * rect.width,
            rect.yMin + pixel.y / PhotoHeight * rect.height);
        return target.InverseTransformPoint(photoRect.TransformPoint(photoLocal));
    }

    // Anchors relative to the photo give a 300x300 photo-pixel area at any displayed size.
    private static void SetStampArea(RectTransform rectTransform, Vector2 center)
    {
        SetRevealArea(rectTransform, center, 1f);
    }

    // Covers the top part of the stamp's area. visibleFraction ranges from 0 (nothing) to 1 (whole stamp).
    private static void SetRevealArea(RectTransform rectTransform, Vector2 center, float visibleFraction)
    {
        Vector2 photoSize = new Vector2(PhotoWidth, PhotoHeight);
        Vector2 halfSize = Vector2.one * (StampPhotoSize * 0.5f);
        Vector2 min = center - halfSize;
        Vector2 max = center + halfSize;
        min.y = max.y - StampPhotoSize * visibleFraction;

        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMin = min / photoSize;
        rectTransform.anchorMax = max / photoSize;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }

    // Moves the fully revealed stamp back onto the photo and marks it as placed.
    private void CompleteStampRoll()
    {
        RectTransform stampRect = placedStampImage.rectTransform;
        stampRect.SetParent(activePhotoImage.rectTransform, false);
        SetStampArea(stampRect, placedStampCenter);
        isStampPlaced = true;
        EndStampRoll();
    }

    // Destroys the roll and the reveal mask, if any.
    private void EndStampRoll()
    {
        if (activeStampRoll != null)
        {
            activeStampRoll.SetActive(false);
            Destroy(activeStampRoll);
        }

        if (activeStampMask != null)
        {
            activeStampMask.gameObject.SetActive(false);
            Destroy(activeStampMask.gameObject);
        }

        activeStampRoll = null;
        activeStampMask = null;
        if (activePhotoRotateButton != null)
            activePhotoRotateButton.interactable = true;
    }

    private void OnPhotoClicked(PointerEventData eventData)
    {
        if (selectedStamp == null || activePhotoImage == null)
            return;

        RectTransform photoRect = activePhotoImage.rectTransform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                photoRect, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
            return;

        Rect rect = photoRect.rect;
        if (!rect.Contains(localPoint))
            return;

        // Clicked position in photo pixels (origin at the bottom left).
        placedStampCenter = new Vector2(
            (localPoint.x - rect.xMin) / rect.width * PhotoWidth,
            (localPoint.y - rect.yMin) / rect.height * PhotoHeight);

        // Only one stamp can be on the photo, so clicking again moves it (and it must be rolled on again).
        RemovePlacedStamp();
        placedStampImage = CreateStampImage(selectedStamp, photoRect, placedStampCenter);
        if (placedStampImage != null)
            placedStamp = selectedStamp;
    }

    // Rotates the photo and any placed stamp as one composition.
    private void RotatePhoto180()
    {
        // The button is disabled during a roll; this also covers other callers.
        if (activePhotoPopUp == null || activePhotoTexture == null || activePhotoImage == null ||
            activeStampRoll != null)
            return;

        Color32[] pixels = activePhotoTexture.GetPixels32();
        int halfLength = pixels.Length / 2;
        for (int i = 0; i < halfLength; i++)
        {
            int opposite = pixels.Length - 1 - i;
            Color32 temp = pixels[i];
            pixels[i] = pixels[opposite];
            pixels[opposite] = temp;
        }

        activePhotoTexture.SetPixels32(pixels);
        activePhotoTexture.Apply();
        activePhotoImage.texture = activePhotoTexture;

        if (placedStamp != null)
        {
            placedStampCenter = new Vector2(
                PhotoWidth - placedStampCenter.x,
                PhotoHeight - placedStampCenter.y);

            if (placedStampImage != null)
            {
                RectTransform stampRect = placedStampImage.rectTransform;
                SetStampArea(stampRect, placedStampCenter);
                stampRect.Rotate(0f, 0f, 180f);
                placedStampRotated = !placedStampRotated;
            }
        }
    }

    private void RemovePlacedStamp()
    {
        EndStampRoll();

        if (placedStampImage != null)
        {
            placedStampImage.gameObject.SetActive(false);
            Destroy(placedStampImage.gameObject);
        }

        placedStampImage = null;
        placedStamp = null;
        placedStampRotated = false;
        isStampPlaced = false;
    }

    private void SubmitPhoto()
    {
        if (activePhotoPopUp == null || activePhotoTexture == null)
            return;

        activePhotoSubmitButton.interactable = false;

        // Only a fully rolled-on stamp that has a sprite counts as added.
        StampChoice addedStamp = null;
        Texture2D output = null;
        try
        {
            Color32[] pixels = activePhotoTexture.GetPixels32();
            if (isStampPlaced && placedStamp != null && placedStampImage != null && placedStampImage.sprite != null)
            {
                DrawStamp(pixels, placedStampImage, placedStampCenter, placedStampRotated);
                addedStamp = placedStamp;
            }

            output = new Texture2D(PhotoWidth, PhotoHeight, TextureFormat.RGB24, false);
            output.SetPixels32(pixels);
            output.Apply();

            string directory = GetAppPrivateDirectory();
            Directory.CreateDirectory(directory);
            string destinationPath = Path.Combine(directory, activePhotoPlaceName + ".jpg");
            File.WriteAllBytes(destinationPath, output.EncodeToJPG(PhotoJpegQuality));

            LastSubmittedPhotoPath = destinationPath;
            Debug.Log("PopUpManager: Submitted photo saved to " + destinationPath);
        }
        catch (Exception exception)
        {
            Debug.LogError("PopUpManager: Failed to save submitted photo. " + exception);
            ShowToast("Could not save the photo. Please try again.");
            activePhotoSubmitButton.interactable = true;
            return;
        }
        finally
        {
            if (output != null)
                Destroy(output);
        }

        // The stamp is consumed only after the photo has been saved successfully.
        if (addedStamp != null)
            DataManager.Instance.RemoveStamp(addedStamp.Color, addedStamp.Path, 1);

        CompletePhotoFlow(true);
    }

    // Alpha-blends the tinted stamp sprite into the photo pixels, matching the on-screen preview.
    private static void DrawStamp(Color32[] photoPixels, Image stampImage, Vector2 center, bool rotate180)
    {
        Sprite sprite = stampImage.sprite;
        Rect fullRect = sprite.rect;                // Sprite size including trimmed transparent edges.
        Rect textureRect = sprite.textureRect;      // Region actually stored in the texture.
        Vector2 trimOffset = sprite.textureRectOffset;
        Color tint = stampImage.color;

        float drawWidth = StampPhotoSize;
        float drawHeight = StampPhotoSize;
        if (stampImage.preserveAspect)
        {
            float aspect = fullRect.width / fullRect.height;
            if (aspect > 1f)
                drawHeight = StampPhotoSize / aspect;
            else
                drawWidth = StampPhotoSize * aspect;
        }

        float left = center.x - drawWidth * 0.5f;
        float bottom = center.y - drawHeight * 0.5f;
        int minX = Mathf.Max(0, Mathf.FloorToInt(left));
        int maxX = Mathf.Min(PhotoWidth, Mathf.CeilToInt(left + drawWidth));
        int minY = Mathf.Max(0, Mathf.FloorToInt(bottom));
        int maxY = Mathf.Min(PhotoHeight, Mathf.CeilToInt(bottom + drawHeight));

        // Several samples per pixel keep large sprites smooth when scaled down.
        int samples = Mathf.Clamp(Mathf.CeilToInt(
            Mathf.Max(fullRect.width / drawWidth, fullRect.height / drawHeight)), 2, 4);

        Texture2D readable = CreateReadableCopy(sprite.texture);
        try
        {
            Color32[] stampPixels = readable.GetPixels32();

            for (int y = minY; y < maxY; y++)
            {
                for (int x = minX; x < maxX; x++)
                {
                    float red = 0f, green = 0f, blue = 0f, alpha = 0f;

                    for (int sy = 0; sy < samples; sy++)
                    {
                        float fy = (y + (sy + 0.5f) / samples - bottom) / drawHeight;
                        for (int sx = 0; sx < samples; sx++)
                        {
                            float fx = (x + (sx + 0.5f) / samples - left) / drawWidth;
                            if (fx < 0f || fx > 1f || fy < 0f || fy > 1f)
                                continue;

                            if (rotate180)
                            {
                                fx = 1f - fx;
                                fy = 1f - fy;
                            }

                            float localX = fx * fullRect.width - trimOffset.x;
                            float localY = fy * fullRect.height - trimOffset.y;
                            if (localX < 0f || localX > textureRect.width ||
                                localY < 0f || localY > textureRect.height)
                                continue;

                            Color texel = SampleBilinear(stampPixels, readable.width, readable.height,
                                textureRect.x + localX, textureRect.y + localY);

                            // Premultiplied sum, so transparent texels do not darken the edges.
                            red += texel.r * texel.a;
                            green += texel.g * texel.a;
                            blue += texel.b * texel.a;
                            alpha += texel.a;
                        }
                    }

                    if (alpha <= 0f)
                        continue;

                    float coverage = alpha / (samples * samples) * tint.a;
                    Color stampColor = new Color(
                        red / alpha * tint.r, green / alpha * tint.g, blue / alpha * tint.b, 1f);

                    int index = y * PhotoWidth + x;
                    photoPixels[index] = Color.Lerp(photoPixels[index], stampColor, coverage);
                }
            }
        }
        finally
        {
            Destroy(readable);
        }
    }

    // Sprite textures usually have Read/Write disabled, so copy through a RenderTexture.
    private static Texture2D CreateReadableCopy(Texture texture)
    {
        RenderTexture renderTexture = RenderTexture.GetTemporary(
            texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;
        try
        {
            Graphics.Blit(texture, renderTexture);
            RenderTexture.active = renderTexture;

            Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            copy.Apply();
            return copy;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(renderTexture);
        }
    }

    /// <summary>
    /// Android: use Context.getFilesDir(), the app's private internal storage.
    /// (Application.persistentDataPath is usually on external storage there.)
    /// Other platforms use persistentDataPath.
    /// </summary>
    private string GetAppPrivateDirectory()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using (AndroidJavaClass unityPlayerClass = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (AndroidJavaObject activity = unityPlayerClass.GetStatic<AndroidJavaObject>("currentActivity"))
        using (AndroidJavaObject filesDirectory = activity.Call<AndroidJavaObject>("getFilesDir"))
        {
            return filesDirectory.Call<string>("getAbsolutePath");
        }
#else
        return Application.persistentDataPath;
#endif
    }

    private void ResetPhotoState()
    {
        if (activePhotoTexture != null)
            Destroy(activePhotoTexture);

        activePhotoPopUp = null;
        activePhotoImage = null;
        activePhotoSubmitButton = null;
        activePhotoTexture = null;
        activePhotoOnComplete = null;
        activePhotoPlaceName = null;
        selectedStamp = null;
        placedStamp = null;
        placedStampImage = null;
        placedStampRotated = false;
        isStampPlaced = false;
        activeStampRoll = null;
        activeStampMask = null;
        activePhotoRotateButton = null;
        isTakingPhoto = false;
    }

    private void CompletePhotoFlow(bool result)
    {
        GameObject popupToDestroy = activePhotoPopUp;
        Action<bool> callback = activePhotoOnComplete;

        ResetPhotoState();

        // Destroy the popup before the callback, so the callback can safely open another one.
        if (popupToDestroy != null)
            Destroy(popupToDestroy);

        callback?.Invoke(result);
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

    private void TriggerAndroidShare(string photoPath)
    {
        if (string.IsNullOrEmpty(photoPath) || !File.Exists(photoPath))
        {
            Debug.LogError("Photo path is empty or file does not exist: " + photoPath);
            return;
        }

        // Only run the Android native share intent on Android devices
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            // 1. Get current Unity activity and context
            AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            AndroidJavaObject currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");

            // 2. Create the file object for the photo
            AndroidJavaObject fileObject = new AndroidJavaObject("java.io.File", photoPath);

            // 3. Get URI using FileProvider for Android 7.0+ (API 24+) security compliance
            AndroidJavaClass fileProviderClass = new AndroidJavaClass("androidx.core.content.FileProvider");
            string authority = currentActivity.Call<string>("getPackageName") + ".fileprovider";
            AndroidJavaObject fileUri = fileProviderClass.CallStatic<AndroidJavaObject>("getUriForFile", currentActivity, authority, fileObject);

            // 4. Create the ACTION_SEND Intent
            AndroidJavaObject intentObject = new AndroidJavaObject("android.content.Intent");
            intentObject.Call<AndroidJavaObject>("setAction", "android.intent.action.SEND");
            
            // 5. Put the image stream and MIME type into the intent
            intentObject.Call<AndroidJavaObject>("setType", "image/jpeg");
            intentObject.Call<AndroidJavaObject>("putExtra", "android.intent.extra.STREAM", fileUri);
            
            // 6. Grant read permission to receiving apps
            intentObject.Call<AndroidJavaObject>("addFlags", 1); // Intent.FLAG_GRANT_READ_URI_PERMISSION

            // 7. Wrap in a Chooser to display standard share sheet options
            AndroidJavaClass intentClass = new AndroidJavaClass("android.content.Intent");
            AndroidJavaObject chooserObject = intentClass.CallStatic<AndroidJavaObject>("createChooser", intentObject, "Share Photo");

            // 8. Start the activity
            currentActivity.Call("startActivity", chooserObject);
        }
        catch (System.Exception e)
        {
            Debug.LogError("Failed to open Android share sheet: " + e.Message);
        }
#else
        Debug.Log("Native sharing is only supported on Android devices. Path: " + photoPath);
#endif
    }
}
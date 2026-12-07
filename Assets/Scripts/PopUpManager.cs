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
        public string caption;   // ShowStamp: date + where the stamp came from

        public static PopupRequest StampReward(string colorHex, string path)
        {
            return new PopupRequest { type = PopupType.StampReward, colorHex = colorHex, path = path };
        }

        public static PopupRequest Stamp(string colorHex, string path, string caption)
        {
            return new PopupRequest { type = PopupType.ShowStamp, colorHex = colorHex, path = path, caption = caption };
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
    private float placedStampAngle;  // Counter-clockwise rotation of the placed stamp, in degrees.
    private Action<float> activeRollApply;  // Moves the running stamp roll to a progress between 0 and 1.
    private Func<float> activeRollProgress;
    private bool gesturePending;        // A finger is down on the photo with a stamp selected.
    private bool gestureRolling;        // The swipe has started and the stamp is rolling on.
    private Vector2 gestureStart;       // Where the finger went down (photo local space).
    private Vector2 gestureDirection;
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
            SetPopupText(PopUp.transform, isPhoto ? PhotoCaption(request) : (request.caption ?? string.Empty));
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
            yield return StartCoroutine(AnimateStampSequence(content.transform, null));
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
    public void ShowStamp(string colorHex, string path, string caption = "")
    {
        EnqueuePopup(PopupRequest.Stamp(colorHex, path, caption));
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

    // Text above a stamp in the album: the day it was collected, and where it came from underneath
    public static string StampCaption(long unixSeconds, string source)
    {
        string caption = "";
        if (unixSeconds > 0)
        {
            DateTime local = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime;
            caption = "<size=80%>" + local.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + "</size>";
        }
        if (!string.IsNullOrEmpty(source))
            caption += (caption.Length > 0 ? "\n" : "") + "<size=55%><alpha=#B0>" + source;
        return caption;
    }

    // Place name (smaller than before) with the day the photo was taken underneath, in a lighter tone
    private string PhotoCaption(PopupRequest request)
    {
        string caption = "<size=80%>" + GetPlaceName(request.placeId) + "</size>";
        try
        {
            if (!string.IsNullOrEmpty(request.photoPath) && File.Exists(request.photoPath))
            {
                DateTime taken = File.GetLastWriteTime(request.photoPath);
                caption += "\n<size=50%><alpha=#B0>" + taken.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        catch (Exception) { /* no date is fine */ }
        return caption;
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
    /// Opens the quiz page (built in code, see QuizScreen). The callback receives true when every question was answered right,
    /// false when the player left with the back button.
    /// </summary>
    public void OpenQuizPopUp(List<QuizQuestion> questions, Action<bool> onComplete)
    {
        if (activeQuizPopUp != null)
        {
            Debug.LogWarning("PopUpManager: A quiz popup is already open.");
            onComplete?.Invoke(false);
            return;
        }

        Canvas targetCanvas = GetTargetCanvas();
        if (targetCanvas == null || questions == null || questions.Count == 0)
        {
            Debug.LogError("PopUpManager: No canvas or no quiz questions.");
            onComplete?.Invoke(false);
            return;
        }

        TMP_Text anyText = quizPopUpPrefab != null ? quizPopUpPrefab.GetComponentInChildren<TMP_Text>(true) : null;
        TMP_FontAsset font = anyText != null ? anyText.font : null;

        activeQuizPopUp = QuizScreen.Show(targetCanvas.transform, font, this, questions, ok =>
        {
            activeQuizPopUp = null;
            onComplete?.Invoke(ok);
        }, ShowToast);
    }

    /// <summary>
    /// (Old version with the prefab.) Opens the quiz popup. The callback receives true when both answers are correct,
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

        // Stamp strip at the bottom: same colour as the bottom menu bar (instead of see-through white)
        Transform stripTransform = root.Find("Scroll View");
        Image stripImage = stripTransform != null ? stripTransform.GetComponent<Image>() : null;
        if (stripImage != null) { stripImage.enabled = true; stripImage.color = UiKit.CardColor; } // the Image in the prefab is disabled

        // Confirm button: a check mark instead of the word "OK"
        TMP_Text okText = submitTransform.GetComponentInChildren<TMP_Text>(true);
        if (okText != null) okText.gameObject.SetActive(false);
        Image check = UiKit.CenteredImage("Check", submitTransform, UiSprites.Check(), Color.white, 90f);
        check.raycastTarget = false;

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

        // Swipe on the photo: where the finger goes down is the stamp's center, the swipe direction rolls it on.
        AddTrigger(trigger, EventTriggerType.PointerDown, OnPhotoPointerDown);
        AddTrigger(trigger, EventTriggerType.Drag, OnPhotoDrag);
        AddTrigger(trigger, EventTriggerType.PointerUp, OnPhotoPointerUp);

        PopulateStampSelectors(content);

        activePhotoSubmitButton.onClick.AddListener(SubmitPhoto);
        backButton.onClick.AddListener(() => CompletePhotoFlow(false));
        rotateButton.onClick.AddListener(RotatePhoto180);

        bool stampExist = false;
        foreach (var stamp in DataManager.Instance.inventory.stamps)
        {
            if (stamp.amount > 0)
            {
                stampExist = true;
                break;
            }
        }
        if (TutorialManager.Instance != null && !stampExist)
        {
            TutorialManager.Instance.Tutorial("photo-ok");
        } 
        else if (TutorialManager.Instance != null && stampExist)
        {
            TutorialManager.Instance.Tutorial("photo+stamp");
        }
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
                    if (TutorialManager.Instance != null)
                    {
                        TutorialManager.Instance.Tutorial("put-stamp");
                    }
                });
            }
        }
    }

    // Instantiates StampPrefab with the stamp's color and sprite.
    // Without photoCenter, the caller sets its layout. With photoCenter (in photo pixels), parent must be
    // the photo's RectTransform: the stamp starts hidden at that position and StampRollPrefab is shown
    // to roll it on. Returns null if the roll cannot be set up.
    private Image CreateStampImage(StampChoice choice, Transform parent, Vector2? photoCenter = null, float angle = 0f)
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

        if (photoCenter.HasValue && !BeginStampRoll(image, (RectTransform)parent, photoCenter.Value, angle))
        {
            Destroy(stampObject);
            return null;
        }

        return image;
    }

    // Direction the roll travels for a stamp turned counter-clockwise by angle degrees.
    // At 0 degrees the roll goes down (the stamp's top edge leads).
    private static Vector2 RollDirection(float angle)
    {
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians));
    }

    // Rolls the stamp on along any direction. A rotated "frame" around the stamp's spot holds a Mask that grows from
    // the stamp's top edge (a stencil Mask, because RectMask2D cannot be rotated). StampRollPrefab sits on the leading edge.
    private bool BeginStampRoll(Image stampImage, RectTransform photoRect, Vector2 center, float angle)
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

        // The swipe happens on the photo, so the roll itself must not catch clicks. Its grey grab box is hidden.
        foreach (Graphic graphic in roll.GetComponentsInChildren<Graphic>())
            graphic.raycastTarget = false;
        Image grabArea = roll.GetComponent<Image>();
        if (grabArea != null) grabArea.color = Color.clear;

        // Leading edge: start and end of the roll in the roll parent's local space.
        Vector2 direction = RollDirection(angle);
        Vector2 halfStep = direction * (StampPhotoSize * 0.5f);
        Vector2 startLocal = PhotoPixelToLocal(photoRect, center - halfStep, rollParent);
        Vector2 endLocal = PhotoPixelToLocal(photoRect, center + halfStep, rollParent);

        // With anchors at 0.5, anchoredPosition is measured from the center of the parent's rect.
        Vector2 rollCenter = rollParent.rect.center;
        rollRect.localRotation = Quaternion.Euler(0f, 0f, angle);
        rollRect.anchoredPosition = startLocal - rollCenter;
        rollRect.SetAsLastSibling();

        Vector2 stampSize = new Vector2(
            photoRect.rect.width * StampPhotoSize / PhotoWidth,
            photoRect.rect.height * StampPhotoSize / PhotoHeight);

        // Frame: sits on the stamp's spot and is turned like the stamp, so "top" is the stamp's top edge.
        GameObject frameObject = new GameObject("StampReveal", typeof(RectTransform));
        RectTransform frameRect = (RectTransform)frameObject.transform;
        frameRect.SetParent(photoRect, false);
        frameRect.anchorMin = frameRect.anchorMax = center / new Vector2(PhotoWidth, PhotoHeight);
        frameRect.pivot = new Vector2(0.5f, 0.5f);
        frameRect.anchoredPosition = Vector2.zero;
        frameRect.sizeDelta = stampSize;
        frameRect.localRotation = Quaternion.Euler(0f, 0f, angle);

        // The mask covers only the revealed top part of the frame.
        GameObject maskObject = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
        RectTransform maskRect = (RectTransform)maskObject.transform;
        maskRect.SetParent(frameRect, false);
        maskObject.GetComponent<Image>().color = Color.white;
        maskObject.GetComponent<Mask>().showMaskGraphic = false;

        // The stamp keeps its full size and spot; only the mask around it grows.
        RectTransform stampRect = stampImage.rectTransform;
        stampRect.SetParent(maskRect, false);
        stampRect.anchorMin = stampRect.anchorMax = stampRect.pivot = new Vector2(0.5f, 0.5f);
        stampRect.sizeDelta = stampSize;
        stampRect.localRotation = Quaternion.identity;

        void SetFraction(float fraction)
        {
            maskRect.anchorMin = new Vector2(0f, 1f - fraction);
            maskRect.anchorMax = Vector2.one;
            maskRect.offsetMin = Vector2.zero;
            maskRect.offsetMax = Vector2.zero;
            // Keeps the stamp's center on the frame's center while the mask's center moves.
            stampRect.anchoredPosition = new Vector2(0f, stampSize.y * (fraction - 1f) * 0.5f);
        }
        SetFraction(0f);

        activeStampRoll = roll;
        activeStampMask = frameRect;
        if (activePhotoRotateButton != null)
            activePhotoRotateButton.interactable = false;

        float progress = 0f;
        void ApplyProgress(float value)
        {
            // The roll only moves forward: it never hides the stamp again.
            if (activeStampRoll != roll) return;
            progress = Mathf.Max(progress, Mathf.Clamp01(value));
            rollRect.anchoredPosition = Vector2.Lerp(startLocal, endLocal, progress) - rollCenter;
            SetFraction(progress);

            if (progress >= 1f)
                CompleteStampRoll();
        }

        activeRollApply = ApplyProgress;
        activeRollProgress = () => progress;
        return true;
    }

    private static void AddTrigger(EventTrigger trigger, EventTriggerType type, Action<PointerEventData> action)
    {
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(data => action((PointerEventData)data));
        trigger.triggers.Add(entry);
    }

    private const float StampRollDuration = 0.5f;

    // Finishes the roll on its own, e.g. after the finger was lifted before the end of the swipe.
    private IEnumerator AutoRollStamp(GameObject roll, Func<float> getProgress, Action<float> setProgress, Func<bool> isGrabbed)
    {
        while (roll != null && activeStampRoll == roll)
        {
            if (!isGrabbed())
                setProgress(getProgress() + Time.unscaledDeltaTime / StampRollDuration);
            yield return null;
        }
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
        Vector2 photoSize = new Vector2(PhotoWidth, PhotoHeight);
        Vector2 halfSize = Vector2.one * (StampPhotoSize * 0.5f);

        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMin = (center - halfSize) / photoSize;
        rectTransform.anchorMax = (center + halfSize) / photoSize;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }

    // Moves the fully revealed stamp back onto the photo and marks it as placed.
    private void CompleteStampRoll()
    {
        RectTransform stampRect = placedStampImage.rectTransform;
        stampRect.SetParent(activePhotoImage.rectTransform, false);
        SetStampArea(stampRect, placedStampCenter);
        stampRect.localRotation = Quaternion.Euler(0f, 0f, placedStampAngle);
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
        activeRollApply = null;
        activeRollProgress = null;
        if (activePhotoRotateButton != null)
            activePhotoRotateButton.interactable = true;
    }

    private bool TryGetPhotoPoint(PointerEventData eventData, out Vector2 point)
    {
        point = default;
        return activePhotoImage != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            activePhotoImage.rectTransform, eventData.position, eventData.pressEventCamera, out point);
    }

    private void OnPhotoPointerDown(PointerEventData eventData)
    {
        gesturePending = false;
        gestureRolling = false;
        if (selectedStamp == null || !TryGetPhotoPoint(eventData, out Vector2 point) ||
            !activePhotoImage.rectTransform.rect.Contains(point))
            return;

        gesturePending = true;
        gestureStart = point;
    }

    private void OnPhotoDrag(PointerEventData eventData)
    {
        if (!gesturePending || !TryGetPhotoPoint(eventData, out Vector2 point))
            return;

        Rect rect = activePhotoImage.rectTransform.rect;
        Vector2 delta = point - gestureStart;

        if (!gestureRolling)
        {
            // Wait for a clear swipe, then lock in its direction. The stamp is turned so that its top edge leads.
            if (delta.magnitude < rect.width * 0.05f)
                return;

            float angle = Mathf.Atan2(delta.x, -delta.y) * Mathf.Rad2Deg;
            placedStampCenter = new Vector2(
                (gestureStart.x - rect.xMin) / rect.width * PhotoWidth,
                (gestureStart.y - rect.yMin) / rect.height * PhotoHeight);

            // Only one stamp can be on the photo, so a new swipe replaces the old stamp.
            RemovePlacedStamp();
            placedStampAngle = Mathf.Repeat(angle, 360f);
            placedStampImage = CreateStampImage(selectedStamp, activePhotoImage.rectTransform, placedStampCenter, angle);
            if (placedStampImage == null)
            {
                gesturePending = false;
                return;
            }

            placedStamp = selectedStamp;
            gestureRolling = true;
            gestureDirection = RollDirection(angle);
        }

        // Swiping one stamp-length in the roll direction rolls the whole stamp on.
        float stampLength = StampPhotoSize * rect.width / PhotoWidth;
        activeRollApply?.Invoke(Vector2.Dot(point - gestureStart, gestureDirection) / stampLength);
    }

    private void OnPhotoPointerUp(PointerEventData eventData)
    {
        bool wasRolling = gestureRolling;
        gesturePending = false;
        gestureRolling = false;

        // Lifting the finger early lets the stamp finish rolling on by itself.
        if (wasRolling && activeStampRoll != null && activeRollApply != null)
            StartCoroutine(AutoRollStamp(activeStampRoll, activeRollProgress, activeRollApply, () => false));

        if (TutorialManager.Instance != null) {
            TutorialManager.Instance.Tutorial("photo-ok-2");
        }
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
                placedStampAngle = Mathf.Repeat(placedStampAngle + 180f, 360f);
                stampRect.localRotation = Quaternion.Euler(0f, 0f, placedStampAngle);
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
        placedStampAngle = 0f;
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
                DrawStamp(pixels, placedStampImage, placedStampCenter, placedStampAngle);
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
    // angle is the stamp's counter-clockwise rotation in degrees.
    private static void DrawStamp(Color32[] photoPixels, Image stampImage, Vector2 center, float angle)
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

        // A turned stamp can reach beyond its own box, so scan the circle around it.
        float reach = Mathf.Sqrt(drawWidth * drawWidth + drawHeight * drawHeight) * 0.5f;
        int minX = Mathf.Max(0, Mathf.FloorToInt(center.x - reach));
        int maxX = Mathf.Min(PhotoWidth, Mathf.CeilToInt(center.x + reach));
        int minY = Mathf.Max(0, Mathf.FloorToInt(center.y - reach));
        int maxY = Mathf.Min(PhotoHeight, Mathf.CeilToInt(center.y + reach));

        float cos = Mathf.Cos(angle * Mathf.Deg2Rad);
        float sin = Mathf.Sin(angle * Mathf.Deg2Rad);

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
                        float dy = y + (sy + 0.5f) / samples - center.y;
                        for (int sx = 0; sx < samples; sx++)
                        {
                            float dx = x + (sx + 0.5f) / samples - center.x;

                            // Undo the stamp's rotation to find the matching position in the unturned stamp.
                            float fx = (dx * cos + dy * sin) / drawWidth + 0.5f;
                            float fy = (-dx * sin + dy * cos) / drawHeight + 0.5f;
                            if (fx < 0f || fx > 1f || fy < 0f || fy > 1f)
                                continue;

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
        placedStampAngle = 0f;
        isStampPlaced = false;
        activeStampRoll = null;
        activeStampMask = null;
        activeRollApply = null;
        activeRollProgress = null;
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
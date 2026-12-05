using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public class AlbumPopulator : MonoBehaviour
{
    private const string PhotosState = "photos";
    private const string StampsState = "stamps";

    private static readonly Color ActiveButtonColor = new Color32(0x61, 0x8B, 0x25, 0xFF);
    private static readonly Color InactiveButtonColor = new Color32(0xFF, 0xFC, 0xF9, 0xFF);

    [Header("Navigation Buttons")]
    [SerializeField] private Button buttonPhotos;
    [SerializeField] private Button buttonStamps;

    [Header("Scroll Views")]
    [SerializeField] private GameObject scrollViewStamps;
    [SerializeField] private GameObject scrollViewPhotos;

    [Header("Prefabs")]
    [SerializeField] private GameObject stampPrefab;
    [SerializeField] private GameObject photoPrefab;

    private Transform stampsContent;
    private Transform photosContent;

    private string currentState = PhotosState;
    private bool stampsPopulated = false;
    private bool photosPopulated = false;

    private void Awake()
    {
        stampsContent = FindContent(scrollViewStamps);
        photosContent = FindContent(scrollViewPhotos);

        if (buttonPhotos != null)
            buttonPhotos.onClick.AddListener(ShowPhotos);

        if (buttonStamps != null)
            buttonStamps.onClick.AddListener(ShowStamps);
    }

    private void Start()
    {
        // Another scene (e.g. the shop) can ask the album to open on the stamps tab and show one stamp.
        string focusColor = null;
        string focusPath = null;
        bool openOnStamp = DataManager.Instance != null &&
            DataManager.Instance.ConsumeAlbumStampRequest(out focusColor, out focusPath);

        SetState(openOnStamp ? StampsState : PhotosState);

        if (openOnStamp)
            StartCoroutine(ScrollToAndRevealStamp(focusColor, focusPath));
    }

    // Remembers the last spawned object per stamp type, so we can find "the newest copy" again.
    private readonly Dictionary<string, GameObject> lastStampObjects = new Dictionary<string, GameObject>();

    private static string StampKey(string color, string path)
    {
        return color + "|" + path;
    }

    // Scrolls the stamps list to the given stamp and lets it pop in.
    private IEnumerator ScrollToAndRevealStamp(string color, string path)
    {
        if (!lastStampObjects.TryGetValue(StampKey(color, path), out GameObject target) || target == null)
            yield break;

        RectTransform targetRect = target.transform as RectTransform;
        ScrollRect scrollRect = scrollViewStamps != null ? scrollViewStamps.GetComponent<ScrollRect>() : null;

        // Hide it first, so it does not flash at full size before the pop-in.
        target.transform.localScale = Vector3.zero;

        // Wait one frame, so the grid layout has its final positions.
        yield return null;
        Canvas.ForceUpdateCanvases();

        if (scrollRect != null && scrollRect.content != null && scrollRect.viewport != null && targetRect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);

            // Move the content so the stamp ends up in the middle of the viewport (clamped to the list end).
            Vector2 targetInViewport = scrollRect.viewport.InverseTransformPoint(targetRect.TransformPoint(targetRect.rect.center));
            Vector2 content = scrollRect.content.anchoredPosition;
            content.y += scrollRect.viewport.rect.center.y - targetInViewport.y;

            scrollRect.StopMovement();
            scrollRect.content.anchoredPosition = content;
            scrollRect.verticalNormalizedPosition = Mathf.Clamp01(scrollRect.verticalNormalizedPosition);
        }

        // Short pause so the player sees the list first, then the stamp pops in.
        yield return new WaitForSeconds(0.25f);

        const float duration = 0.5f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (target == null)
                yield break;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration) - 1f;
            float scale = 1f + 2.70158f * t * t * t + 1.70158f * t * t; // ease out back (slight overshoot)
            target.transform.localScale = Vector3.one * scale;
            yield return null;
        }

        if (target != null)
            target.transform.localScale = Vector3.one;
    }

    private void OnDestroy()
    {
        if (buttonPhotos != null)
            buttonPhotos.onClick.RemoveListener(ShowPhotos);

        if (buttonStamps != null)
            buttonStamps.onClick.RemoveListener(ShowStamps);
    }

    public void ShowPhotos()
    {
        SetState(PhotosState);
    }

    public void ShowStamps()
    {
        SetState(StampsState);
    }

    private void SetState(string newState)
    {
        currentState = newState;

        if (scrollViewPhotos != null)
            scrollViewPhotos.SetActive(currentState == PhotosState);

        if (scrollViewStamps != null)
            scrollViewStamps.SetActive(currentState == StampsState);

        SetButtonColor(buttonPhotos, currentState == PhotosState);
        SetButtonColor(buttonStamps, currentState == StampsState);

        if (currentState == PhotosState)
            PopulatePhotos();
        else
            PopulateStamps();
    }

    private static void SetButtonColor(Button button, bool isActive)
    {
        if (button == null)
            return;

        Graphic target = button.targetGraphic;
        if (target != null)
            target.color = isActive ? ActiveButtonColor : InactiveButtonColor;
    }

    private static Transform FindContent(GameObject scrollView)
    {
        if (scrollView == null)
            return null;

        Transform viewport = scrollView.transform.Find("Viewport");
        if (viewport == null)
        {
            Debug.LogError($"AlbumPopulator: Viewport was not found under {scrollView.name}.");
            return null;
        }

        Transform content = viewport.Find("Content");
        if (content == null)
            Debug.LogError($"AlbumPopulator: Content was not found under {scrollView.name}/Viewport.");

        return content;
    }

    private void PopulateStamps()
    {
        if (stampsContent == null || stampPrefab == null)
        {
            Debug.LogError("AlbumPopulator: Stamps Content or Stamp Prefab is not assigned/found.");
            return;
        }

        if (DataManager.Instance == null || DataManager.Instance.inventory == null)
        {
            Debug.LogWarning("AlbumPopulator: DataManager or inventory was not found.");
            return;
        }

        var stamps = DataManager.Instance.inventory.stamps;
        bool hasStamps = false;

        if (stamps != null)
        {
            foreach (StampItem stampItem in stamps)
            {
                if (stampItem != null && stampItem.amount > 0)
                {
                    hasStamps = true;
                    break;
                }
            }
        }

        if (hasStamps && !stampsPopulated)
        {
            DestroyChildren(stampsContent);
            lastStampObjects.Clear();
            stampsPopulated = false;
        }

        if (!hasStamps || stampsPopulated)
            return;

        foreach (StampItem stampItem in stamps)
        {
            if (stampItem == null || stampItem.amount <= 0)
                continue;

            for (int i = 0; i < stampItem.amount; i++)
            {
                GameObject stampObject = Instantiate(stampPrefab, stampsContent);
                Image stampImage = stampObject.GetComponent<Image>();

                if (stampImage != null)
                {
                    if (ColorUtility.TryParseHtmlString(stampItem.color, out Color parsedColor) ||
                        ColorUtility.TryParseHtmlString("#" + stampItem.color, out parsedColor))
                    {
                        stampImage.color = parsedColor;
                    }
                    else
                    {
                        stampImage.color = Color.white;
                    }

                    if (!string.IsNullOrEmpty(stampItem.path))
                    {
                        Sprite stampSprite = Resources.Load<Sprite>("Stamps/" + stampItem.path);
                        if (stampSprite != null)
                            stampImage.sprite = stampSprite;
                        else
                            Debug.LogWarning($"AlbumPopulator: Stamp sprite not found at Resources/Stamps/{stampItem.path}.");
                    }
                }
                else
                {
                    Debug.LogWarning("AlbumPopulator: StampPrefab is missing an Image component.");
                }

                Button stampButton = GetOrAddButton(stampObject);
                string stampColor = stampItem.color;
                string stampPath = stampItem.path;
                lastStampObjects[StampKey(stampColor, stampPath)] = stampObject; // last copy wins = newest

                stampButton.onClick.AddListener(() =>
                    PopUpManager.Instance.ShowStamp(stampColor, stampPath));
            }
        }

        stampsPopulated = true;
    }

    private void PopulatePhotos()
    {
        if (photosContent == null || photoPrefab == null)
        {
            Debug.LogError("AlbumPopulator: Photos Content or Photo Prefab is not assigned/found.");
            return;
        }

        if (DataManager.Instance == null ||
            DataManager.Instance.placeDatabase == null ||
            DataManager.Instance.placeDatabase.places == null)
        {
            Debug.LogWarning("AlbumPopulator: DataManager or place database was not found.");
            return;
        }

        bool hasPhotos = false;
        foreach (var place in DataManager.Instance.placeDatabase.places)
        {
            if (place != null && place.tasks != null &&
                place.tasks.photo != null && place.tasks.photo.completed)
            {
                hasPhotos = true;
                break;
            }
        }

        if (hasPhotos && !photosPopulated)
        {
            DestroyChildren(photosContent);
            photosPopulated = false;
        }

        if (!hasPhotos || photosPopulated)
            return;

        string privateDirectory = GetAppPrivateDirectory();

        foreach (var place in DataManager.Instance.placeDatabase.places)
        {
            if (place == null || place.tasks == null ||
                place.tasks.photo == null || !place.tasks.photo.completed)
                continue;

            string photoPath = Path.Combine(privateDirectory, place.id + ".jpg");

            if (!File.Exists(photoPath))
            {
                Debug.LogWarning($"AlbumPopulator: Photo file was not found: {photoPath}");
                continue;
            }

            GameObject photoObject = Instantiate(photoPrefab, photosContent);
            Image photoImage = photoObject.GetComponent<Image>();

            if (photoImage == null)
                photoImage = photoObject.GetComponentInChildren<Image>();

            if (photoImage != null)
            {
                byte[] imageBytes = File.ReadAllBytes(photoPath);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);

                if (texture.LoadImage(imageBytes))
                {
                    photoImage.sprite = Sprite.Create(
                        texture,
                        new Rect(0, 0, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f));
                    photoImage.preserveAspect = true;
                }
                else
                {
                    Debug.LogWarning($"AlbumPopulator: Could not load photo image: {photoPath}");
                    Destroy(texture);
                }
            }
            else
            {
                Debug.LogWarning("AlbumPopulator: PhotoPrefab is missing an Image component.");
            }

            Button photoButton = GetOrAddButton(photoObject);
            string capturedPhotoPath = photoPath;

            photoButton.onClick.AddListener(() =>
                PopUpManager.Instance.ShowPhoto(place.id, capturedPhotoPath));
        }

        photosPopulated = true;
    }

    private static Button GetOrAddButton(GameObject target)
    {
        Button button = target.GetComponent<Button>();
        if (button == null)
            button = target.AddComponent<Button>();

        Graphic graphic = target.GetComponent<Graphic>();
        if (graphic == null)
            graphic = target.GetComponentInChildren<Graphic>();

        if (button.targetGraphic == null)
            button.targetGraphic = graphic;

        return button;
    }

    private static void DestroyChildren(Transform content)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
            Destroy(content.GetChild(i).gameObject);
    }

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
}

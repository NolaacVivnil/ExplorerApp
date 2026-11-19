using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Collections;

public class PopUpManager : MonoBehaviour
{
    public static PopUpManager Instance { get; private set; }

    [Header("Prefab References")]
    [Tooltip("The main reward popup container prefab.")]
    [SerializeField] private GameObject rewardPopUpPrefab;

    [Tooltip("The stamp prefab that goes inside the popup.")]
    [SerializeField] private GameObject stampPrefab;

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

    /// <summary>
    /// Queues or immediately displays a reward popup.
    /// </summary>
    /// <param name="colorHex">HTML color code without '#' (e.g., "FF0000")</param>
    /// <param name="path">Asset path inside Resources/Stamps/ folder</param>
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
}
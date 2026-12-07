using UnityEngine;
using UnityEngine.UI;
using System.IO;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using TMPro;

[System.Serializable]
public class TutorialSaveData
{
    public List<string> completedTutorials = new List<string>();
}

public class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }
    public enum ShapeType { Rectangle, Circle }

    [Header("Font Settings")]
    [SerializeField] private TMP_FontAsset tutorialFont;

    [Header("UI Settings")]
    [Tooltip("Optional: Default Canvas fallback. If left empty, it will automatically search for any active Canvas in the current scene.")]
    [SerializeField] private Canvas defaultCanvas;

    private GameObject activeTutorialOverlay;
    private TutorialSaveData saveData = new TutorialSaveData();
    private string saveFilePath;

    private void Awake()
    {
        // Implement Singleton pattern to keep this manager alive between scenes
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);

            // Define persistent storage file path for Android / cross-platform
            saveFilePath = Path.Combine(Application.persistentDataPath, "tutorial_progress.json");
            LoadProgress();

            Tutorial("home");
        }
        else
        {
            Destroy(gameObject);
            return;
        }
    }

    #region Persistent Storage Handling
    private void LoadProgress()
    {
        if (File.Exists(saveFilePath))
        {
            try
            {
                string json = File.ReadAllText(saveFilePath);
                saveData = JsonUtility.FromJson<TutorialSaveData>(json);
                if (saveData == null) saveData = new TutorialSaveData();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Failed to load tutorial progress: " + e.Message);
                saveData = new TutorialSaveData();
            }
        }
    }

    private void SaveProgress()
    {
        try
        {
            string json = JsonUtility.ToJson(saveData);
            File.WriteAllText(saveFilePath, json);
        }
        catch (System.Exception e)
        {
            Debug.LogError("Failed to save tutorial progress: " + e.Message);
        }
    }

    public bool HasTutorialBeenShown(string uniqueID)
    {
        return saveData.completedTutorials.Contains(uniqueID);
    }

    private void MarkTutorialShown(string uniqueID)
    {
        if (!HasTutorialBeenShown(uniqueID))
        {
            saveData.completedTutorials.Add(uniqueID);
            SaveProgress();
        }
    }
    #endregion

    public void Tutorial(string uniqueID)
    {
        // Skip if already shown in the past
        if (HasTutorialBeenShown(uniqueID))
        {
            return;
        }

        // Mark as shown so it won't trigger again
        MarkTutorialShown(uniqueID);

        // Hardcoded switch-case router for your tutorials
        switch (uniqueID)
        {
            case "home":
                // You can now pass an optional size argument at the end (e.g., 200f)
                ShowTutorial(new Vector2(700f, 525f), ShapeType.Circle, "", true, 450f);
                break;
            case "photo-ok":
                ShowTutorial(new Vector2(50f, 225f), ShapeType.Circle, "", true, 500f);
                break;
            case "photo-ok-2":
                ShowTutorial(new Vector2(50f, 225f), ShapeType.Circle, "", true, 500f);
                break;
            case "photo+stamp":
                ShowTutorial(new Vector2(400f, 225f), ShapeType.Circle, "", true, 500f);
                break;
            case "put-stamp":
                ShowTutorial(new Vector2(480f, 1300f), ShapeType.Rectangle, "", true, 300f);
                break;
            case "start":
                ShowTutorial(new Vector2(480f, 360f), ShapeType.Circle, "", true, 250f);
                break;
            default:
                Debug.LogWarning($"Tutorial ID '{uniqueID}' not found in switch-case.");
                break;
        }
    }

    // Added cutoutSize argument with a default fallback of 150f
    public void ShowTutorial(Vector2 center, ShapeType shape, string tutorialText, bool isUpper, float cutoutSize = 150f)
    {
        if (activeTutorialOverlay != null)
        {
            Destroy(activeTutorialOverlay);
        }

        // Create Canvas if not present in scene
        Canvas canvas = GetTargetCanvas();

        // Root Overlay GameObject
        activeTutorialOverlay = new GameObject("TutorialOverlay");
        activeTutorialOverlay.transform.SetParent(canvas.transform, false);

        RectTransform rectTransform = activeTutorialOverlay.AddComponent<RectTransform>();
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.sizeDelta = Vector2.zero;

        // Add Cutout & Pulsing Component and pass the size
        TutorialCutout cutout = activeTutorialOverlay.AddComponent<TutorialCutout>();
        cutout.Initialize(center, shape, cutoutSize);

        // Add Text at Golden Ratio (0.618)
        GameObject textObj = new GameObject("TutorialText");
        textObj.transform.SetParent(activeTutorialOverlay.transform, false);
        
        TextMeshProUGUI txt = textObj.AddComponent<TextMeshProUGUI>();
        txt.text = tutorialText;
        if (tutorialFont != null) txt.font = tutorialFont;
        txt.fontSize = 60;
        txt.color = Color.white;
        txt.alignment = TextAlignmentOptions.Center;

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0.1f, 0f);
        textRect.anchorMax = new Vector2(0.9f, 0f);
        textRect.sizeDelta = new Vector2(0, 100);

        // Golden Ratio positioning (0.618 from the bottom)
        float screenHeight = Screen.height;
        float targetY = isUpper ? screenHeight * 0.618f : screenHeight * (1f - 0.618f);
        
        textRect.anchoredPosition = new Vector2(0, targetY);

        // Add Click Listener Handler
        TutorialClickHandler clickHandler = activeTutorialOverlay.AddComponent<TutorialClickHandler>();
        clickHandler.OnClicked += () => Destroy(activeTutorialOverlay);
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
}

[RequireComponent(typeof(CanvasRenderer))]
public class TutorialCutout : MaskableGraphic
{
    private Vector2 centerPosition;
    private TutorialManager.ShapeType shapeType;
    private float cutoutSize = 150f;
    private float animTimer;

    // Rectangle animation timings (in seconds)
    private const float SlideDuration = 1.0f;
    private const float HiddenDuration = 0.6f;

    public void Initialize(Vector2 center, TutorialManager.ShapeType shape, float size)
    {
        centerPosition = center;
        shapeType = shape;
        cutoutSize = size;
        animTimer = 0f;
        color = new Color(0.1f, 0.1f, 0.1f, 0.7f); // Semi-transparent dark overlay

        // Force RectTransform to span the entire canvas with a bottom-left pivot (0,0)
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.pivot = Vector2.zero;
        rectTransform.sizeDelta = Vector2.zero;
        rectTransform.anchoredPosition = Vector2.zero;

        SetAllDirty();
    }

    private void Update()
    {
        animTimer += Time.unscaledDeltaTime;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        float width = rectTransform.rect.width;
        float height = rectTransform.rect.height;

        if (width <= 0) width = Screen.width;
        if (height <= 0) height = Screen.height;

        if (shapeType == TutorialManager.ShapeType.Rectangle)
        {
            float totalCycle = SlideDuration + HiddenDuration;
            float cycleTime = animTimer % totalCycle;

            // Disappear phase: draw a single solid overlay covering the entire screen
            if (cycleTime >= SlideDuration)
            {
                AddRect(vh, 0, 0, width, height);
                return;
            }

            // Slide phase: smooth progress from 0 to 1
            float t = Mathf.SmoothStep(0f, 1f, cycleTime / SlideDuration);
            float halfSize = cutoutSize * 0.5f;

            // Slide downward by a distance equal to its height (cutoutSize)
            float currentCenterY = centerPosition.y - (t * cutoutSize);

            float minX = Mathf.Clamp(centerPosition.x - halfSize, 0, width);
            float maxX = Mathf.Clamp(centerPosition.x + halfSize, 0, width);
            float minY = Mathf.Clamp(currentCenterY - halfSize, 0, height);
            float maxY = Mathf.Clamp(currentCenterY + halfSize, 0, height);

            // Frame the sliding rectangle
            AddRect(vh, 0, 0, width, minY);       // Bottom Panel
            AddRect(vh, 0, maxY, width, height);   // Top Panel
            AddRect(vh, 0, minY, minX, maxY);      // Left Panel
            AddRect(vh, maxX, minY, width, maxY);  // Right Panel
        }
        else // Circle: keep the original pulsing animation
        {
            float currentSize = cutoutSize + Mathf.Sin(animTimer * 3f) * 15f;
            float halfSize = currentSize * 0.5f;

            float minX = Mathf.Clamp(centerPosition.x - halfSize, 0, width);
            float maxX = Mathf.Clamp(centerPosition.x + halfSize, 0, width);
            float minY = Mathf.Clamp(centerPosition.y - halfSize, 0, height);
            float maxY = Mathf.Clamp(centerPosition.y + halfSize, 0, height);

            // 1. Four outer rectangular strips framing the cutout's bounding box
            AddRect(vh, 0, 0, width, minY);       // Bottom Panel
            AddRect(vh, 0, maxY, width, height);   // Top Panel
            AddRect(vh, 0, minY, minX, maxY);      // Left Panel
            AddRect(vh, maxX, minY, width, maxY);  // Right Panel

            // 2. Fill the 4 corner pockets between the bounding box and the circle arc
            float cx = centerPosition.x;
            float cy = centerPosition.y;
            float radius = halfSize;
            int segmentsPerCorner = 16;

            AddCornerPocket(vh, new Vector2(maxX, maxY), cx, cy, radius, 0f, Mathf.PI * 0.5f, segmentsPerCorner, width, height);
            AddCornerPocket(vh, new Vector2(minX, maxY), cx, cy, radius, Mathf.PI * 0.5f, Mathf.PI, segmentsPerCorner, width, height);
            AddCornerPocket(vh, new Vector2(minX, minY), cx, cy, radius, Mathf.PI, Mathf.PI * 1.5f, segmentsPerCorner, width, height);
            AddCornerPocket(vh, new Vector2(maxX, minY), cx, cy, radius, Mathf.PI * 1.5f, Mathf.PI * 2f, segmentsPerCorner, width, height);
        }
    }

    private void AddRect(VertexHelper vh, float xMin, float yMin, float xMax, float yMax)
    {
        if (xMin >= xMax || yMin >= yMax) return;

        int startIndex = vh.currentVertCount;
        vh.AddVert(new Vector3(xMin, yMin), color, Vector2.zero);
        vh.AddVert(new Vector3(xMin, yMax), color, Vector2.zero);
        vh.AddVert(new Vector3(xMax, yMax), color, Vector2.zero);
        vh.AddVert(new Vector3(xMax, yMin), color, Vector2.zero);

        vh.AddTriangle(startIndex, startIndex + 1, startIndex + 2);
        vh.AddTriangle(startIndex, startIndex + 2, startIndex + 3);
    }

    private void AddCornerPocket(VertexHelper vh, Vector2 boxCorner, float cx, float cy, float radius, float startAngle, float endAngle, int segments, float screenW, float screenH)
    {
        int cornerVertIndex = vh.currentVertCount;
        vh.AddVert(new Vector3(boxCorner.x, boxCorner.y), color, Vector2.zero);

        int[] arcIndices = new int[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float angle = Mathf.Lerp(startAngle, endAngle, t);
            
            float x = Mathf.Clamp(cx + Mathf.Cos(angle) * radius, 0, screenW);
            float y = Mathf.Clamp(cy + Mathf.Sin(angle) * radius, 0, screenH);
            
            arcIndices[i] = vh.currentVertCount;
            vh.AddVert(new Vector3(x, y), color, Vector2.zero);
        }

        for (int i = 0; i < segments; i++)
        {
            vh.AddTriangle(cornerVertIndex, arcIndices[i], arcIndices[i + 1]);
        }
    }
}

public class TutorialClickHandler : MonoBehaviour, ICanvasRaycastFilter
{
    public event System.Action OnClicked;
    private bool clicked = false;

    private void Update()
    {
        if (clicked) return;

        bool isClickedOrTouched = false;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            isClickedOrTouched = true;
        }

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            isClickedOrTouched = true;
        }

        if (isClickedOrTouched)
        {
            clicked = true;
            OnClicked?.Invoke();
        }
    }

    public bool IsRaycastLocationValid(Vector2 sp, Camera eventCamera)
    {
        return false; 
    }
}

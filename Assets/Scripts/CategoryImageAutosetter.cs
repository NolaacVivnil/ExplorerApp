using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

[ExecuteAlways]
public class CategoryImageAutosetter : MonoBehaviour
{
    private struct CategoryInfo
    {
        public string spriteName;
        public Color mainColor;

        public CategoryInfo(string name, string hexColor)
        {
            spriteName = name;
            ColorUtility.TryParseHtmlString(hexColor, out mainColor);
        }
    }

    // Mapping dictionary with sprite names and mapped background colors
    private static readonly Dictionary<string, CategoryInfo> CategoryMapping = new Dictionary<string, CategoryInfo>()
    {
        { "Must-See", new CategoryInfo("icon-mustsee", "#F26419") },
        { "Culture", new CategoryInfo("icon-culture", "#2B3A67") },
        { "Nature", new CategoryInfo("icon-nature", "#618B25") },
        { "Shopping", new CategoryInfo("icon-shopping", "#023436") },
        { "Sport", new CategoryInfo("icon-sport", "#011627") }
    };

    void Start()
    {
        SetupCategory();
    }

    // Allows you to right-click the component header in the Inspector and select "Setup Category" to run it immediately
    [ContextMenu("Setup Category")]
    public void SetupCategory()
    {
        // Find the TextMeshProUGUI component in children
        TextMeshProUGUI textComponent = GetComponentInChildren<TextMeshProUGUI>();
        if (textComponent == null)
        {
            Debug.LogWarning("No TextMeshProUGUI component found in the children of " + gameObject.name);
            return;
        }

        string categoryText = textComponent.text.Trim();

        // Check if the text fits any key in the mapping
        if (CategoryMapping.TryGetValue(categoryText, out CategoryInfo info))
        {
            // 1. Set main object image color according to mapping
            Image mainImage = GetComponent<Image>();
            if (mainImage != null)
            {
                mainImage.color = info.mainColor;
            }

            // 3. Set text child anchors to (0, 0) to (1, 0.5)
            RectTransform textRect = textComponent.GetComponent<RectTransform>();
            if (textRect != null)
            {
                textRect.anchorMin = new Vector2(0, 0);
                textRect.anchorMax = new Vector2(1, 0.5f);
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;
            }

            // 4. Set text child font size to 50
            textComponent.fontSize = 50f;

            // 1. Create or find child Image named "CategoryIcon"
            Transform imageTransform = transform.Find("CategoryIcon");
            GameObject imageObj;
            Image childImageComponent;

            if (imageTransform == null)
            {
                imageObj = new GameObject("CategoryIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                imageObj.transform.SetParent(transform, false);
            }
            else
            {
                imageObj = imageTransform.gameObject;
            }

            childImageComponent = imageObj.GetComponent<Image>();

            // Set child image color to FFFCF9
            if (ColorUtility.TryParseHtmlString("#FFFCF9", out Color iconColor))
            {
                childImageComponent.color = iconColor;
            }

            // Set image anchors to (0, 0.3) to (1, 0.9)
            RectTransform imageRect = imageObj.GetComponent<RectTransform>();
            imageRect.anchorMin = new Vector2(0, 0.3f);
            imageRect.anchorMax = new Vector2(1, 0.9f);
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;

            // Attach & Configure AspectRatioFitter (Height Controls Width, Aspect 1)
            AspectRatioFitter aspectFitter = imageObj.GetComponent<AspectRatioFitter>();
            if (aspectFitter == null)
            {
                aspectFitter = imageObj.AddComponent<AspectRatioFitter>();
            }
            aspectFitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            aspectFitter.aspectRatio = 1f;

            // 2. Set image sprite from "Resources/Icons/" subfolder according to mapping
            string resourcePath = "Icons/" + info.spriteName;
            Sprite iconSprite = Resources.Load<Sprite>(resourcePath);
            if (iconSprite != null)
            {
                childImageComponent.sprite = iconSprite;
            }
            else
            {
                Debug.LogWarning($"Sprite '{info.spriteName}' could not be found in 'Resources/Icons/'.");
            }
        }
        /*else
        {
            Debug.Log($"Text '{categoryText}' did not match any category mapping keys.");
        }*/
    }
}
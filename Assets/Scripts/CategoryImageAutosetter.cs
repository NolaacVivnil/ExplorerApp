using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

[ExecuteAlways]
public class CategoryImageAutosetter : MonoBehaviour
{
    // Mapping dictionary with category text to sprite names
    private static readonly Dictionary<string, string> CategoryMapping = new Dictionary<string, string>()
    {
        { "Must-See", "cat-mustsee" },
        { "Culture", "cat-culture" },
        { "Nature", "cat-nature" },
        { "Shopping", "cat-shopping" },
        { "Sport", "cat-sport" },
        { "WHAT'S NEARBY?", "cat-nearby" }
    };

    void Start()
    {
        SetupCategory();
    }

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
        if (CategoryMapping.TryGetValue(categoryText, out string spriteName))
        {
            // Set main object image sprite according to mapping
            Image mainImage = GetComponent<Image>();
            if (mainImage != null)
            {
                string resourcePath = "Categories/" + spriteName;
                Sprite iconSprite = Resources.Load<Sprite>(resourcePath);
                if (iconSprite != null)
                {
                    mainImage.sprite = iconSprite;
                }
                else
                {
                    Debug.LogWarning($"Sprite '{spriteName}' could not be found in 'Resources/Categories/'.");
                }
            }
        }
    }
}

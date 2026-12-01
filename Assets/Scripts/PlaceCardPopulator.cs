using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class PlaceCardPopulator : MonoBehaviour
{
    [Header("UI References")]
    public Transform scrollContent;        // The Content rect transform inside Scroll View
    public GameObject placeCardPrefab;     // Your PlaceCardPrefab
    public TMP_Text headerTitleText;       // Optional: To display the category name
    public GameObject categoryImage;

    // Mapping dictionary with sprite names and mapped background colors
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
        PopulateList();
    }

    void PopulateList()
    {
        if (DataManager.Instance == null || DataManager.Instance.placeDatabase == null)
        {
            Debug.LogError("DataManager or database not found!");
            return;
        }

        int targetArea = DataManager.Instance.selectedArea;
        string targetCategory = DataManager.Instance.selectedCategory;

        if (headerTitleText != null)
        {
            headerTitleText.text = targetCategory;
        }

        if (categoryImage != null)
        {
            Image categoryImageImage = categoryImage.GetComponent<Image>();

            if (CategoryMapping.TryGetValue(targetCategory, out string spriteName))
            {
                if (categoryImageImage != null)
                {
                    string resourcePath = "Categories/" + spriteName;
                    Sprite iconSprite = Resources.Load<Sprite>(resourcePath);
                    if (iconSprite != null)
                    {
                        categoryImageImage.sprite = iconSprite;
                    }
                    else
                    {
                        Debug.LogWarning($"Sprite '{spriteName}' could not be found in 'Resources/Categories/'.");
                    }
                }
                else
                {
                    Debug.Log("No categoryImageImage");
                }
            }
            else
            {
                Debug.LogWarning($"Category '{targetCategory}' not found in CategoryMapping.");
            }
        }
        else
        {
            Debug.Log("No categoryImage");
        }

        List<PlaceData> filteredPlaces = new List<PlaceData>();
        if (LocationManager.Instance != null && targetCategory == "WHAT'S NEARBY?")
        {
            float threshold = 500f;
            float maxThreshold = 5000f;
            float step = 500f;
            while (threshold <= maxThreshold)
            {
                filteredPlaces = DataManager.Instance.placeDatabase.places
                    .Where(place => LocationManager.Instance.IsPlaceNearby(place.lat, place.lon, threshold))
                    .ToList();
                if (filteredPlaces.Count >= 3 || threshold >= maxThreshold)
                {
                    break;
                }
                threshold += step;
            }
        }
        else
        {
            filteredPlaces = DataManager.Instance.placeDatabase.places
                .FindAll(p => (targetArea == -1 || p.area == targetArea) && p.categories != null && p.categories.Contains(targetCategory))
                .OrderBy(p => p.completed) 
                .ToList();
        }

        foreach (Transform child in scrollContent)
        {
            Destroy(child.gameObject);
        }

        foreach (var place in filteredPlaces)
        {
            GameObject card = Instantiate(placeCardPrefab, scrollContent);

            Transform imageTransform = card.transform.Find("Image");
            if (imageTransform != null)
            {
                // Get the CenterCropImage component attached to the image object
                CenterCropImage cropImageComponent = imageTransform.GetComponent<CenterCropImage>();
                if (cropImageComponent != null && !string.IsNullOrEmpty(place.image))
                {
                    // Load Texture2D from Assets/Resources/Images/{filename}
                    string imageName = Path.GetFileNameWithoutExtension(place.image);
                    Texture2D loadedTexture = Resources.Load<Texture2D>("Images/" + imageName);
                    
                    if (loadedTexture != null)
                    {
                        // Pass the texture to CenterCropImage, which will crop and apply it automatically
                        cropImageComponent.SetSourceTexture(loadedTexture);
                        LayoutRebuilder.ForceRebuildLayoutImmediate(imageTransform as RectTransform);
                    }
                    else
                    {
                        Debug.LogWarning($"Could not find texture at Resources/Images/{place.image}");
                    }
                }
            }

            Transform nameTransform = card.transform.Find("NameText");
            if (nameTransform != null)
            {
                TMP_Text nameText = nameTransform.GetComponent<TMP_Text>();
                if (nameText != null)
                {
                    nameText.text = place.name;
                }
            }

            Transform coverTransform = card.transform.Find("Cover");
            if (coverTransform != null)
            {
                // Enables the cover GameObject if place is marked completed
                coverTransform.gameObject.SetActive(place.completed);
            }

            Button btn = card.GetComponent<Button>();
            if (btn != null)
            {
                string currentPlaceId = place.id;
                bool isLocked = place.locked;

                btn.onClick.AddListener(() => {
                    if (isLocked)
                    {
                        Debug.Log("This place is locked!");
                        return;
                    }

                    DataManager.Instance.selectedPlaceId = currentPlaceId;
                    SceneManager.LoadScene("PlaceDetailsScene");
                });
            }
        }
    }
}
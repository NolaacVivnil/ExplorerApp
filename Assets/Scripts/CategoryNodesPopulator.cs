using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class CategoryNodesPopulator : MonoBehaviour
{
    [Header("UI References")]
    public Transform nodesVerticalContainer;   // NodesVerticalContainer in the hierarchy
    public GameObject categoryNodePrefab;      // CategoryNodePrefab button

    void Start()
    {
        PopulateCategories();
    }

    // The category images have rounded corners (radius 150 on a 350 big node, see the prefab): 150 / 350 of the width
    private const float BorderCornerRadius = 150f / 350f;
    private const float BorderThickness = 0.025f;   // 2.5 % of the width (about 9 units on a 350 big node), still a thin line on a phone

    // Thin white outline on top of the image: its own child with a hollow rounded square, so the prefab stays untouched.
    public static void AddWhiteBorder(GameObject node)
    {
        GameObject border = new GameObject("WhiteBorder", typeof(RectTransform), typeof(Image));
        border.layer = node.layer;
        RectTransform rect = border.GetComponent<RectTransform>();
        rect.SetParent(node.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        // slightly larger than the image, so no dark image edge peeks out behind the white line
        rect.offsetMin = new Vector2(-2f, -2f);
        rect.offsetMax = new Vector2(2f, 2f);

        Image image = border.GetComponent<Image>();
        image.sprite = UiSprites.RoundedRing(BorderCornerRadius, BorderThickness);
        image.color = Color.white;
        image.raycastTarget = false; // taps go to the button as before
    }

    // Soft shadow behind a category circle. The circle's own image uses a special rounded-corner material, so a shadow
    // directly on it would be cut wrongly. Instead: a white rounded square with the same size sits right behind the circle
    // (the circle covers it completely) and carries the shadow.
    public static void AddShadowBehind(GameObject node)
    {
        UiKit.AddShadowBehind(node, BorderCornerRadius * 350f); // corner radius of the circles: 150
    }

    void PopulateCategories()
    {
        if (DataManager.Instance == null || DataManager.Instance.placeDatabase == null)
        {
            Debug.LogError("DataManager or placeDatabase not found!");
            return;
        }

        // 1. Delete all previous children of container before populating
        foreach (Transform child in nodesVerticalContainer)
        {
            Destroy(child.gameObject);
        }

        // 2. Find unique categories across all areas from placeDatabase
        List<string> uniqueCategories = DataManager.Instance.placeDatabase.places
            .Where(p => p.categories != null)
            .SelectMany(p => p.categories)
            .Distinct()
            .ToList();

        // 3. Populate container with unique category buttons
        foreach (string category in uniqueCategories)
        {
            GameObject node = Instantiate(categoryNodePrefab, nodesVerticalContainer);
            
            // Name button accordingly
            node.name = category;
            AddWhiteBorder(node);

            // Set Text
            TMP_Text categoryText = node.GetComponentInChildren<TMP_Text>();
            if (categoryText != null)
            {
                categoryText.text = category;
            }

            // Check if all places from database within that category are completed
            List<PlaceData> categoryPlaces = DataManager.Instance.placeDatabase.places
                .Where(p => p.categories != null && p.categories.Contains(category))
                .ToList();

            bool allCompleted = categoryPlaces.Count > 0 && categoryPlaces.All(p => p.completed);

            // Setup button and text colors
            /*Image nodeImage = node.GetComponent<Image>();
            if (nodeImage != null)
            {
                string hexColor = allCompleted ? "#618B25" : "#FFFCF9";
                if (ColorUtility.TryParseHtmlString(hexColor, out Color newImgColor))
                {
                    nodeImage.color = newImgColor;
                }
            }

            if (categoryText != null)
            {
                string hexTextColor = allCompleted ? "#FFFCF9" : "#14110F";
                if (ColorUtility.TryParseHtmlString(hexTextColor, out Color newTextColor))
                {
                    categoryText.color = newTextColor;
                }
            }*/

            // Setup button click hooks
            Button btn = node.GetComponent<Button>();
            if (btn != null)
            {
                string targetCategory = category;
                btn.onClick.AddListener(() => {
                    DataManager.Instance.lastScene = DataManager.Instance.currentScene;
                    DataManager.Instance.selectedArea = -1;
                    DataManager.Instance.selectedCategory = targetCategory;
                    SceneManager.LoadScene("ByCategoryScene");
                });
            }
        }

        // 4. Populate container with one more custom button: "WHAT'S NEARBY?"
        GameObject nearbyNode = Instantiate(categoryNodePrefab, nodesVerticalContainer);
        nearbyNode.name = "WHAT'S NEARBY?";
        AddWhiteBorder(nearbyNode);

        TMP_Text nearbyText = nearbyNode.GetComponentInChildren<TMP_Text>();
        if (nearbyText != null)
        {
            nearbyText.text = "WHAT'S NEARBY?";
        }

        // Leave space for your custom click hook assignment later (no color changes applied)
        Button nearbyBtn = nearbyNode.GetComponent<Button>();
        if (nearbyBtn != null)
        {
            nearbyBtn.onClick.AddListener(() => {
                // TODO: Add your custom click hook for WHAT'S NEARBY? here
                Debug.Log("WHAT'S NEARBY not implemented yet. TODO!");
            });
        }
    }
}
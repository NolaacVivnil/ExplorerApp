using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;

public class AreaPopulator : MonoBehaviour
{
    [Header("Configuration")]
    public GameObject categoryNodePrefab;
    public Transform categoriesContainer;

    [Header("Layout Settings")]
    public float nodeSpacingMultiplier = 1.1f;

    // Home zigzag (multiples of the node width). Constants on purpose: public fields get frozen in the scene by Unity,
    // so a changed default in the code would be ignored.
    private const float homeNodeScale = 1.15f;      // size of the circles on Home (1 = prefab size)
    private const float leftColumnDrop = 70f;      // how far the left column is moved down (in canvas units)
    private const float zigzagSideOffset = 0.55f;   // distance of each column from the center line
    private const float zigzagRowSpacing = 0.55f;    // vertical distance between two neighbours

    // Order on the Home screen from top to bottom: first = top left, second = right below it, ...
    private static readonly List<string> HomeOrder = new List<string>
    {
        "Must-See", "Nature", "Sport", "Culture", "Shopping", "WHAT'S NEARBY?"
    };

    void Start()
    {
        PopulateArea();
    }

    public void PopulateArea()
    {
        if (DataManager.Instance == null || DataManager.Instance.placeDatabase == null)
        {
            Debug.LogError("DataManager or database not found!");
            return;
        }

        List<string> categoriesList;

        if (DataManager.Instance.selectedArea == -1)
        {
            categoriesList = DataManager.Instance.placeDatabase.places
                .Where(p => p.categories != null)
                .SelectMany(p => p.categories)
                .Distinct()
                .ToList();

            categoriesList.Add("WHAT'S NEARBY?");
        }
        else
        {
            List<PlaceData> filteredPlaces = DataManager.Instance.placeDatabase.places
                .FindAll(p => p.area == DataManager.Instance.selectedArea);

            HashSet<string> uniqueCategories = new HashSet<string>();
            foreach (var place in filteredPlaces)
            {
                if (place.categories != null)
                {
                    foreach (var cat in place.categories)
                    {
                        uniqueCategories.Add(cat);
                    }
                }
            }

            categoriesList = new List<string>(uniqueCategories);
        }

        int totalCategories = categoriesList.Count;

        if (totalCategories == 0) return;

        float nodeWidth = 400f;
        if (categoryNodePrefab != null)
        {
            RectTransform prefabRect = categoryNodePrefab.GetComponent<RectTransform>();
            if (prefabRect != null)
            {
                nodeWidth = Mathf.Max(prefabRect.rect.width, prefabRect.rect.height);
            }
        }

        float minCircumference = totalCategories * nodeWidth * nodeSpacingMultiplier;
        float calculatedRadius = minCircumference / (2f * Mathf.PI);

        for (int i = 0; i < totalCategories; i++)
        {
            string category = categoriesList[i];
            
            float angle = (i * (360f / totalCategories) - (DataManager.Instance.selectedArea == -1 ? 30 : 90)) * Mathf.Deg2Rad;
            float x = Mathf.Cos(angle) * calculatedRadius;
            float y = Mathf.Sin(angle) * calculatedRadius;

            if (DataManager.Instance.selectedArea == -1)
            {
                // Home: tilted "W" (zigzag), left / right / left ... from top to bottom
                int row = HomeOrder.IndexOf(category);
                if (row < 0) row = HomeOrder.Count + i; // unknown categories simply continue the zigzag
                float size = nodeWidth * homeNodeScale;
                x = (row % 2 == 0 ? -1f : 1f) * size * zigzagSideOffset;
                y = ((totalCategories - 1) / 2f - row) * size * zigzagRowSpacing;
                if (row % 2 == 0) y -= leftColumnDrop; // left stack a bit lower
            }

            GameObject catNode = Instantiate(categoryNodePrefab, categoriesContainer);
            catNode.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, y);

            // Home screen only (selectedArea == -1): thin white outline around the category circles
            if (DataManager.Instance.selectedArea == -1)
            {
                CategoryNodesPopulator.AddWhiteBorder(catNode);
                catNode.transform.localScale = Vector3.one * homeNodeScale;
                CategoryNodesPopulator.AddShadowBehind(catNode);
            }
            
            TMP_Text catText = catNode.GetComponentInChildren<TMP_Text>();
            if (catText != null) catText.text = category;
            if (catText != null && DataManager.Instance.selectedArea == -1 && i == 0) BuildHomeQuestion(catText.font);

            Button btn = catNode.GetComponent<Button>();
            if (btn != null)
            {
                /*if (category == "WHAT'S NEARBY?")
                {
                    catNode.name = "WHAT'S NEARBY?";
                    btn.onClick.AddListener(() => {
                        // TODO: Add your custom click hook for WHAT'S NEARBY? here
                        Debug.Log("WHAT'S NEARBY not implemented yet. TODO!");
                    });
                }
                else
                {
                    btn.onClick.AddListener(() => OnCategoryClicked(category));
                }*/
                btn.onClick.AddListener(() => OnCategoryClicked(category));
            }
            
            /*Image catImage = catNode.GetComponent<Image>();
            if (catImage != null)
            {
                string hexColor = "#FFFCF9";
                if (ColorUtility.TryParseHtmlString(hexColor, out Color newImgColor))
                {
                    catImage.color = newImgColor;
                }
            }

            if (catText != null)
            {
                string hexTextColor = "#14110F";
                if (ColorUtility.TryParseHtmlString(hexTextColor, out Color newTextColor))
                {
                    catText.color = newTextColor;
                }
            }*/
        }
    }

    // Question at the top of the Home screen: "Where to next," on the left, "explorer?" on the next line, both left-aligned
    private const float QuestionFontSize = 58f;
    private const float QuestionTopMargin = 70f;     // distance from the top edge
    private const float QuestionSideMargin = 50f;    // distance from the left edge
    private const float QuestionBubbleWidth = 590f;
    private const float QuestionBubbleHeight = 215f;
    private const float QuestionPadding = 40f;       // space between bubble edge and text
    private const float QuestionTailWidth = 19f;     // how far the tail sticks out to the left
    private const float QuestionTailHeight = 30f;    // height of the tail
    private const float QuestionCornerRadius = 48f;  // corner radius of the rounded sprite (see UiSprites.Rounded)

    private void BuildHomeQuestion(TMP_FontAsset font)
    {
        // White speech bubble: rounded rectangle + a small tilted square as the tail, so both are one white shape
        GameObject go = new GameObject("HomeQuestion", typeof(RectTransform), typeof(Image));
        go.layer = categoriesContainer.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(categoriesContainer, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(QuestionSideMargin, -QuestionTopMargin);
        rect.sizeDelta = new Vector2(QuestionBubbleWidth, QuestionBubbleHeight);

        Image bubble = go.GetComponent<Image>();
        UiKit.MakeRounded(bubble);
        bubble.color = Color.white;
        bubble.raycastTarget = false; // do not block taps
        UiKit.AddCardShadow(go);      // same soft shadow as the white cards in the shop and album

        // WhatsApp has a sharp corner where the tail sits: a white square fills the rounded top-left corner (radius 48),
        // otherwise the triangle looks cut off next to the curve
        GameObject cornerGo = new GameObject("TailCorner", typeof(RectTransform), typeof(Image));
        cornerGo.layer = go.layer;
        RectTransform corner = cornerGo.GetComponent<RectTransform>();
        corner.SetParent(rect, false);
        corner.anchorMin = corner.anchorMax = new Vector2(0f, 1f);
        corner.pivot = new Vector2(0f, 1f);
        corner.anchoredPosition = Vector2.zero;
        corner.sizeDelta = new Vector2(QuestionCornerRadius, QuestionCornerRadius);
        Image cornerImage = cornerGo.GetComponent<Image>();
        cornerImage.color = Color.white;
        cornerImage.raycastTarget = false;

        // tail like WhatsApp: a small triangle at the top-left corner, sticking out to the left, top edge flush with the bubble
        GameObject tailGo = new GameObject("Tail", typeof(RectTransform), typeof(Image));
        tailGo.layer = go.layer;
        RectTransform tail = tailGo.GetComponent<RectTransform>();
        tail.SetParent(rect, false);
        tail.anchorMin = tail.anchorMax = new Vector2(0f, 1f);   // top-left corner of the bubble
        tail.pivot = new Vector2(1f, 1f);                        // the triangle's top-right corner sits on it
        tail.sizeDelta = new Vector2(QuestionTailWidth, QuestionTailHeight);
        tail.anchoredPosition = new Vector2(2f, 0f);             // 2 units overlap, so there is no gap
        Image tailImage = tailGo.GetComponent<Image>();
        tailImage.sprite = UiSprites.TailTriangle();
        tailImage.color = Color.white;
        tailImage.raycastTarget = false;
        UiKit.AddCardShadow(tailGo);

        // text inside the bubble
        GameObject textGo = new GameObject("Text", typeof(RectTransform));
        textGo.layer = go.layer;
        RectTransform textRect = textGo.GetComponent<RectTransform>();
        textRect.SetParent(rect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(QuestionPadding, 0f);
        textRect.offsetMax = new Vector2(-QuestionPadding, 0f);

        TextMeshProUGUI label = textGo.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.text = "Where to next,\nexplorer?";
        label.fontSize = QuestionFontSize;
        label.fontStyle = FontStyles.Bold;
        label.color = new Color32(0x14, 0x11, 0x0F, 255);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
    }

    void OnCategoryClicked(string category)
    {
        DataManager.Instance.selectedCategory = category;
        SceneManager.LoadScene("ByCategoryScene");
    }
}

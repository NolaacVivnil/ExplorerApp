using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MenuButton : MonoBehaviour
{
    [System.Serializable]
    public class SceneButtonMapping
    {
        public Button button;
        public string targetScene;
    }

    [Header("Menu Buttons Setup")]
    [SerializeField] private SceneButtonMapping[] sceneButtons;

    [Header("Active Scene Styling")]
    [SerializeField] private Color activeColor = new Color(0.318f, 0.271f, 0.239f, 1f); // #51453D

    Color targetTextColor = new Color32(255, 252, 249, 255);

    void Start()
    {
        SetupButtons();
    }

    void SetupButtons()
    {
        if (DataManager.Instance == null) return;

        string currentScene = DataManager.Instance.currentScene;

        foreach (var mapping in sceneButtons)
        {
            if (mapping.button == null) continue;

            // The profile is no longer a tab: it is reached through the round button on the album page.
            // Hide the whole slot (the direct child of the bar's layout group), so the other four share the width.
            if (mapping.targetScene == "Profile")
            {
                Transform slot = mapping.button.transform;
                while (slot.parent != null && slot.parent.GetComponent<LayoutGroup>() == null)
                    slot = slot.parent;
                slot.gameObject.SetActive(false);
                continue;
            }

            // 1. Highlight the button if its target scene matches the current scene
            Image buttonImage = mapping.button.GetComponent<Image>();
            if (buttonImage != null && 
                mapping.targetScene == currentScene && 
                DataManager.Instance.selectedArea == -1 && 
                string.IsNullOrEmpty(DataManager.Instance.selectedCategory) && 
                string.IsNullOrEmpty(DataManager.Instance.selectedPlaceId))
            {
                //buttonImage.color = activeColor;

                var tmpText = mapping.button.GetComponentInChildren<TMPro.TextMeshProUGUI>();
                if (tmpText != null)
                {
                    //tmpText.color = targetTextColor;
                }

                var childImage = mapping.button.transform.GetChild(0).GetComponent<Image>();
                if (childImage != null)
                {
                    childImage.color = activeColor;//targetTextColor;
                }
                // Change sprite (-1 to -2 naming convention)
                if (childImage.sprite != null)
                {
                    string currentSpriteName = childImage.sprite.name;
                    string newSpriteName = currentSpriteName.Replace("-1", "-2");
                    Sprite alternateSprite = Resources.Load<Sprite>("Icons/" + newSpriteName);
                    if (alternateSprite != null)
                    {
                        childImage.sprite = alternateSprite;
                    }
                    else
                    {
                        Debug.LogWarning($"Could not find alternate sprite: {newSpriteName}");
                    }
                }
            }

            // 2. Automatically assign the click listener using the scene stored in the array
            string sceneToLoad = mapping.targetScene; // Local copy for the lambda closure
            mapping.button.onClick.AddListener(() => GoToScene(sceneToLoad));
        }
    }

    public void GoToScene(string targetScene)
    {
        if (DataManager.Instance != null)
        {
            DataManager.Instance.selectedArea = -1;
            DataManager.Instance.selectedCategory = "";
            DataManager.Instance.selectedPlaceId = "";
            DataManager.Instance.lastScene = DataManager.Instance.currentScene;
            DataManager.Instance.currentScene = targetScene;
            SceneManager.LoadScene(targetScene);
        }
    }
}
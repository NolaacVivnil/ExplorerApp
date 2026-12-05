using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Puts the parchment background behind EVERY scene, without touching the scene files.
/// It starts by itself (no object in a scene needed): after each scene load it adds a full-screen image
/// as the very first child of the canvas, so it is drawn behind everything else.
/// Analogy: like a theme with a window background in Android, that every Activity gets automatically.
/// </summary>
public static class AppBackground
{
    // Resources/background-main.jpg (without the file ending)
    private const string ResourceName = "background-main";
    private const string ObjectName = "AppBackground";

    // Scenes with their own background: scene name -> file in Resources (without file ending).
    // All other scenes use ResourceName above.
    private static readonly System.Collections.Generic.Dictionary<string, string> SceneBackgrounds =
        new System.Collections.Generic.Dictionary<string, string>
        {
            { "Album", "background-album" },
        };

    // Scenes that keep their own background (Map: blue water behind the map images)
    private static readonly System.Collections.Generic.HashSet<string> ExcludedScenes =
        new System.Collections.Generic.HashSet<string> { "Map" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded += (scene, mode) => Apply();
        Apply(); // the first scene was already loaded before we subscribed
    }

    private static void Apply()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (ExcludedScenes.Contains(sceneName)) return; // leave the scene exactly as it is
        string resource = SceneBackgrounds.TryGetValue(sceneName, out string special) ? special : ResourceName;

        Sprite sprite = Resources.Load<Sprite>(resource); // Unity caches this, so loading again is cheap
        if (sprite == null)
        {
            Debug.LogError("AppBackground: Resources/" + resource + " not found or not imported as Sprite.");
            return;
        }

        Canvas canvas = FindMainCanvas();
        if (canvas == null) return;
        if (canvas.transform.Find(ObjectName) != null) return; // already there

        // Old full-screen "Background" images would cover the new one: switch them off (they stay in the scene, just invisible)
        foreach (Transform child in canvas.transform)
        {
            // "Cover" = old full-screen overlay (brownish, with newspaper text) that lay over the old background
            if (!child.name.StartsWith("Background") && child.name != "Cover") continue;
            Image old = child.GetComponent<Image>();
            RectTransform rect = child as RectTransform;
            if (old != null && rect != null && rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one)
                old.enabled = false;
        }

        GameObject go = new GameObject(ObjectName, typeof(RectTransform), typeof(Image));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform r = go.GetComponent<RectTransform>();
        r.SetParent(canvas.transform, false);
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        r.SetAsFirstSibling(); // behind everything

        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.raycastTarget = false;
    }

    // The scene's main canvas: the root canvas that is named "Canvas", otherwise the first root canvas
    private static Canvas FindMainCanvas()
    {
        Canvas first = null;
        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.isRootCanvas || !c.gameObject.scene.IsValid()) continue;
            if (c.name == "Canvas") return c;
            if (first == null) first = c;
        }
        return first;
    }
}

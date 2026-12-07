using System.IO;
using UnityEngine;

/// <summary>
/// One place for "which image does this place show?". If a place has no image entry, or the file does not
/// exist in Resources/Images, the placeholder image is used, so an activity never shows an empty picture.
/// </summary>
public static class PlaceImages
{
    public const string PlaceholderName = "placeholder"; // Resources/Images/placeholder.png

    /// <summary>
    /// Returns the image name (without folder and extension) to load from Resources/Images:
    /// the place's own image if it exists, otherwise the placeholder.
    /// </summary>
    // TEMPORARY: every activity shows the hand-drawn placeholder (the real photos look bad for now).
    // Set to false to use the "image" of each place from places.json again.
    public static readonly bool AlwaysUsePlaceholder = false; // not const: avoids an "unreachable code" warning

    private static readonly string[] PlaceholderExceptions = { "red-bird-hkust" };

    public static string ResolveName(string imageFromJson)
    {
        // Exceptions to AlwaysUsePlaceholder: these images may be shown (e.g. for colour tests)
        bool isException = !string.IsNullOrEmpty(imageFromJson) &&
                           System.Array.IndexOf(PlaceholderExceptions, Path.GetFileNameWithoutExtension(imageFromJson)) >= 0;

        if (AlwaysUsePlaceholder && !isException)
        {
            return PlaceholderName;
        }

        if (string.IsNullOrEmpty(imageFromJson))
        {
            return PlaceholderName;
        }

        // Resources.Load expects names without extension
        string name = Path.GetFileNameWithoutExtension(imageFromJson);

        if (Resources.Load<Texture2D>("Images/" + name) != null)
        {
            return name;
        }

        Debug.LogWarning($"PlaceImages: Resources/Images/{name} not found, using the placeholder instead.");
        return PlaceholderName;
    }
}

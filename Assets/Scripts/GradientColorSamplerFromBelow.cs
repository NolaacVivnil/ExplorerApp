using UnityEngine;
using System.Reflection;

public class GradientColorSamplerFromBelow : MonoBehaviour
{
    [Header("Reference Settings")]
    [Tooltip("Drag the reference GameObject (lower layer) here.")]
    public GameObject referenceObject;

    private Component upperGradientImage;
    private Component referenceGradientImage;
    private RectTransform upperRect;
    private RectTransform referenceRect;

    // Binding flags to catch private/serialized fields in Unity custom scripts[cite: 1]
    private const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    void Start()
    {
        upperRect = GetComponent<RectTransform>();

        if (referenceObject == null)
        {
            Debug.LogError("Reference GameObject is not assigned!");
            enabled = false;
            return;
        }

        referenceRect = referenceObject.GetComponent<RectTransform>();
        if (referenceRect == null)
        {
            Debug.LogError("Reference GameObject does not have a RectTransform!");
            enabled = false;
            return;
        }

        // Find the 'GradientImage' components dynamically[cite: 1]
        upperGradientImage = FindGradientImageComponent(transform);
        referenceGradientImage = FindGradientImageComponent(referenceObject.transform);

        if (upperGradientImage == null || referenceGradientImage == null)
        {
            Debug.LogError("Could not find 'GradientImage' component on one or both GameObjects!");
            enabled = false;
        }
    }

    void Update()
    {
        UpdateGradientColors();
    }

    void UpdateGradientColors()
    {
        if (upperRect == null || referenceRect == null || upperGradientImage == null || referenceGradientImage == null)
            return;

        // 1. Calculate top and bottom local positions of the upper object[cite: 1]
        float halfHeight = upperRect.rect.height * 0.5f;
        Vector2 localBottom = new Vector2(0, -halfHeight);
        Vector2 localTop = new Vector2(0, halfHeight);

        // 2. Convert to World Positions[cite: 1]
        Vector3 worldBottom = upperRect.TransformPoint(localBottom);
        Vector3 worldTop = upperRect.TransformPoint(localTop);

        // 3. Convert World Positions to Reference Object's local space[cite: 1]
        Vector2 refLocalBottom = referenceRect.InverseTransformPoint(worldBottom);
        Vector2 refLocalTop = referenceRect.InverseTransformPoint(worldTop);

        // 4. Sample colors from the lower reference gradient[cite: 1]
        Color bottomColor = SampleColorFromGradientComponent(referenceGradientImage, referenceRect, refLocalBottom);
        Color topColor = SampleColorFromGradientComponent(referenceGradientImage, referenceRect, refLocalTop);

        // 5. Apply the sampled colors to the upper gradient image[cite: 1]
        ApplyColorsToGradientComponent(upperGradientImage, bottomColor, topColor);
    }

    Component FindGradientImageComponent(Transform objTransform)
    {
        foreach (var comp in objTransform.GetComponents<Component>())
        {
            if (comp != null && comp.GetType().Name == "GradientImage")
            {
                return comp;
            }
        }
        return null;
    }

    Color SampleColorFromGradientComponent(Component gradientComp, RectTransform rectTrans, Vector2 localPos)
    {
        Rect rect = rectTrans.rect;

        // Check if the point falls inside the reference bounds[cite: 1]
        if (!rect.Contains(localPos))
        {
            return Color.clear; // Outside bounds[cite: 1]
        }

        // Calculate normalized vertical position (0 to 1) from bottom to top[cite: 1]
        float v = (localPos.y - rect.y) / rect.height;
        v = Mathf.Clamp01(v);

        // Try to get the Unity Gradient object from the reference component and evaluate it[cite: 1]
        Gradient grad = GetGradientFromComponent(gradientComp);
        if (grad != null)
        {
            return grad.Evaluate(v);
        }

        return Color.white;
    }

    Gradient GetGradientFromComponent(Component comp)
    {
        var type = comp.GetType();

        // Check common property names[cite: 1]
        var prop = type.GetProperty("gradient", flags) ?? type.GetProperty("Gradient", flags);
        if (prop != null && prop.PropertyType == typeof(Gradient))
            return prop.GetValue(comp) as Gradient;

        // Check common field names (handles [SerializeField] private fields)[cite: 1]
        var field = type.GetField("gradient", flags) ?? 
                    type.GetField("m_gradient", flags) ?? 
                    type.GetField("Gradient", flags) ?? 
                    type.GetField("m_Gradient", flags);
        if (field != null && field.FieldType == typeof(Gradient))
            return field.GetValue(comp) as Gradient;

        // Fallback: Search all fields for any Gradient type[cite: 1]
        foreach (var f in type.GetFields(flags))
        {
            if (f.FieldType == typeof(Gradient))
                return f.GetValue(comp) as Gradient;
        }

        return null;
    }

    void ApplyColorsToGradientComponent(Component gradientComp, Color bottomColor, Color topColor)
    {
        var type = gradientComp.GetType();

        // Get or create the Gradient object on the upper component[cite: 1]
        Gradient grad = GetGradientFromComponent(gradientComp);
        if (grad == null)
        {
            grad = new Gradient();
            SetGradientFieldOrProperty(type, gradientComp, grad);
        }

        // Update the gradient keys with our eyedropped bottom and top colors[cite: 1]
        grad.colorKeys = new GradientColorKey[] 
        {
            new GradientColorKey(bottomColor, 0f), // Bottom[cite: 1]
            new GradientColorKey(topColor, 1f)     // Top[cite: 1]
        };
        
        // Forced alpha to 1f (fully opaque / nontransparent)
        grad.alphaKeys = new GradientAlphaKey[] 
        {
            new GradientAlphaKey(1f, 0f),
            new GradientAlphaKey(1f, 1f)
        };

        // Ensure the gradient reference is set back on the component[cite: 1]
        SetGradientFieldOrProperty(type, gradientComp, grad);

        // Trigger a UI redraw/rebuild so Unity updates the visual immediately[cite: 1]
        var method = type.GetMethod("SetVerticesDirty", flags) ?? 
                     type.GetMethod("Rebuild", flags) ?? 
                     type.GetMethod("UpdateGradient", flags);
        
        if (method != null && method.GetParameters().Length == 0)
        {
            method.Invoke(gradientComp, null);
        }
    }

    void SetGradientFieldOrProperty(System.Type type, Component comp, Gradient gradient)
    {
        var prop = type.GetProperty("gradient", flags) ?? type.GetProperty("Gradient", flags);
        if (prop != null && prop.PropertyType == typeof(Gradient))
        {
            prop.SetValue(comp, gradient);
            return;
        }

        var field = type.GetField("gradient", flags) ?? 
                    type.GetField("m_gradient", flags) ?? 
                    type.GetField("Gradient", flags) ?? 
                    type.GetField("m_Gradient", flags);
        if (field != null && field.FieldType == typeof(Gradient))
        {
            field.SetValue(comp, gradient);
            return;
        }

        foreach (var f in type.GetFields(flags))
        {
            if (f.FieldType == typeof(Gradient))
            {
                f.SetValue(comp, gradient);
                return;
            }
        }
    }
}
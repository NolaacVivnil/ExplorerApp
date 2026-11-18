using UnityEngine;
using UnityEngine.UI;
using Nobi.UiRoundedCorners;

[ExecuteAlways]
[RequireComponent(typeof(Image))]
public class CenterCropImage : MonoBehaviour
{
    [SerializeField]
    [Tooltip("The source texture or image you want to center crop.")]
    private Texture2D sourceTexture;

    [SerializeField]
    [Tooltip("Target aspect ratio (Width / Height). E.g., 16f / 9f = 1.777, 1f / 1f = 1.0")]
    private float aspectRatio = 1.0f;

    [SerializeField]
    [Tooltip("Pixels Per Unit for the generated sprite.")]
    private float pixelsPerUnit = 100f;

    private Image uiImage;
    private Sprite currentGeneratedSprite;

    private void Awake()
    {
        InitializeImage();
    }

    private void OnEnable()
    {
        InitializeImage();
        UpdateCrop();
    }

    private void OnDisable()
    {
        CleanupOldSprite();
    }

    private void Start()
    {
        UpdateCrop();
    }

#if UNITY_EDITOR
    private void Update()
    {
        if (!Application.isPlaying)
        {
            UpdateCrop();
        }
    }
#endif

    private void OnValidate()
    {
        UpdateCrop();
    }

    private void InitializeImage()
    {
        if (uiImage == null)
            uiImage = GetComponent<Image>();

        if (uiImage != null)
        {
            uiImage.preserveAspect = false;
            uiImage.type = Image.Type.Simple;
            uiImage.useSpriteMesh = false;
        }
    }

    public void UpdateCrop()
    {
        if (uiImage == null)
            InitializeImage();

        if (uiImage == null || sourceTexture == null)
            return;

        int texWidth = sourceTexture.width;
        int texHeight = sourceTexture.height;

        float targetAspect = Mathf.Max(0.01f, aspectRatio);
        float currentAspect = (float)texWidth / texHeight;

        int cropWidth = texWidth;
        int cropHeight = texHeight;
        int xOffset = 0;
        int yOffset = 0;

        // Calculate center crop dimensions based on target aspect ratio
        if (currentAspect > targetAspect)
        {
            // Image is wider than target -> crop width (sides)
            cropWidth = Mathf.RoundToInt(texHeight * targetAspect);
            xOffset = (texWidth - cropWidth) / 2;
        }
        else
        {
            // Image is taller than target -> crop height (top/bottom)
            cropHeight = Mathf.RoundToInt(texWidth / targetAspect);
            yOffset = (texHeight - cropHeight) / 2;
        }

        cropWidth = Mathf.Clamp(cropWidth, 1, texWidth);
        cropHeight = Mathf.Clamp(cropHeight, 1, texHeight);

        Rect cropRect = new Rect(xOffset, yOffset, cropWidth, cropHeight);
        Vector2 pivot = new Vector2(0.5f, 0.5f);

        // Clean up previously generated runtime sprite to prevent memory leaks
        CleanupOldSprite();

        currentGeneratedSprite = Sprite.Create(
            sourceTexture,
            cropRect,
            pivot,
            pixelsPerUnit,
            0,
            SpriteMeshType.FullRect
        );

        uiImage.sprite = currentGeneratedSprite;

        // Refresh rounded corners after assigning the new sprite
        ImageWithIndependentRoundedCorners roundedCorners =
            GetComponent<ImageWithIndependentRoundedCorners>();

        if (roundedCorners != null)
        {
            roundedCorners.Validate();
            roundedCorners.Refresh();
        }
    }

    public void SetSourceTexture(Texture2D newTexture)
    {
        if (sourceTexture == newTexture && currentGeneratedSprite != null)
            return;

        sourceTexture = newTexture;
        UpdateCrop();
    }

    private void CleanupOldSprite()
    {
        if (currentGeneratedSprite != null)
        {
            if (Application.isPlaying)
            {
                Destroy(currentGeneratedSprite);
            }
            else
            {
                DestroyImmediate(currentGeneratedSprite);
            }
            currentGeneratedSprite = null;
        }
    }
}
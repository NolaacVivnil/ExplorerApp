using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A trail of boar tracks between two quest steps (the circles). The tracks sit along the line from step A to step B,
/// alternate a little to the left and right (like a walking animal) and point into the walking direction.
/// Show(true) lets them pop up one after the other, from A to B. Show(false) shows them at once (page was just opened).
/// The positions are recalculated every frame, so the trail follows its circles when the list is moved or re-spaced
/// (e.g. when a task pop-up opens). Analogy: like a Compose Modifier that is recomposed with the position of its anchors.
/// </summary>
public class BoarTrail : MonoBehaviour
{
    // --- Look (tweak here) ---
    private const float TrackSize = 84f;       // size of one track
    private const float SideOffset = 24f;      // how far the tracks swing to the left / right of the straight line
    private const float EdgeGap = 16f;         // gap between circle edge and the first / last track
    private const float SpacePerTrack = 150f;  // roughly one track per this distance
    private const int MinTracks = 3;
    private const int MaxTracks = 5;
    private const float PopDuration = 0.32f;   // one track pops up
    private const float StepDelay = 0.24f;     // time until the next track starts (the "walking speed")

    private static Sprite trackSprite;   // white silhouette (tinted grey for walked ways)
    private static Sprite brownSprite;   // the original brown picture (way of the current step)
    private bool isDone;

    private RectTransform from;
    private RectTransform to;
    private readonly List<RectTransform> tracks = new List<RectTransform>();
    private readonly List<Image> images = new List<Image>();
    private Coroutine playing;

    public bool Shown { get; private set; }

    private float strength = 1f;   // 1 = full colour (step done), lower = faint preview of the way that is still to come
    private Coroutine fading;

    /// <summary>How visible the tracks are (0 - 1). animate = glides to the new value.</summary>
    public void SetStrength(float target, bool animate)
    {
        if (fading != null) StopCoroutine(fading);
        if (!animate || !gameObject.activeInHierarchy)
        {
            strength = target;
            ApplyStrength();
            return;
        }
        fading = StartCoroutine(FadeStrength(target));
    }

    private IEnumerator FadeStrength(float target)
    {
        float start = strength;
        const float duration = 0.6f;
        for (float time = 0f; time < duration; time += Time.deltaTime)
        {
            strength = Mathf.Lerp(start, target, time / duration);
            ApplyStrength();
            yield return null;
        }
        strength = target;
        ApplyStrength();
    }

    private void ApplyStrength()
    {
        for (int i = 0; i < images.Count; i++)
        {
            if (tracks[i].localScale.x < 0.01f) continue; // still hidden / popping up: SetProgress takes the strength into account
            Color color = images[i].color;
            color.a = strength;
            images[i].color = color;
        }
    }

    /// <summary>Creates the (still hidden) trail as a child of parent. Returns null if the track picture is missing.</summary>
    public static BoarTrail Create(Transform parent, RectTransform from, RectTransform to)
    {
        if (trackSprite == null)
        {
            Sprite original = UiKit.LoadSprite("Images/boar-track");
            if (original != null) { trackSprite = MakeSilhouette(original); brownSprite = original; }
        }
        if (trackSprite == null)
        {
            Debug.LogWarning("BoarTrail: Resources/Images/boar-track.png not found.");
            return null;
        }

        RectTransform root = UiKit.NewRect("BoarTrail", parent);
        root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; // must not disturb the vertical list
        BoarTrail trail = root.gameObject.AddComponent<BoarTrail>();
        trail.from = from;
        trail.to = to;

        float distance = Vector3.Distance(parent.InverseTransformPoint(Center(from)), parent.InverseTransformPoint(Center(to)));
        int count = Mathf.Clamp(Mathf.RoundToInt(distance / SpacePerTrack), MinTracks, MaxTracks);
        for (int i = 0; i < count; i++)
        {
            Image image = UiKit.NewImage("Track" + i, root, brownSprite, Color.white);
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.rectTransform.sizeDelta = new Vector2(TrackSize, TrackSize);
            image.rectTransform.localScale = Vector3.zero; // hidden until shown
            trail.tracks.Add(image.rectTransform);
            trail.images.Add(image);
        }
        return trail;
    }

    // The greyish colour of everything "done": circles and tracks
    // Done = bright green with a light white veil on top (like a completed route card): circles and tracks
    public static readonly Color DoneGreen = Color.Lerp(UiKit.GreenColor, Color.white, VeilAmount);
    public const float VeilAmount = 0.45f;               // how much white is laid over "done" things
    public const float WalkedStrength = 1f - VeilAmount;  // tracks: same veil as an alpha
    public static readonly Color DoneGrey = new Color32(0xA7, 0xA1, 0x9A, 255); // = the grey "Completed" button

    // The track picture is brown; a tint cannot make it grey. So its shape (alpha) is copied into a white picture,
    // which can then be tinted to any colour (here: DoneGrey).
    private static Sprite MakeSilhouette(Sprite source)
    {
        Texture2D texture = source.texture;
        RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(texture, target); // works even if the texture is not marked "Read/Write enabled"
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        Color32[] pixels = copy.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(255, 255, 255, pixels[i].a);
        copy.SetPixels32(pixels);
        copy.filterMode = FilterMode.Bilinear;
        copy.Apply();
        return Sprite.Create(copy, new Rect(0, 0, copy.width, copy.height), new Vector2(0.5f, 0.5f), source.pixelsPerUnit);
    }

    private static Vector3 Center(RectTransform rect)
    {
        return rect.TransformPoint(rect.rect.center);
    }

    public void Show(bool animate)
    {
        if (Shown) return;
        Shown = true;
        if (playing != null) StopCoroutine(playing);
        playing = StartCoroutine(Reveal(animate));
    }

    /// <summary>done = walked way (brown with a white veil), otherwise the full brown tracks.</summary>
    public void SetDone(bool done)
    {
        if (isDone == done) return;
        isDone = done;
        SetStrength(done ? WalkedStrength : 1f, false); // walked: still brown, but veiled (lighter), like a completed route card
    }

    public void Hide()
    {
        if (!Shown) return;
        Shown = false;
        if (playing != null) StopCoroutine(playing);
        foreach (RectTransform track in tracks) track.localScale = Vector3.zero;
    }

    private IEnumerator Reveal(bool animate)
    {
        if (!animate)
        {
            SetProgress(1000f);
            yield break;
        }

        float total = (tracks.Count - 1) * StepDelay + PopDuration;
        for (float time = 0f; time < total; time += Time.deltaTime)
        {
            SetProgress(time);
            yield return null;
        }
        SetProgress(1000f);
    }

    // time = seconds since the start; track k starts at k * StepDelay
    private void SetProgress(float time)
    {
        for (int i = 0; i < tracks.Count; i++)
        {
            float t = Mathf.Clamp01((time - i * StepDelay) / PopDuration);
            tracks[i].localScale = Vector3.one * UiTween.EaseOutBack(t);
            Color color = images[i].color;
            color.a = Mathf.Clamp01(t * 3f) * strength; // fades in quickly while it grows
            images[i].color = color;
        }
    }

    private void LateUpdate()
    {
        if (from == null || to == null)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 a = Center(from);
        Vector3 b = Center(to);
        Vector3 direction = b - a;
        float length = direction.magnitude;
        if (length < 1f) return;
        direction /= length;

        // everything in world units: scale converts canvas units to them
        float scale = from.lossyScale.x;
        Vector3 start = a + direction * (from.rect.width * 0.5f * scale + EdgeGap * scale);
        Vector3 end = b - direction * (to.rect.width * 0.5f * scale + EdgeGap * scale);
        Vector3 sideways = new Vector3(-direction.y, direction.x, 0f);
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f; // the picture points up

        for (int i = 0; i < tracks.Count; i++)
        {
            float t = (i + 0.5f) / tracks.Count;
            float side = (i % 2 == 0 ? 1f : -1f) * SideOffset * scale;
            tracks[i].position = Vector3.Lerp(start, end, t) + sideways * side;
            tracks[i].rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }
}

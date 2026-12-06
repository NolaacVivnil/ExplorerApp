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

    private static Sprite trackSprite;

    private RectTransform from;
    private RectTransform to;
    private readonly List<RectTransform> tracks = new List<RectTransform>();
    private readonly List<Image> images = new List<Image>();
    private Coroutine playing;

    public bool Shown { get; private set; }

    /// <summary>Creates the (still hidden) trail as a child of parent. Returns null if the track picture is missing.</summary>
    public static BoarTrail Create(Transform parent, RectTransform from, RectTransform to)
    {
        if (trackSprite == null) trackSprite = UiKit.LoadSprite("Images/boar-track");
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
            Image image = UiKit.NewImage("Track" + i, root, trackSprite, Color.white);
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.rectTransform.sizeDelta = new Vector2(TrackSize, TrackSize);
            image.rectTransform.localScale = Vector3.zero; // hidden until shown
            trail.tracks.Add(image.rectTransform);
            trail.images.Add(image);
        }
        return trail;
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
            color.a = Mathf.Clamp01(t * 3f); // fades in quickly while it grows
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

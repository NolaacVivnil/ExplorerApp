using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Soft shadow made of several light, black copies of the graphic, each moved by its own offset.
///
/// Why not the built-in Shadow / Outline components? Every one of them copies ALL vertices that exist so far, including
/// the copies of the components before it. Several of them on one object multiply each other (4 shadows + 2 outlines =
/// dozens of overlapping copies), the alphas add up and the shadow becomes almost black and far too big.
/// This component copies only the ORIGINAL graphic, once per layer, so the result is exactly what the layers say.
/// </summary>
public class SoftShadow : BaseMeshEffect
{
    /// <summary>One copy of the graphic: moved by (x, y) and drawn black with this alpha (0 - 1).</summary>
    public struct Layer
    {
        public Vector2 offset;
        public float alpha;

        public Layer(float x, float y, float alpha)
        {
            offset = new Vector2(x, y);
            this.alpha = alpha;
        }
    }

    private Layer[] layers = new Layer[0];
    private bool followGraphicAlpha;

    /// <summary>Adds the component and sets its layers. followGraphicAlpha: the shadow fades together with the graphic.</summary>
    public static SoftShadow Add(GameObject target, bool followGraphicAlpha, params Layer[] layers)
    {
        SoftShadow shadow = target.AddComponent<SoftShadow>();
        shadow.layers = layers;
        shadow.followGraphicAlpha = followGraphicAlpha;
        return shadow;
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || layers.Length == 0)
            return;

        List<UIVertex> original = new List<UIVertex>();
        vh.GetUIVertexStream(original);
        if (original.Count == 0)
            return;

        List<UIVertex> result = new List<UIVertex>(original.Count * (layers.Length + 1));

        // The shadow layers first (they end up BEHIND the graphic), the graphic itself last
        for (int i = 0; i < layers.Length; i++)
        {
            Layer layer = layers[i];
            for (int v = 0; v < original.Count; v++)
            {
                UIVertex vertex = original[v];
                vertex.position += new Vector3(layer.offset.x, layer.offset.y, 0f);

                float alpha = layer.alpha;
                if (followGraphicAlpha)
                    alpha *= vertex.color.a / 255f;

                vertex.color = new Color32(0, 0, 0, (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
                result.Add(vertex);
            }
        }

        result.AddRange(original);

        vh.Clear();
        vh.AddUIVertexTriangleStream(result);
    }
}

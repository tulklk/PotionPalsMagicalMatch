using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.VFX
{
    /// <summary>
    /// Feeds the PotionPals/UI/TileDissolve shader through vertex streams (UV1–UV3) instead of material properties,
    /// so every tile keeps sharing ONE material: no per-tile material instances, no leaks, batching preserved.
    /// Animate <see cref="Amount"/> with DOTween (0 = intact, 1 = gone).
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    [DisallowMultipleComponent]
    public sealed class UIDissolveEffect : BaseMeshEffect
    {
        [SerializeField, Range(0f, 1f)] private float amount;
        [SerializeField, Range(0.01f, 0.5f)] private float edgeWidth = 0.2f;
        [SerializeField, Range(0f, 6f)] private float edgeIntensity = 1.4f;
        [SerializeField, ColorUsage(true, true)] private Color edgeColor = new Color(1f, 0.78f, 0.43f, 1f);

        public float Amount
        {
            get => amount;
            set
            {
                value = Mathf.Clamp01(value);
                if (Mathf.Approximately(value, amount)) return;
                amount = value;
                if (graphic != null) graphic.SetVerticesDirty();
            }
        }

        public void SetEdge(Color color, float intensity = -1f)
        {
            edgeColor = color;
            if (intensity >= 0f) edgeIntensity = intensity;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            var rect = graphic.rectTransform.rect;
            float w = Mathf.Max(rect.width, 1f), h = Mathf.Max(rect.height, 1f);
            var vert = new UIVertex();
            var d = new Vector4(amount, edgeWidth, edgeIntensity, 0f);
            var e = new Vector4(edgeColor.r, edgeColor.g, edgeColor.b, 1f);
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vert, i);
                vert.uv1 = d;
                vert.uv2 = e;
                vert.uv3 = new Vector4((vert.position.x - rect.xMin) / w, (vert.position.y - rect.yMin) / h, 0f, 0f);
                vh.SetUIVertex(vert, i);
            }
        }
    }
}

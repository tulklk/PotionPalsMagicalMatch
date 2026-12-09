using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// Full-screen dim with a transparent rounded-rect hole and a feathered edge (one mesh, one draw call, no mask / no
    /// stencil). Raycasts pass through the hole only, so the target stays tappable while everything else is shielded.
    /// The decorative Tutorial_Spotlight sprite is drawn separately — it is never used as the functional cut-out.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SpotlightDimGraphic : MaskableGraphic, ICanvasRaycastFilter, IPointerClickHandler
    {
        [SerializeField] private float feather = 40f;
        [SerializeField] private float cornerRadius = 34f;
        [SerializeField, Range(2, 12)] private int cornerSegments = 7;

        private Rect _hole;
        private Rect _band;
        private bool _hasBand;
        private float _bandSoftness;
        private bool _hasHole;

        /// <summary>False = purely visual (contextual tips never block gameplay).</summary>
        public bool BlocksInput { get; set; } = true;
        private bool _drawHole = true;
        /// <summary>False = the dim is drawn solid (the guided target is lifted above it instead); raycasts still pass through the hole.</summary>
        public bool DrawHole { get => _drawHole; set { if (_drawHole == value) return; _drawHole = value; SetVerticesDirty(); } }
        public bool HasHole => _hasHole;
        public Rect Hole => _hole;
        public bool HasBand => _hasBand;
        public Rect Band => _band;
        public event Action Clicked;

        public void SetHole(Rect localRect)
        {
            if (_hasHole && Approximately(localRect, _hole)) return;
            _hole = localRect;
            _hasHole = true;
            SetVerticesDirty();
        }

        /// <summary>
        /// Draw the dim only inside this horizontal band (local y range; full width), with soft top / bottom edges.
        /// Purely visual: raycast shielding still covers the whole rect.
        /// </summary>
        public void SetBand(float yMin, float yMax, float softness)
        {
            var b = Rect.MinMaxRect(-1f, yMin, 1f, yMax);
            if (_hasBand && Mathf.Abs(b.yMin - _band.yMin) < 0.5f && Mathf.Abs(b.yMax - _band.yMax) < 0.5f && Mathf.Approximately(softness, _bandSoftness)) return;
            _band = b; _bandSoftness = Mathf.Max(0f, softness); _hasBand = true;
            SetVerticesDirty();
        }

        public void ClearBand()
        {
            if (!_hasBand) return;
            _hasBand = false;
            SetVerticesDirty();
        }

        public void ClearHole()
        {
            if (!_hasHole) return;
            _hasHole = false;
            SetVerticesDirty();
        }

        private static bool Approximately(Rect a, Rect b) =>
            Mathf.Abs(a.xMin - b.xMin) < 0.5f && Mathf.Abs(a.yMin - b.yMin) < 0.5f && Mathf.Abs(a.width - b.width) < 0.5f && Mathf.Abs(a.height - b.height) < 0.5f;

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!BlocksInput) return false;
            if (!_hasHole) return true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var local);
            return !_hole.Contains(local);
        }

        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            Color32 solid = color;
            Color32 clear = color; clear.a = 0;
            if (_hasBand)
            {
                // board band only: soft gradient strips at both ends, the hole logic runs inside the solid core
                float y0 = Mathf.Max(r.yMin, _band.yMin), y1 = Mathf.Min(r.yMax, _band.yMax);
                if (y1 - y0 <= 1f) return;
                float s = Mathf.Min(_bandSoftness, (y1 - y0) * 0.5f);
                GradientQuad(vh, r.xMin, y0, r.xMax, y0 + s, clear, solid);
                GradientQuad(vh, r.xMin, y1 - s, r.xMax, y1, solid, clear);
                r = Rect.MinMaxRect(r.xMin, y0 + s, r.xMax, y1 - s);
            }
            // no hole, or the hole lies outside the drawn area (e.g. a booster target under a board-only dim)
            if (!_hasHole || !_drawHole || _hole.center.y < r.yMin || _hole.center.y > r.yMax) { Quad(vh, r.xMin, r.yMin, r.xMax, r.yMax, solid); return; }

            var h = _hole;
            float rad = Mathf.Min(cornerRadius, Mathf.Min(h.width, h.height) * 0.5f);
            var e = new Rect(h.xMin - feather, h.yMin - feather, h.width + feather * 2f, h.height + feather * 2f);

            // 1. four strips around the feathered box E
            Quad(vh, r.xMin, Mathf.Max(e.yMax, r.yMin), r.xMax, r.yMax, solid);                            // top
            Quad(vh, r.xMin, r.yMin, r.xMax, Mathf.Min(e.yMin, r.yMax), solid);                            // bottom
            Quad(vh, r.xMin, Mathf.Max(e.yMin, r.yMin), Mathf.Max(e.xMin, r.xMin), Mathf.Min(e.yMax, r.yMax), solid); // left
            Quad(vh, Mathf.Min(e.xMax, r.xMax), Mathf.Max(e.yMin, r.yMin), r.xMax, Mathf.Min(e.yMax, r.yMax), solid); // right

            // 2. feather ring (inner rounded rect alpha 0 → outer rounded rect alpha 1) + 3. corner fans to E's corners
            Vector2[] centres =
            {
                new Vector2(h.xMax - rad, h.yMax - rad), new Vector2(h.xMin + rad, h.yMax - rad),
                new Vector2(h.xMin + rad, h.yMin + rad), new Vector2(h.xMax - rad, h.yMin + rad),
            };
            Vector2[] boxCorners = { new Vector2(e.xMax, e.yMax), new Vector2(e.xMin, e.yMax), new Vector2(e.xMin, e.yMin), new Vector2(e.xMax, e.yMin) };
            int perCorner = cornerSegments + 1;
            int ringStart = vh.currentVertCount;
            for (int c = 0; c < 4; c++)
                for (int s = 0; s <= cornerSegments; s++)
                {
                    float a = (c * 90f + s * 90f / cornerSegments) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    vh.AddVert(centres[c] + dir * rad, clear, Vector4.zero);
                    vh.AddVert(centres[c] + dir * (rad + feather), solid, Vector4.zero);
                }
            int count = 4 * perCorner;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                int pi = ringStart + i * 2, pj = ringStart + j * 2;
                vh.AddTriangle(pi, pi + 1, pj + 1);
                vh.AddTriangle(pi, pj + 1, pj);
            }
            for (int c = 0; c < 4; c++)
            {
                int corner = vh.currentVertCount;
                vh.AddVert(boxCorners[c], solid, Vector4.zero);
                for (int s = 0; s < cornerSegments; s++)
                {
                    int a = ringStart + (c * perCorner + s) * 2 + 1, b = a + 2;
                    vh.AddTriangle(corner, a, b);
                }
            }
        }

        private static void GradientQuad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 bottom, Color32 top)
        {
            if (x1 - x0 <= 0.01f || y1 - y0 <= 0.01f) return;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), bottom, Vector4.zero);
            vh.AddVert(new Vector3(x0, y1), top, Vector4.zero);
            vh.AddVert(new Vector3(x1, y1), top, Vector4.zero);
            vh.AddVert(new Vector3(x1, y0), bottom, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 c)
        {
            if (x1 - x0 <= 0.01f || y1 - y0 <= 0.01f) return;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), c, Vector4.zero);
            vh.AddVert(new Vector3(x0, y1), c, Vector4.zero);
            vh.AddVert(new Vector3(x1, y1), c, Vector4.zero);
            vh.AddVert(new Vector3(x1, y0), c, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }
    }
}

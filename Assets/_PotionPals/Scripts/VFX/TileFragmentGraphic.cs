using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.VFX
{
    /// <summary>
    /// One ceramic shard: a convex polygon drawn three times in a single mesh — a slightly larger dark rim (edge thickness),
    /// the Tile_Base pixels (light top edge → darker bottom edge) and, when the icon shares the atlas, the ingredient pixels.
    /// The mesh is rebuilt only when a shard is assigned (once per spawn), never per frame; alpha fades via CanvasRenderer.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TileFragmentGraphic : MaskableGraphic
    {
        private Texture _texture;
        private Vector2[] _poly, _icon;
        private Vector2 _centroid;
        private float _size;
        private Vector4 _baseUV, _iconUV;
        private Rect _iconRect;
        private bool _drawBase, _drawIcon, _drawRim;
        private Color32 _rim, _light, _dark;
        private float _rimScale;

        public override Texture mainTexture => _texture != null ? _texture : s_WhiteTexture;

        public void SetShard(ShatterProfile.Fragment f, float tileSize, Texture texture, bool drawBase, Vector4 baseUV, bool drawIcon, Vector4 iconUV,
                             Rect iconRect, bool drawRim, Color rim, Color light, Color dark, float rimScale)
        {
            _poly = f.poly; _icon = f.iconPoly; _centroid = f.centroid; _size = tileSize;
            _texture = texture; _drawBase = drawBase; _baseUV = baseUV; _drawIcon = drawIcon && f.iconPoly != null && f.iconPoly.Length >= 3;
            _iconUV = iconUV; _iconRect = iconRect; _drawRim = drawRim;
            _rim = rim; _light = light; _dark = dark; _rimScale = rimScale;
            raycastTarget = false;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_poly == null || _poly.Length < 3) return;
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (var p in _poly) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            var centreUV = new Vector2((_baseUV.x + _baseUV.z) * 0.5f, (_baseUV.y + _baseUV.w) * 0.5f);
            if (_drawRim) Fan(vh, _poly, _rimScale, _ => centreUV, (_, __) => _rim);
            if (_drawBase)
                Fan(vh, _poly, 1f, p => new Vector2(Mathf.Lerp(_baseUV.x, _baseUV.z, p.x), Mathf.Lerp(_baseUV.y, _baseUV.w, p.y)),
                    (p, _) => Color32.Lerp(_dark, _light, Mathf.InverseLerp(minY, maxY, p.y)));
            if (_drawIcon)
                Fan(vh, _icon, 1f, p => new Vector2(Mathf.Lerp(_iconUV.x, _iconUV.z, (p.x - _iconRect.x) / _iconRect.width),
                                                    Mathf.Lerp(_iconUV.y, _iconUV.w, (p.y - _iconRect.y) / _iconRect.height)),
                    (p, _) => Color32.Lerp(_dark, _light, 0.35f + 0.65f * Mathf.InverseLerp(minY, maxY, p.y)));
        }

        private void Fan(VertexHelper vh, Vector2[] poly, float scale, System.Func<Vector2, Vector2> uv, System.Func<Vector2, int, Color32> col)
        {
            int start = vh.currentVertCount;
            var c = Vector2.zero;
            foreach (var p in poly) c += p;
            c /= poly.Length;
            vh.AddVert(Local(c, scale), col(c, 0), uv(c));
            for (int i = 0; i < poly.Length; i++) vh.AddVert(Local(poly[i], scale), col(poly[i], i), uv(poly[i]));
            for (int i = 0; i < poly.Length; i++) vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % poly.Length);
        }

        // tile space → this shard's local pixels (shard pivot = its centroid)
        private Vector3 Local(Vector2 p, float scale) => (Vector3)((p - _centroid) * _size * scale);
    }
}

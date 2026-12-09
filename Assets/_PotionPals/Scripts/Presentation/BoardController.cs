using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Core;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Spawns the board from a LevelDefinition and keeps tile visuals in sync with the GameSession.
    /// Logical position (board units) → anchored pixels: the tile size is fitted to the board rect (3–72 tile layouts),
    /// capped by LevelDefinition.maxTileSize, with compact visual spacing. Layers are drawn bottom → top.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardController : MonoBehaviour
    {
        [SerializeField] private RectTransform boardRoot;
        [SerializeField] private TileView tilePrefab;
        [SerializeField] private float tileSize = 184f;
        [Tooltip("Upper layers are nudged up a little so the stack reads as depth.")]
        [SerializeField] private float layerLift = 8f;
        [Tooltip("Smallest tile size allowed when fitting (keeps tiles readable on phones).")]
        [SerializeField] private float minPitch = 100f;
        [Tooltip("Multiplies the maxTileSize cap of real boards (> 12 tiles): big, chunky tiles whenever the board rect has room (the fit still wins).")]
        [SerializeField, Range(1f, 1.6f)] private float maxTileScale = 1.2f;

        public event Action<TileView> TileClicked;

        private readonly Dictionary<int, TileView> _views = new Dictionary<int, TileView>();
        private readonly Dictionary<int, Vector2> _home = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, int> _drawOrder = new Dictionary<int, int>();
        private float _scale = 1f;

        public IReadOnlyDictionary<int, TileView> Views => _views;
        /// <summary>Tile size currently used on the board (after fitting).</summary>
        public float TileSize => tileSize * _scale;
        public RectTransform Root => boardRoot;

        /// <summary>Visual pitch as a fraction of the tile rect, measured on Tile_Base (alpha ≥ 64): the opaque face fills 0.855 × 0.852
        /// of the rect (incl. the bottom edge). Pitch = face + a ~1 px hairline, so same-layer neighbours sit flush.</summary>
        public const float PitchX = 0.86f, PitchY = 0.856f, FaceW = 0.855f, FaceH = 0.852f;

        /// <summary>Union of the tile faces in boardRoot local space (independent of the spawn animation).</summary>
        public Rect ContentRectLocal { get; private set; }
        /// <summary>Tile rect size in px on this board (after fitting).</summary>
        public float TileSizePx => tileSize * _scale;

        public void Build(LevelDefinition level, GameSession session, MotionSettings motion, bool animate)
        {
            Clear();
            var layout = session.Layout;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            int maxLayer = 0;
            for (int i = 0; i < layout.TileCount; i++)
            {
                minX = Mathf.Min(minX, layout.X[i]); maxX = Mathf.Max(maxX, layout.X[i]);
                minY = Mathf.Min(minY, layout.Y[i]); maxY = Mathf.Max(maxY, layout.Y[i]);
                maxLayer = Mathf.Max(maxLayer, layout.Layers[i]);
            }
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f;
            float spanX = maxX - minX, spanY = maxY - minY;
            var area = boardRoot.rect.size;
            // largest tile that fits the gameplay area (rect-driven, so taller phones get bigger boards), capped per level
            float fit = Mathf.Min(area.x / (PitchX * spanX + FaceW), (area.y - maxLayer * layerLift) / (PitchY * spanY + FaceH));
            // real boards get the bigger cap; small teaching boards (a few tiles) keep their authored size
            float maxTile = (level != null && level.maxTileSize > 0f ? level.maxTileSize : tileSize) * (layout.TileCount > 12 ? maxTileScale : 1f);
            float t = Mathf.Clamp(fit, minPitch, maxTile);
            _scale = t / tileSize;
            float px = t * PitchX, py = t * PitchY;
            float lift = layerLift * _scale;
            ContentRectLocal = new Rect(boardRoot.rect.center.x - (spanX * px + t * FaceW) * 0.5f, boardRoot.rect.center.y - (spanY * py + t * FaceH) * 0.5f,
                                        spanX * px + t * FaceW, spanY * py + t * FaceH + maxLayer * lift);
            // the tile keeps its authored size and is scaled as a whole, so hitbox, icon, highlight and FX anchor stay proportional
            float size = tileSize;

            // draw bottom layer first so upper tiles render (and raycast) on top
            var order = new List<int>();
            for (int i = 0; i < layout.TileCount; i++) order.Add(i);
            order.Sort((a, b) => layout.Layers[a] != layout.Layers[b] ? layout.Layers[a].CompareTo(layout.Layers[b]) : a.CompareTo(b));

            int k = 0;
            foreach (var id in order)
            {
                var view = Instantiate(tilePrefab, boardRoot);
                view.Bind(id, level.tileTypes[layout.Types[id]]);
                var rt = (RectTransform)view.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = Vector2.one * size;
                var home = new Vector2((layout.X[id] - cx) * px, (layout.Y[id] - cy) * py + layout.Layers[id] * lift);
                rt.anchoredPosition = home;
                _home[id] = home;
                _drawOrder[id] = k;
                view.SetBlocked(session.IsBlocked(id));
                view.Clicked += OnTileClicked;
                _views[id] = view;

                rt.localScale = Vector3.one * _scale;
                if (animate)
                {
                    rt.localScale = Vector3.zero;
                    rt.DOScale(_scale, motion.spawnDuration).SetEase(motion.spawnEase).SetDelay(k * motion.spawnStagger * Mathf.Min(1f, 24f / layout.TileCount)).SetLink(view.gameObject);
                }
                k++;
            }
        }

        public void RefreshBlocked(GameSession session, IEnumerable<int> changed, float duration)
        {
            foreach (var id in changed)
                if (_views.TryGetValue(id, out var v)) v.SetBlocked(session.IsBlocked(id), duration);
        }

        public void RefreshAllBlocked(GameSession session, float duration)
        {
            foreach (var kv in _views) kv.Value.SetBlocked(session.IsBlocked(kv.Key), duration);
        }

        /// <summary>Removes the view from the board bookkeeping (the tray takes ownership).</summary>
        public TileView Detach(int id)
        {
            if (!_views.TryGetValue(id, out var v)) return null;
            _views.Remove(id);
            v.Clicked -= OnTileClicked;
            v.SetBlocked(false);
            return v;
        }

        /// <summary>World position of a tile's board slot (Undo flight target).</summary>
        public Vector3 HomeWorldPosition(int id) =>
            _home.TryGetValue(id, out var p) ? boardRoot.TransformPoint(new Vector3(p.x, p.y, 0f) + (Vector3)RootCenterOffset()) : boardRoot.position;

        /// <summary>Undo: the board takes the view back at its authored slot and draw order.</summary>
        public void Reattach(TileView v, GameSession session)
        {
            if (v == null) return;
            int id = v.TileId;
            var rt = (RectTransform)v.transform;
            rt.SetParent(boardRoot, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.one * tileSize;
            rt.anchoredPosition = _home.TryGetValue(id, out var h) ? h : Vector2.zero;
            rt.localScale = Vector3.one * _scale;
            rt.localRotation = Quaternion.identity;
            int below = 0;
            int mine = _drawOrder.TryGetValue(id, out var o) ? o : int.MaxValue;
            foreach (var kv in _views) if (_drawOrder.TryGetValue(kv.Key, out var ko) && ko < mine) below++;
            rt.SetSiblingIndex(below);
            _views[id] = v;
            v.Clicked -= OnTileClicked;
            v.Clicked += OnTileClicked;
            v.RestoreBoardLook();
            v.SetBlocked(session.IsBlocked(id));
        }

        /// <summary>Shuffle: refresh every board tile's ingredient from the session types.</summary>
        public void RebindTypes(LevelDefinition level, GameSession session)
        {
            foreach (var kv in _views) kv.Value.SetDefinition(level.tileTypes[session.Layout.Types[kv.Key]]);
        }

        public void Clear()
        {
            foreach (var v in _views.Values)
            {
                if (v == null) continue;
                v.KillTweens();
                Destroy(v.gameObject);
            }
            _views.Clear();
            _home.Clear();
            _drawOrder.Clear();
        }

        // anchoredPosition is relative to the anchor (rect centre); TransformPoint expects pivot-relative local space
        private Vector2 RootCenterOffset() => boardRoot.rect.center;

        private void OnTileClicked(TileView v) => TileClicked?.Invoke(v);
    }
}

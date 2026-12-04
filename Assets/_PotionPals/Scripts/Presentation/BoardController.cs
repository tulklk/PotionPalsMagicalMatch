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
    /// Logical position (board units) → anchored pixels via <see cref="pitch"/>; layers are drawn in order.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoardController : MonoBehaviour
    {
        [SerializeField] private RectTransform boardRoot;
        [SerializeField] private TileView tilePrefab;
        [SerializeField] private float tileSize = 184f;
        [SerializeField] private float pitch = 192f;
        [Tooltip("Upper layers are nudged up a little so the stack reads as depth.")]
        [SerializeField] private float layerLift = 6f;

        public event Action<TileView> TileClicked;

        private readonly Dictionary<int, TileView> _views = new Dictionary<int, TileView>();
        public IReadOnlyDictionary<int, TileView> Views => _views;
        public float TileSize => tileSize;

        public void Build(LevelDefinition level, GameSession session, MotionSettings motion, bool animate)
        {
            Clear();
            var layout = session.Layout;
            float cx = 0f, cy = 0f;
            for (int i = 0; i < layout.TileCount; i++) { cx += layout.X[i]; cy += layout.Y[i]; }
            cx /= layout.TileCount; cy /= layout.TileCount;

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
                rt.sizeDelta = Vector2.one * tileSize;
                rt.anchoredPosition = new Vector2((layout.X[id] - cx) * pitch, (layout.Y[id] - cy) * pitch + layout.Layers[id] * layerLift);
                view.SetBlocked(session.IsBlocked(id));
                view.Clicked += OnTileClicked;
                _views[id] = view;

                if (animate)
                {
                    rt.localScale = Vector3.zero;
                    rt.DOScale(1f, motion.spawnDuration).SetEase(motion.spawnEase).SetDelay(k * motion.spawnStagger).SetLink(view.gameObject);
                }
                k++;
            }
        }

        public void RefreshBlocked(GameSession session, IEnumerable<int> changed, float duration)
        {
            foreach (var id in changed)
                if (_views.TryGetValue(id, out var v)) v.SetBlocked(session.IsBlocked(id), duration);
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

        public void Clear()
        {
            foreach (var v in _views.Values)
            {
                if (v == null) continue;
                v.KillTweens();
                Destroy(v.gameObject);
            }
            _views.Clear();
        }

        private void OnTileClicked(TileView v) => TileClicked?.Invoke(v);
    }
}

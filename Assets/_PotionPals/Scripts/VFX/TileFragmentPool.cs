using System.Collections.Generic;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// Pool of <see cref="TileShatterEffect"/> (each holds up to 18 shards). Instances are created lazily and reused; the
    /// number of simultaneously breaking tiles is capped (oldest effect is recycled), so chained matches never pile up.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TileFragmentPool : MonoBehaviour
    {
        [SerializeField] private TileShatterEffect prefab;
        [SerializeField] private ShatterProfile profile;
        [SerializeField] private RectTransform container;
        [SerializeField, Range(3, 30)] private int maxActive = 12;
        [Tooltip("Shard scale relative to the breaking tile (1 = exactly the swollen tile the player sees).")]
        [SerializeField, Range(1f, 2.5f)] private float sizeBoost = 1f;

        private readonly Stack<TileShatterEffect> _free = new Stack<TileShatterEffect>();
        private readonly List<TileShatterEffect> _active = new List<TileShatterEffect>();

        public int ActiveCount => _active.Count;
        public int InstanceCount { get; private set; }
        public int SpawnCount { get; private set; }
        public ShatterProfile Profile => profile;

        /// <summary>Breaks one tile. <paramref name="tileTransform"/> gives position / rotation / scale (the view is destroyed right after).</summary>
        public TileShatterEffect Shatter(RectTransform tileTransform, Sprite baseSprite, Sprite iconSprite, float power, Color rimTint, int pieces = 0)
        {
            if (prefab == null || profile == null || tileTransform == null) return null;
            if (_active.Count >= maxActive) _active[0].Release(); // cap: recycle the oldest
            var e = _free.Count > 0 ? _free.Pop() : null;
            if (e == null)
            {
                e = Instantiate(prefab, container != null ? container : transform);
                e.Pool = this;
                InstanceCount++;
            }
            var rt = (RectTransform)e.transform;
            rt.position = tileTransform.position;
            var parentScale = rt.parent != null ? rt.parent.lossyScale.x : 1f;
            rt.localScale = Vector3.one * (tileTransform.lossyScale.x / Mathf.Max(1e-5f, parentScale) * sizeBoost);
            rt.localRotation = Quaternion.identity;
            rt.SetAsLastSibling();
            _active.Add(e);
            SpawnCount++;
            e.Play(profile, baseSprite, iconSprite, tileTransform.rect.width, power, rimTint, pieces);
            return e;
        }

        internal void Return(TileShatterEffect e)
        {
            if (!_active.Remove(e)) return;
            e.gameObject.SetActive(false);
            _free.Push(e);
        }

        public void StopAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--) _active[i].Release();
        }
    }
}

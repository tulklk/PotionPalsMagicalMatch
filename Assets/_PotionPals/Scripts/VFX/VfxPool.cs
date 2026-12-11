using System.Collections.Generic;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>Minimal per-prefab pool. Instances live under <see cref="container"/> (a layer inside the canvas).</summary>
    [DisallowMultipleComponent]
    public sealed class VfxPool : MonoBehaviour
    {
        [SerializeField] private Transform container;

        private readonly Dictionary<VfxEffect, Stack<VfxEffect>> _free = new Dictionary<VfxEffect, Stack<VfxEffect>>();
        private readonly List<VfxEffect> _active = new List<VfxEffect>();
        public int ActiveCount => _active.Count;
        public int InstanceCount { get; private set; }

        public VfxEffect Spawn(VfxEffect prefab, Vector3 worldPosition, Color tint)
        {
            if (prefab == null) return null;
            if (!_free.TryGetValue(prefab, out var stack)) _free[prefab] = stack = new Stack<VfxEffect>();
            VfxEffect e = null;
            while (stack.Count > 0 && e == null) e = stack.Pop();
            if (e == null)
            {
                e = Instantiate(prefab, container != null ? container : transform);
                e.Pool = this; e.Key = prefab;
                InstanceCount++;
            }
            var p = worldPosition;
            if (container != null) p.z = container.position.z;
            e.transform.position = p;
            e.transform.localScale = Vector3.one; // a previous user may have scaled this instance (combo spell, fireworks)
            e.gameObject.SetActive(true);
            _active.Add(e);
            e.Play(tint);
            return e;
        }

        internal void Return(VfxEffect e)
        {
            if (e == null) return;
            if (!_active.Remove(e)) return;
            e.gameObject.SetActive(false);
            if (e.Key != null) _free[e.Key].Push(e);
        }

        /// <summary>Instantly recycles every active effect (Replay / Home).</summary>
        public void StopAll()
        {
            for (int i = _active.Count - 1; i >= 0; i--) _active[i].Release();
        }
    }
}

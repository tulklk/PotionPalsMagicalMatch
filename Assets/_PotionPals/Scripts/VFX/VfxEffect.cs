using DG.Tweening;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// One pooled visual effect (one or more Particle Systems, optional TrailRenderer).
    /// Tint is applied through startColor (vertex colour) so all effects share their materials.
    /// Sizes are authored in canvas pixels (scalingMode = Hierarchy under the canvas).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VfxEffect : MonoBehaviour
    {
        [Tooltip("Systems whose start colour follows the tint (others keep their authored colours).")]
        [SerializeField] private ParticleSystem[] tintable = new ParticleSystem[0];
        [Tooltip("Seconds before the effect returns to the pool. <= 0 = looping until Release().")]
        [SerializeField] private float lifetime = 1f;
        [SerializeField] private TrailRenderer trail;
        [SerializeField] private float trailWidthPx = 40f;

        internal VfxPool Pool;
        internal VfxEffect Key;
        private ParticleSystem[] _all;
        private Tween _release;
        private Transform _follow;

        public bool IsLooping => lifetime <= 0f;

        private void Awake() => _all = GetComponentsInChildren<ParticleSystem>(true);

        public void Play(Color tint)
        {
            if (_all == null) Awake();
            // vertex colours clamp at 1: an HDR tint would turn white. Keep hue, let the material intensity provide HDR.
            float max = Mathf.Max(tint.r, Mathf.Max(tint.g, tint.b));
            if (max > 1f) { tint.r /= max; tint.g /= max; tint.b /= max; }
            foreach (var ps in tintable)
            {
                var main = ps.main;
                var c = tint; c.a = main.startColor.color.a > 0f ? main.startColor.color.a : 1f;
                main.startColor = c;
            }
            if (trail != null)
            {
                trail.Clear();
                trail.widthMultiplier = trailWidthPx * transform.lossyScale.x;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                          new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
                trail.colorGradient = g;
                trail.emitting = true;
            }
            foreach (var ps in _all) { ps.Clear(true); }
            if (_all.Length > 0) _all[0].Play(true);
            _release?.Kill();
            if (lifetime > 0f) _release = DOVirtual.DelayedCall(lifetime, Release, false).SetLink(gameObject);
        }

        /// <summary>Follow a transform every frame (used by trails / energy orbs).</summary>
        public void Follow(Transform target) => _follow = target;

        /// <summary>Stop emitting and return to the pool once the remaining particles have faded.</summary>
        public void StopAndRelease(float fade = 0.4f)
        {
            _follow = null;
            foreach (var ps in _all) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (trail != null) trail.emitting = false;
            _release?.Kill();
            _release = DOVirtual.DelayedCall(fade, Release, false).SetLink(gameObject);
        }

        public void Release()
        {
            _release?.Kill();
            _release = null;
            _follow = null;
            transform.DOKill();
            if (Pool != null) Pool.Return(this); else gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_follow != null) transform.position = _follow.position;
        }
    }
}

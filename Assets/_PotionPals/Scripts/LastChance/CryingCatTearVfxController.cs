using UnityEngine;

namespace PotionPals.LastChance
{
    /// <summary>
    /// The crying water: two tear stream ribbons, falling droplets, ground splashes, a puddle that grows (capped) while the
    /// cat cries and ripples across it. <see cref="tearFlow"/> is keyed by every Animator clip (the clip decides how hard the
    /// cat cries at each moment); <see cref="Intensity"/> is the gameplay multiplier (CryIntensity). Stopping drains the
    /// streams, lets live droplets finish their lifetime and fades the puddle — nothing switches off in one frame.
    /// Particles are emitted with EmitParams (no Instantiate / Destroy) on unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(4)]
    public sealed class CryingCatTearVfxController : MonoBehaviour
    {
        [Tooltip("Animated by the crying clips (0 = dry, 1 = crying, >1 = sobbing burst).")]
        public float tearFlow;

        [SerializeField] private TearStreamRibbon streamLeft;
        [SerializeField] private TearStreamRibbon streamRight;
        [SerializeField] private ParticleSystem droplets;
        [SerializeField] private ParticleSystem splashDrops;
        [SerializeField] private ParticleSystem ripples;
        [SerializeField] private SpriteRenderer splashLeft;
        [SerializeField] private SpriteRenderer splashRight;
        [SerializeField] private SpriteRenderer puddle;
        [SerializeField] private Color dropColor = new Color(0.62f, 0.9f, 1f, 0.95f);

        [Header("Rates (per side, at flow 1)")]
        [SerializeField] private float dropletsPerSecond = 11f;
        [SerializeField] private float splashPerSecond = 9f;
        [SerializeField] private float ripplesPerSecond = 2.6f;
        [Header("Puddle")]
        [SerializeField] private Vector2 puddleScaleRange = new Vector2(0.8f, 1.15f);
        [Tooltip("Seconds of crying until the puddle reaches its maximum size.")]
        [SerializeField] private float puddleGrowTime = 4.5f;
        [Range(0f, 1f)] [SerializeField] private float quality = 1f;

        /// <summary>Gameplay multiplier (CryIntensity). 0 stops the water.</summary>
        public float Intensity { get; set; } = 1f;
        /// <summary>Low / Medium / High VFX quality: scales particle counts, never the streams.</summary>
        public float Quality { get => quality; set => quality = Mathf.Clamp01(value); }
        public float CurrentFlow => _flow;
        public float PuddleAmount => _puddle;
        public TearStreamRibbon StreamLeft => streamLeft;
        public TearStreamRibbon StreamRight => streamRight;
        public float Alpha { get; set; } = 1f;

        private float _flow, _puddle, _puddleAlpha, _dropAcc, _splashAcc, _rippleAcc, _time;
        private Vector3 _puddleBase, _splashBaseL, _splashBaseR;
        private bool _cached;

        private void Cache()
        {
            if (_cached) return;
            _cached = true;
            if (puddle != null) _puddleBase = puddle.transform.localScale;
            if (splashLeft != null) _splashBaseL = splashLeft.transform.localScale;
            if (splashRight != null) _splashBaseR = splashRight.transform.localScale;
        }

        public void ResetWater()
        {
            Cache();
            _flow = _puddle = _puddleAlpha = _dropAcc = _splashAcc = _rippleAcc = _time = 0f;
            tearFlow = 0f;
            streamLeft?.ResetStream(); streamRight?.ResetStream();
            foreach (var ps in new[] { droplets, splashDrops, ripples }) if (ps != null) ps.Clear(true);
            Apply(0f);
        }

        /// <summary>A sob: a short gush plus a spray of drops from both eyes.</summary>
        public void SobBurst()
        {
            Burst(streamLeft, 5, 0.1f, 0.35f, 1.3f);
            Burst(streamRight, 5, 0.1f, 0.35f, 1.3f);
        }

        /// <summary>The paw wipes the eye: a few drops flick outward.</summary>
        public void WipeSplash(bool right)
        {
            var s = right ? streamRight : streamLeft;
            Burst(s, 7, 0f, 0.08f, 1.8f);
        }

        private void LateUpdate() => Step(Time.unscaledDeltaTime);

        public void Step(float dt)
        {
            Cache();
            if (dt <= 0f) return;
            _time += dt;
            float target = Mathf.Max(0f, tearFlow) * Intensity;
            _flow = Mathf.MoveTowards(_flow, target, dt * (target > _flow ? 4f : 2.2f));
            if (streamLeft != null) { streamLeft.Flow = _flow; streamLeft.Alpha = Alpha; streamLeft.Step(dt); }
            if (streamRight != null) { streamRight.Flow = _flow; streamRight.Alpha = Alpha; streamRight.Step(dt); }

            bool landing = (streamLeft != null && streamLeft.Reach >= 0.98f) || (streamRight != null && streamRight.Reach >= 0.98f);
            float q = Mathf.Lerp(0.35f, 1f, quality);
            if (_flow > 0.08f)
            {
                _dropAcc += dropletsPerSecond * q * Mathf.Clamp(_flow, 0f, 1.6f) * dt * 2f;
                while (_dropAcc >= 1f) { _dropAcc -= 1f; EmitDrop(Random.value < 0.5f ? streamLeft : streamRight, Random.Range(0.15f, 0.7f), 0.45f); }
                if (landing)
                {
                    _splashAcc += splashPerSecond * q * Mathf.Clamp(_flow, 0f, 1.5f) * dt * 2f;
                    while (_splashAcc >= 1f) { _splashAcc -= 1f; EmitSplash(Random.value < 0.5f ? streamLeft : streamRight); }
                }
                _puddle = Mathf.Min(1f, _puddle + dt / Mathf.Max(0.1f, puddleGrowTime) * Mathf.Clamp01(_flow));
                _puddleAlpha = Mathf.MoveTowards(_puddleAlpha, 1f, dt * 2.5f);
            }
            else _puddleAlpha = Mathf.MoveTowards(_puddleAlpha, 0f, dt * 1.6f); // the puddle dries up softly
            if (_puddleAlpha > 0.2f && _flow > 0.05f)
            {
                _rippleAcc += ripplesPerSecond * q * dt;
                while (_rippleAcc >= 1f) { _rippleAcc -= 1f; EmitRipple(); }
            }
            Apply(landing ? Mathf.Clamp01(_flow) : 0f);
        }

        private void Apply(float splash)
        {
            if (puddle != null)
            {
                float s = Mathf.Lerp(puddleScaleRange.x, puddleScaleRange.y, Smooth(_puddle));
                puddle.transform.localScale = new Vector3(_puddleBase.x * s, _puddleBase.y * s, 1f);
                var c = puddle.color; c.a = 0.88f * _puddleAlpha * Alpha; puddle.color = c;
            }
            SplashSprite(splashLeft, _splashBaseL, splash, 0f);
            SplashSprite(splashRight, _splashBaseR, splash, 1.7f);
        }

        private void SplashSprite(SpriteRenderer sr, Vector3 baseScale, float amount, float phase)
        {
            if (sr == null) return;
            // a churning splash where the stream lands: soft scale in / out, never higher than its base
            float boil = Mathf.Sin(_time * 11f + phase) * 0.07f, hop = Mathf.Sin(_time * 13.5f + phase * 2f) * 0.12f;
            float a = Smooth(amount);
            sr.transform.localScale = new Vector3(baseScale.x * a * (1f + boil), baseScale.y * a * (0.9f + hop), 1f);
            var c = sr.color; c.a = 0.9f * a * Alpha; sr.color = c;
            sr.enabled = a > 0.01f;
        }

        private void Burst(TearStreamRibbon s, int count, float tMin, float tMax, float speed)
        {
            if (s == null || !s.Visible) return;
            for (int i = 0; i < count; i++) EmitDrop(s, Random.Range(tMin, tMax), speed);
        }

        private void EmitDrop(TearStreamRibbon s, float t, float speed)
        {
            if (droplets == null || s == null || !s.Visible) return;
            var p = new ParticleSystem.EmitParams
            {
                // drops break off the outer edge of the water (never from the middle of the stream)
                position = droplets.transform.InverseTransformPoint(s.EdgePointWorld(t, Random.value < 0.75f ? s.Side : -s.Side)),
                velocity = new Vector3(s.Side * Random.Range(0.25f, 1f) * speed, Random.Range(0.05f, 0.7f) * speed, 0f),
                startSize = Random.Range(0.06f, 0.13f),
                startLifetime = Random.Range(0.3f, 0.55f),
                startColor = dropColor,
                rotation = Random.Range(-15f, 15f),
                applyShapeToPosition = false,
            };
            droplets.Emit(p, 1);
        }

        private void EmitSplash(TearStreamRibbon s)
        {
            if (splashDrops == null || s == null) return;
            var g = splashDrops.transform.InverseTransformPoint(s.GroundWorld);
            float dir = Random.value < 0.7f ? s.Side : -s.Side; // most of the splash kicks outward
            float force = Mathf.Lerp(0.8f, 1.35f, Mathf.Clamp01(_flow - 0.5f));    // harder sobbing, livelier splash
            var p = new ParticleSystem.EmitParams
            {
                position = g + new Vector3(Random.Range(-0.05f, 0.05f), 0.04f, 0f),
                velocity = new Vector3(dir * Random.Range(0.4f, 1.1f) * force, Random.Range(0.45f, 1f) * force, 0f),
                startSize = Random.Range(0.04f, 0.09f),
                startLifetime = Random.Range(0.22f, 0.38f),
                startColor = dropColor,
                applyShapeToPosition = false,
            };
            splashDrops.Emit(p, 1);
        }

        private void EmitRipple()
        {
            if (ripples == null || puddle == null) return;
            // ripples spread from where the water lands (sometimes elsewhere on the puddle)
            Vector3 at;
            var s = Random.value < 0.5f ? streamLeft : streamRight;
            if (Random.value < 0.75f && s != null && s.Reach >= 0.98f) at = ripples.transform.InverseTransformPoint(s.GroundWorld) + new Vector3(Random.Range(-0.06f, 0.06f), 0f, 0f);
            else
            {
                var centre = ripples.transform.InverseTransformPoint(puddle.transform.position);
                float span = 0.8f * Mathf.Lerp(puddleScaleRange.x, puddleScaleRange.y, _puddle);
                at = centre + new Vector3(Random.Range(-span, span), Random.Range(-0.03f, 0.03f), 0f);
            }
            var p = new ParticleSystem.EmitParams
            {
                position = at,
                velocity = Vector3.zero,
                startSize = Random.Range(0.35f, 0.6f),
                startLifetime = Random.Range(0.8f, 1.1f),
                startColor = new Color(0.8f, 0.96f, 1f, 0.7f * _puddleAlpha),
                applyShapeToPosition = false,
            };
            ripples.Emit(p, 1);
        }

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }
}

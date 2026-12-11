using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// Continuous fireworks for the result screen: rockets launch from the two outer ends of the title ribbon, arc outwards and up
    /// with a glowing trail, then burst (colourful spark shower + golden firework bloom + flash), alternating left / right for as
    /// long as the screen is shown. Built once in code on the Overlay sorting layer (above the screen), reusing existing particle
    /// materials, so nothing needs wiring. Everything is emitted into 4 shared systems (no per-burst objects, no per-frame allocation).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SideFireworks : MonoBehaviour
    {
        private RectTransform _space, _ribbon;
        private ParticleSystem _sparks, _bloom, _flash, _trail;
        private bool _running;
        private float _next, _t;
        private int _side, _shot;
        private System.Random _rng = new System.Random(5);
        // two rockets in flight at most
        private readonly Rocket[] _rockets = { new Rocket(), new Rocket(), new Rocket(), new Rocket() };
        private readonly Vector3[] _corners = new Vector3[4];

        private sealed class Rocket { public bool on; public Vector2 from, to; public float age, dur; public Color c; }

        private static readonly Color[] Colours =
        {
            new Color(1f, 0.82f, 0.32f), new Color(1f, 0.45f, 0.72f), new Color(0.45f, 0.86f, 1f),
            new Color(0.78f, 0.52f, 1f), new Color(0.52f, 1f, 0.66f), new Color(1f, 0.62f, 0.3f),
        };

        private float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        /// <param name="space">Full-screen rect the fireworks live in.</param>
        /// <param name="ribbon">The title ribbon: rockets leave from its two outer ends.</param>
        public static SideFireworks Ensure(RectTransform space, RectTransform ribbon, Material star, Material bloom, Material glow, string layer, int order)
        {
            var f = space.GetComponentInChildren<SideFireworks>(true);
            if (f == null)
            {
                var go = new GameObject("SideFireworks", typeof(RectTransform)) { layer = space.gameObject.layer };
                go.SetActive(false); // a new ParticleSystem would start playing (and refuse its settings) while active
                var rt = (RectTransform)go.transform;
                rt.SetParent(space, false);
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                f = go.AddComponent<SideFireworks>();
                f._sparks = Sys(rt, "Sparks", star, layer, order + 2, 700, 1.6f);
                f._bloom = Sys(rt, "Bloom", bloom != null ? bloom : glow, layer, order, 20, 1f);
                f._flash = Sys(rt, "Flash", glow, layer, order + 1, 20, 0.3f);
                f._trail = Sys(rt, "Trail", glow, layer, order + 1, 300, 0.35f);
                Spark(f._sparks); Bloom(f._bloom, bloom != null); Fade(f._flash, 1f); Fade(f._trail, 0.9f); Shrink(f._trail);
                go.SetActive(true);
            }
            f._space = (RectTransform)f.transform;
            f._ribbon = ribbon;
            f.transform.SetAsLastSibling();
            return f;
        }

        private static ParticleSystem Sys(Transform parent, string name, Material mat, string layer, int order, int max, float life)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var m = ps.main;
            m.playOnAwake = false; m.loop = true; m.duration = 1f; m.useUnscaledTime = true;
            m.startLifetime = life; m.startSpeed = 0f; m.startSize = 20f;
            m.simulationSpace = ParticleSystemSimulationSpace.Local; m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m.maxParticles = max;
            var em = ps.emission; em.enabled = false;          // everything is emitted by hand
            var sh = ps.shape; sh.enabled = false;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View;
            r.sortingLayerName = layer; r.sortingOrder = order; r.maxParticleSize = 4f; r.minParticleSize = 0f;
            return ps;
        }

        private static AnimationCurve K(float a, float b) => new AnimationCurve(new Keyframe(0f, a), new Keyframe(1f, b));

        private static void Fade(ParticleSystem ps, float a0)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a0 * 0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        private static void Shrink(ParticleSystem ps) { var s = ps.sizeOverLifetime; s.enabled = true; s.size = new ParticleSystem.MinMaxCurve(1f, K(1f, 0.1f)); }

        private static void Spark(ParticleSystem ps)
        {
            // the burst's own velocity slows (drag) while a light pull drags the sparks down: a willow-like shower
            var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 0f; lv.dampen = 0.06f;
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(1f, K(0f, 0f)); v.z = new ParticleSystem.MinMaxCurve(1f, K(0f, 0f));
            v.y = new ParticleSystem.MinMaxCurve(1f, K(0f, -260f));
            var rol = ps.rotationOverLifetime; rol.enabled = true; rol.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); // white-hot → the burst colour → fade (twinkle via size)
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var s = ps.sizeOverLifetime; s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.75f), new Keyframe(0.8f, 1f), new Keyframe(0.9f, 0.5f), new Keyframe(1f, 0.1f)));
        }

        private static void Bloom(ParticleSystem ps, bool sheet)
        {
            if (sheet)
            {
                var t = ps.textureSheetAnimation; t.enabled = true;
                t.mode = ParticleSystemAnimationMode.Grid; t.numTilesX = 6; t.numTilesY = 6;
                t.animation = ParticleSystemAnimationType.WholeSheet;
                t.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0, 1, 0.9999f));
            }
            else Fade(ps, 0.8f);
        }

        public bool Running => _running;

        public void Begin(float delay = 0.35f)
        {
            _running = true; _t = 0f; _next = delay; _side = 0; _shot = 0;
            foreach (var r in _rockets) r.on = false;
            foreach (var ps in new[] { _sparks, _bloom, _flash, _trail }) { ps.Clear(); ps.Play(); }
        }

        /// <summary>Stops launching; what is in the air finishes (or is cleared right away).</summary>
        public void Stop(bool clear = false)
        {
            _running = false;
            foreach (var r in _rockets) r.on = false;
            if (clear) foreach (var ps in new[] { _sparks, _bloom, _flash, _trail }) if (ps != null) ps.Clear();
        }

        private void Update() => Step(Time.unscaledDeltaTime);

        /// <summary>Advances the show (Update; also callable directly for previews).</summary>
        public void Step(float dt)
        {
            dt = Mathf.Min(dt, 0.1f);
            _t += dt;
            if (_running && _t >= _next) { Launch(); if (_shot % 3 == 0) Launch(); _next = _t + R(0.3f, 0.5f); } // every third volley: both sides at once
            for (int i = 0; i < _rockets.Length; i++)
            {
                var r = _rockets[i];
                if (!r.on) continue;
                r.age += dt;
                float k = Mathf.Clamp01(r.age / r.dur);
                float e = 1f - (1f - k) * (1f - k);                  // fast launch, slowing near the top
                var p = Vector2.Lerp(r.from, r.to, e) + new Vector2(0f, Mathf.Sin(k * Mathf.PI) * 40f);
                Emit(_trail, p, Vector2.zero, R(14f, 22f), Color.Lerp(Color.white, r.c, 0.4f), 0.35f);
                if (k >= 1f) { r.on = false; Burst(r.to, r.c); }
            }
        }

        private void Launch()
        {
            if (_space == null) return;
            Rocket r = null;
            foreach (var x in _rockets) if (!x.on) { r = x; break; }
            if (r == null) return;
            float dir = _side == 0 ? -1f : 1f;
            _side ^= 1;
            // the ribbon's outer end on that side (in this rect's local space)
            Vector2 from;
            if (_ribbon != null)
            {
                _ribbon.GetWorldCorners(_corners);
                var a = (Vector2)_space.InverseTransformPoint(_corners[0]); var b = (Vector2)_space.InverseTransformPoint(_corners[2]);
                from = new Vector2(dir < 0 ? a.x + (b.x - a.x) * 0.1f : b.x - (b.x - a.x) * 0.1f, Mathf.Lerp(a.y, b.y, 0.55f));
            }
            else from = new Vector2(dir * _space.rect.width * 0.3f, 0f);
            var rect = _space.rect;
            // outwards and up, kept on screen
            var to = from + new Vector2(dir * R(120f, 300f), R(160f, 520f));
            to.x = Mathf.Clamp(to.x, rect.xMin + 110f, rect.xMax - 110f);
            to.y = Mathf.Min(to.y, rect.yMax - 160f);
            r.from = from; r.to = to; r.age = 0f; r.dur = R(0.45f, 0.65f); r.c = Colours[_shot++ % Colours.Length]; r.on = true;
        }

        private void Burst(Vector2 at, Color c)
        {
            int n = 64;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n + R(-0.08f, 0.08f);
                float v = R(280f, 540f) * (i % 3 == 0 ? 1.15f : 1f);
                var col = i % 5 == 0 ? Color.Lerp(c, Color.white, 0.6f) : c;
                Emit(_sparks, at, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * v, R(20f, 34f), col, R(1.1f, 1.7f));
            }
            Emit(_bloom, at, Vector2.zero, R(340f, 440f), Color.Lerp(c, Color.white, 0.35f), 0.9f);
            Emit(_flash, at, Vector2.zero, 300f, new Color(c.r, c.g, c.b, 0.8f), 0.3f);
        }

        private static void Emit(ParticleSystem ps, Vector2 pos, Vector2 vel, float size, Color c, float life)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = new Vector3(pos.x, pos.y, 0f), applyShapeToPosition = false,
                velocity = new Vector3(vel.x, vel.y, 0f), startSize = size, startColor = c, startLifetime = life,
                rotation = 0f,
            };
            ps.Emit(ep, 1);
        }

        private void OnDisable() => Stop(true);
    }
}

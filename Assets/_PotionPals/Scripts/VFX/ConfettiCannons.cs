using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// Celebration confetti fired from two cannons at the left and right screen edges: the pieces shoot up and inwards in an arc,
    /// flutter and fall (instead of raining from the top). One instance per root canvas, built once in code (two particle systems
    /// + gold stars per side) with the materials and sorting of the existing confetti effect, so nothing new needs wiring.
    /// Unscaled time (works under paused popups); every later <see cref="Fire"/> only repositions, clears and replays.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ConfettiCannons : MonoBehaviour
    {
        private ParticleSystem _root;
        private ParticleSystem[] _systems;
        private RectTransform _host;

        /// <summary>Fires both cannons over the screen that <paramref name="from"/> lives on.</summary>
        /// <param name="style">An existing confetti effect (VFX_ResultConfetti): its materials / sorting are reused.</param>
        /// <param name="strength">1 = full volley, 0.5 = a lighter second volley.</param>
        public static ConfettiCannons Fire(Component from, VfxEffect style, float strength = 1f)
        {
            if (from == null || style == null) return null;
            var canvas = from.GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            var host = (RectTransform)canvas.rootCanvas.transform;
            var c = host.GetComponentInChildren<ConfettiCannons>(true);
            if (c == null) c = Create(host, style);
            c.Play(strength);
            return c;
        }

        private static ConfettiCannons Create(RectTransform host, VfxEffect style)
        {
            var go = new GameObject("ConfettiCannons", typeof(RectTransform)) { layer = host.gameObject.layer };
            go.SetActive(false); // built inactive: a new ParticleSystem would start playing (and refuse its settings) otherwise
            var rt = (RectTransform)go.transform;
            rt.SetParent(host, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var c = go.AddComponent<ConfettiCannons>();
            c._host = host;
            c._root = go.AddComponent<ParticleSystem>();
            var rm = c._root.main; rm.playOnAwake = false; rm.loop = false; rm.duration = 0.1f; rm.useUnscaledTime = true;
            var re = c._root.emission; re.enabled = false;
            var rs = c._root.shape; rs.enabled = false;
            c._root.GetComponent<ParticleSystemRenderer>().enabled = false;

            Material confettiMat = null, starMat = null; string layer = "Overlay"; int order = 10;
            foreach (var r in style.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (r.name == "Confetti") { confettiMat = r.sharedMaterial; layer = r.sortingLayerName; order = r.sortingOrder; }
                else if (r.name == "Stars") starMat = r.sharedMaterial;
            }
            c._systems = new[]
            {
                Build(rt, "Left", confettiMat, layer, order, +1f, false),
                Build(rt, "Right", confettiMat, layer, order, -1f, false),
                Build(rt, "LeftStars", starMat != null ? starMat : confettiMat, layer, order + 1, +1f, true),
                Build(rt, "RightStars", starMat != null ? starMat : confettiMat, layer, order + 1, -1f, true),
            };
            go.SetActive(true);
            return c;
        }

        /// <param name="dir">+1 = fires to the right (left cannon), −1 = to the left.</param>
        private static ParticleSystem Build(Transform parent, string name, Material mat, string layer, int order, float dir, bool stars)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var m = ps.main;
            m.playOnAwake = false; m.loop = false; m.duration = 0.6f; m.useUnscaledTime = true;
            m.startLifetime = stars ? new ParticleSystem.MinMaxCurve(1.5f, 2f) : new ParticleSystem.MinMaxCurve(2f, 2.6f);
            m.startSpeed = 0f;
            m.startSize = stars ? new ParticleSystem.MinMaxCurve(18f, 30f) : new ParticleSystem.MinMaxCurve(22f, 38f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            m.maxParticles = stars ? 40 : 140;
            if (stars) m.startColor = new Color(1f, 0.86f, 0.45f);
            else
            {
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.78f, 0.3f), 0f), new GradientColorKey(new Color(0.46f, 0.85f, 0.71f), 0.3f),
                                  new GradientColorKey(new Color(0.75f, 0.6f, 1f), 0.55f), new GradientColorKey(new Color(1f, 0.55f, 0.7f), 0.8f),
                                  new GradientColorKey(new Color(1f, 0.95f, 0.85f), 1f) },
                          new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                m.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
            }
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(stars
                ? new[] { new ParticleSystem.Burst(0f, 12), new ParticleSystem.Burst(0.2f, 8) }
                : new[] { new ParticleSystem.Burst(0f, 45), new ParticleSystem.Burst(0.18f, 30), new ParticleSystem.Burst(0.4f, 20) });
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 24f; sh.radiusThickness = 1f;
            // velocity (px/s) over the lifetime: a strong launch up and inwards that slows, turns and falls (an arc, like a cannon)
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            AnimationCurve K(float a, float b) => new AnimationCurve(new Keyframe(0f, a), new Keyframe(1f, b));
            v.x = new ParticleSystem.MinMaxCurve(1f, K(300f * dir, 40f * dir), K(760f * dir, 120f * dir));
            v.y = new ParticleSystem.MinMaxCurve(1f, K(1000f, -750f), K(1450f, -600f));
            v.z = new ParticleSystem.MinMaxCurve(1f, K(0f, 0f), K(0f, 0f));
            var rol = ps.rotationOverLifetime; rol.enabled = true; rol.z = new ParticleSystem.MinMaxCurve(-7f, 7f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 40f; noise.frequency = 0.6f; noise.scrollSpeed = 0.3f; noise.damping = true;
            var col = ps.colorOverLifetime; col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(fade);
            if (stars) { var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, K(1f, 0.3f)); }
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View;
            r.sortingLayerName = layer; r.sortingOrder = order; r.maxParticleSize = 4f; r.minParticleSize = 0f;
            return ps;
        }

        private void Play(float strength)
        {
            if (_host == null || _root == null) return;
            transform.SetAsLastSibling();
            var rect = ((RectTransform)transform).rect;
            // cannons just outside the side edges, a little below the middle of the screen
            var left = new Vector3(rect.xMin - 10f, rect.yMin + rect.height * 0.32f, 0f);
            var right = new Vector3(rect.xMax + 10f, rect.yMin + rect.height * 0.32f, 0f);
            for (int i = 0; i < _systems.Length; i++)
            {
                var ps = _systems[i];
                ps.transform.localPosition = i % 2 == 0 ? left : right;
                var em = ps.emission;
                for (int b = 0; b < em.burstCount; b++)
                {
                    var burst = em.GetBurst(b);
                    short full = (short)(i < 2 ? (b == 0 ? 45 : b == 1 ? 30 : 20) : (b == 0 ? 12 : 8));
                    burst.count = Mathf.Max(1, Mathf.RoundToInt(full * Mathf.Clamp(strength, 0.2f, 1.5f)));
                    em.SetBurst(b, burst);
                }
            }
            _root.Clear(true);
            _root.Play(true);
        }
    }
}

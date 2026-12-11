using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.Presentation
{
    /// <summary>Tunable Magical Wind Shuffle (Inspector on the GameFeedbackController).</summary>
    [Serializable]
    public sealed class ShuffleWindSettings
    {
        [Header("Timing (seconds)")]
        [Tooltip("Booster charge-up while the re-deal is being verified (button glow, energy flying to the board).")]
        public float chargeDuration = 0.2f;
        [Tooltip("How long the wind takes to cross the board area (its head enters left, leaves right).")]
        public float windDuration = 0.7f;
        [Tooltip("Anticipation + flip out + flip in of one tile.")]
        public float flipDuration = 0.32f;
        public float settleDuration = 0.12f;
        public float settleOvershoot = 1.05f;

        [Header("Tile")]
        [Tooltip("Anticipation lift, as a fraction of the tile height.")]
        [Range(0f, 0.15f)] public float liftFraction = 0.06f;
        [Range(0f, 8f)] public float tiltDegrees = 3.5f;
        [Tooltip("Extra delay per row from the top (keeps the wave organic without losing the left→right sweep).")]
        public float rowJitter = 0.04f;
        [Tooltip("Extra delay for tiles in lower layers (drawn earlier).")]
        public float layerJitter = 0.03f;

        [Header("Wind")]
        [Range(1, 3)] public int lanes = 3;
        [Tooltip("Width of a wind ribbon, canvas px.")]
        public float laneWidth = 46f;
        [Tooltip("Height of the ribbons' curves, canvas px.")]
        public float laneAmplitude = 70f;
        [Tooltip("How long a ribbon's tail stays (fades) behind its head.")]
        public float trailTime = 0.32f;
        public int starsPerSecondPerLane = 36;
        public int dustCount = 36;
        public int sparklesPerTile = 3;
        [Tooltip("Flip sounds per shuffle (grouped, never one per tile).")]
        public int maxFlipSounds = 6;

        [Header("Default colours (a phase theme overrides them)")]
        public Color primary = new Color(0.72f, 0.48f, 1f);
        public Color secondary = new Color(1f, 0.84f, 0.45f);
        public Color highlight = new Color(1f, 0.96f, 0.86f);
    }

    /// <summary>
    /// Magical Wind Shuffle presentation. The re-deal is computed and applied by the rules first; this only shows it:
    /// 2–3 curving wind ribbons (purple / gold trails with stars and dust) blow left → right across the board, and each tile flips
    /// when the wind front reaches it (anticipation → edge-on swap → settle), then sparkles; a soft ring closes the reveal.
    /// Built once in code on the effects layer (materials reused from existing VFX), reused for every shuffle, no per-frame
    /// allocation. Never touches the board / tray / layers, never decides anything.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShuffleWindPresenter : MonoBehaviour
    {
        private RectTransform _space;
        private ParticleSystem _stars, _dust, _sparkle, _ring;
        private TrailRenderer[] _lanes;
        private ShuffleWindSettings _s;
        private Color _primary, _secondary, _highlight;
        private Material _defaultStar;
        private float _windT = -1f, _xL, _xR, _yMin, _yMax;
        private float[] _emitAcc = new float[3];
        private readonly Vector3[] _corners = new Vector3[4];
        private static readonly float[] LaneSpeed = { 1f, 0.92f, 1.08f };
        private static readonly float[] LanePhase = { 0f, 2.1f, 4.2f };
        private static readonly float[] LanePeriod = { 520f, 430f, 610f };

        public bool WindActive => _windT >= 0f;
        public int LastFlipCount { get; private set; }

        public static ShuffleWindPresenter Create(RectTransform space, Material trail, Material star, Material soft, Material ring, string layer, int order)
        {
            var go = new GameObject("ShuffleWind", typeof(RectTransform)) { layer = space.gameObject.layer };
            go.SetActive(false); // particle systems refuse their settings while playing
            var rt = (RectTransform)go.transform;
            rt.SetParent(space, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var p = go.AddComponent<ShuffleWindPresenter>();
            p._space = rt;
            p._defaultStar = star;
            p._dust = Sys(rt, "Dust", soft, layer, order, 120);
            p._stars = Sys(rt, "Stars", star, layer, order + 2, 300);
            p._sparkle = Sys(rt, "TileSparkle", star, layer, order + 3, 400);
            p._ring = Sys(rt, "RevealRing", ring != null ? ring : soft, layer, order, 4);
            Fade(p._dust); Fade(p._stars); Fade(p._sparkle); Fade(p._ring);
            Shrink(p._stars); Shrink(p._sparkle);
            var rs = p._ring.sizeOverLifetime; rs.enabled = true; rs.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f, 0f, 2.5f), new Keyframe(1f, 1f)));
            var noise = p._dust.noise; noise.enabled = true; noise.strength = 30f; noise.frequency = 0.7f; noise.damping = true;
            p._lanes = new TrailRenderer[3];
            for (int i = 0; i < 3; i++)
            {
                var lane = new GameObject("WindLane" + i) { layer = go.layer };
                lane.transform.SetParent(rt, false);
                var tr = lane.AddComponent<TrailRenderer>();
                tr.sharedMaterial = trail; tr.emitting = false; tr.time = 0.3f; tr.minVertexDistance = 0.01f;
                tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.35f, 0.75f), new Keyframe(1f, 0f)); // a clear head, a fading tail
                tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View; tr.numCapVertices = 4;
                tr.sortingLayerName = layer; tr.sortingOrder = order + 1;
                p._lanes[i] = tr;
            }
            go.SetActive(true);
            foreach (var ps in new[] { p._dust, p._stars, p._sparkle, p._ring }) ps.Play();
            return p;
        }

        private static ParticleSystem Sys(Transform parent, string name, Material mat, string layer, int order, int max)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var m = ps.main;
            m.playOnAwake = false; m.loop = true; m.duration = 1f; m.startSpeed = 0f; m.startSize = 20f; m.startLifetime = 0.6f;
            m.simulationSpace = ParticleSystemSimulationSpace.Local; m.scalingMode = ParticleSystemScalingMode.Hierarchy; m.maxParticles = max;
            var em = ps.emission; em.enabled = false; // emitted by hand, in sync with the wind
            var sh = ps.shape; sh.enabled = false;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View;
            r.sortingLayerName = layer; r.sortingOrder = order; r.maxParticleSize = 4f; r.minParticleSize = 0f;
            return ps;
        }

        private static void Fade(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        private static void Shrink(ParticleSystem ps)
        {
            var s = ps.sizeOverLifetime; s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f)));
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
        }

        private Vector2 Local(Vector3 world) => _space.InverseTransformPoint(world);

        private static void Emit(ParticleSystem ps, Vector2 pos, Vector2 vel, float size, Color c, float life)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = new Vector3(pos.x, pos.y, 0f), applyShapeToPosition = false, velocity = new Vector3(vel.x, vel.y, 0f),
                startSize = size, startColor = c, startLifetime = life, rotation = UnityEngine.Random.Range(0f, 360f),
            };
            ps.Emit(ep, 1);
        }

        // ------------------------------------------------------------------ charge
        /// <summary>Booster charge: a stream of golden energy flies from the Shuffle button to the board.</summary>
        public void Charge(Vector3 fromWorld, Vector3 toWorld, ShuffleWindSettings s, Color gold)
        {
            var a = Local(fromWorld); var b = Local(toWorld);
            float t = Mathf.Max(0.12f, s.chargeDuration + 0.15f);
            for (int i = 0; i < 16; i++)
            {
                var target = b + UnityEngine.Random.insideUnitCircle * 140f;
                Emit(_stars, a + UnityEngine.Random.insideUnitCircle * 30f, (target - a) / t, UnityEngine.Random.Range(14f, 26f),
                     i % 3 == 0 ? Color.white : gold, t);
            }
        }

        // ------------------------------------------------------------------ wind + flip wave
        /// <param name="defFor">The precomputed ingredient of a tile id (the shuffle was already applied by the rules).</param>
        public Sequence Play(IReadOnlyDictionary<int, TileView> views, Func<int, TileDefinition> defFor, ShuffleWindSettings s,
                             Color primary, Color secondary, Color highlight, Material themeStar, Action flipSound, Action reveal)
        {
            _s = s; _primary = primary; _secondary = secondary; _highlight = highlight;
            var starMat = themeStar != null ? themeStar : _defaultStar;
            foreach (var ps in new[] { _stars, _sparkle }) ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = starMat;
            transform.SetAsLastSibling();

            // board bounds (local), from the tiles themselves
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            float tileH = 120f;
            foreach (var kv in views)
            {
                if (kv.Value == null) continue;
                var p = Local(kv.Value.transform.position);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
                var body = kv.Value.Body;
                if (body != null) tileH = body.rect.height;
            }
            var seq = DOTween.Sequence();
            if (minX > maxX) return seq;
            const float margin = 220f;
            _xL = minX - margin; _xR = maxX + margin; _yMin = minY; _yMax = maxY;
            float wd = Mathf.Max(0.2f, s.windDuration);

            seq.InsertCallback(0f, StartWind);
            int n = 0, flipped = 0;
            foreach (var kv in views) if (kv.Value != null) n++;
            int soundEvery = Mathf.Max(1, Mathf.CeilToInt(n / (float)Mathf.Max(1, s.maxFlipSounds)));
            float lastEnd = 0f;
            int order = 0;
            foreach (var kv in views)
            {
                var v = kv.Value;
                if (v == null) continue;
                var p = Local(v.transform.position);
                // the wind front reaches this tile …
                float front = wd * Mathf.InverseLerp(_xL, _xR, p.x);
                float row = (_yMax - p.y) / Mathf.Max(1f, _yMax - _yMin);           // 0 top … 1 bottom
                float layer = 1f - v.transform.GetSiblingIndex() / (float)Mathf.Max(1, v.transform.parent.childCount); // lower layers drawn first
                float delay = Mathf.Max(0f, front - s.flipDuration * 0.25f) + row * s.rowJitter + layer * s.layerJitter;
                var def = defFor(kv.Key);
                var tile = v;
                seq.Insert(0f, v.PlayWindFlip(def, delay, s.flipDuration, s.liftFraction * tileH, s.tiltDegrees, s.settleDuration, s.settleOvershoot, () =>
                {
                    if (tile == null) return;
                    var at = Local(tile.transform.position);
                    for (int i = 0; i < s.sparklesPerTile; i++)
                        Emit(_sparkle, at + UnityEngine.Random.insideUnitCircle * 30f, UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(50f, 120f),
                             UnityEngine.Random.Range(12f, 22f), i == 0 ? _highlight : _secondary, 0.45f);
                    if (++flipped % soundEvery == 0) flipSound?.Invoke();
                }));
                lastEnd = Mathf.Max(lastEnd, delay + s.flipDuration + s.settleDuration);
                order++;
            }
            LastFlipCount = order;
            seq.InsertCallback(Mathf.Max(0f, lastEnd - 0.12f), () => { Reveal(); reveal?.Invoke(); });
            if (seq.Duration() < wd) seq.AppendInterval(wd - seq.Duration());
            return seq;
        }

        private void StartWind()
        {
            _windT = 0f;
            for (int i = 0; i < _lanes.Length; i++)
            {
                var tr = _lanes[i];
                bool on = i < Mathf.Clamp(_s.lanes, 1, 3);
                tr.Clear();
                tr.emitting = false;
                tr.gameObject.SetActive(on);
                if (!on) continue;
                tr.time = _s.trailTime;
                tr.widthMultiplier = _s.laneWidth * (i == 0 ? 1f : 0.7f) * _space.lossyScale.x;
                var c = i == 1 ? _secondary : _primary; // purple, gold, purple ribbons
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.Lerp(c, Color.white, 0.35f), 0f), new GradientColorKey(c, 1f) },
                          new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.55f, 0.4f), new GradientAlphaKey(0f, 1f) });
                tr.colorGradient = g;
                tr.transform.localPosition = LanePoint(i, 0f);
                tr.Clear();
                tr.emitting = true;
                _emitAcc[i] = 0f;
            }
            // floating magic dust drifting with the wind across the board
            for (int i = 0; i < _s.dustCount; i++)
            {
                var pos = new Vector2(UnityEngine.Random.Range(_xL + 160f, _xR - 160f), UnityEngine.Random.Range(_yMin - 60f, _yMax + 60f));
                Emit(_dust, pos, new Vector2(UnityEngine.Random.Range(60f, 140f), UnityEngine.Random.Range(-15f, 25f)), UnityEngine.Random.Range(8f, 16f),
                     i % 2 == 0 ? _highlight : _primary, UnityEngine.Random.Range(0.7f, 1.1f));
            }
        }

        /// <summary>A lane's head at normalised progress <paramref name="k"/> (curving, each lane its own height / speed).</summary>
        private Vector3 LanePoint(int i, float k)
        {
            float x = Mathf.Lerp(_xL, _xR, Mathf.Clamp01(k));
            float baseY = Mathf.Lerp(_yMax, _yMin, (i + 1f) / 4f);
            float y = baseY + Mathf.Sin(LanePhase[i] + (x - _xL) * Mathf.PI * 2f / LanePeriod[i]) * _s.laneAmplitude * (i == 1 ? 0.8f : 1f);
            return new Vector3(x, y, 0f);
        }

        private void Update() => Step(Time.deltaTime);

        /// <summary>Advances the wind (Update; also callable directly for previews).</summary>
        public void Step(float dt)
        {
            if (_windT < 0f || _s == null) return;
            _windT += dt;
            float wd = Mathf.Max(0.2f, _s.windDuration);
            bool any = false;
            for (int i = 0; i < _lanes.Length; i++)
            {
                var tr = _lanes[i];
                if (!tr.gameObject.activeSelf) continue;
                float k = _windT / (wd * LaneSpeed[i]);
                if (k <= 1f)
                {
                    any = true;
                    var head = LanePoint(i, k);
                    tr.transform.localPosition = head;
                    // stars and sparkles shed by the ribbon's head
                    _emitAcc[i] += _s.starsPerSecondPerLane * dt;
                    while (_emitAcc[i] >= 1f)
                    {
                        _emitAcc[i] -= 1f;
                        Emit(_stars, (Vector2)head + UnityEngine.Random.insideUnitCircle * 18f, new Vector2(UnityEngine.Random.Range(-40f, 40f), UnityEngine.Random.Range(-30f, 50f)),
                             UnityEngine.Random.Range(10f, 22f), UnityEngine.Random.value < 0.5f ? _secondary : _highlight, UnityEngine.Random.Range(0.4f, 0.7f));
                    }
                }
                else if (tr.emitting) tr.emitting = false;
            }
            if (!any && _windT > wd * 1.2f + _s.trailTime) _windT = -1f;
        }

        private void Reveal()
        {
            // a soft ring of energy spreads over the board as the last tiles settle
            var centre = new Vector2((_xL + _xR) * 0.5f, (_yMin + _yMax) * 0.5f);
            float w = (_xR - _xL) - 200f;
            Emit(_ring, centre, Vector2.zero, w, new Color(_secondary.r, _secondary.g, _secondary.b, 0.45f), 0.5f);
            for (int i = 0; i < 18; i++)
                Emit(_sparkle, centre + new Vector2(UnityEngine.Random.Range(-w * 0.45f, w * 0.45f), UnityEngine.Random.Range(_yMin - centre.y, _yMax - centre.y)),
                     new Vector2(0f, UnityEngine.Random.Range(30f, 80f)), UnityEngine.Random.Range(12f, 20f), _secondary, 0.6f);
        }

        /// <summary>Replay / Home / scene change: everything off at once.</summary>
        public void StopAll()
        {
            _windT = -1f;
            if (_lanes != null) foreach (var tr in _lanes) if (tr != null) { tr.emitting = false; tr.Clear(); }
            foreach (var ps in new[] { _stars, _dust, _sparkle, _ring }) if (ps != null) ps.Clear();
        }
    }
}

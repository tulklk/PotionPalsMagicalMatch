using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>Presentation of the Magic Booster, driven by the flow after the rules committed the plan (never decides anything).</summary>
    public interface IMagicBoosterPresenter
    {
        bool Available { get; }
        /// <summary>Starts summon → charge → swing for these targets; returns seconds until the first target is locked.</summary>
        float Begin(IReadOnlyList<TileView> targets);
        float TargetStagger { get; }
        /// <summary>Seconds from a target's lock (spell bolt leaves the wand) to its lift-off.</summary>
        float LockToFlight { get; }
        void Lock(TileView target, int index);
        TrayController.MagicFlight FlightFor(int index, int count);
        /// <summary>The wand bows out (finishing twirl, shrinks into magic dust).</summary>
        void End();
    }

    /// <summary>Tunable Magic Wand – Triple Summoning Spell (Inspector on the GameFeedbackController).</summary>
    [Serializable]
    public sealed class MagicWandSettings
    {
        [Header("Wand")]
        [Tooltip("Wand height (star + handle) as a fraction of the screen width.")]
        [Range(0.15f, 0.4f)] public float wandSize = 0.26f;
        [Tooltip("Resting lean of the wand (degrees, negative = tip to the right).")]
        public float restAngle = -18f;

        [Header("Timing (seconds)")]
        public float activation = 0.15f;
        public float summon = 0.25f;
        public float charge = 0.15f;
        public float swing = 0.3f;
        [Tooltip("Delay between the spell bolts of consecutive targets.")]
        public float targetStagger = 0.1f;
        [Tooltip("Travel time of a spell bolt from the star to its tile.")]
        public float boltTravel = 0.18f;
        [Tooltip("From a bolt leaving the wand to its tile lifting off.")]
        public float lockToFlight = 0.24f;
        public float disappear = 0.28f;

        [Header("Tiles")]
        [Range(0.05f, 0.2f)] public float levitateLift = 0.12f;
        public float levitate = 0.15f;
        public float flight = 0.45f;
        [Range(0f, 10f)] public float flightTilt = 5f;

        [Header("Particles")]
        public int chargeParticles = 14;
        public int lockSparkles = 10;
        public int disappearDust = 22;

        [Header("Default colours (a phase theme overrides them)")]
        public Color primary = new Color(0.72f, 0.48f, 1f);
        public Color secondary = new Color(1f, 0.84f, 0.45f);
        public Color highlight = new Color(1f, 0.96f, 0.86f);
    }

    /// <summary>
    /// Magic Wand – Triple Summoning Spell. A purple-and-gold wand is summoned between the tray and the board (rune circle, sparkles
    /// gathering), charges its star, swings a soft S-curve leaving a trail, then fires one curved spell bolt per target tile (rune +
    /// golden outline + punch on hit). The tiles then levitate and fly their own curves into the tray (TrayController.MagicFlight);
    /// the match itself is the regular one. Finally the wand twirls, shrinks and dissolves into dust.
    /// Built once in code (wand sprites + existing particle materials), reused, no per-frame allocation, never touches game state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MagicWandPresenter : MonoBehaviour, IMagicBoosterPresenter
    {
        public struct Cues { public Action summon, swing, disappear; public Action<int> lockHit; }

        private RectTransform _space, _wandRoot, _star, _tip;
        private CanvasGroup _wandGroup;
        private Image _glow;
        private TrailRenderer _swingTrail;
        private readonly List<RectTransform> _bolts = new List<RectTransform>();
        private readonly List<TrailRenderer> _boltTrails = new List<TrailRenderer>();
        private ParticleSystem _sparks, _dust, _rune;
        private MagicWandSettings _s = new MagicWandSettings();
        private Color _primary, _secondary, _highlight;
        private Vector3 _summonWorld, _buttonWorld, _ceilingWorld;
        private bool _hasCeiling;
        private Cues _cues;
        private Sequence _seq;
        private Material _defaultStar;

        public bool Available => _space != null && isActiveAndEnabled;
        public bool Active { get; private set; }
        public float TargetStagger => _s.targetStagger;
        public float LockToFlight => _s.lockToFlight;
        public RectTransform Wand => _wandRoot;

        public static MagicWandPresenter Create(RectTransform space, Sprite handle, Sprite star, Sprite glow, Material glowMat,
                                                Material trail, Material starMat, Material soft, Material rune, string layer, int order)
        {
            var go = new GameObject("MagicWandSpell", typeof(RectTransform)) { layer = space.gameObject.layer };
            go.SetActive(false); // particle systems refuse their settings while playing
            var rt = (RectTransform)go.transform;
            rt.SetParent(space, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var p = go.AddComponent<MagicWandPresenter>();
            p._space = rt; p._defaultStar = starMat;
            // the wand draws on the effects layer: above the board, below the sparkles
            var canvas = go.AddComponent<Canvas>(); canvas.overrideSorting = true; canvas.sortingLayerName = layer; canvas.sortingOrder = order;
            // WandMotionRoot (pivot at the grip) → handle, tip glow, star, spell emission point
            p._wandRoot = Rect("WandMotionRoot", rt);
            p._wandRoot.pivot = new Vector2(0.5f, 0.18f);
            p._wandRoot.sizeDelta = new Vector2(120f, 300f);
            p._wandGroup = p._wandRoot.gameObject.AddComponent<CanvasGroup>(); p._wandGroup.blocksRaycasts = false; p._wandGroup.interactable = false;
            var h = Img("WandHandle", p._wandRoot, handle); var hr = h.rectTransform;
            hr.anchorMin = new Vector2(0.5f, 0f); hr.anchorMax = new Vector2(0.5f, 0f); hr.pivot = new Vector2(0.5f, 0f);
            hr.anchoredPosition = Vector2.zero; hr.sizeDelta = new Vector2(52f, 208f);
            p._glow = Img("WandTipGlow", p._wandRoot, glow); p._glow.material = glowMat;
            var gr = p._glow.rectTransform; gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 1f); gr.anchoredPosition = new Vector2(0f, -40f); gr.sizeDelta = new Vector2(230f, 230f);
            var s = Img("WandStarTip", p._wandRoot, star); p._star = s.rectTransform;
            p._star.anchorMin = p._star.anchorMax = new Vector2(0.5f, 1f); p._star.anchoredPosition = new Vector2(0f, -40f); p._star.sizeDelta = new Vector2(120f, 120f);
            p._tip = Rect("SpellEmissionPoint", p._star); p._tip.anchoredPosition = Vector2.zero;
            // the swing trail rides on the star
            var tgo = new GameObject("WandTrailAnchor") { layer = go.layer };
            tgo.transform.SetParent(p._star, false);
            p._swingTrail = Trail(tgo, trail, layer, order - 1);
            // spell bolts: a small star with a curved trail, one per target
            for (int i = 0; i < 3; i++)
            {
                var b = Img("SpellBolt" + i, rt, star); b.rectTransform.sizeDelta = new Vector2(46f, 46f);
                var bt = Trail(b.gameObject, trail, layer, order + 1);
                b.gameObject.SetActive(false);
                p._bolts.Add(b.rectTransform); p._boltTrails.Add(bt);
            }
            p._dust = Sys(rt, "PurpleMagicDust", soft, layer, order + 2, 120);
            p._sparks = Sys(rt, "GoldenSparkles", starMat, layer, order + 3, 200);
            p._rune = Sys(rt, "MagicCircle", rune != null ? rune : soft, layer, order - 1, 8);
            var rs = p._rune.sizeOverLifetime; rs.enabled = true;
            rs.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f, 0f, 2.5f), new Keyframe(1f, 1.05f)));
            var rrot = p._rune.rotationOverLifetime; rrot.enabled = true; rrot.z = new ParticleSystem.MinMaxCurve(1.4f);
            p._wandRoot.gameObject.SetActive(false);
            go.SetActive(true);
            foreach (var ps in new[] { p._dust, p._sparks, p._rune }) ps.Play();
            return p;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var r = (RectTransform)go.transform; r.SetParent(parent, false); return r;
        }

        private static Image Img(string name, Transform parent, Sprite sprite)
        {
            var img = Rect(name, parent).gameObject.AddComponent<Image>();
            img.sprite = sprite; img.preserveAspect = true; img.raycastTarget = false;
            return img;
        }

        private static TrailRenderer Trail(GameObject go, Material mat, string layer, int order)
        {
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = mat; tr.emitting = false; tr.time = 0.25f; tr.minVertexDistance = 0.005f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)); // bright head, soft fading tail
            tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View; tr.numCapVertices = 4;
            tr.sortingLayerName = layer; tr.sortingOrder = order;
            return tr;
        }

        private static ParticleSystem Sys(Transform parent, string name, Material mat, string layer, int order, int max)
        {
            var go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var m = ps.main;
            m.playOnAwake = false; m.loop = true; m.duration = 1f; m.startSpeed = 0f; m.startSize = 20f; m.startLifetime = 0.5f;
            m.simulationSpace = ParticleSystemSimulationSpace.Local; m.scalingMode = ParticleSystemScalingMode.Hierarchy; m.maxParticles = max;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.2f)));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.renderMode = ParticleSystemRenderMode.Billboard; r.alignment = ParticleSystemRenderSpace.View;
            r.sortingLayerName = layer; r.sortingOrder = order; r.maxParticleSize = 4f; r.minParticleSize = 0f;
            return ps;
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

        private void Burst(ParticleSystem ps, Vector2 at, int n, float speedMin, float speedMax, float size, Color a, Color b, float life)
        {
            for (int i = 0; i < n; i++)
            {
                float ang = i * Mathf.PI * 2f / Mathf.Max(1, n) + UnityEngine.Random.Range(-0.3f, 0.3f);
                Emit(ps, at, new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * UnityEngine.Random.Range(speedMin, speedMax),
                     size * UnityEngine.Random.Range(0.6f, 1.1f), i % 3 == 0 ? b : a, life);
            }
        }

        /// <summary>Per use: settings, theme colours, where the wand appears and where the Magic button is.</summary>
        /// <param name="ceilingWorld">Lowest point the wand (and its rune) may reach up to: the tray's bottom edge.</param>
        public void Setup(MagicWandSettings s, Vector3 summonWorld, Vector3 buttonWorld, Color primary, Color secondary, Color highlight, Material themeStar, Cues cues,
                          Vector3? ceilingWorld = null)
        {
            _s = s ?? new MagicWandSettings();
            _summonWorld = summonWorld; _buttonWorld = buttonWorld;
            _hasCeiling = ceilingWorld.HasValue; if (_hasCeiling) _ceilingWorld = ceilingWorld.Value;
            _primary = primary; _secondary = secondary; _highlight = highlight; _cues = cues;
            _sparks.GetComponent<ParticleSystemRenderer>().sharedMaterial = themeStar != null ? themeStar : _defaultStar;
            SetTrail(_swingTrail, _primary, _secondary, 34f);
            for (int i = 0; i < _boltTrails.Count; i++) SetTrail(_boltTrails[i], i == 1 ? _secondary : _primary, _highlight, 20f);
        }

        private void SetTrail(TrailRenderer tr, Color head, Color tail, float widthPx)
        {
            tr.widthMultiplier = widthPx * _space.lossyScale.x;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.Lerp(head, Color.white, 0.3f), 0f), new GradientColorKey(tail, 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.45f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
        }

        // ------------------------------------------------------------------ IMagicBoosterPresenter
        public float Begin(IReadOnlyList<TileView> targets)
        {
            _seq?.Kill(true);
            Active = true;
            transform.SetAsLastSibling();
            float screenW = _space.rect.width;
            float h = Mathf.Max(160f, screenW * _s.wandSize);
            _wandRoot.sizeDelta = new Vector2(h * 0.42f, h);
            var star = _star; star.sizeDelta = Vector2.one * h * 0.42f; star.anchoredPosition = new Vector2(0f, -h * 0.13f);
            _glow.rectTransform.sizeDelta = Vector2.one * h * 0.8f; _glow.rectTransform.anchoredPosition = star.anchoredPosition;
            var handle = (RectTransform)_wandRoot.GetChild(0); handle.sizeDelta = new Vector2(h * 0.17f, h * 0.7f);

            var home = Local(_summonWorld);
            // keep the whole wand (star, glow, rune, hover and swing) below the tray: never over the HUD / tray
            if (_hasCeiling) home.y = Mathf.Min(home.y, Local(_ceilingWorld).y - h * 0.82f - 70f);
            Vector2 centroid = home + new Vector2(0f, -200f);
            if (targets != null && targets.Count > 0)
            {
                centroid = Vector2.zero;
                foreach (var t in targets) centroid += Local(t.transform.position);
                centroid /= targets.Count;
            }
            // the wand points its star at the targets: rotation where local +Y (towards the star) faces the centroid
            float aimAngle = AimAngle(home, centroid);

            _wandRoot.gameObject.SetActive(true);
            _wandRoot.anchoredPosition = home;
            _wandRoot.localScale = Vector3.one * 0.2f;
            _wandRoot.localRotation = Quaternion.Euler(0f, 0f, _s.restAngle);
            _wandGroup.alpha = 0f;
            SetGlow(0f);
            _swingTrail.Clear(); _swingTrail.emitting = false;

            float tSummon = _s.activation, tCharge = tSummon + _s.summon, tSwing = tCharge + _s.charge, tRelease = tSwing + _s.swing;
            _seq = DOTween.Sequence().SetLink(gameObject);
            // 01 activation: energy flies from the Magic button up to the summoning point
            _seq.InsertCallback(0f, () =>
            {
                var from = Local(_buttonWorld);
                for (int i = 0; i < _s.chargeParticles; i++)
                {
                    var to = home + UnityEngine.Random.insideUnitCircle * 60f;
                    Emit(_sparks, from + UnityEngine.Random.insideUnitCircle * 30f, (to - from) / Mathf.Max(0.12f, _s.activation + 0.1f),
                         UnityEngine.Random.Range(14f, 24f), i % 3 == 0 ? _highlight : _secondary, _s.activation + 0.1f);
                }
            });
            // 02 summoning: a small star, a rune circle opening, sparkles gathering, the wand grows from the magic
            _seq.InsertCallback(tSummon, () =>
            {
                Emit(_rune, home + new Vector2(0f, h * 0.35f), Vector2.zero, h * 1.15f, new Color(_secondary.r, _secondary.g, _secondary.b, 0.8f), _s.summon + _s.charge + 0.2f);
                Burst(_sparks, home + new Vector2(0f, h * 0.35f), 10, -140f, -60f, 18f, _secondary, _highlight, _s.summon); // converging
                _cues.summon?.Invoke();
            });
            _seq.Insert(tSummon, _wandGroup.DOFade(1f, _s.summon * 0.5f));
            _seq.Insert(tSummon, _wandRoot.DOScale(1.08f, _s.summon * 0.7f).SetEase(Ease.OutBack, 1.6f));
            _seq.Insert(tSummon + _s.summon * 0.7f, _wandRoot.DOScale(1f, _s.summon * 0.3f).SetEase(Ease.InOutSine));
            // gentle hover from the moment it exists
            _seq.Insert(tSummon, _wandRoot.DOAnchorPos(home + new Vector2(0f, 10f), _s.summon + _s.charge).SetEase(Ease.InOutSine));
            // 03 energy charge: the star gathers light, particles converge on it
            _seq.Insert(tCharge, DOTween.To(() => 0f, SetGlow, 1f, _s.charge).SetEase(Ease.InQuad));
            _seq.InsertCallback(tCharge, () =>
            {
                var tip = Local(_tip.position);
                for (int i = 0; i < 12; i++)
                {
                    var off = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(90f, 150f);
                    Emit(_dust, tip + off, -off / Mathf.Max(0.1f, _s.charge), UnityEngine.Random.Range(10f, 18f), i % 2 == 0 ? _primary : _secondary, _s.charge);
                }
            });
            // 04 swing: anticipation lean back, then an S-curve sweep (accelerating) that ends aimed at the targets, with a trail
            var back = home + new Vector2(-50f, 34f);
            var fwd = home + new Vector2(36f, -18f);
            _seq.Insert(tSwing, _wandRoot.DOAnchorPos(back, _s.swing * 0.3f).SetEase(Ease.OutQuad));
            _seq.Insert(tSwing, _wandRoot.DOLocalRotate(new Vector3(0f, 0f, _s.restAngle + 32f), _s.swing * 0.3f).SetEase(Ease.OutQuad));
            _seq.InsertCallback(tSwing + _s.swing * 0.3f, () => { _swingTrail.Clear(); _swingTrail.emitting = true; _cues.swing?.Invoke(); });
            float k = 0f;
            var c1 = back + new Vector2(120f, 70f); var c2 = fwd + new Vector2(-110f, -60f);
            float a0 = _s.restAngle + 32f;
            _seq.Insert(tSwing + _s.swing * 0.3f, DOTween.To(() => k, x =>
            {
                k = x;
                _wandRoot.anchoredPosition = Cubic(back, c1, c2, fwd, x);
                // follow-through: overshoots the aim a little, then settles on it
                float over = Mathf.Sin(x * Mathf.PI) * -14f;
                _wandRoot.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(a0, aimAngle, x) + over);
            }, 1f, _s.swing * 0.7f).SetEase(Ease.InOutCubic));
            // 05 release: a thin rune flashes at the star, the trail stops
            _seq.InsertCallback(tRelease, () =>
            {
                _swingTrail.emitting = false;
                var tip = Local(_tip.position);
                Emit(_rune, tip, Vector2.zero, h * 0.6f, new Color(_secondary.r, _secondary.g, _secondary.b, 0.85f), 0.35f);
                Burst(_sparks, tip, 8, 80f, 160f, 16f, _secondary, _highlight, 0.4f);
            });
            _seq.Insert(tRelease, DOTween.To(() => 1f, SetGlow, 0.55f, 0.2f));
            return Mathf.Max(0f, tRelease - 0.08f);
        }

        /// <summary>Angle (degrees) that points the wand's +Y axis from <paramref name="from"/> towards <paramref name="to"/>.</summary>
        private static float AimAngle(Vector2 from, Vector2 to)
        {
            var d = to - from;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f;
            return Mathf.Clamp(Mathf.DeltaAngle(0f, ang), -150f, 150f) * 0.55f; // a readable point, never upside down
        }

        private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        private void SetGlow(float k)
        {
            var c = _secondary; c.a = 0.85f * k; _glow.color = c;
            _glow.rectTransform.localScale = Vector3.one * (0.6f + 0.5f * k);
        }

        public void Lock(TileView target, int index)
        {
            if (target == null || index < 0) return;
            var bolt = _bolts[index % _bolts.Count];
            var trail = _boltTrails[index % _boltTrails.Count];
            var from = Local(_tip.position);
            var to = Local(target.transform.position);
            float side = index == 0 ? -1f : index == 1 ? 0.35f : 1f;
            var dist = Vector2.Distance(from, to);
            var c1 = from + new Vector2(side * dist * 0.45f, dist * 0.2f);
            var c2 = to + new Vector2(side * dist * 0.3f, dist * 0.35f);
            bolt.gameObject.SetActive(true);
            bolt.anchoredPosition = from; bolt.localScale = Vector3.one;
            trail.Clear(); trail.emitting = true;
            // the wand nods towards this target
            _wandRoot.DOKill();
            _wandRoot.DOLocalRotate(new Vector3(0f, 0f, AimAngle(Local(_wandRoot.position), to)), _s.boltTravel).SetEase(Ease.OutQuad).SetLink(gameObject);
            float p = 0f;
            DOTween.Sequence().SetLink(gameObject)
                .Append(DOTween.To(() => p, x => { p = x; bolt.anchoredPosition = Cubic(from, c1, c2, to, x); bolt.localRotation = Quaternion.Euler(0f, 0f, x * 300f); },
                                   1f, _s.boltTravel).SetEase(Ease.InOutSine))
                .AppendCallback(() =>
                {
                    trail.emitting = false;
                    bolt.gameObject.SetActive(false);
                    if (target == null) return;
                    // hit: golden outline, a small rune around the tile, a punch, sparkles swirling out
                    var at = Local(target.transform.position);
                    float tile = target.Body != null ? target.Body.rect.width : 120f;
                    Emit(_rune, at, Vector2.zero, tile * 1.35f, new Color(_secondary.r, _secondary.g, _secondary.b, 0.9f), 0.45f);
                    Burst(_sparks, at, _s.lockSparkles, 90f, 170f, 16f, _secondary, _highlight, 0.45f);
                    target.SetHighlighted(true); // cleared by the tray on touchdown
                    if (target.Body != null) target.Body.DOPunchScale(Vector3.one * 0.05f, 0.18f, 4, 0.6f).SetLink(target.gameObject);
                    _cues.lockHit?.Invoke(index);
                });
        }

        public TrayController.MagicFlight FlightFor(int index, int count)
        {
            float side = count <= 1 ? 0f : count == 2 ? (index == 0 ? -1f : 1f) : (index == 0 ? -1f : index == 1 ? 0f : 1f);
            return new TrayController.MagicFlight { side = side, lift = _s.levitateLift, levitate = _s.levitate, fly = _s.flight, tilt = _s.flightTilt };
        }

        public void End()
        {
            if (!Active) return;
            var tip = Local(_tip.position);
            _seq?.Kill();
            _wandRoot.DOKill();
            _seq = DOTween.Sequence().SetLink(gameObject)
                .Append(_wandRoot.DOLocalRotate(new Vector3(0f, 0f, _wandRoot.localEulerAngles.z - 200f), _s.disappear, RotateMode.FastBeyond360).SetEase(Ease.InQuad))
                .Join(_wandRoot.DOScale(0.15f, _s.disappear).SetEase(Ease.InBack, 1.4f))
                .Join(_wandGroup.DOFade(0f, _s.disappear).SetEase(Ease.InQuad))
                .Join(DOTween.To(() => 0.55f, SetGlow, 1f, _s.disappear * 0.4f))
                .InsertCallback(0f, () => { _cues.disappear?.Invoke(); Burst(_sparks, tip, 10, 60f, 140f, 18f, _secondary, _highlight, 0.5f); })
                .InsertCallback(_s.disappear * 0.7f, () => Burst(_dust, Local(_tip.position), _s.disappearDust, 30f, 110f, 14f, _primary, _highlight, 0.6f))
                .OnComplete(Hide);
        }

        private void Hide()
        {
            Active = false;
            _swingTrail.emitting = false;
            _wandRoot.gameObject.SetActive(false);
        }

        /// <summary>Replay / Home / scene change: everything off at once.</summary>
        public void StopAll()
        {
            _seq?.Kill();
            _wandRoot.DOKill();
            Hide();
            for (int i = 0; i < _bolts.Count; i++) { _boltTrails[i].emitting = false; _boltTrails[i].Clear(); _bolts[i].gameObject.SetActive(false); }
            _swingTrail.Clear();
            foreach (var ps in new[] { _sparks, _dust, _rune }) if (ps != null) ps.Clear();
        }

        private void OnDisable() { if (_wandRoot != null) StopAll(); }
    }
}

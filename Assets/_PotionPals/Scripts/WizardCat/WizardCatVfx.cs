using System;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.WizardCat
{
    public enum CatFx { Bubble, BubbleClear, Steam, SparkleGold, SparklePurple, Splash, Drop, Sweat, Star, OrbitStar }

    /// <summary>
    /// Brewing VFX for the uGUI diorama: a fixed pool of Images simulated by hand (position, velocity, scale, rotation, alpha
    /// over lifetime). No GameObject is created or destroyed after <see cref="Awake"/>, nothing allocates per frame and the
    /// particle count is capped by the pool. One-shot effects (magic circle, light beam, burst, potion pool) are dedicated
    /// Images driven by <see cref="Pulse"/> timers. Unscaled time; everything stops with the component.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WizardCatVfx : MonoBehaviour
    {
        [Header("Spawn points (in the FX layer)")]
        [SerializeField] private RectTransform space;
        [SerializeField] private RectTransform liquid;
        [SerializeField] private RectTransform headPoint;
        [SerializeField] private RectTransform chestPoint;
        [Tooltip("Where a streak star flies to (the streak counter).")]
        [SerializeField] private RectTransform streakTarget;
        [Header("Sprites")]
        [SerializeField] private Sprite bubble, bubbleClear, steamA, steamB, sparkleGold, sparkleGoldB, sparklePurple, star, drop;
        [Header("One-shot layers")]
        [SerializeField] private Image magicCircle;
        [SerializeField] private Image lightBeam;
        [SerializeField] private Image burst;
        [SerializeField] private Image potionPool;
        [SerializeField] private Image ring;
        [Header("Pool")]
        [SerializeField, Range(8, 64)] private int poolSize = 40;
        [Tooltip("Quality: 0 = low, 1 = medium, 2 = high (scales the continuous spawn rates).")]
        [SerializeField, Range(0, 2)] private int quality = 2;

        struct P
        {
            public bool alive; public CatFx kind; public float t, life, size0, size1, rot, spin, alpha;
            public Vector2 pos, vel, acc, target; public bool homing;
        }

        Image[] _imgs = new Image[0];
        P[] _p = new P[0];
        float _bubbleAcc, _steamAcc, _sparkleAcc;
        float _circleT = -1f, _circleDur, _circleScale = 1f, _beamT = -1f, _burstT = -1f, _poolT = -1f, _ringT = -1f;
        Vector2 _circleAt, _burstAt;
        System.Random _rng = new System.Random(7);

        public int Alive { get; private set; }
        public int PoolSize => _imgs.Length;
        public bool CircleVisible => magicCircle != null && magicCircle.enabled;
        public RectTransform StreakTarget { get => streakTarget; set => streakTarget = value; }

        float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        private void Awake() => Prepare();

        /// <summary>Creates the particle pool once (Awake; editor previews call it directly — objects are DontSave there).</summary>
        public void Prepare()
        {
            if (_imgs.Length > 0) return;
            if (space == null) space = (RectTransform)transform;
            _imgs = new Image[poolSize];
            _p = new P[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("FxParticle", typeof(RectTransform)) { layer = gameObject.layer };
                if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
                var rt = (RectTransform)go.transform;
                rt.SetParent(space, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                var img = go.AddComponent<Image>();
                img.raycastTarget = false; img.preserveAspect = true; img.enabled = false;
                _imgs[i] = img;
            }
            foreach (var one in new[] { magicCircle, lightBeam, burst, potionPool, ring }) if (one != null) { one.enabled = false; one.raycastTarget = false; }
        }

        private void OnDisable() => Clear();

        public void Clear()
        {
            for (int i = 0; i < _p.Length; i++) { _p[i].alive = false; if (_imgs[i] != null) _imgs[i].enabled = false; }
            Alive = 0;
            _circleT = _beamT = _burstT = _poolT = _ringT = -1f;
            foreach (var one in new[] { magicCircle, lightBeam, burst, potionPool, ring }) if (one != null) one.enabled = false;
        }

        Vector2 Local(RectTransform t) => t != null ? (Vector2)space.InverseTransformPoint(t.position) : Vector2.zero;

        // ------------------------------------------------------------------ continuous emission (rates per second from the pose)
        public void Tick(float dt, float bubbleRate, float steamRate, float sparkleRate)
        {
            float q = quality == 0 ? 0.4f : quality == 1 ? 0.7f : 1f;
            _bubbleAcc += dt * bubbleRate * q; _steamAcc += dt * steamRate * q; _sparkleAcc += dt * sparkleRate * q;
            var lq = Local(liquid);
            while (_bubbleAcc >= 1f) { _bubbleAcc -= 1f; Spawn(_rng.NextDouble() < 0.7 ? CatFx.Bubble : CatFx.BubbleClear, lq + new Vector2(R(-34f, 34f), R(-2f, 6f)), new Vector2(R(-6f, 6f), R(28f, 52f)), R(0.8f, 1.3f), R(10f, 18f), R(4f, 8f)); }
            while (_steamAcc >= 1f) { _steamAcc -= 1f; Spawn(CatFx.Steam, lq + new Vector2(R(-22f, 22f), 18f), new Vector2(R(-8f, 8f), R(26f, 40f)), R(2.2f, 3f), R(40f, 56f), R(90f, 120f)); }
            while (_sparkleAcc >= 1f) { _sparkleAcc -= 1f; Spawn(_rng.NextDouble() < 0.7 ? CatFx.SparkleGold : CatFx.SparklePurple, lq + new Vector2(R(-150f, 150f), R(20f, 190f)), new Vector2(0f, R(4f, 12f)), R(0.9f, 1.5f), 4f, R(18f, 30f)); }
            Step(dt);
        }

        // ------------------------------------------------------------------ bursts
        public void Splash()
        {
            var lq = Local(liquid);
            for (int i = 0; i < 7; i++) Spawn(CatFx.Splash, lq + new Vector2(R(-14f, 14f), 4f), new Vector2(R(-60f, 60f), R(70f, 130f)), R(0.45f, 0.7f), R(10f, 16f), R(6f, 10f), gravity: -320f);
            for (int i = 0; i < 6; i++) Spawn(CatFx.Bubble, lq + new Vector2(R(-30f, 30f), 0f), new Vector2(R(-10f, 10f), R(40f, 70f)), R(0.6f, 1f), R(12f, 20f), R(4f, 8f));
            _poolT = 0f;
        }

        public void Drops(int n)
        {
            var lq = Local(liquid);
            for (int i = 0; i < n; i++) Spawn(CatFx.Drop, lq + new Vector2(-4f + R(-4f, 4f), 52f + i * 9f), new Vector2(R(-6f, 6f), -30f), 0.42f, 9f, 8f, gravity: -300f);
        }

        public void Sweat()
        {
            var h = Local(headPoint);
            Spawn(CatFx.Sweat, h + new Vector2(56f, 30f), new Vector2(16f, 10f), 0.9f, 16f, 14f, gravity: -120f);
        }

        public void SparkleBurst(int n, Vector2? at = null)
        {
            var c = at ?? Local(liquid) + new Vector2(0f, 60f);
            for (int i = 0; i < n; i++)
            {
                float a = (float)(i * Math.PI * 2 / n) + R(-0.2f, 0.2f), sp = R(80f, 150f);
                Spawn(i % 3 == 0 ? CatFx.SparklePurple : CatFx.SparkleGold, c, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp, R(0.6f, 1f), R(22f, 34f), R(4f, 8f), gravity: -40f);
            }
        }

        /// <summary>Stars circling the cauldron (casting / legendary).</summary>
        public void OrbitStars(int n, float duration)
        {
            var c = Local(liquid) + new Vector2(0f, 40f);
            for (int i = 0; i < n; i++)
            {
                int k = Spawn(CatFx.OrbitStar, c, Vector2.zero, duration, R(20f, 30f), R(20f, 30f));
                if (k >= 0) { _p[k].rot = (float)(i * Math.PI * 2 / n); _p[k].target = c; }
            }
        }

        /// <summary>A golden star rises from the potion and flies to the streak counter.</summary>
        public void StreakStar()
        {
            var from = Local(liquid) + new Vector2(0f, 20f);
            int k = Spawn(CatFx.Star, from, new Vector2(0f, 120f), 1.1f, 26f, 44f);
            if (k >= 0 && streakTarget != null) { _p[k].homing = true; _p[k].target = Local(streakTarget); _p[k].acc = from; } // acc = start point
        }

        public void MagicCircle(bool atChest, float duration, float scale = 1f)
        {
            _circleAt = atChest && chestPoint != null ? Local(chestPoint) : Local(liquid) + new Vector2(0f, 6f);
            _circleT = 0f; _circleDur = duration; _circleScale = scale;
        }

        public void LightBeam() { _beamT = 0f; }
        public void Burst(bool atChest = false) { _burstAt = atChest && chestPoint != null ? Local(chestPoint) : Local(liquid) + new Vector2(0f, 40f); _burstT = 0f; }
        public void Ring() { _ringT = 0f; }

        // ------------------------------------------------------------------ simulation
        int Spawn(CatFx kind, Vector2 at, Vector2 vel, float life, float s0, float s1, float gravity = 0f)
        {
            for (int i = 0; i < _p.Length; i++)
            {
                if (_p[i].alive) continue;
                _p[i] = new P { alive = true, kind = kind, t = 0f, life = life, size0 = s0, size1 = s1, pos = at, vel = vel, acc = new Vector2(0f, gravity), rot = R(-20f, 20f), spin = R(-40f, 40f), alpha = 1f };
                var img = _imgs[i];
                img.sprite = SpriteFor(kind);
                img.color = ColorFor(kind);
                img.enabled = true;
                img.transform.SetAsLastSibling();
                return i;
            }
            return -1; // pool full: the effect is simply skipped (budget)
        }

        Sprite SpriteFor(CatFx k) => k switch
        {
            CatFx.Bubble => bubble, CatFx.BubbleClear => bubbleClear, CatFx.Steam => _rng.NextDouble() < 0.5 ? steamA : steamB,
            CatFx.SparkleGold => _rng.NextDouble() < 0.5 ? sparkleGold : sparkleGoldB, CatFx.SparklePurple => sparklePurple,
            CatFx.Splash => bubble, CatFx.Drop => bubble, CatFx.Sweat => bubbleClear, CatFx.Star => star, CatFx.OrbitStar => sparkleGold, _ => bubble,
        };

        static Color ColorFor(CatFx k) => k switch
        {
            CatFx.Steam => new Color(1f, 1f, 1f, 0.55f), CatFx.Sweat => new Color(0.75f, 0.9f, 1f, 1f), CatFx.Drop => new Color(0.8f, 1f, 0.75f, 1f),
            _ => Color.white,
        };

        void Step(float dt)
        {
            int alive = 0;
            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.alive) continue;
                p.t += dt;
                float u = p.t / p.life;
                if (u >= 1f) { p.alive = false; _imgs[i].enabled = false; continue; }
                alive++;
                if (p.kind == CatFx.OrbitStar)
                {
                    float ang = p.rot + p.t * 2.6f, rad = Mathf.Lerp(40f, 130f, Mathf.Min(1f, u * 3f));
                    p.pos = p.target + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad * 0.42f + u * 30f);
                }
                else if (p.homing)
                {
                    // quadratic arc: up out of the potion, then into the counter (ease-in-out)
                    float k = u * u * (3f - 2f * u);
                    var ctrl = p.acc + new Vector2((p.target.x - p.acc.x) * 0.2f, 170f);
                    p.pos = Vector2.Lerp(Vector2.Lerp(p.acc, ctrl, k), Vector2.Lerp(ctrl, p.target, k), k);
                }
                else
                {
                    p.vel += p.acc * dt;
                    p.pos += p.vel * dt;
                    if (p.kind == CatFx.Steam) p.vel.x += Mathf.Sin(p.t * 3f + i) * 6f * dt;
                }
                p.rot += p.spin * dt;
                var rt = _imgs[i].rectTransform;
                float size = Mathf.Lerp(p.size0, p.size1, p.kind == CatFx.Bubble || p.kind == CatFx.BubbleClear ? Mathf.Min(1f, u * 4f) : u);
                if (p.kind == CatFx.SparkleGold || p.kind == CatFx.SparklePurple || p.kind == CatFx.OrbitStar) size = p.size1 * Mathf.Sin(Mathf.Min(1f, u) * Mathf.PI) + 2f;
                rt.anchoredPosition = p.pos;
                rt.sizeDelta = new Vector2(size, size);
                rt.localRotation = Quaternion.Euler(0f, 0f, p.kind == CatFx.Steam || p.kind == CatFx.SparkleGold || p.kind == CatFx.SparklePurple || p.kind == CatFx.OrbitStar ? p.rot : 0f);
                float fade = p.kind == CatFx.Steam ? Mathf.Sin(u * Mathf.PI) * 0.55f
                           : p.kind == CatFx.Bubble || p.kind == CatFx.BubbleClear ? (u < 0.85f ? 1f : (1f - u) / 0.15f) * 0.9f
                           : 1f - Mathf.Max(0f, (u - 0.7f) / 0.3f);
                var c = _imgs[i].color; c.a = fade; _imgs[i].color = c;
            }
            Alive = alive;
            OneShot(0, magicCircle, ref _circleT, _circleDur, dt);
            OneShot(1, lightBeam, ref _beamT, 1.4f, dt);
            OneShot(2, burst, ref _burstT, 0.7f, dt);
            OneShot(3, potionPool, ref _poolT, 0.8f, dt);
            OneShot(4, ring, ref _ringT, 0.9f, dt);
        }

        void OneShot(int which, Image img, ref float t, float dur, float dt)
        {
            if (img == null) return;
            if (t < 0f) { if (img.enabled) img.enabled = false; return; }
            t += dt;
            float u = t / Mathf.Max(0.01f, dur);
            if (u >= 1f) { t = -1f; img.enabled = false; return; }
            if (!img.enabled) img.enabled = true;
            var rt = img.rectTransform;
            switch (which)
            {
                case 0: // magic circle lies flat over the cauldron / chest
                {
                    rt.anchoredPosition = _circleAt;
                    float sc = Mathf.SmoothStep(0.3f, 1f, Mathf.Min(1f, u * 4f)) * _circleScale;
                    rt.localScale = new Vector3(sc, sc * 0.42f, 1f);
                    img.color = new Color(1f, 1f, 1f, Mathf.Min(1f, u * 5f) * Mathf.Min(1f, (1f - u) * 4f));
                    break;
                }
                case 1: img.color = new Color(1f, 1f, 1f, Mathf.Sin(u * Mathf.PI) * 0.9f); rt.localScale = new Vector3(1f, Mathf.SmoothStep(0.2f, 1.2f, u), 1f); break;
                case 2:
                {
                    rt.anchoredPosition = _burstAt; float sc = Mathf.Lerp(0.3f, 1.6f, Mathf.Sqrt(u));
                    rt.localScale = new Vector3(sc, sc, 1f); img.color = new Color(1f, 1f, 1f, 1f - u); rt.localRotation = Quaternion.Euler(0f, 0f, u * 40f);
                    break;
                }
                case 3:
                {
                    rt.anchoredPosition = Local(liquid) + new Vector2(0f, 4f); float sc = Mathf.Lerp(0.6f, 1.15f, u);
                    rt.localScale = new Vector3(sc, sc, 1f); img.color = new Color(1f, 1f, 1f, (1f - u) * 0.9f);
                    break;
                }
                default:
                {
                    rt.anchoredPosition = Local(liquid) + new Vector2(0f, 30f + u * 60f); float sc = Mathf.Lerp(0.5f, 1.3f, u);
                    rt.localScale = new Vector3(sc, sc, 1f); img.color = new Color(1f, 1f, 1f, 1f - u);
                    break;
                }
            }
        }
    }
}

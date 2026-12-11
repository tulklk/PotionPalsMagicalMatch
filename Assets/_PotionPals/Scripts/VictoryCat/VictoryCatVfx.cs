using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.VictoryCat
{
    /// <summary>
    /// Victory VFX inside the win panel's Canvas: a fixed pool of UI Images simulated by hand (golden sparkles, star bursts,
    /// gold / purple confetti with gravity and spin, purple magic dust, orbiting stars) plus two one-shot rings (gold and
    /// purple magic circles). No GameObject is created after <see cref="Prepare"/>, no allocation per frame, unscaled time.
    /// Quality 0 / 1 / 2 scales every spawn count.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VictoryCatVfx : MonoBehaviour
    {
        enum Kind : byte { Sparkle, Star, Confetti, Dust, Orbit }

        struct P
        {
            public Image img; public RectTransform rt; public bool alive; public Kind kind;
            public Vector2 pos, vel; public float age, life, size, rot, spin, gravity, drag, phase, radius, angle, angSpeed; public Vector2 centre;
        }

        [SerializeField] private RectTransform space;
        [SerializeField, Range(16, 96)] private int poolSize = 56;
        [SerializeField, Range(0, 2)] private int quality = 2;
        [Header("Sprites")]
        [SerializeField] private Sprite[] stars = new Sprite[0];
        [SerializeField] private Sprite[] confettiGold = new Sprite[0];
        [SerializeField] private Sprite[] confettiPurple = new Sprite[0];
        [Tooltip("Throw the gold / purple confetti pieces (off: no coloured dots, the stars / rings / dust still play).")]
        [SerializeField] private bool throwConfetti;
        [SerializeField] private Sprite dust;
        [SerializeField] private Material additive;
        [Header("One-shots")]
        [SerializeField] private Image ringGold;
        [SerializeField] private Image ringPurple;

        P[] _p = new P[0];
        float _ambientAcc, _dustAcc, _ringGoldT = -1f, _ringPurpleT = -1f, _ringGoldDur = 1f, _ringPurpleDur = 1f, _ringGoldScale = 1f, _ringPurpleScale = 1f;
        Vector2 _ringGoldAt, _ringPurpleAt;
        uint _seed = 0x9E3779B9u;

        public int PoolSize => _p.Length;
        public int Alive { get { int n = 0; for (int i = 0; i < _p.Length; i++) if (_p[i].alive) n++; return n; } }
        public int Quality { get => quality; set => quality = Mathf.Clamp(value, 0, 2); }
        public RectTransform Space => space;

        void Awake() => Prepare();

        /// <summary>Creates the pool once (idempotent).</summary>
        public void Prepare()
        {
            if (space == null) space = (RectTransform)transform;
            if (_p.Length == poolSize) return;
            _p = new P[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("P", typeof(RectTransform)) { layer = space.gameObject.layer };
                if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
                var rt = (RectTransform)go.transform; rt.SetParent(space, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                var img = go.AddComponent<Image>(); img.raycastTarget = false; img.enabled = false;
                _p[i] = new P { img = img, rt = rt };
            }
            if (ringGold != null) ringGold.enabled = false;
            if (ringPurple != null) ringPurple.enabled = false;
        }

        public void Clear()
        {
            for (int i = 0; i < _p.Length; i++) { _p[i].alive = false; if (_p[i].img != null) _p[i].img.enabled = false; }
            _ringGoldT = _ringPurpleT = -1f;
            if (ringGold != null) ringGold.enabled = false;
            if (ringPurple != null) ringPurple.enabled = false;
            _ambientAcc = _dustAcc = 0f;
        }

        float Rnd() { _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5; return (_seed & 0xFFFFFF) / 16777215f; }
        float R(float a, float b) => a + (b - a) * Rnd();
        int Count(int n) => Mathf.Max(1, Mathf.RoundToInt(n * (quality == 0 ? 0.4f : quality == 1 ? 0.7f : 1f)));

        /// <summary>A world point in this layer's local space.</summary>
        public Vector2 Local(Vector3 world) => space != null ? (Vector2)space.InverseTransformPoint(world) : Vector2.zero;

        int Free()
        {
            for (int i = 0; i < _p.Length; i++) if (!_p[i].alive) return i;
            // all busy: recycle the oldest (relative) particle
            int best = 0; float most = -1f;
            for (int i = 0; i < _p.Length; i++) { float k = _p[i].age / Mathf.Max(0.01f, _p[i].life); if (k > most) { most = k; best = i; } }
            return best;
        }

        void Spawn(Kind kind, Sprite s, bool add, Vector2 pos, Vector2 vel, float life, float size, float gravity, float drag, Color c)
        {
            if (s == null || _p.Length == 0) return;
            int i = Free();
            ref var q = ref _p[i];
            q.alive = true; q.kind = kind; q.pos = pos; q.vel = vel; q.age = 0f; q.life = life; q.size = size; q.gravity = gravity; q.drag = drag;
            q.rot = R(0f, 360f); q.spin = kind == Kind.Confetti ? R(-420f, 420f) : kind == Kind.Dust ? R(-30f, 30f) : R(-90f, 90f); q.phase = R(0f, 6.283f);
            q.img.sprite = s; q.img.material = add ? additive : null; q.img.color = new Color(c.r, c.g, c.b, 0f); q.img.preserveAspect = true; q.img.enabled = true;
            q.rt.sizeDelta = new Vector2(size, size); q.rt.anchoredPosition = pos; q.rt.SetAsLastSibling();
        }

        Sprite Pick(Sprite[] a) => a == null || a.Length == 0 ? null : a[Mathf.Min(a.Length - 1, (int)(Rnd() * a.Length))];

        // ------------------------------------------------------------------ bursts
        /// <summary>Golden stars bursting out radially (+ a few slow sparkles).</summary>
        public void StarBurst(Vector2 at, int n, float speed = 520f)
        {
            n = Count(n);
            for (int i = 0; i < n; i++)
            {
                float a = i * 6.2832f / n + R(-0.25f, 0.25f), v = speed * R(0.55f, 1.05f);
                Spawn(Kind.Star, Pick(stars), true, at, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * v, R(0.7f, 1.1f), R(40f, 78f), -220f, 2.2f, new Color(1f, 0.9f, 0.55f));
            }
        }

        /// <summary>Gold and purple confetti thrown up and out, falling with gravity, angular velocity and a flutter.</summary>
        public void Confetti(Vector2 at, int n, float spread = 1f)
        {
            if (!throwConfetti) return;
            n = Count(n);
            for (int i = 0; i < n; i++)
            {
                bool gold = (i & 1) == 0;
                float a = R(25f, 155f) * Mathf.Deg2Rad, v = R(520f, 980f) * spread;
                Spawn(Kind.Confetti, Pick(gold ? confettiGold : confettiPurple), false, at + new Vector2(R(-40f, 40f), R(-20f, 20f)),
                      new Vector2(Mathf.Cos(a) * v * 0.7f, Mathf.Sin(a) * v), R(1.8f, 2.8f), R(30f, 52f), -980f, 1.4f, Color.white);
            }
        }

        /// <summary>A few golden sparkles twinkling around a point (paws, chest); <paramref name="inner"/> (0..1 of the radius)
        /// stays clear, e.g. the cat's face.</summary>
        public void Sparkles(Vector2 at, int n, float radius, float inner = 0.15f)
        {
            n = Count(n);
            for (int i = 0; i < n; i++)
            {
                float a = R(0f, 6.283f), r = radius * Mathf.Lerp(Mathf.Clamp01(inner), 1f, Mathf.Sqrt(Rnd()));
                Spawn(Kind.Sparkle, Pick(stars), true, at + new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r), new Vector2(R(-12f, 12f), R(10f, 40f)), R(0.6f, 1.1f), R(26f, 54f), 0f, 0.5f, new Color(1f, 0.92f, 0.6f));
            }
        }

        /// <summary>Golden stars orbiting a centre (phase completed).</summary>
        public void Orbit(Vector2 centre, int n, float radius, float duration)
        {
            n = Count(n);
            for (int i = 0; i < n; i++)
            {
                int k = Free(); Spawn(Kind.Orbit, Pick(stars), true, centre, Vector2.zero, duration, R(40f, 60f), 0f, 0f, new Color(1f, 0.88f, 0.5f));
                ref var q = ref _p[k]; q.centre = centre; q.radius = radius * R(0.9f, 1.1f); q.angle = i * 6.2832f / n; q.angSpeed = R(2.2f, 2.8f);
            }
        }

        /// <summary>Expanding, fading magic circle (gold or purple).</summary>
        public void Ring(Vector2 at, bool purple, float scale = 1f, float duration = 1f)
        {
            if (purple) { if (ringPurple == null) return; _ringPurpleT = 0f; _ringPurpleAt = at; _ringPurpleDur = duration; _ringPurpleScale = scale; ringPurple.enabled = true; }
            else { if (ringGold == null) return; _ringGoldT = 0f; _ringGoldAt = at; _ringGoldDur = duration; _ringGoldScale = scale; ringGold.enabled = true; }
        }

        // ------------------------------------------------------------------ simulation
        /// <summary>Advance every particle; ambient sparkles / dust are emitted around <paramref name="around"/> at the given rates (per second).</summary>
        public void Tick(float dt, Vector2 around, float halfWidth, float sparkleRate, float dustRate)
        {
            if (_p.Length == 0) return;
            float q = quality == 0 ? 0.4f : quality == 1 ? 0.7f : 1f;
            _ambientAcc += dt * sparkleRate * q;
            while (_ambientAcc >= 1f)
            {
                _ambientAcc -= 1f;
                Spawn(Kind.Sparkle, Pick(stars), true, around + new Vector2(R(-halfWidth, halfWidth), R(-80f, 260f)), new Vector2(R(-8f, 8f), R(18f, 46f)), R(1.4f, 2.4f), R(22f, 44f), 0f, 0.2f, new Color(1f, 0.92f, 0.62f));
            }
            _dustAcc += dt * dustRate * q;
            while (_dustAcc >= 1f)
            {
                _dustAcc -= 1f;
                Spawn(Kind.Dust, dust, true, around + new Vector2(R(-halfWidth * 0.8f, halfWidth * 0.8f), R(-140f, 120f)), new Vector2(R(-14f, 14f), R(14f, 34f)), R(1.6f, 2.6f), R(18f, 34f), 0f, 0.1f, new Color(0.82f, 0.6f, 1f));
            }
            for (int i = 0; i < _p.Length; i++)
            {
                ref var p = ref _p[i];
                if (!p.alive) continue;
                p.age += dt;
                if (p.age >= p.life) { p.alive = false; p.img.enabled = false; continue; }
                float k = p.age / p.life;
                if (p.kind == Kind.Orbit)
                {
                    p.angle += p.angSpeed * dt;
                    float r = p.radius * (k < 0.15f ? k / 0.15f : 1f);
                    p.pos = p.centre + new Vector2(Mathf.Cos(p.angle) * r, Mathf.Sin(p.angle) * r * 0.35f);
                }
                else
                {
                    p.vel.y += p.gravity * dt;
                    p.vel *= Mathf.Max(0f, 1f - p.drag * dt);
                    if (p.kind == Kind.Confetti) p.vel.x += Mathf.Sin(p.age * 7f + p.phase) * 140f * dt; // flutter
                    p.pos += p.vel * dt;
                }
                p.rot += p.spin * dt;
                float a = p.kind == Kind.Confetti ? Mathf.Clamp01(k * 10f) * Mathf.Clamp01((1f - k) * 3f)
                        : p.kind == Kind.Sparkle || p.kind == Kind.Dust ? Mathf.Sin(k * Mathf.PI)
                        : Mathf.Clamp01(k * 8f) * Mathf.Clamp01((1f - k) * 2.5f);
                float sz = p.size * (p.kind == Kind.Star ? 1f + 0.4f * (1f - k) : p.kind == Kind.Sparkle ? 0.6f + 0.4f * Mathf.Sin(k * Mathf.PI) : 1f);
                if (p.kind == Kind.Confetti) p.rt.localScale = new Vector3(Mathf.Abs(Mathf.Cos(p.age * 9f + p.phase)) * 0.75f + 0.25f, 1f, 1f); // tumbling
                p.rt.anchoredPosition = p.pos;
                p.rt.sizeDelta = new Vector2(sz, sz);
                p.rt.localRotation = Quaternion.Euler(0f, 0f, p.rot);
                var c = p.img.color; c.a = a; p.img.color = c;
            }
            StepRing(ringGold, ref _ringGoldT, _ringGoldDur, _ringGoldAt, _ringGoldScale, dt, 1f);
            StepRing(ringPurple, ref _ringPurpleT, _ringPurpleDur, _ringPurpleAt, _ringPurpleScale, dt, -1f);
        }

        static void StepRing(Image ring, ref float t, float dur, Vector2 at, float scale, float dt, float spinSign)
        {
            if (ring == null || t < 0f) return;
            t += dt;
            float k = t / Mathf.Max(0.05f, dur);
            if (k >= 1f) { t = -1f; ring.enabled = false; return; }
            var rt = ring.rectTransform;
            rt.anchoredPosition = at;
            float e = 1f - (1f - k) * (1f - k);
            rt.localScale = Vector3.one * scale * (0.35f + 0.85f * e);
            rt.localRotation = Quaternion.Euler(0f, 0f, spinSign * 70f * t);
            var c = ring.color; c.a = Mathf.Clamp01(k * 6f) * (1f - k); ring.color = c;
        }
    }
}

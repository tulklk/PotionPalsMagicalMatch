using System;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace PotionPals.UI
{
    /// <summary>
    /// Living, boiling potion for the Home cauldron (uGUI). The surface heaves gently; small bubbles rise out of it, swell and
    /// pop with a ripple ring and a few flicked droplets; now and then a big bubble wobbles up out of the cauldron and bursts;
    /// soft steam curls rise and fade. Every element is a pooled Image (created once), driven on unscaled time, with no
    /// allocation per frame. Stops when the Home screen is hidden.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CauldronBoil : MonoBehaviour
    {
        [Header("Surface")]
        [SerializeField] private RectTransform surface;
        [Tooltip("Liquid surface ellipse (centre + radii) in this transform's local space.")]
        [SerializeField] private Vector2 surfaceCentre = new Vector2(0f, 60f);
        [SerializeField] private Vector2 surfaceRadii = new Vector2(140f, 34f);
        [SerializeField] private float heave = 0.05f;

        [Header("Layers (children, back to front)")]
        [SerializeField] private RectTransform surfaceLayer;  // ripples + surface bubbles (in the cauldron mouth)
        [SerializeField] private RectTransform airLayer;      // big bubbles, droplets, steam (above the rim)

        [Header("Art (imported VFX)")]
        [SerializeField] private Sprite[] bubbleSprites = Array.Empty<Sprite>();
        [SerializeField] private Sprite rippleSprite;
        [SerializeField] private Sprite[] steamSprites = Array.Empty<Sprite>();
        [SerializeField] private Color steamTint = new Color(0.86f, 1f, 0.9f, 1f);

        [Header("Rates")]
        [SerializeField] private float smallBubblesPerSecond = 9f;
        [SerializeField] private float bigBubblesPerSecond = 0.9f;
        [SerializeField] private float steamPerSecond = 1.2f;

        private enum Kind { Small, Big, Ripple, Drop, Steam }

        private struct Fx
        {
            public Image img; public RectTransform rt; public Kind kind; public bool live;
            public float t, life, size, phase; public Vector2 pos, vel;
        }

        private Fx[] _fx;
        private float _time, _accSmall, _accBig, _accSteam;
        private Vector3 _surfaceScale = Vector3.one;
        private bool _built;

        public int LiveCount { get { int n = 0; if (_fx != null) foreach (var f in _fx) if (f.live) n++; return n; } }

        private void Awake() => Build();

        private void Build()
        {
            if (_built) return;
            _built = true;
            if (surface != null) _surfaceScale = surface.localScale;
            _fx = new Fx[64];
            for (int i = 0; i < _fx.Length; i++)
            {
                var go = new GameObject("BoilFx", typeof(RectTransform), typeof(Image));
                go.layer = gameObject.layer;
                var img = go.GetComponent<Image>();
                img.raycastTarget = false;
                img.enabled = false;
                _fx[i] = new Fx { img = img, rt = (RectTransform)go.transform };
            }
        }

        private void OnDisable()
        {
            if (_fx == null) return;
            for (int i = 0; i < _fx.Length; i++) { _fx[i].live = false; if (_fx[i].img != null) _fx[i].img.enabled = false; }
        }

        private void Update() => Step(Time.unscaledDeltaTime);

        /// <summary>Advance the boil (public for the editor preview).</summary>
        public void Step(float dt)
        {
            Build();
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            _time += dt;
            if (surface != null) // a slow, uneven heave: the potion is boiling, not breathing
            {
                float a = Mathf.Sin(_time * 2.1f) * 0.6f + Mathf.Sin(_time * 3.7f + 1.3f) * 0.4f;
                surface.localScale = new Vector3(_surfaceScale.x * (1f + heave * 0.35f * a), _surfaceScale.y * (1f - heave * a), 1f);
            }
            _accSmall += smallBubblesPerSecond * dt * (0.75f + 0.5f * Mathf.PerlinNoise(_time * 0.6f, 0.3f));
            while (_accSmall >= 1f) { _accSmall -= 1f; SpawnSmall(); }
            _accBig += bigBubblesPerSecond * dt;
            while (_accBig >= 1f) { _accBig -= 1f; SpawnBig(); }
            _accSteam += steamPerSecond * dt;
            while (_accSteam >= 1f) { _accSteam -= 1f; SpawnSteam(); }

            for (int i = 0; i < _fx.Length; i++)
            {
                if (!_fx[i].live) continue;
                ref var f = ref _fx[i];
                f.t += dt;
                float k = f.t / f.life;
                if (k >= 1f)
                {
                    if (f.kind == Kind.Small || f.kind == Kind.Big) Pop(f.pos, f.size, f.kind == Kind.Big);
                    f.live = false; f.img.enabled = false; continue;
                }
                switch (f.kind)
                {
                    case Kind.Small: // swells out of the surface, wobbles, then pops
                    {
                        float grow = Smooth(k / 0.55f);
                        float pop = k > 0.86f ? (k - 0.86f) / 0.14f : 0f;
                        f.pos.y += 9f * dt;
                        float s = f.size * grow * (1f + 0.35f * pop) * (1f + 0.06f * Mathf.Sin(_time * 18f + f.phase));
                        Place(ref f, s, s * (0.92f + 0.08f * grow), 1f - pop);
                        break;
                    }
                    case Kind.Big: // leaves the cauldron, sways, swells a little
                    {
                        f.pos += f.vel * dt;
                        f.pos.x += Mathf.Sin(_time * 4f + f.phase) * 18f * dt;
                        float s = f.size * Mathf.Lerp(0.5f, 1.1f, Smooth(k / 0.3f)) * (1f + 0.05f * Mathf.Sin(_time * 11f + f.phase));
                        Place(ref f, s, s, Smooth(k / 0.1f));
                        break;
                    }
                    case Kind.Ripple: // a flat ring spreading over the surface
                    {
                        float s = f.size * Mathf.Lerp(0.3f, 1.25f, 1f - (1f - k) * (1f - k));
                        Place(ref f, s, s * 0.34f, (1f - k) * 0.75f);
                        break;
                    }
                    case Kind.Drop: // flicked droplets fall back
                    {
                        f.vel.y -= 520f * dt;
                        f.pos += f.vel * dt;
                        Place(ref f, f.size, f.size, 1f - k * k);
                        break;
                    }
                    case Kind.Steam: // soft curls rising and widening
                    {
                        f.pos += f.vel * dt;
                        f.pos.x += Mathf.Sin(_time * 0.9f + f.phase) * 10f * dt;
                        float s = f.size * Mathf.Lerp(0.55f, 1.45f, k);
                        float a = Mathf.Sin(Mathf.PI * k) * 0.36f;
                        Place(ref f, s, s, a);
                        f.rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(f.phase + k * 2f) * 12f);
                        break;
                    }
                }
            }
        }

        private void Place(ref Fx f, float w, float h, float alpha)
        {
            f.rt.anchoredPosition = f.pos;
            f.rt.sizeDelta = new Vector2(w, h);
            var c = f.img.color; c.a = Mathf.Clamp01(alpha) * (f.kind == Kind.Steam ? 1f : 1f); f.img.color = c;
        }

        private int Take(Kind kind, RectTransform layer, Sprite sprite, Color color)
        {
            if (layer == null || sprite == null) return -1;
            for (int i = 0; i < _fx.Length; i++)
            {
                if (_fx[i].live) continue;
                ref var f = ref _fx[i];
                if (f.rt.parent != layer) { f.rt.SetParent(layer, false); f.rt.anchorMin = f.rt.anchorMax = new Vector2(0.5f, 0.5f); }
                f.rt.SetAsLastSibling();
                f.rt.localRotation = Quaternion.identity;
                f.rt.localScale = Vector3.one;
                f.img.sprite = sprite; f.img.color = new Color(color.r, color.g, color.b, 0f); f.img.enabled = true;
                f.kind = kind; f.live = true; f.t = 0f; f.phase = Random.value * 6.28f; f.vel = Vector2.zero;
                return i;
            }
            return -1;
        }

        private Vector2 SurfacePoint(float spread)
        {
            var p = Random.insideUnitCircle * spread;
            return surfaceCentre + new Vector2(p.x * surfaceRadii.x, p.y * surfaceRadii.y);
        }

        private Sprite Bubble() => bubbleSprites.Length > 0 ? bubbleSprites[Random.value < 0.72f ? 0 : Random.Range(0, bubbleSprites.Length)] : null;

        private void SpawnSmall()
        {
            int i = Take(Kind.Small, surfaceLayer, Bubble(), Color.white);
            if (i < 0) return;
            _fx[i].pos = SurfacePoint(0.85f);
            _fx[i].size = Random.Range(20f, 46f);
            _fx[i].life = Random.Range(0.45f, 0.9f);
        }

        private void SpawnBig()
        {
            int i = Take(Kind.Big, airLayer, Bubble(), Color.white);
            if (i < 0) return;
            _fx[i].pos = SurfacePoint(0.6f) + new Vector2(0f, 8f);
            _fx[i].size = Random.Range(44f, 74f);
            _fx[i].vel = new Vector2(Random.Range(-12f, 12f), Random.Range(70f, 120f));
            _fx[i].life = Random.Range(0.9f, 1.5f);
        }

        private void SpawnSteam()
        {
            if (steamSprites.Length == 0) return;
            int i = Take(Kind.Steam, airLayer, steamSprites[Random.Range(0, steamSprites.Length)], steamTint);
            if (i < 0) return;
            _fx[i].pos = SurfacePoint(0.7f) + new Vector2(0f, 20f);
            _fx[i].size = Random.Range(110f, 170f);
            _fx[i].vel = new Vector2(Random.Range(-14f, 14f), Random.Range(32f, 52f)); // stays around the mouth, never veils the cat's face
            _fx[i].life = Random.Range(2.2f, 3.2f);
        }

        private void Pop(Vector2 at, float size, bool big)
        {
            if (!big)
            {
                int r = Take(Kind.Ripple, surfaceLayer, rippleSprite, Color.white);
                if (r >= 0) { _fx[r].pos = at; _fx[r].size = size * Random.Range(2.4f, 3.2f); _fx[r].life = Random.Range(0.5f, 0.75f); }
            }
            int drops = big ? Random.Range(3, 6) : (Random.value < 0.45f ? Random.Range(1, 3) : 0);
            for (int n = 0; n < drops; n++)
            {
                int d = Take(Kind.Drop, airLayer, bubbleSprites.Length > 0 ? bubbleSprites[0] : null, Color.white);
                if (d < 0) return;
                _fx[d].pos = at;
                _fx[d].size = Random.Range(8f, big ? 16f : 12f);
                _fx[d].vel = new Vector2(Random.Range(-90f, 90f), Random.Range(90f, big ? 220f : 160f));
                _fx[d].life = Random.Range(0.35f, 0.6f);
            }
        }

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }
}

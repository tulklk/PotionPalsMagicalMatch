using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// A living UI flame: three stacked flame layers (outer, middle tongue, white-hot core) pivoted at their base stretch,
    /// squash and sway on independent Perlin noise (the inner layers flicker faster), the heat glow breathes, and embers rise
    /// from the tip and burn out. Unscaled time, a fixed ember pool, no allocation per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FlameFlicker : MonoBehaviour
    {
        [SerializeField] private RectTransform[] layers = new RectTransform[0];
        [Tooltip("Flicker speed per layer (outer → core).")]
        [SerializeField] private float[] speeds = { 2.4f, 3.6f, 5.2f };
        [Tooltip("Vertical stretch amplitude per layer.")]
        [SerializeField] private float[] stretch = { 0.10f, 0.14f, 0.18f };
        [Tooltip("Sway in degrees per layer.")]
        [SerializeField] private float[] sway = { 4f, 6f, 8f };
        [SerializeField] private Image glow;
        [SerializeField] private Vector2 glowAlpha = new Vector2(0.35f, 0.7f);
        [Header("Embers")]
        [SerializeField] private RectTransform emberRoot;
        [SerializeField] private Sprite emberSprite;
        [SerializeField] private Material emberMaterial;
        [SerializeField, Min(0)] private int emberCount = 7;
        [SerializeField] private Vector2 emberInterval = new Vector2(0.18f, 0.42f);
        [Tooltip("Where embers start (emberRoot-local), and the spread around it.")]
        [SerializeField] private Vector2 emberOrigin = new Vector2(0f, 40f);
        [SerializeField] private float emberSpread = 26f;

        private Vector3[] _base;
        private float[] _seed;
        private Image[] _embers;
        private Vector2[] _emberVel;
        private float[] _emberLife, _emberAge;
        private float _time, _nextEmber;
        private uint _rng = 2463534242u;
        private Color _glowColor;

        public int ActiveEmbers { get { int n = 0; if (_embers != null) foreach (var e in _embers) if (e != null && e.gameObject.activeSelf) n++; return n; } }

        private void Awake()
        {
            _base = new Vector3[layers.Length];
            _seed = new float[layers.Length];
            for (int i = 0; i < layers.Length; i++) { _base[i] = layers[i] != null ? layers[i].localScale : Vector3.one; _seed[i] = 17.3f * (i + 1); }
            if (glow != null) _glowColor = glow.color;
            if (emberRoot != null && emberSprite != null && emberCount > 0)
            {
                _embers = new Image[emberCount]; _emberVel = new Vector2[emberCount]; _emberLife = new float[emberCount]; _emberAge = new float[emberCount];
                for (int i = 0; i < emberCount; i++)
                {
                    var go = new GameObject("Ember_" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    go.transform.SetParent(emberRoot, false);
                    var img = go.GetComponent<Image>(); img.sprite = emberSprite; img.raycastTarget = false;
                    if (emberMaterial != null) img.material = emberMaterial;
                    var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    go.SetActive(false);
                    _embers[i] = img;
                }
            }
        }

        private void OnDisable()
        {
            if (_embers != null) foreach (var e in _embers) if (e != null) e.gameObject.SetActive(false);
        }

        private float Rnd() { _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5; return (_rng & 0xFFFFFF) / 16777215f; }

        private void Update() => Step(Mathf.Min(Time.unscaledDeltaTime, 0.1f));

        /// <summary>Advances the flame by <paramref name="dt"/> seconds (also used by editor previews).</summary>
        public void Step(float dt)
        {
            if (_base == null) Awake();
            _time += dt;
            for (int i = 0; i < layers.Length; i++)
            {
                var rt = layers[i]; if (rt == null) continue;
                float sp = i < speeds.Length ? speeds[i] : 3f;
                float a = Mathf.PerlinNoise(_seed[i], _time * sp) - 0.5f;               // stretch / squash
                float b = Mathf.PerlinNoise(_seed[i] + 7.1f, _time * sp * 0.6f) - 0.5f; // sway
                float st = i < stretch.Length ? stretch[i] : 0.12f;
                rt.localScale = new Vector3(_base[i].x * (1f - a * st * 0.8f), _base[i].y * (1f + a * st * 2f), 1f);
                rt.localRotation = Quaternion.Euler(0f, 0f, b * 2f * (i < sway.Length ? sway[i] : 5f));
            }
            if (glow != null)
            {
                float f = Mathf.PerlinNoise(91.7f, _time * 3.1f);
                var c = _glowColor; c.a = Mathf.Lerp(glowAlpha.x, glowAlpha.y, f); glow.color = c;
                glow.rectTransform.localScale = Vector3.one * (0.94f + 0.12f * f);
            }
            StepEmbers(dt);
        }

        private void StepEmbers(float dt)
        {
            if (_embers == null) return;
            _nextEmber -= dt;
            if (_nextEmber <= 0f)
            {
                _nextEmber = Mathf.Lerp(emberInterval.x, emberInterval.y, Rnd());
                for (int i = 0; i < _embers.Length; i++)
                {
                    if (_embers[i].gameObject.activeSelf) continue;
                    var rt = _embers[i].rectTransform;
                    rt.anchoredPosition = emberOrigin + new Vector2((Rnd() - 0.5f) * 2f * emberSpread, (Rnd() - 0.5f) * 10f);
                    float s = Mathf.Lerp(10f, 20f, Rnd()); rt.sizeDelta = new Vector2(s, s);
                    _emberVel[i] = new Vector2((Rnd() - 0.5f) * 30f, Mathf.Lerp(55f, 95f, Rnd()));
                    _emberLife[i] = Mathf.Lerp(0.8f, 1.4f, Rnd()); _emberAge[i] = 0f;
                    _embers[i].color = Color.Lerp(new Color(1f, 0.85f, 0.35f), new Color(1f, 0.45f, 0.15f), Rnd());
                    _embers[i].gameObject.SetActive(true);
                    break;
                }
            }
            for (int i = 0; i < _embers.Length; i++)
            {
                var e = _embers[i]; if (!e.gameObject.activeSelf) continue;
                _emberAge[i] += dt;
                float u = _emberAge[i] / _emberLife[i];
                if (u >= 1f) { e.gameObject.SetActive(false); continue; }
                var rt = e.rectTransform;
                // rises and drifts, wobbling sideways; shrinks and burns out (red, then gone)
                var v = _emberVel[i];
                rt.anchoredPosition += new Vector2(v.x + Mathf.Sin((_time + i) * 9f) * 12f, v.y) * dt;
                rt.localScale = Vector3.one * (1f - u * 0.7f);
                var c = e.color; c.a = u < 0.15f ? u / 0.15f : 1f - (u - 0.15f) / 0.85f; c.g = Mathf.Max(0.3f, c.g - dt * 0.4f); e.color = c;
            }
        }
    }
}

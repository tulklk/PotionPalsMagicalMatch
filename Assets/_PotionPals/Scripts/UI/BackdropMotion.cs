using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Gentle living backdrop for full-screen celebration screens: the magic circle on the floor pulses with a soft glow and a few
    /// sparkles twinkle in and out at random places. Optional (off by default): a slow breathing zoom of the art, rising motes.
    /// Unscaled time, created once in Awake, no per-frame allocation. Purely decorative (raycasts off).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BackdropMotion : MonoBehaviour
    {
        [SerializeField] private RectTransform art;
        [SerializeField] private Image floorGlow;
        [SerializeField] private RectTransform fxRoot;
        [SerializeField] private Sprite sparkleSprite;
        [SerializeField] private Sprite moteSprite;
        [SerializeField] private Material glowMaterial;
        [SerializeField, Range(0, 24)] private int sparkleCount = 10;
        [SerializeField, Range(0, 24)] private int moteCount = 0;
        [Tooltip("Breathing zoom of the art (0 = the background stays still).")]
        [SerializeField] private float breathe = 0f;
        [SerializeField] private float breathePeriod = 9f;

        private Image[] _sparkles, _motes;
        private float[] _sPhase, _sPeriod, _mSpeed, _mSway, _mPhase;
        private System.Random _rng = new System.Random(11);
        private float _t, _glowAlpha;

        private float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        private void Awake()
        {
            if (floorGlow != null) _glowAlpha = floorGlow.color.a;
            if (fxRoot == null) return;
            _sparkles = Make("Sparkle", sparkleCount, sparkleSprite, new Color(1f, 0.9f, 0.6f, 0f));
            _motes = Make("Mote", moteCount, moteSprite, new Color(1f, 0.85f, 0.55f, 0f));
            _sPhase = new float[_sparkles.Length]; _sPeriod = new float[_sparkles.Length];
            for (int i = 0; i < _sparkles.Length; i++) { _sPeriod[i] = R(2.2f, 3.6f); _sPhase[i] = R(0f, 1f); Place(_sparkles[i].rectTransform, false); }
            _mSpeed = new float[_motes.Length]; _mSway = new float[_motes.Length]; _mPhase = new float[_motes.Length];
            for (int i = 0; i < _motes.Length; i++) { ResetMote(i, true); }
        }

        private Image[] Make(string name, int n, Sprite sprite, Color c)
        {
            var arr = new Image[sprite != null ? n : 0];
            for (int i = 0; i < arr.Length; i++)
            {
                var go = new GameObject(name + i, typeof(RectTransform)) { layer = gameObject.layer };
                go.transform.SetParent(fxRoot, false);
                var img = go.AddComponent<Image>();
                img.sprite = sprite; img.color = c; img.raycastTarget = false; img.preserveAspect = true;
                if (glowMaterial != null) img.material = glowMaterial;
                arr[i] = img;
            }
            return arr;
        }

        /// <summary>A random spot in the upper ~80 % of the screen (sparkles) or a start just under the bottom (motes).</summary>
        private void Place(RectTransform rt, bool bottom)
        {
            var r = fxRoot.rect;
            float x = R(r.xMin + r.width * 0.06f, r.xMax - r.width * 0.06f);
            float y = bottom ? r.yMin + R(0f, r.height * 0.25f) : R(r.yMin + r.height * 0.2f, r.yMax - r.height * 0.05f);
            rt.anchoredPosition = new Vector2(x, y);
            float s = bottom ? R(10f, 22f) : R(28f, 54f);
            rt.sizeDelta = new Vector2(s, s);
        }

        private void ResetMote(int i, bool anywhere)
        {
            var rt = _motes[i].rectTransform;
            Place(rt, true);
            if (anywhere) { var p = rt.anchoredPosition; p.y = R(fxRoot.rect.yMin, fxRoot.rect.yMax); rt.anchoredPosition = p; }
            _mSpeed[i] = R(28f, 70f); _mSway[i] = R(10f, 26f); _mPhase[i] = R(0f, 6.28f);
        }

        private void OnEnable() { _t = 0f; }

        private void Update() => Step(Time.unscaledDeltaTime);

        /// <summary>Advances the motion (Update; also callable directly for previews).</summary>
        public void Step(float dt)
        {
            dt = Mathf.Min(dt, 0.1f);
            _t += dt;
            if (art != null && breathe > 0f) art.localScale = Vector3.one * (1f + breathe + breathe * Mathf.Sin(_t * Mathf.PI * 2f / Mathf.Max(1f, breathePeriod)));
            if (floorGlow != null)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(_t * 1.6f);
                var c = floorGlow.color; c.a = _glowAlpha * (0.55f + 0.45f * k); floorGlow.color = c;
                floorGlow.rectTransform.localScale = Vector3.one * (0.96f + 0.06f * k);
            }
            if (_sparkles != null)
                for (int i = 0; i < _sparkles.Length; i++)
                {
                    float u = _sPhase[i] + dt / _sPeriod[i];
                    if (u >= 1f) { u -= 1f; Place(_sparkles[i].rectTransform, false); _sPeriod[i] = R(2.2f, 3.6f); }
                    _sPhase[i] = u;
                    float a = Mathf.Sin(u * Mathf.PI); a *= a;                 // twinkle in and out
                    var c = _sparkles[i].color; c.a = a * 0.9f; _sparkles[i].color = c;
                    var rt = _sparkles[i].rectTransform;
                    rt.localScale = Vector3.one * (0.4f + 0.6f * a);
                    rt.localRotation = Quaternion.Euler(0f, 0f, u * 90f);
                }
            if (_motes != null)
            {
                var r = fxRoot.rect;
                for (int i = 0; i < _motes.Length; i++)
                {
                    var rt = _motes[i].rectTransform;
                    var p = rt.anchoredPosition;
                    p.y += _mSpeed[i] * dt;
                    p.x += Mathf.Cos(_t * 0.9f + _mPhase[i]) * _mSway[i] * dt;
                    rt.anchoredPosition = p;
                    float h = Mathf.InverseLerp(r.yMin, r.yMax, p.y);
                    var c = _motes[i].color; c.a = 0.75f * Mathf.Clamp01(h * 6f) * Mathf.Clamp01((0.85f - h) * 4f); _motes[i].color = c;
                    if (p.y > r.yMax) ResetMote(i, false);
                }
            }
        }
    }
}

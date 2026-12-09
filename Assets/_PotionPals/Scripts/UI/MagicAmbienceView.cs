using PotionPals.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Living backdrop behind Home and Gameplay (sits inside the shared Home_Background, above the painted art):
    /// twinkling dust and an occasional shooting star.
    /// Everything is pooled UI quads under one nested Canvas (one cheap batch, never touches the main canvas),
    /// created at runtime with DontSave (nothing is written to the scene), animated in Update without allocations
    /// on unscaled time. During a level the layer eases to a calmer intensity so the board always reads first.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class MagicAmbienceView : MonoBehaviour
    {
        [SerializeField] private Sprite glowSprite;
        [SerializeField] private Sprite starSprite;
        [Tooltip("Additive UI material (optional): makes the light layers glow instead of tint.")]
        [SerializeField] private Material additive;
        [SerializeField] private GameFlowController flow;

        [Header("Amounts")]
        [SerializeField, Range(0, 30)] private int dustCount = 16;
        [SerializeField] private Vector2 shootingStarInterval = new Vector2(3.5f, 8f);

        [Header("Intensity")]
        [SerializeField, Range(0f, 1f)] private float homeIntensity = 1f;
        [SerializeField, Range(0f, 1f)] private float gameplayIntensity = 0.55f;

        static readonly Color Gold = new Color(1f, 0.83f, 0.45f), Lavender = new Color(0.78f, 0.62f, 1f);

        struct Dust { public RectTransform rt; public Image img; public float phase, speed, size, alpha; }

        Dust[] _dust;
        RectTransform _root, _star, _trail;
        Image _starImg, _trailImg;
        CanvasGroup _group;
        Vector2 _starFrom, _starTo;
        float _starT = -1f, _nextStar, _time, _intensity = -1f, _target = 1f;
        uint _seed = 0x9E3779B9u;
        bool _built;

        public bool Built => _built;
        public int ElementCount => _built ? _dust.Length + 2 : 0;
        public float Intensity => _intensity;

        void Awake() { if (flow == null) flow = FindFirstObjectByType<GameFlowController>(); }

        void OnEnable()
        {
            Build();
            if (flow != null) { flow.StateChanged += OnFlow; OnFlow(flow.State); }
            if (_intensity < 0f) _intensity = _target;
        }

        void OnDisable() { if (flow != null) flow.StateChanged -= OnFlow; }

        void OnFlow(FlowState s) => _target = s == FlowState.Home ? homeIntensity : gameplayIntensity;

        void Update() => Step(Time.unscaledDeltaTime);

        /// <summary>Builds the pooled elements (idempotent). Children are DontSave: the scene only stores this component.</summary>
        public void Build()
        {
            if (_built) return;
            _built = true;
            var canvas = GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>(); // own batch: animating never rebuilds the main canvas
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false; _group.interactable = false;

            _root = NewRect("FX", (RectTransform)transform);
            _root.anchorMin = Vector2.zero; _root.anchorMax = Vector2.one; _root.offsetMin = _root.offsetMax = Vector2.zero;

            _dust = new Dust[dustCount];
            for (int i = 0; i < _dust.Length; i++)
            {
                ref var d = ref _dust[i];
                d.img = NewImage("Dust" + i, starSprite, true, out d.rt);
                d.img.color = i % 3 == 0 ? Lavender : Gold;
                PlaceDust(ref d);
                d.phase = R(0f, 6.283f);
            }

            _trailImg = NewImage("ShootingTrail", glowSprite, true, out _trail);
            _trailImg.color = new Color(Gold.r, Gold.g, Gold.b, 0f);
            _trail.pivot = new Vector2(1f, 0.5f);
            _starImg = NewImage("ShootingStar", starSprite, true, out _star);
            _starImg.color = new Color(1f, 1f, 1f, 0f);
            _star.sizeDelta = new Vector2(70f, 70f);
            _nextStar = R(1.5f, 3f);
        }

        /// <summary>Advances the animation (also used by editor previews / tests to render a frame without Play mode).</summary>
        public void Step(float dt)
        {
            if (!_built) Build();
            dt = Mathf.Min(dt, 0.1f);
            _time += dt;
            _intensity = _intensity < 0f ? _target : Mathf.MoveTowards(_intensity, _target, dt * 0.8f);
            _group.alpha = _intensity;
            var size = ((RectTransform)transform).rect.size;
            if (size.x < 1f || size.y < 1f) return;

            for (int i = 0; i < _dust.Length; i++)
            {
                ref var d = ref _dust[i];
                d.phase += dt * d.speed;
                if (d.phase > 6.283f) { d.phase -= 6.283f; PlaceDust(ref d); }
                float tw = Mathf.Max(0f, Mathf.Sin(d.phase));
                tw *= tw;
                d.rt.sizeDelta = new Vector2(d.size, d.size) * (0.4f + 0.6f * tw);
                d.rt.localRotation = Quaternion.Euler(0f, 0f, d.phase * 25f);
                SetAlpha(d.img, d.alpha * tw);
            }

            StepShootingStar(dt, size);
        }

        void StepShootingStar(float dt, Vector2 size)
        {
            if (_starT < 0f)
            {
                _nextStar -= dt;
                if (_nextStar > 0f) return;
                bool ltr = R(0f, 1f) < 0.5f;
                _starFrom = new Vector2(ltr ? R(-0.05f, 0.35f) : R(0.65f, 1.05f), R(0.78f, 0.97f));
                _starTo = _starFrom + new Vector2(ltr ? R(0.35f, 0.55f) : -R(0.35f, 0.55f), -R(0.16f, 0.26f));
                _starT = 0f;
            }
            _starT += dt / 1.1f;
            if (_starT >= 1f)
            {
                _starT = -1f; _nextStar = R(shootingStarInterval.x, shootingStarInterval.y);
                SetAlpha(_starImg, 0f); SetAlpha(_trailImg, 0f);
                return;
            }
            float e = 1f - (1f - _starT) * (1f - _starT);
            var from = Vector2.Scale(_starFrom, size); var to = Vector2.Scale(_starTo, size);
            var p = Vector2.LerpUnclamped(from, to, e);
            float a = Mathf.Clamp01(_starT * 6f) * Mathf.Clamp01((1f - _starT) * 3f);
            _star.anchoredPosition = p;
            _star.localRotation = Quaternion.Euler(0f, 0f, _time * 220f);
            SetAlpha(_starImg, a);
            var dir = (to - from).normalized;
            _trail.anchoredPosition = p;
            _trail.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            _trail.sizeDelta = new Vector2(Mathf.Lerp(90f, 420f, Mathf.Clamp01(_starT * 3f)), 34f);
            SetAlpha(_trailImg, a * 0.75f);
        }

        void PlaceDust(ref Dust d)
        {
            var size = ((RectTransform)transform).rect.size;
            d.rt.anchoredPosition = new Vector2(R(0.04f, 0.96f) * size.x, R(0.12f, 0.95f) * size.y);
            d.speed = R(0.9f, 1.8f); d.size = R(36f, 70f); d.alpha = R(0.85f, 1f);
        }

        Image NewImage(string n, Sprite s, bool glow, out RectTransform rt)
        {
            rt = NewRect(n, _root);
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = s; img.raycastTarget = false;
            if (glow && additive != null) img.material = additive;
            return img;
        }

        static RectTransform NewRect(string n, RectTransform parent)
        {
            var go = new GameObject(n, typeof(RectTransform)) { hideFlags = HideFlags.DontSave, layer = parent.gameObject.layer };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            if (Mathf.Abs(c.a - a) < 0.002f) return;
            c.a = a; g.color = c;
        }

        float R(float a, float b)
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5; // xorshift: deterministic, no allocations
            return a + (b - a) * (_seed & 0xFFFFFF) / 16777215f;
        }

        void OnDestroy()
        {
            if (_root != null)
            {
                if (Application.isPlaying) Destroy(_root.gameObject); else DestroyImmediate(_root.gameObject);
            }
        }
    }
}

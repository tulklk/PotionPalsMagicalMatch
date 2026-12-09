using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    public enum CosmeticDisplayMode { Static, Lite, Full }

    /// <summary>
    /// Animates ONE cosmetic (an avatar or a frame) inside a <see cref="ProfileAvatarWidget"/> from its data-driven
    /// <see cref="CosmeticAnimationProfile"/>: back glow, aura, energy ring, shimmer, light sweep, traveling highlights, themed
    /// particles, orbiting stars, accent glows and the equip reveal. All quads are pooled (created once, reused, hidden when
    /// unused); stepping is allocation-free on unscaled time, so it keeps running while the game is paused. Front particles fade
    /// out near the centre so they never cover the character's face.
    /// </summary>
    public sealed class CosmeticAnimationController
    {
        struct Particle { public Image img; public RectTransform rt; public Vector2 pos, vel; public float age, life, size, rot, spin, phase; }

        readonly RectTransform _widget, _back, _front, _space;
        RectTransform _breatheTarget;
        readonly Image _shimmer, _sweep;
        readonly RectTransform _sweepArea;
        readonly bool _isFrame;
        readonly List<Image> _pool = new List<Image>();
        readonly List<Tween> _reveal = new List<Tween>();

        CosmeticFxSprites _fx;
        CosmeticAnimationProfile _p;
        CosmeticDisplayMode _mode;
        Image _glow, _aura, _ring;
        Particle[] _particles = new Particle[0];
        Image[] _orbit = new Image[0];
        Image[] _travel = new Image[0];
        Image[] _accent = new Image[0];
        int _poolUsed;
        float _time, _scale = 1f;
        uint _seed = 2463534242u;

        /// <summary>Over-scale of the moving avatar art: 1.05 hides a moving tile rim behind the silhouette mask; layered avatars
        /// (only the character moves, the tile and its rim stay still) use 1 so the character stays exactly in place.</summary>
        public float OverScale { get; set; } = 1.05f;

        public bool Animating { get; private set; }
        public int ActiveElements { get; private set; }

        public CosmeticAnimationController(RectTransform widget, RectTransform back, RectTransform front, RectTransform breatheTarget,
                                           Image shimmer, Image sweep, RectTransform sweepArea, bool isFrame, RectTransform space = null)
        {
            _widget = widget; _back = back; _front = front; _breatheTarget = breatheTarget; _space = space != null ? space : widget;
            _shimmer = shimmer; _sweep = sweep; _sweepArea = sweepArea; _isFrame = isFrame;
            _seed ^= (uint)(isFrame ? 0x5bd1e995 : 0x27d4eb2d);
        }

        /// <summary>Applies a profile. <paramref name="balance"/> (0..1) tones particles / alpha down when the other cosmetic also animates.</summary>
        public void Play(CosmeticAnimationProfile p, CosmeticFxSprites fx, CosmeticDisplayMode mode, float balance)
        {
            Stop();
            _p = p; _fx = fx; _mode = mode;
            if (p == null || fx == null || !p.animated || mode == CosmeticDisplayMode.Static) return;
            // Home (Lite) runs ~35 % of the effect so the small header portrait keeps its border detail; the preview runs it fully
            _scale = Mathf.Clamp(p.strength, 0f, 1.5f) * Mathf.Clamp01(balance <= 0f ? 1f : balance) * (mode == CosmeticDisplayMode.Lite ? 0.4f : 1f);
            float amount = mode == CosmeticDisplayMode.Lite ? 0.35f : 1f;
            _time = 0f;
            _poolUsed = 0;

            if (p.glow) _glow = Take(fx.glow, _back, true, p.primary);
            if (p.aura) _aura = Take(fx.aura, _back, true, p.primary);
            if (p.ring) _ring = Take(fx.ring, _back, true, p.secondary);

            int n = Mathf.CeilToInt(p.particleCount * amount * Mathf.Min(1f, balance <= 0f ? 1f : balance + 0.25f));
            if (p.particle == CosmeticFx.None) n = 0;
            _particles = new Particle[n];
            for (int i = 0; i < n; i++)
            {
                var img = Take(fx.For(p.particle), _front, CosmeticFxSprites.IsAdditive(p.particle), i % 3 == 2 ? p.secondary : p.primary);
                _particles[i] = new Particle { img = img, rt = img.rectTransform };
                Respawn(ref _particles[i], true);
            }
            int o = Mathf.CeilToInt(p.orbiters * amount);
            _orbit = new Image[o];
            for (int i = 0; i < o; i++) _orbit[i] = Take(i % 2 == 0 ? fx.star : fx.sparkle, _front, true, i % 2 == 0 ? p.primary : p.secondary);
            int tv = mode == CosmeticDisplayMode.Lite ? 0 : p.travelers;
            _travel = new Image[tv * 4]; // head + 3 trail dots
            for (int i = 0; i < _travel.Length; i++) _travel[i] = Take(fx.glow, _front, true, i % 4 == 0 ? Color.white : p.primary);
            int ac = p.accents != null ? p.accents.Length : 0;
            _accent = new Image[ac];
            for (int i = 0; i < ac; i++) _accent[i] = Take(fx.glow, _front, true, p.accentColor);

            if (_shimmer != null && p.shimmer) { _shimmer.enabled = true; _shimmer.color = WithA(p.primary, 0f); }
            if (_sweep != null && p.sweep && _fx.sweep != null) { _sweep.sprite = _fx.sweep; _sweep.enabled = true; _sweep.color = WithA(Color.white, 0f); }
            ActiveElements = _poolUsed;
            Animating = true;
            Step(0f);
        }

        /// <summary>What the motion moves (the character layer of a layered avatar, or the whole art) and its over-scale.</summary>
        public void SetMotionTarget(RectTransform target, float overScale)
        {
            if (_breatheTarget != null && _breatheTarget != target) { _breatheTarget.localScale = Vector3.one; _breatheTarget.localRotation = Quaternion.identity; _breatheTarget.anchoredPosition = Vector2.zero; }
            _breatheTarget = target; OverScale = overScale;
        }

        public void Stop()
        {
            Animating = false;
            KillReveal();
            for (int i = 0; i < _pool.Count; i++) if (_pool[i] != null) _pool[i].gameObject.SetActive(false);
            _poolUsed = 0; ActiveElements = 0;
            _glow = _aura = _ring = null;
            _particles = new Particle[0]; _orbit = new Image[0]; _travel = new Image[0]; _accent = new Image[0];
            if (_shimmer != null) _shimmer.enabled = false;
            if (_sweep != null) _sweep.enabled = false;
            if (_breatheTarget != null) { _breatheTarget.localScale = Vector3.one; _breatheTarget.localRotation = Quaternion.identity; _breatheTarget.anchoredPosition = Vector2.zero; }
        }

        public void Step(float dt)
        {
            if (!Animating || _p == null) return;
            _time += dt;
            float S = Size();
            if (S < 1f) return;
            var p = _p;
            float tau = Mathf.PI * 2f;

            if (_glow != null)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(_time * tau / Mathf.Max(0.5f, p.glowPeriod));
                _glow.rectTransform.sizeDelta = Vector2.one * S * p.glowScale * (0.94f + 0.08f * k);
                SetA(_glow, p.glowAlpha * (0.6f + 0.4f * k) * _scale * (_isFrame ? 0.8f : 0.45f)); // toned: never washes out the border / the character
            }
            if (_aura != null)
            {
                _aura.rectTransform.sizeDelta = Vector2.one * S * (_isFrame ? 1.18f : 0.95f); // avatars: the aura swirls inside the silhouette
                _aura.rectTransform.localRotation = Quaternion.Euler(0f, 0f, _time * p.auraSpeed);
                float k = 0.5f + 0.5f * Mathf.Sin(_time * 1.3f);
                _aura.color = WithA(Color.Lerp(p.primary, p.secondary, k), (0.35f + 0.2f * k) * _scale * (_isFrame ? 1f : 0.5f)); // over the art inside avatars: softer
            }
            if (_ring != null)
            {
                _ring.rectTransform.sizeDelta = Vector2.one * S * (_isFrame ? 1.08f : 0.9f);
                _ring.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -_time * p.ringSpeed);
                SetA(_ring, (0.55f + 0.25f * Mathf.Sin(_time * 2.1f)) * _scale * (_isFrame ? 1f : 0.6f));
            }
            if (_shimmer != null && _shimmer.enabled)
            {
                float ph = Mathf.Repeat(_time / Mathf.Max(0.8f, p.shimmerPeriod), 1f);
                float k = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(ph * tau)), 3f);
                SetA(_shimmer, p.shimmerAlpha * k * _scale * 0.7f); // additive copy of the sprite: kept soft so the art stays crisp
            }
            if (_sweep != null && _sweep.enabled && _sweepArea != null)
            {
                float period = Mathf.Max(1.2f, p.sweepPeriod), run = 0.9f;
                float ph = Mathf.Repeat(_time, period);
                var area = _sweepArea.rect.size;
                var rt = _sweep.rectTransform;
                rt.sizeDelta = new Vector2(area.x * 0.32f, area.y * 1.9f);
                rt.localRotation = Quaternion.Euler(0f, 0f, -24f);
                if (ph < run)
                {
                    float u = ph / run;
                    rt.anchoredPosition = new Vector2(Mathf.Lerp(-area.x * 0.85f, area.x * 0.85f, u), 0f);
                    SetA(_sweep, Mathf.Sin(u * Mathf.PI) * 0.45f * _scale);
                }
                else SetA(_sweep, 0f);
            }
            if (_breatheTarget != null) { if (_isFrame) { if (p.breathe > 0f) _breatheTarget.localScale = Vector3.one * (1f + p.breathe * Mathf.Sin(_time * tau / 4f)); } else StepMotion(S); }

            for (int i = 0; i < _particles.Length; i++) StepParticle(ref _particles[i], dt, S);

            for (int i = 0; i < _orbit.Length; i++)
            {
                float a = _time * p.orbitSpeed * Mathf.Deg2Rad + i * tau / _orbit.Length;
                float r = (_isFrame ? 0.52f : 0.36f) * S; // avatars: the orbit stays inside the avatar silhouette
                var pos = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 0.92f);
                var rt = _orbit[i].rectTransform;
                rt.anchoredPosition = pos;
                float depth = 0.5f + 0.5f * Mathf.Sin(a);
                rt.sizeDelta = Vector2.one * Mathf.Lerp(p.particleSize.x, p.particleSize.y, depth) * S / 360f * 1.2f;
                rt.localRotation = Quaternion.Euler(0f, 0f, _time * 90f + i * 40f);
                SetA(_orbit[i], (0.45f + 0.55f * depth) * _scale);
            }

            int heads = _travel.Length / 4;
            for (int h = 0; h < heads; h++)
            {
                float t0 = _time * p.travelSpeed + (float)h / Mathf.Max(1, heads);
                for (int k = 0; k < 4; k++)
                {
                    var img = _travel[h * 4 + k];
                    var rt = img.rectTransform;
                    rt.anchoredPosition = BorderPoint(t0 - k * 0.018f, S);
                    rt.sizeDelta = Vector2.one * S * (k == 0 ? 0.16f : 0.12f - k * 0.02f);
                    SetA(img, (k == 0 ? 0.95f : 0.7f - k * 0.18f) * _scale);
                }
            }

            for (int i = 0; i < _accent.Length; i++)
            {
                var u = p.accents[i];
                float k = 0.5f + 0.5f * Mathf.Sin(_time * 2.4f + i * 1.7f);
                var rt = _accent[i].rectTransform;
                rt.anchoredPosition = new Vector2((u.x - 0.5f) * S, (u.y - 0.5f) * S);
                rt.sizeDelta = Vector2.one * S * (0.16f + 0.08f * k);
                SetA(_accent[i], (0.35f + 0.55f * k) * _scale);
            }
        }


        /// <summary>
        /// The character moves inside its own silhouette and bobs / sways / bounces / floats / waddles / hops, while the static
        /// avatar-shaped mask around it keeps every pixel inside the original outline. Layered avatars move only the character
        /// layer (pivot at its feet; the tile and its rim stay still); a flat avatar moves its whole art, over-scaled a little.
        /// </summary>
        void StepMotion(float S)
        {
            var p = _p;
            var m = p.ResolvedMotion;
            var rt = _breatheTarget;
            if (m == CosmeticMotion.None || m == CosmeticMotion.Auto) { rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity; rt.anchoredPosition = Vector2.zero; return; }
            float a = Mathf.Clamp(p.motionAmount, 0f, 2f) * (_mode == CosmeticDisplayMode.Lite ? 0.6f : 1f);
            float tau = Mathf.PI * 2f, t = _time;
            float y = 0f, rot = 0f, sx = 1f, sy = 1f;
            switch (m)
            {
                case CosmeticMotion.Bob:
                    y = Mathf.Sin(t * tau / 2.4f) * 0.013f; sx = sy = 1f + 0.008f * Mathf.Sin(t * tau / 2.4f + 1f);
                    break;
                case CosmeticMotion.Sway:
                    rot = Mathf.Sin(t * tau / 3.2f) * 2f; y = Mathf.Sin(t * tau / 1.6f) * 0.006f;
                    break;
                case CosmeticMotion.Bounce:
                {
                    float ph = Mathf.Repeat(t / 1.4f, 1f);
                    y = Mathf.Abs(Mathf.Sin(ph * Mathf.PI)) * 0.016f;
                    float sq = Mathf.Cos(ph * tau);                 // squash at the bottom, stretch at the top
                    sx = 1f + 0.018f * sq; sy = 1f - 0.018f * sq;
                    break;
                }
                case CosmeticMotion.Float:
                    y = Mathf.Sin(t * tau / 3.6f) * 0.015f; rot = Mathf.Sin(t * tau / 5f) * 1f;
                    sx = sy = 1f + 0.008f * Mathf.Sin(t * tau / 4f);
                    break;
                case CosmeticMotion.Waddle:
                    rot = Mathf.Sin(t * tau / 1.1f) * 2.5f; y = Mathf.Abs(Mathf.Sin(t * tau / 1.1f)) * 0.008f;
                    break;
                case CosmeticMotion.Hop:
                {
                    float ph = Mathf.Repeat(t / 2.2f, 1f);
                    if (ph < 0.4f)
                    {
                        float u = ph / 0.4f;
                        y = Mathf.Sin(u * Mathf.PI) * 0.022f;
                        float sq = u < 0.15f ? 1f - u / 0.15f : u > 0.85f ? (u - 0.85f) / 0.15f : 0f; // squash on take-off / landing
                        sx = 1f + 0.025f * sq; sy = 1f - 0.025f * sq;
                    }
                    break;
                }
            }
            // a small over-scale hides the moving tile rim behind the silhouette mask; kept low (with small amplitudes above)
            // so the hat / ears near the tile edge are never cut off
            float over = OverScale;
            rt.anchoredPosition = new Vector2(0f, y * a * S);
            rt.localRotation = Quaternion.Euler(0f, 0f, rot * a);
            rt.localScale = new Vector3(over * (1f + (sx - 1f) * a), over * (1f + (sy - 1f) * a), 1f);
        }

        float Size() { var r = _space != null ? _space.rect : _widget.rect; return Mathf.Min(r.width, r.height); }
        void StepParticle(ref Particle q, float dt, float S)
        {
            var p = _p;
            q.age += dt * Mathf.Max(0.1f, p.particleSpeed);
            if (q.age >= q.life) { Respawn(ref q, false); }
            float k = q.age / q.life;
            float env = Mathf.Clamp01(k * 4f) * Mathf.Clamp01((1f - k) * 3f);
            Vector2 pos = q.pos;
            switch (p.motion)
            {
                case CosmeticFxMotion.Twinkle:
                    env = Mathf.Sin(k * Mathf.PI); env *= env;
                    break;
                case CosmeticFxMotion.Rise:
                case CosmeticFxMotion.Fall:
                case CosmeticFxMotion.Drift:
                    pos = q.pos + q.vel * q.age + new Vector2(Mathf.Sin(q.age * 2.2f + q.phase) * 0.035f, 0f);
                    break;
                case CosmeticFxMotion.Orbit:
                    float a = q.phase + q.age * 1.4f;
                    float r = q.pos.magnitude + q.age * 0.02f;
                    pos = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    break;
            }
            // keep the face clear: particles vanish inside the central circle
            float rr = pos.magnitude;
            float faceFade = _isFrame ? Mathf.Clamp01((rr - 0.28f) / 0.12f) : Mathf.Clamp01((rr - 0.2f) / 0.1f);
            q.rt.anchoredPosition = pos * S;
            float sz = q.size * S / 360f * (p.motion == CosmeticFxMotion.Twinkle ? 0.5f + 0.5f * env : 1f);
            q.rt.sizeDelta = new Vector2(sz, sz);
            q.rt.localRotation = Quaternion.Euler(0f, 0f, q.rot + q.spin * q.age);
            SetA(q.img, env * faceFade * _scale * 0.95f);
        }

        void Respawn(ref Particle q, bool anywhere)
        {
            var p = _p;
            q.size = R(p.particleSize.x, p.particleSize.y);
            q.phase = R(0f, 6.283f);
            q.rot = R(0f, 360f);
            q.spin = p.particle is CosmeticFx.Leaf or CosmeticFx.Petal or CosmeticFx.Snow or CosmeticFx.Crystal or CosmeticFx.Star ? R(-70f, 70f) : 0f;
            switch (p.motion)
            {
                case CosmeticFxMotion.Rise:
                    q.pos = new Vector2(R(-0.46f, 0.46f), R(-0.5f, -0.3f));
                    q.vel = new Vector2(R(-0.02f, 0.02f), R(0.1f, 0.18f));
                    q.life = R(3.2f, 5f);
                    break;
                case CosmeticFxMotion.Fall:
                    q.pos = new Vector2(R(-0.5f, 0.5f), R(0.42f, 0.56f));
                    q.vel = new Vector2(R(-0.04f, 0.04f), -R(0.1f, 0.16f));
                    q.life = R(5f, 7f);
                    break;
                case CosmeticFxMotion.Drift:
                    q.pos = _isFrame ? RingPoint(0.36f, 0.5f) : RingPoint(0.24f, 0.42f);
                    q.vel = q.pos.normalized * R(0.02f, 0.05f) + new Vector2(0f, R(0.005f, 0.03f));
                    q.life = R(2.8f, 4.5f);
                    break;
                case CosmeticFxMotion.Orbit:
                    q.pos = _isFrame ? RingPoint(0.42f, 0.52f) : RingPoint(0.3f, 0.42f);
                    q.phase = Mathf.Atan2(q.pos.y, q.pos.x);
                    q.life = R(3f, 5f);
                    break;
                default:
                    q.pos = _isFrame ? BorderPoint(R(0f, 1f), 1f) + new Vector2(R(-0.04f, 0.04f), R(-0.04f, 0.04f)) : RingPoint(0.24f, 0.44f);
                    q.life = R(1.2f, 2.4f);
                    break;
            }
            q.age = anywhere ? R(0f, q.life * 0.9f) : 0f;
            SetA(q.img, 0f);
        }

        /// <summary>Point on the frame border path (rounded square, half size 0.43, corner 0.12), t in loops.</summary>
        static Vector2 BorderPoint(float t, float S)
        {
            const float h = 0.43f, r = 0.12f;
            float straight = (h - r) * 2f, arc = Mathf.PI * r * 0.5f, side = straight + arc, per = side * 4f;
            float d = Mathf.Repeat(t, 1f) * per;
            int s = Mathf.Min(3, (int)(d / side));
            float u = d - s * side;
            Vector2 pt;
            if (u < straight) pt = new Vector2(-h + r + u, h);
            else { float a = (u - straight) / r; pt = new Vector2(h - r + Mathf.Sin(a) * r, h - r + Mathf.Cos(a) * r); }
            // rotate the top-edge segment to the side it belongs to (clockwise)
            for (int i = 0; i < s; i++) pt = new Vector2(pt.y, -pt.x);
            return pt * S;
        }

        Vector2 RingPoint(float rMin, float rMax)
        {
            float a = R(0f, 6.283f), r = R(rMin, rMax);
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        // ------------------------------------------------------------------ equip reveal (one-shot, pooled, unscaled)
        public void PlayReveal(CosmeticReveal style, Color a, Color b)
        {
            if (_fx == null || style == CosmeticReveal.None || _widget == null) return;
            KillReveal();
            float S = Size();
            float dur = style switch { CosmeticReveal.Sparkle => 0.6f, CosmeticReveal.Burst => 0.8f, CosmeticReveal.Ring => 0.9f, _ => 1.15f };
            int sparks = style switch { CosmeticReveal.Sparkle => 6, CosmeticReveal.Burst => 10, CosmeticReveal.Ring => 10, _ => 14 };

            var flash = Take(_fx.glow, _front, true, a);
            flash.rectTransform.anchoredPosition = Vector2.zero;
            flash.rectTransform.sizeDelta = Vector2.one * S * 0.6f;
            SetA(flash, 0.85f);
            _reveal.Add(flash.rectTransform.DOSizeDelta(Vector2.one * S * 1.6f, dur * 0.6f).SetEase(Ease.OutCubic).SetUpdate(true));
            _reveal.Add(flash.DOFade(0f, dur * 0.6f).SetEase(Ease.InQuad).SetUpdate(true).OnComplete(() => flash.gameObject.SetActive(false)));

            if (style != CosmeticReveal.Sparkle && _fx.ring != null)
            {
                int rings = style == CosmeticReveal.Mythic ? 2 : 1;
                for (int i = 0; i < rings; i++)
                {
                    var ring = Take(_fx.ring, _front, true, i == 0 ? a : b);
                    ring.rectTransform.anchoredPosition = Vector2.zero;
                    ring.rectTransform.sizeDelta = Vector2.one * S * 0.55f;
                    SetA(ring, 0f);
                    float delay = i * 0.18f;
                    _reveal.Add(DOTween.Sequence().SetUpdate(true)
                        .AppendInterval(delay)
                        .Append(ring.DOFade(1f, 0.08f))
                        .Join(ring.rectTransform.DOSizeDelta(Vector2.one * S * (_isFrame ? 1.45f : 1f), dur * 0.75f).SetEase(Ease.OutCubic))
                        .Join(ring.rectTransform.DOLocalRotate(new Vector3(0f, 0f, i == 0 ? 120f : -120f), dur * 0.75f, RotateMode.FastBeyond360))
                        .Insert(delay + dur * 0.35f, ring.DOFade(0f, dur * 0.45f))
                        .OnComplete(() => ring.gameObject.SetActive(false)));
                }
            }

            for (int i = 0; i < sparks; i++)
            {
                var sp = Take(i % 3 == 0 ? _fx.star : style == CosmeticReveal.Mythic ? _fx.glow : _fx.sparkle, _front, true, i % 2 == 0 ? a : b);
                float ang = i * Mathf.PI * 2f / sparks + R(-0.2f, 0.2f);
                float dist = S * (_isFrame ? R(0.48f, 0.68f) : R(0.3f, 0.46f)); // avatar reveal stays inside its shape
                var rt = sp.rectTransform;
                rt.anchoredPosition = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * S * 0.2f;
                rt.sizeDelta = Vector2.one * S * R(0.07f, 0.12f);
                SetA(sp, 1f);
                var end = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                var seq = DOTween.Sequence().SetUpdate(true);
                if (style == CosmeticReveal.Mythic)
                {
                    var mid = new Vector2(Mathf.Cos(ang + 0.9f), Mathf.Sin(ang + 0.9f)) * dist * 0.7f; // spirit lights spiral out
                    seq.Append(rt.DOAnchorPos(mid, dur * 0.45f).SetEase(Ease.OutSine)).Append(rt.DOAnchorPos(end, dur * 0.4f).SetEase(Ease.InOutSine));
                }
                else seq.Append(rt.DOAnchorPos(end, dur * 0.7f).SetEase(Ease.OutCubic));
                seq.Join(rt.DOLocalRotate(new Vector3(0f, 0f, 180f), dur * 0.8f, RotateMode.FastBeyond360))
                   .Insert(dur * 0.4f, sp.DOFade(0f, dur * 0.45f))
                   .OnComplete(() => sp.gameObject.SetActive(false));
                _reveal.Add(seq);
            }
        }

        void KillReveal()
        {
            for (int i = 0; i < _reveal.Count; i++) _reveal[i]?.Kill();
            _reveal.Clear();
        }

        // ------------------------------------------------------------------ pool
        Image Take(Sprite s, RectTransform parent, bool additive, Color c)
        {
            Image img = null;
            for (int i = 0; i < _pool.Count; i++)
                if (_pool[i] != null && !_pool[i].gameObject.activeSelf) { img = _pool[i]; break; }
            if (img == null)
            {
                var go = new GameObject("Fx", typeof(RectTransform)) { layer = parent.gameObject.layer };
                if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave; // editor previews never write pooled quads into the scene
                go.transform.SetParent(parent, false);
                img = go.AddComponent<Image>();
                img.raycastTarget = false;
                _pool.Add(img);
            }
            if (img.transform.parent != parent) img.transform.SetParent(parent, false);
            img.transform.SetAsLastSibling();
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localRotation = Quaternion.identity; rt.localScale = Vector3.one; rt.anchoredPosition = Vector2.zero;
            img.sprite = s;
            img.material = additive && _fx != null ? _fx.additive : null;
            img.color = WithA(c, 0f);
            img.gameObject.SetActive(true);
            _poolUsed++;
            return img;
        }

        static Color WithA(Color c, float a) { c.a = a; return c; }

        static void SetA(Graphic g, float a)
        {
            var c = g.color;
            a = Mathf.Clamp01(a);
            if (Mathf.Abs(c.a - a) < 0.003f) return;
            c.a = a; g.color = c;
        }

        float R(float a, float b)
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
            return a + (b - a) * (_seed & 0xFFFFFF) / 16777215f;
        }

        /// <summary>Destroys the pooled quads (widget destroyed).</summary>
        public void Dispose()
        {
            Stop();
            foreach (var i in _pool) if (i != null) { if (Application.isPlaying) Object.Destroy(i.gameObject); else Object.DestroyImmediate(i.gameObject); }
            _pool.Clear();
        }
    }
}

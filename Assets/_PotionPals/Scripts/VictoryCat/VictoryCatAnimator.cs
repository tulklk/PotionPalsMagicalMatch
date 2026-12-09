using DG.Tweening;
using PotionPals.Audio;
using PotionPals.WizardCat;
using UnityEngine;

namespace PotionPals.VictoryCat
{
    /// <summary>The victory cat's states (the "Animator Controller" of this rig).</summary>
    public enum VictoryAction { Idle, Anticipation, Entrance, HappyCelebration, HappyLaugh, MagicalBurst, PawWave, DoublePawCheer, StarEyes, SpecialReward, PhaseCompleted, Exit }

    /// <summary>
    /// Win panel Wizard Cat: a time-based state machine over keyframed channels (monotone cubic curves: the motion flows
    /// through the keys and rests only on peaks; anticipation / overshoot / follow-through authored in the keys), cross-faded,
    /// with a secondary layer on top (breathing, blinking, hat and cape springs, head bob and arm flop that follow the hops,
    /// stretch with speed, a head pop on expression changes, tail and laurel sway, halo pulse, ambient sparkles). <see cref="Begin"/> plays the victory sequence
    /// (anticipation → entrance → celebration → magical burst, or the phase-completed celebration; the special reward
    /// celebration when the win really completed the reward track), then the idle loop with weighted random idles.
    /// Presentation only: it never touches progression, rewards or the save. No allocation per frame, unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VictoryCatAnimator : MonoBehaviour
    {
        [SerializeField] private VictoryCatRig rig;
        [SerializeField] private VictoryCatVfx vfx;
        [SerializeField] private AudioManager audioManager;
        [Tooltip("Where the special reward celebration happens (the chest of the reward track). Optional.")]
        [SerializeField] private RectTransform chestTarget;
        [Header("Random idle")]
        [SerializeField] private Vector2 idleGap = new Vector2(5f, 12f);
        [Tooltip("Weights: PawWave, HappyLaugh, DoublePawCheer, StarEyes.")]
        [SerializeField] private float[] idleWeights = { 35f, 30f, 20f, 15f };
        [Header("Ambient")]
        [SerializeField] private float sparklesPerSecond = 1.2f;
        [SerializeField] private float dustPerSecond = 0.8f;

        static readonly VictoryAction[] IdlePool = { VictoryAction.PawWave, VictoryAction.HappyLaugh, VictoryAction.DoublePawCheer, VictoryAction.StarEyes };

        public VictoryCatRig Rig => rig;
        public VictoryCatVfx Vfx => vfx;
        public VictoryAction Current { get; private set; } = VictoryAction.Idle;
        public float CurrentTime => _t;
        public VictoryFace Face { get; private set; } = VictoryFace.Happy;
        public bool Running { get; private set; }
        public int Upcoming => _queueCount - _queueAt;
        public int RandomIdlesPlayed { get; private set; }
        public RectTransform ChestTarget { get => chestTarget; set => chestTarget = value; }

        readonly VictoryAction[] _queue = new VictoryAction[8];
        int _queueCount, _queueAt;
        float _t, _fade, _fadeT, _idleWait, _time, _blinkIn = 3f, _blinkT = -1f, _hopPrev;
        float _hatLag, _hatVel, _capeLag, _capeVel, _bob, _bobVel, _flop, _flopVel, _pop, _popVel;
        VictoryFace _keyFace = VictoryFace.Happy;
        VictoryPose _from, _pose;
        VictoryAction _lastRandom = VictoryAction.Idle;
        uint _seed = 1234567u;

        void OnDisable() { Running = false; if (vfx != null) vfx.Clear(); }

        void Update()
        {
            if (!Running) return;
            Step(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        // ------------------------------------------------------------------ API
        /// <summary>The victory sequence. <paramref name="specialReward"/>: the win completed the reward track (already granted
        /// by the game); <paramref name="phaseCompleted"/>: it was the last level of a phase.</summary>
        public void Begin(bool specialReward, bool phaseCompleted)
        {
            Prepare();
            _bob = _bobVel = _flop = _flopVel = _pop = _popVel = 0f; // a fresh show: no motion left over from the last one
            _keyFace = VictoryFace.Neutral;                          // the anticipation face: no pop on the first frame
            _queueCount = _queueAt = 0;
            Enqueue(VictoryAction.Anticipation);
            Enqueue(VictoryAction.Entrance);
            if (phaseCompleted) Enqueue(VictoryAction.PhaseCompleted);
            else { Enqueue(VictoryAction.HappyCelebration); Enqueue(VictoryAction.MagicalBurst); }
            if (specialReward) Enqueue(VictoryAction.SpecialReward);
            Running = true;
            _pose = Evaluate(VictoryAction.Anticipation, 0f);
            Current = VictoryAction.Idle; _t = 0f;
            NextFromQueue(0f);
            Apply(0f);
        }

        /// <summary>Play an action now (fade = cross-fade seconds). Random idles never interrupt the victory sequence.</summary>
        public void Play(VictoryAction a, float fade = 0.2f)
        {
            Prepare();
            Running = true;
            _from = _pose; _fade = Mathf.Max(0.0001f, fade); _fadeT = fade <= 0f ? 1f : 0f;
            Current = a; _t = 0f;
            if (a == VictoryAction.Idle) _idleWait = NextGap();
        }

        /// <summary>Next level / replay / home: arms drop, rays and VFX fade (0.3 s), then everything stops.</summary>
        public void Exit()
        {
            if (!Running) return;
            _queueCount = _queueAt = 0;
            Play(VictoryAction.Exit, 0.08f);
        }

        /// <summary>Stops at once (panel hidden): no animation, no VFX, no callbacks left.</summary>
        public void Stop()
        {
            Running = false;
            _queueCount = _queueAt = 0;
            if (vfx != null) vfx.Clear();
        }

        /// <summary>Editor previews / tests: start in the idle loop, deterministic random.</summary>
        public void InitForPreview(int seed)
        {
            _seed = (uint)Mathf.Max(1, seed) * 2654435761u;
            Prepare();
            _queueCount = _queueAt = 0;
            _pose = Evaluate(VictoryAction.Idle, 0f);
            Running = true;
            Play(VictoryAction.Idle, 0.01f);
            _fadeT = 1f;
            Apply(0f);
        }

        void Prepare()
        {
            if (rig != null) rig.CacheRest();
            if (vfx != null) { vfx.Prepare(); }
        }

        void Enqueue(VictoryAction a) { if (_queueCount < _queue.Length) _queue[_queueCount++] = a; }

        void NextFromQueue(float fade)
        {
            if (_queueAt < _queueCount) Play(_queue[_queueAt++], fade);
            else Play(VictoryAction.Idle, 0.25f);
        }

        float Rnd() { _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5; return (_seed & 0xFFFFFF) / 16777215f; }
        float NextGap() => Mathf.Lerp(idleGap.x, Mathf.Max(idleGap.x, idleGap.y), Rnd());

        VictoryAction PickRandomIdle()
        {
            float total = 0f;
            for (int i = 0; i < IdlePool.Length; i++) if (IdlePool[i] != _lastRandom) total += i < idleWeights.Length ? Mathf.Max(0f, idleWeights[i]) : 0f;
            float r = Rnd() * Mathf.Max(0.0001f, total);
            for (int i = 0; i < IdlePool.Length; i++)
            {
                if (IdlePool[i] == _lastRandom) continue;
                float w = i < idleWeights.Length ? Mathf.Max(0f, idleWeights[i]) : 0f;
                if (r < w) return IdlePool[i];
                r -= w;
            }
            return IdlePool[0] != _lastRandom ? IdlePool[0] : IdlePool[1];
        }

        // ------------------------------------------------------------------ frame
        /// <summary>Advance by <paramref name="dt"/> seconds (time-based: the same duration at any frame rate).</summary>
        public void Step(float dt)
        {
            if (!Running) return;
            _time += dt;
            float prevT = _t;
            _t += dt;
            if (_fadeT < 1f) _fadeT = Mathf.Min(1f, _fadeT + dt / _fade);
            FireEvents(Current, prevT, _t);

            float dur = Duration(Current);
            if (Current == VictoryAction.Idle)
            {
                _idleWait -= dt;
                if (_t >= dur) _t -= dur; // seamless loop (the idle keys end on their start values)
                if (_idleWait <= 0f && _queueAt >= _queueCount)
                {
                    var a = PickRandomIdle();
                    _lastRandom = a; RandomIdlesPlayed++;
                    Play(a, 0.25f);
                }
                else if (_queueAt < _queueCount) NextFromQueue(0.2f);
            }
            else if (_t >= dur)
            {
                if (Current == VictoryAction.Exit) { Stop(); return; }
                NextFromQueue(0.18f);
            }
            Apply(dt);
        }

        void Apply(float dt)
        {
            var target = Evaluate(Current, _t);
            _pose = _fadeT >= 1f ? target : VictoryPose.Lerp(_from, target, Smooth(_fadeT));
            var p = _pose;

            // secondary layer
            const float tau = Mathf.PI * 2f;
            float breath = Mathf.Sin(_time * tau / 3.1f) * 0.012f;
            float hopVel = dt > 0f ? (p.hop - _hopPrev) / dt : 0f; _hopPrev = p.hop;
            WizardCatAnimator.Spring(ref _hatLag, ref _hatVel, Mathf.Clamp((p.headTilt + p.lean) * 0.45f + hopVel * 0.035f, -12f, 12f) + Mathf.Sin(_time * tau / 2.7f) * 1.2f, 60f, 0.32f, Mathf.Max(dt, 0.0001f));
            WizardCatAnimator.Spring(ref _capeLag, ref _capeVel, Mathf.Clamp(p.lean * 0.4f + hopVel * 0.018f, -8f, 8f) + Mathf.Sin(_time * tau / 3.4f + 1f) * 0.8f, 40f, 0.4f, Mathf.Max(dt, 0.0001f));
            // overlapping action: the head and the arms lag behind the body's hops (they settle a beat after a landing),
            // the body stretches a little with speed, and each new expression lands with a small head pop
            float sdt = Mathf.Max(dt, 0.0001f);
            WizardCatAnimator.Spring(ref _bob, ref _bobVel, Mathf.Clamp(-hopVel * 0.03f, -7f, 7f), 90f, 0.4f, sdt);
            WizardCatAnimator.Spring(ref _flop, ref _flopVel, Mathf.Clamp(hopVel * 0.05f, -10f, 10f), 55f, 0.32f, sdt);
            if (p.face != _keyFace) { _keyFace = p.face; _popVel += 0.9f; }
            WizardCatAnimator.Spring(ref _pop, ref _popVel, 0f, 180f, 0.35f, sdt);
            p.headY += _bob;
            p.armLOut += _flop; p.armROut += _flop;
            p.squash += Mathf.Clamp(-Mathf.Abs(hopVel) * 0.0003f, -0.05f, 0f);
            p.headPop = Mathf.Clamp(_pop, -0.04f, 0.08f);
            float tailSpeed = Current == VictoryAction.Idle ? 1f : 1.6f;
            float tail = Mathf.Sin(_time * tau / 2.2f * tailSpeed) * 9f + Mathf.Sin(_time * tau / 0.93f + 0.7f) * 2f;
            float laurel = Mathf.Sin(_time * tau / 4.3f) * 2.2f + Mathf.Sin(_time * tau / 1.7f + 2f) * 0.6f;
            float banner = Mathf.Sin(_time * tau / 5.1f + 0.4f) * 0.9f;
            float halo = 0.5f + 0.5f * Mathf.Sin(_time * tau / 2.6f);
            // paws: small independent micro-motion on top of the keys
            p.pawL += Mathf.Sin(_time * tau / 1.9f) * 2.5f;
            p.pawR += Mathf.Sin(_time * tau / 2.3f + 1.3f) * 2.5f;

            Face = Blink(p, dt);
            if (rig != null) rig.Apply(p, Face, breath, _hatLag, _capeLag, tail, laurel, banner, halo);
            if (vfx != null && rig != null)
            {
                float busy = Current == VictoryAction.Idle ? 1f : 2f;
                vfx.Tick(dt, vfx.Local(rig.HeadPosition), 300f, sparklesPerSecond * busy * Mathf.Clamp01(p.rays), dustPerSecond * Mathf.Clamp01(p.rays));
            }
        }

        static float Smooth(float u) => u * u * (3f - 2f * u);

        /// <summary>Natural blinking: a closed-eye variant of the current face for ~0.13 s every 2.4–5.2 s.</summary>
        VictoryFace Blink(in VictoryPose p, float dt)
        {
            var f = p.face;
            if (_blinkT >= 0f)
            {
                _blinkT += dt;
                if (_blinkT >= 0.13f) _blinkT = -1f;
            }
            else
            {
                _blinkIn -= dt;
                if (_blinkIn <= 0f) { _blinkIn = Mathf.Lerp(2.4f, 5.2f, Rnd()); if (!p.eyesLocked && Closed(f) != f) _blinkT = 0f; }
            }
            return _blinkT >= 0f && !p.eyesLocked ? Closed(f) : f;
        }

        static VictoryFace Closed(VictoryFace f) => f switch
        {
            VictoryFace.Happy => VictoryFace.Laugh,
            VictoryFace.Smile => VictoryFace.ClosedSmile,
            VictoryFace.Neutral => VictoryFace.ClosedEyes,
            VictoryFace.Surprised => VictoryFace.ClosedEyes,
            VictoryFace.Focused => VictoryFace.Content,
            _ => f,
        };

        // ------------------------------------------------------------------ events (VFX / audio cues; never data)
        void FireEvents(VictoryAction a, float from, float to)
        {
            if (vfx == null || rig == null) return;
            switch (a)
            {
                case VictoryAction.Anticipation:
                    if (Crossed(0.05f, from, to)) vfx.Sparkles(vfx.Local(rig.HatTopPosition), 4, 220f);
                    break;
                case VictoryAction.Entrance:
                    if (Crossed(0.32f, from, to)) { vfx.Sparkles(vfx.Local(rig.HeadPosition), 7, 230f, 0.75f); PlaySfx(Sfx.MatchSparkle, 0.6f); }
                    break;
                case VictoryAction.HappyCelebration:
                    if (Crossed(0.4f, from, to)) vfx.Sparkles(vfx.Local(rig.PawRPosition), 3, 50f);
                    if (Crossed(0.95f, from, to)) vfx.Sparkles(vfx.Local(rig.PawLPosition), 3, 50f);
                    break;
                case VictoryAction.MagicalBurst:
                    if (Crossed(0.3f, from, to))
                    {
                        var head = vfx.Local(rig.HeadPosition);
                        var top = vfx.Local(rig.HatTopPosition);
                        vfx.StarBurst(top + new Vector2(0f, 40f), 12);                 // from above the hat: the face stays clear
                        vfx.Ring(head + new Vector2(0f, -300f), true, 1.1f, 1.1f);      // a magic circle at the cat's waist (behind the banner)
                        vfx.Confetti(top + new Vector2(0f, 60f), 18);
                        vfx.Sparkles(head, 8, 300f, 0.7f);
                        if (rig.banner != null) PunchBanner();
                        PlaySfx(Sfx.MagicWand, 0.8f);
                    }
                    break;
                case VictoryAction.DoublePawCheer:
                    if (Crossed(0.45f, from, to)) { vfx.Sparkles(vfx.Local(rig.PawLPosition), 4, 60f); vfx.Sparkles(vfx.Local(rig.PawRPosition), 4, 60f); }
                    break;
                case VictoryAction.StarEyes:
                    if (Crossed(0.3f, from, to)) vfx.Sparkles(vfx.Local(rig.HeadPosition), 7, 230f, 0.72f);
                    break;
                case VictoryAction.SpecialReward:
                    if (Crossed(0.9f, from, to))
                    {
                        var at = chestTarget != null ? vfx.Local(chestTarget.position) : vfx.Local(rig.HeadPosition) + new Vector2(0f, -420f);
                        vfx.StarBurst(at, 10, 420f);
                        vfx.Sparkles(at, 6, 90f);
                        vfx.Confetti(at + new Vector2(0f, 40f), 14, 0.85f);
                        PlaySfx(Sfx.RewardReveal, 0.8f);
                    }
                    break;
                case VictoryAction.PhaseCompleted:
                    {
                        var head = vfx.Local(rig.HeadPosition);
                        var top = vfx.Local(rig.HatTopPosition);
                        if (Crossed(0.5f, from, to)) { vfx.Ring(head + new Vector2(0f, -300f), false, 1.5f, 1.3f); vfx.Orbit(head + new Vector2(0f, -40f), 6, 300f, 2.6f); PlaySfx(Sfx.ComboMagical, 0.8f); }
                        if (Crossed(0.7f, from, to)) vfx.Confetti(top + new Vector2(0f, 80f), 22, 1.1f);
                        if (Crossed(1.25f, from, to)) { vfx.StarBurst(top + new Vector2(0f, 40f), 14, 600f); vfx.Ring(head + new Vector2(0f, -300f), true, 1.3f, 1.1f); if (rig.banner != null) PunchBanner(); }
                        if (Crossed(1.8f, from, to)) vfx.Confetti(top + new Vector2(0f, 80f), 16, 0.9f);
                    }
                    break;
            }
        }

        static bool Crossed(float at, float from, float to) => from < at && to >= at;

        void PlaySfx(Sfx s, float volume) { if (audioManager != null) audioManager.Play(s, volume); }

        void PunchBanner()
        {
            var b = rig.banner;
            b.DOComplete(); // a previous punch ends on its rest scale first (never stacks)
            b.DOPunchScale(Vector3.one * 0.06f, 0.45f, 5, 0.6f).SetUpdate(true).SetLink(b.gameObject);
        }

        // ------------------------------------------------------------------ keyframes (time, value pairs)
        /// <summary>
        /// Monotone cubic (Hermite) through the keys: Catmull-Rom tangents limited so a rising / falling run never overshoots,
        /// zero tangent on peaks, valleys, holds and the first / last key. The motion keeps its speed through in-between keys
        /// instead of easing in and out of every one, and still lands exactly on the authored values (loops and rest poses).
        /// </summary>
        public static float K(float t, float[] k)
        {
            int n = k.Length;
            if (t <= k[0]) return k[1];
            if (t >= k[n - 2]) return k[n - 1];
            int i = 2;
            while (k[i] < t) i += 2;                       // segment from key i-2 to key i
            float t0 = k[i - 2], v0 = k[i - 1], t1 = k[i], v1 = k[i + 1];
            float h = Mathf.Max(0.0001f, t1 - t0);
            float m0 = Tangent(k, i - 2), m1 = Tangent(k, i);
            float u = (t - t0) / h, u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * v0 + (u3 - 2f * u2 + u) * h * m0 + (-2f * u3 + 3f * u2) * v1 + (u3 - u2) * h * m1;
        }

        /// <summary>Tangent at the key whose time is k[j].</summary>
        static float Tangent(float[] k, int j)
        {
            if (j <= 0 || j >= k.Length - 2) return 0f;
            float dPrev = (k[j + 1] - k[j - 1]) / Mathf.Max(0.0001f, k[j] - k[j - 2]);
            float dNext = (k[j + 3] - k[j + 1]) / Mathf.Max(0.0001f, k[j + 2] - k[j]);
            if (dPrev * dNext <= 0f) return 0f;            // a peak, a valley or a hold: the motion rests there
            float m = (k[j + 3] - k[j - 1]) / Mathf.Max(0.0001f, k[j + 2] - k[j - 2]);
            float limit = 3f * Mathf.Min(Mathf.Abs(dPrev), Mathf.Abs(dNext)); // Fritsch–Carlson: monotone runs stay monotone
            return Mathf.Clamp(m, -limit, limit);
        }

        static void Lift(ref float outward, ref float lift)
        {
            if (outward >= 0f) return;
            // raise the paw beside the cheek and splay it slightly outward: rotating the sleeve inwards would tuck the paw
            // behind the head / hat brim (the head is drawn over the shoulders). Blended in over the first 10° (smoothstep)
            // so the arm never snaps from "swinging in" to "lifting": the motion is continuous with a continuous speed.
            float a = -outward;
            float u = Mathf.Clamp01(a / 10f), s = u * u * (3f - 2f * u);
            lift = 0.85f * a * s;
            outward = -a + 1.3f * a * s;                   // → +0.3·a once fully lifted
        }
        static bool In(float t, float a, float b) => t >= a && t < b;

        public static float Duration(VictoryAction a) => a switch
        {
            VictoryAction.Idle => 5f,
            VictoryAction.Anticipation => 0.32f,
            VictoryAction.Entrance => 0.75f,
            VictoryAction.HappyCelebration => 1.6f,
            VictoryAction.HappyLaugh => 1.3f,
            VictoryAction.MagicalBurst => 1.1f,
            VictoryAction.PawWave => 1.8f,
            VictoryAction.DoublePawCheer => 1.5f,
            VictoryAction.StarEyes => 1.3f,
            VictoryAction.SpecialReward => 2.3f,
            VictoryAction.PhaseCompleted => 3.6f,
            VictoryAction.Exit => 0.3f,
            _ => 1f,
        };

        // anticipation: low behind the banner, crouching (ready to spring up)
        static readonly float[] AntHop = { 0, -150, 0.32f, -168 }, AntSquash = { 0, 0.05f, 0.32f, 0.16f }, AntRays = { 0, 0, 0.32f, 0.35f };
        // entrance: springs up with overshoot, arms up, laurels open, rays in
        static readonly float[] EntHop = { 0, -168, 0.32f, 22, 0.5f, -6, 0.75f, 0 };
        static readonly float[] EntSquash = { 0, 0.16f, 0.22f, -0.1f, 0.42f, 0.05f, 0.6f, -0.02f, 0.75f, 0 };
        static readonly float[] EntArmL = { 0, 70, 0.3f, -18, 0.5f, 6, 0.75f, 0 }, EntArmR = { 0, 70, 0.34f, -16, 0.55f, 5, 0.75f, 0 };
        static readonly float[] EntTilt = { 0, 0, 0.35f, -5, 0.6f, 2, 0.75f, 0 };
        static readonly float[] EntLaurel = { 0, 0, 0.15f, 0.1f, 0.48f, 1.12f, 0.75f, 1 }, EntRays = { 0, 0.35f, 0.4f, 1.1f, 0.75f, 1 };
        // happy celebration: two small hops, arms up with offset timing, laugh, head tilts
        static readonly float[] CelHop = { 0, 0, 0.2f, -8, 0.4f, 28, 0.6f, 0, 0.75f, -6, 0.95f, 22, 1.15f, 0, 1.6f, 0 };
        static readonly float[] CelSquash = { 0, 0, 0.2f, 0.08f, 0.4f, -0.06f, 0.6f, 0.04f, 0.75f, 0.07f, 0.95f, -0.05f, 1.15f, 0.03f, 1.4f, 0, 1.6f, 0 };
        static readonly float[] CelArmL = { 0, 0, 0.3f, -20, 0.55f, 5, 0.8f, -18, 1.05f, 4, 1.3f, -10, 1.6f, 0 };
        static readonly float[] CelArmR = { 0, 0, 0.38f, -18, 0.62f, 6, 0.88f, -20, 1.12f, 3, 1.38f, -8, 1.6f, 0 };
        static readonly float[] CelPawR = { 0, 0, 0.5f, 10, 0.7f, -8, 0.9f, 10, 1.1f, -6, 1.6f, 0 };
        static readonly float[] CelTilt = { 0, 0, 0.4f, 6, 0.9f, -6, 1.3f, 3, 1.6f, 0 };
        // happy laugh: closed eyes, big laugh, shoulders bounce with the laugh rhythm
        static readonly float[] LauSquash = { 0, 0, 0.15f, 0.035f, 0.3f, -0.01f, 0.45f, 0.035f, 0.6f, -0.01f, 0.75f, 0.03f, 0.9f, 0, 1.3f, 0 };
        static readonly float[] LauArm = { 0, 0, 0.25f, -14, 0.45f, -8, 0.65f, -14, 0.85f, -8, 1.3f, 0 };
        static readonly float[] LauTilt = { 0, 0, 0.25f, 8, 0.5f, 5, 0.75f, 8, 1.0f, 3, 1.3f, 0 };
        static readonly float[] LauHeadY = { 0, 0, 0.15f, 3, 0.3f, 0, 0.45f, 3, 0.6f, 0, 0.75f, 3, 0.9f, 0, 1.3f, 0 };
        // magical burst: wide eyes → star eyes, arms high, the light peaks
        static readonly float[] BurArm = { 0, 0, 0.3f, -32, 0.8f, -28, 1.1f, 0 }, BurHop = { 0, 0, 0.2f, -6, 0.35f, 14, 0.6f, 0, 1.1f, 0 };
        static readonly float[] BurSquash = { 0, 0, 0.2f, 0.06f, 0.35f, -0.05f, 0.6f, 0, 1.1f, 0 }, BurRays = { 0, 1, 0.35f, 1.6f, 1.1f, 1 };
        static readonly float[] BurTilt = { 0, 0, 0.3f, 0, 0.6f, -3, 1.1f, 0 }, BurHeadY = { 0, 0, 0.3f, 6, 0.8f, 4, 1.1f, 0 };
        // idle (5 s loop, every channel ends on its start value)
        static readonly float[] IdlTilt = { 0, 0, 1.2f, 3, 2.5f, 0, 3.8f, -3, 5f, 0 };
        static readonly float[] IdlArmL = { 0, 0, 1.5f, 4, 3f, 0, 4.2f, 2, 5f, 0 }, IdlArmR = { 0, 0, 1.0f, 2, 2.6f, 5, 3.9f, 1, 5f, 0 };
        static readonly float[] IdlHeadX = { 0, 0, 1.6f, 2, 3.3f, -2, 5f, 0 };
        // paw wave: one paw rests on the banner, the other waves 3 times; head tilts towards the wave
        static readonly float[] WavArmR = { 0, 0, 0.25f, -25, 0.45f, -15, 0.7f, -28, 0.95f, -15, 1.2f, -28, 1.45f, -20, 1.8f, 0 };
        static readonly float[] WavPawR = { 0, 0, 0.3f, 12, 0.5f, -12, 0.75f, 12, 1.0f, -12, 1.25f, 12, 1.5f, 0, 1.8f, 0 };
        static readonly float[] WavArmL = { 0, 0, 0.3f, 38, 1.5f, 38, 1.8f, 0 }, WavTilt = { 0, 0, 0.4f, -6, 1.5f, -6, 1.8f, 0 };
        // double paw cheer: both paws up (pads), happy closed eyes, small hop
        static readonly float[] ChArm = { 0, 0, 0.25f, -26, 0.5f, -18, 0.75f, -26, 1.0f, -18, 1.5f, 0 };
        static readonly float[] ChPawL = { 0, 0, 0.3f, 10, 0.55f, -10, 0.8f, 10, 1.05f, -6, 1.5f, 0 }, ChPawR = { 0, 0, 0.3f, -10, 0.55f, 10, 0.8f, -10, 1.05f, 6, 1.5f, 0 };
        static readonly float[] ChHop = { 0, 0, 0.25f, -6, 0.45f, 22, 0.7f, 0, 1.5f, 0 }, ChSquash = { 0, 0, 0.25f, 0.07f, 0.45f, -0.05f, 0.7f, 0.03f, 0.9f, 0, 1.5f, 0 };
        // star eyes: looks up at a magic star, star eyes, sparkles
        static readonly float[] StHeadY = { 0, 0, 0.25f, 8, 1.0f, 8, 1.3f, 0 }, StTilt = { 0, 0, 0.25f, 5, 1.0f, 4, 1.3f, 0 }, StArm = { 0, 0, 0.3f, -8, 1.0f, -6, 1.3f, 0 };
        // special reward: notices the chest (looks down / right), surprised, cheers
        static readonly float[] SpTilt = { 0, 0, 0.2f, -9, 0.9f, -9, 1.2f, 4, 1.8f, 0, 2.3f, 0 }, SpHeadY = { 0, 0, 0.2f, -6, 0.9f, -6, 1.2f, 4, 2.3f, 0 };
        static readonly float[] SpHeadX = { 0, 0, 0.2f, 6, 0.9f, 6, 1.2f, 0, 2.3f, 0 };
        static readonly float[] SpArm = { 0, 0, 0.2f, 10, 0.9f, 10, 1.1f, -30, 1.4f, -18, 1.7f, -28, 2.3f, 0 }, SpHop = { 0, 0, 0.9f, 0, 1.0f, -6, 1.2f, 24, 1.45f, 0, 2.3f, 0 };
        static readonly float[] SpSquash = { 0, 0, 1.0f, 0.07f, 1.2f, -0.06f, 1.45f, 0.03f, 1.7f, 0, 2.3f, 0 };
        // phase completed: arms high, laurels spread wider, circle, a big celebratory jump, orbiting stars, the light peaks
        static readonly float[] PhArm = { 0, 0, 0.35f, -30, 0.9f, -24, 1.1f, -34, 1.6f, -22, 2.2f, -30, 3.0f, -10, 3.6f, 0 };
        static readonly float[] PhHop = { 0, 0, 0.9f, -10, 1.2f, 44, 1.55f, 0, 1.75f, -6, 2.0f, 18, 2.3f, 0, 3.6f, 0 };
        static readonly float[] PhSquash = { 0, 0, 0.9f, 0.12f, 1.2f, -0.1f, 1.55f, 0.06f, 1.75f, 0.05f, 2.0f, -0.04f, 2.3f, 0.02f, 2.6f, 0, 3.6f, 0 };
        static readonly float[] PhLaurel = { 0, 1, 0.5f, 1.28f, 2.6f, 1.22f, 3.6f, 1 }, PhRays = { 0, 1, 0.5f, 1.3f, 1.25f, 1.7f, 2.6f, 1.3f, 3.6f, 1 };
        static readonly float[] PhTilt = { 0, 0, 0.6f, 5, 1.2f, -4, 2.0f, 5, 2.8f, -3, 3.6f, 0 };
        // exit: arms drop a little, light fades (the panel fades out at the same time)
        static readonly float[] ExArm = { 0, 0, 0.3f, 25 }, ExRays = { 0, 1, 0.3f, 0 };

        /// <summary>The pose of an action at time <paramref name="t"/> (pure; no secondary motion).</summary>
        public static VictoryPose Evaluate(VictoryAction a, float t)
        {
            var p = VictoryPose.Rest;
            switch (a)
            {
                case VictoryAction.Idle:
                    p.headTilt = K(t, IdlTilt); p.headX = K(t, IdlHeadX); p.armLOut = K(t, IdlArmL); p.armROut = K(t, IdlArmR);
                    p.face = In(t, 2.6f, 3.6f) ? VictoryFace.Smile : VictoryFace.Happy; // an occasional smaller smile
                    break;
                case VictoryAction.Anticipation:
                    p.hop = K(t, AntHop); p.squash = K(t, AntSquash); p.armLOut = p.armROut = 70f; p.laurelOpen = 0f; p.rays = K(t, AntRays);
                    p.face = VictoryFace.Neutral; p.eyesLocked = true;
                    break;
                case VictoryAction.Entrance:
                    p.hop = K(t, EntHop); p.squash = K(t, EntSquash); p.armLOut = K(t, EntArmL); p.armROut = K(t, EntArmR); p.headTilt = K(t, EntTilt);
                    p.laurelOpen = K(t, EntLaurel); p.rays = K(t, EntRays);
                    p.face = t < 0.3f ? VictoryFace.Surprised : VictoryFace.Happy; p.eyesLocked = true; // eyes open wide, then joy
                    break;
                case VictoryAction.HappyCelebration:
                    p.hop = K(t, CelHop); p.squash = K(t, CelSquash); p.armLOut = K(t, CelArmL); p.armROut = K(t, CelArmR); p.pawR = K(t, CelPawR); p.headTilt = K(t, CelTilt);
                    p.face = In(t, 0.35f, 0.95f) ? VictoryFace.Laugh : VictoryFace.Happy; p.eyesLocked = In(t, 0.3f, 1.0f);
                    break;
                case VictoryAction.HappyLaugh:
                    p.squash = K(t, LauSquash); p.armLOut = p.armROut = K(t, LauArm); p.headTilt = K(t, LauTilt); p.headY = K(t, LauHeadY);
                    p.face = In(t, 0.1f, 1.0f) ? VictoryFace.LaughBig : VictoryFace.Happy; p.eyesLocked = In(t, 0.05f, 1.05f);
                    break;
                case VictoryAction.MagicalBurst:
                    p.armLOut = K(t, BurArm); p.armROut = K(t, BurArm); p.hop = K(t, BurHop); p.squash = K(t, BurSquash); p.rays = K(t, BurRays);
                    p.headTilt = K(t, BurTilt); p.headY = K(t, BurHeadY);
                    p.face = t < 0.2f ? VictoryFace.Surprised : t < 0.9f ? VictoryFace.StarEyes : VictoryFace.Happy; p.eyesLocked = t < 0.95f;
                    break;
                case VictoryAction.PawWave:
                    p.armROut = K(t, WavArmR); p.pawR = K(t, WavPawR); p.armLOut = K(t, WavArmL); p.headTilt = K(t, WavTilt);
                    p.face = In(t, 0.2f, 1.6f) ? VictoryFace.Smile : VictoryFace.Happy;
                    break;
                case VictoryAction.DoublePawCheer:
                    p.armLOut = K(t, ChArm); p.armROut = K(t, ChArm); p.pawL = K(t, ChPawL); p.pawR = K(t, ChPawR); p.hop = K(t, ChHop); p.squash = K(t, ChSquash);
                    p.face = In(t, 0.2f, 1.2f) ? VictoryFace.ClosedSmile : VictoryFace.Happy; p.eyesLocked = In(t, 0.15f, 1.25f);
                    break;
                case VictoryAction.StarEyes:
                    p.headY = K(t, StHeadY); p.headTilt = K(t, StTilt); p.armLOut = p.armROut = K(t, StArm);
                    p.face = In(t, 0.25f, 1.0f) ? VictoryFace.StarEyes : VictoryFace.Smile; p.eyesLocked = In(t, 0.2f, 1.05f);
                    break;
                case VictoryAction.SpecialReward:
                    p.headTilt = K(t, SpTilt); p.headY = K(t, SpHeadY); p.headX = K(t, SpHeadX); p.armLOut = K(t, SpArm); p.armROut = K(t, SpArm);
                    p.hop = K(t, SpHop); p.squash = K(t, SpSquash);
                    p.face = t < 0.1f ? VictoryFace.Happy : t < 0.6f ? VictoryFace.Surprised : t < 1.5f ? VictoryFace.LaughBig : VictoryFace.Happy; p.eyesLocked = t < 1.55f;
                    break;
                case VictoryAction.PhaseCompleted:
                    p.armLOut = K(t, PhArm); p.armROut = K(t, PhArm); p.hop = K(t, PhHop); p.squash = K(t, PhSquash); p.laurelOpen = K(t, PhLaurel); p.rays = K(t, PhRays);
                    p.headTilt = K(t, PhTilt);
                    p.face = t < 0.4f ? VictoryFace.Surprised : t < 1.6f ? VictoryFace.LaughBig : t < 2.6f ? VictoryFace.StarEyes : VictoryFace.Happy; p.eyesLocked = t < 2.7f;
                    break;
                case VictoryAction.Exit:
                    p.armLOut = p.armROut = K(t, ExArm); p.rays = K(t, ExRays); p.face = VictoryFace.Smile; p.eyesLocked = true;
                    break;
            }
            // the keys say "negative = paw up": the arms are short and close to the head, so lifting is mostly a translation
            // along the body (+ a little rotation) — a raised or waving paw stays beside the head, never behind it
            Lift(ref p.armLOut, ref p.armLLift); Lift(ref p.armROut, ref p.armRLift);
            return p;
        }
    }
}

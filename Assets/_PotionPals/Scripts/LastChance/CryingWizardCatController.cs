using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace PotionPals.LastChance
{
    /// <summary>
    /// Front end of PF_CryingWizardCat. Gameplay (LastChanceController) talks to the Animator only through parameters
    /// (AC_CryingWizardCat): the clips move the skeleton, swap faces / arms (animation events → expression presets) and key
    /// how hard the cat cries (tear flow). The Animator never decides anything about the revive: "Cast" is only a cue the
    /// controller may use to time the tile flights it already committed to. Everything runs on unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class CryingWizardCatController : MonoBehaviour
    {
        public static readonly int IsCryingId = Animator.StringToHash("IsCrying");
        public static readonly int CryIntensityId = Animator.StringToHash("CryIntensity");
        public static readonly int ReviveRequestedId = Animator.StringToHash("ReviveRequested");
        public static readonly int ReviveSucceededId = Animator.StringToHash("ReviveSucceeded");
        public static readonly int ReviveFailedId = Animator.StringToHash("ReviveFailed");
        public static readonly int CountdownExpiredId = Animator.StringToHash("CountdownExpired");
        public static readonly int IsWaitingId = Animator.StringToHash("IsWaiting");
        public static readonly int ExitRequestedId = Animator.StringToHash("ExitRequested");
        public static readonly int HeavySobId = Animator.StringToHash("HeavySob");
        public static readonly int LookAtPlayerId = Animator.StringToHash("LookAtPlayer");

        [SerializeField] private Animator animator;
        [SerializeField] private CryingCatExpressionController expressions;
        [SerializeField] private CryingCatTearVfxController tears;
        [SerializeField] private CryingCatSecondaryMotion secondary;
        [Tooltip("Skeleton + visual layers (fade target).")]
        [SerializeField] private Transform characterRoot;

        [Header("Revival magic")]
        [SerializeField] private Transform wandRoot;
        [SerializeField] private Transform wandTip;
        [SerializeField] private SpriteRenderer rune;
        [SerializeField] private SpriteRenderer hatStarGlow;
        [SerializeField] private ParticleSystem magicStars;
        [SerializeField] private ParticleSystem magicDust;
        [SerializeField] private ParticleSystem sparkles;

        /// <summary>Animation cues: "Cast" (wand released), "Sob", "Wipe", "Happy" …</summary>
        public event Action<string> Cue;

        public Animator Animator => animator;
        public CryingCatExpressionController Expressions => expressions;
        public CryingCatTearVfxController Tears => tears;
        public CryingCatSecondaryMotion Secondary => secondary;
        public Transform CharacterRoot => characterRoot;
        public Vector3 WandTipWorld => wandTip != null ? wandTip.position : transform.position;
        public bool IsShown => gameObject.activeSelf && animator != null && animator.enabled;
        public float Alpha { get => _alpha; set { _alpha = Mathf.Clamp01(value); ApplyAlpha(); } }
        public int CastCount { get; private set; }

        private readonly List<SpriteRenderer> _body = new List<SpriteRenderer>();
        private float _alpha = 1f;
        private float _runeT = -1f, _glowT = -1f;
        private Vector3 _runeScale = Vector3.one;

        private void Awake()
        {
            if (animator == null) animator = GetComponent<Animator>();
            CacheRenderers();
        }

        private void CacheRenderers()
        {
            _body.Clear();
            if (characterRoot != null) characterRoot.GetComponentsInChildren(true, _body);
            if (rune != null) _runeScale = rune.transform.localScale;
        }

        // ------------------------------------------------------------------ lifecycle
        /// <summary>Starts from the defeat entrance (Entrance → SadReaction → CryingLoop).</summary>
        public void Show()
        {
            gameObject.SetActive(true);
            if (_body.Count == 0) CacheRenderers();
            animator.enabled = true;
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.Rebind();
            animator.SetBool(IsCryingId, true);
            animator.SetFloat(CryIntensityId, 1f);
            expressions?.SetExpression("Surprised", instant: true); // no cross-fade from the previous visit's face
            animator.Play("Entrance", 0, 0f);
            animator.Update(0f);
            tears?.ResetWater();
            if (tears != null) tears.Intensity = 1f;
            secondary?.ResetMotion();
            StopMagic(true);
            CastCount = 0;
            Alpha = 1f;
        }

        /// <summary>Stops the Animator, particles and streams (nothing keeps running while the panel is closed).</summary>
        public void Hide()
        {
            if (animator != null) { animator.enabled = false; }
            tears?.ResetWater();
            StopMagic(true);
            gameObject.SetActive(false);
        }

        public void SetCryIntensity(float v)
        {
            animator.SetFloat(CryIntensityId, v);
            if (tears != null) tears.Intensity = v;
        }

        public void HeavySob() => animator.SetTrigger(HeavySobId);
        public void LookAtPlayer() => animator.SetTrigger(LookAtPlayerId);

        /// <summary>REVIVE pressed: hopeful idle while the revive is pending (no celebration yet).</summary>
        public void RequestRevive()
        {
            animator.SetBool(IsWaitingId, true);
            animator.SetTrigger(ReviveRequestedId);
        }

        public void ReviveFailed()
        {
            animator.SetBool(IsWaitingId, false);
            animator.ResetTrigger(ReviveRequestedId);
            animator.SetTrigger(ReviveFailedId);
        }

        /// <summary>Confirmed: WipeTears → HappyReaction → MagicRevival ("Cast" cue at the swing).</summary>
        public void ReviveSucceeded()
        {
            animator.SetBool(IsWaitingId, false);
            animator.SetBool(IsCryingId, false);
            // a free / instant provider confirms in the same frame as the request: the pending trigger must not pull the
            // Animator back into HopefulIdle after WipeTears
            ResetBeats();
            animator.ResetTrigger(ReviveRequestedId);
            animator.ResetTrigger(ReviveFailedId);
            animator.SetTrigger(ReviveSucceededId);
        }

        public void CountdownExpired()
        {
            animator.SetBool(IsCryingId, false);
            ResetBeats();
            animator.ResetTrigger(ReviveRequestedId);
            animator.SetTrigger(CountdownExpiredId);
        }

        public void RequestExit() => animator.SetTrigger(ExitRequestedId);

        private void ResetBeats() { animator.ResetTrigger(HeavySobId); animator.ResetTrigger(LookAtPlayerId); }

        // ------------------------------------------------------------------ animation events (AC_CryingWizardCat clips)
        public void Expr(string preset) => expressions?.SetExpression(preset);
        public void ArmL(string label) => expressions?.SetArm(false, label);
        public void ArmR(string label) => expressions?.SetArm(true, label);

        public void Fx(string id)
        {
            switch (id)
            {
                case "SobBurst": tears?.SobBurst(); break;
                case "WipeSplash": tears?.WipeSplash(true); break;
                case "Sparkle": Emit(sparkles, 14, characterRoot != null ? characterRoot.position : transform.position); _glowT = 0f; break;
                case "WandIn": Emit(magicDust, 10, WandTipWorld); break;
                case "Charge": Emit(magicDust, 18, WandTipWorld); _glowT = 0f; break;
                case "Cast":
                    CastCount++;
                    _runeT = 0f;
                    Emit(magicStars, 22, WandTipWorld);
                    break;
            }
            Cue?.Invoke(id);
        }

        /// <summary>Gold sparkles at a world position (a revived tile settling).</summary>
        public void SparkleAt(Vector3 world, int count = 10) => Emit(sparkles, count, world);

        private float _trailAcc;

        /// <summary>Purple &amp; gold magic trail behind a flying tile (rate-based: same density at any frame rate).</summary>
        public void TrailAt(Vector3 world, float dt, float perSecond = 70f)
        {
            _trailAcc += perSecond * dt;
            int n = (int)_trailAcc;
            if (n <= 0) return;
            _trailAcc -= n;
            for (int i = 0; i < n; i++)
            {
                var ps = (i & 1) == 0 ? sparkles : magicDust;
                if (ps == null) continue;
                var p = new ParticleSystem.EmitParams
                {
                    position = ps.transform.InverseTransformPoint(world) + (Vector3)(Random.insideUnitCircle * 0.12f),
                    velocity = (Vector3)(Random.insideUnitCircle * 0.25f),
                    startLifetime = Random.Range(0.35f, 0.6f),
                    startSize = Random.Range(0.07f, 0.13f),
                    applyShapeToPosition = false,
                };
                ps.Emit(p, 1);
            }
        }

        /// <summary>The cat bows out: golden sparkles and purple magic dust where it stood.</summary>
        public void DisappearBurst()
        {
            var at = characterRoot != null ? characterRoot.position + characterRoot.up * (2f * characterRoot.lossyScale.y) : transform.position;
            Emit(sparkles, 26, at);
            Emit(magicDust, 22, at);
            Emit(magicStars, 10, at);
        }

        private static void Emit(ParticleSystem ps, int count, Vector3 world)
        {
            if (ps == null || count <= 0) return;
            var p = new ParticleSystem.EmitParams { position = ps.transform.InverseTransformPoint(world), applyShapeToPosition = true };
            ps.Emit(p, count);
        }

        private void StopMagic(bool clear)
        {
            foreach (var ps in new[] { magicStars, magicDust, sparkles })
                if (ps != null) { if (clear) ps.Clear(true); }
            _runeT = _glowT = -1f;
            if (rune != null) { rune.enabled = false; rune.transform.localScale = _runeScale; }
            if (hatStarGlow != null) hatStarGlow.enabled = false;
        }

        private void LateUpdate() => StepMagic(Time.unscaledDeltaTime);

        /// <summary>Rune circle + hat-star glow (procedural, unscaled). Public for the editor preview.</summary>
        public void StepMagic(float dt)
        {
            if (rune != null)
            {
                if (_runeT >= 0f)
                {
                    _runeT += dt;
                    float k = _runeT / 0.75f;
                    if (k >= 1f) { _runeT = -1f; rune.enabled = false; }
                    else
                    {
                        rune.enabled = true;
                        rune.transform.position = WandTipWorld;
                        float s = Mathf.Lerp(0.2f, 1.25f, 1f - (1f - k) * (1f - k));
                        rune.transform.localScale = _runeScale * s;
                        rune.transform.localRotation = Quaternion.Euler(0f, 0f, -140f * k);
                        var c = rune.color; c.a = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * 1.1f)) * _alpha; rune.color = c;
                    }
                }
            }
            if (hatStarGlow != null)
            {
                if (_glowT >= 0f)
                {
                    _glowT += dt;
                    float k = _glowT / 0.6f;
                    hatStarGlow.enabled = k < 1f;
                    var c = hatStarGlow.color; c.a = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)) * 0.9f * _alpha; hatStarGlow.color = c;
                    if (k >= 1f) _glowT = -1f;
                }
            }
        }

        private void ApplyAlpha()
        {
            if (expressions != null) expressions.MasterAlpha = _alpha;
            foreach (var r in _body)
            {
                if (r == null || r == rune || r == hatStarGlow || (expressions != null && expressions.Owns(r))) continue;
                var c = r.color; c.a = _alpha; r.color = c;
            }
            if (tears != null) tears.Alpha = _alpha;
        }

    }
}

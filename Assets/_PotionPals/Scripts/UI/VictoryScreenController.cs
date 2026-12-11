using System;
using DG.Tweening;
using PotionPals.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// FTUE Victory screen: branches → Wizard Cat celebration → ribbon + "MAGICAL!" → subtitle → potion reveal →
    /// reward progress → chest sparkle → CTA. Decorative steps overlap and can be fast-forwarded by tapping anywhere;
    /// progression was already committed by the FTUE controller before this screen opens (never in a tween callback).
    /// With a <see cref="victoryCat"/> (rigged Wizard Cat diorama) the cat and the laurels are animated by it: anticipation,
    /// entrance, celebration, magical burst (or the phase-completed celebration on the last level of a phase), the special
    /// reward celebration when this win completed the reward track, then the idle loop with random idles. Presentation only.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class VictoryScreenController : MonoBehaviour
    {
        public struct Info
        {
            public int Level;
            public string Subtitle;
            public int PreviousRewardProgress;
            public int RewardProgress;
            public string CtaLabel;
            public bool ShowRewardProgress;
            /// <summary>
            /// A campaign / replay win (Level 5+): the same celebration (rigged cat, dark backdrop, ribbon), no reward track and no
            /// phase celebration; REPLAY and HOME are two big buttons side by side.
            /// </summary>
            public bool ResultMode;
        }

        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image dim;
        [SerializeField] private RectTransform branches;
        [SerializeField] private RectTransform cat;
        [SerializeField] private RectTransform rays;
        [SerializeField] private RectTransform ribbon;
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private TextMeshProUGUI subtitle;
        [SerializeField] private RectTransform potion;
        [SerializeField] private RewardProgressView rewardProgress;
        [SerializeField] private CanvasGroup rewardGroup;
        [SerializeField] private RectTransform ctaRoot;
        [SerializeField] private Button ctaButton;
        [SerializeField] private TextMeshProUGUI ctaLabel;
        [SerializeField] private RectTransform secondaryRoot;
        [SerializeField] private Button replayButton;
        [SerializeField] private Button homeButton;
        [SerializeField] private Button skipCatcher;
        [Tooltip("Result mode: a big HOME button in the CTA style, next to the REPLAY CTA.")]
        [SerializeField] private RectTransform homeCtaRoot;
        [SerializeField] private Button homeCtaButton;
        [SerializeField] private TextMeshProUGUI homeCtaLabel;
        [SerializeField] private ParticleSystem confetti;
        [Tooltip("Multicoloured confetti rain on open (off: a calm screen, only the cat's own celebration).")]
        [SerializeField] private bool playConfetti;
        [Tooltip("Result mode (Level 5+): fireworks bursting on both sides. Found in the scene when empty.")]
        [SerializeField] private PotionPals.VFX.VfxEffect fireworksFx;
        [SerializeField] private AudioManager audioManager;
        [Header("Victory Wizard Cat (rigged)")]
        [SerializeField] private PotionPals.VictoryCat.VictoryCatAnimator victoryCat;
        [Tooltip("Levels per phase: winning level N with N % levelsPerPhase == 0 plays the phase-completed celebration.")]
        [SerializeField, Min(1)] private int levelsPerPhase = 4;
        [Tooltip("Segments of the reward track (the chest is reached when the progress gets there).")]
        [SerializeField, Min(1)] private int rewardTrackLength = 4;

        public event Action CtaPressed;
        public event Action ReplayPressed;
        public event Action HomePressed;

        public bool IsVisible { get; private set; }
        public bool RevealComplete { get; private set; }
        public Info Current { get; private set; }
        public string CtaText => ctaLabel != null ? ctaLabel.text : "";
        public Button Cta => ctaButton;
        public PotionPals.VictoryCat.VictoryCatAnimator VictoryCat => victoryCat;
        /// <summary>The win that opened this screen completed the reward track (the chest milestone).</summary>
        public bool RewardMilestone { get; private set; }
        /// <summary>The win that opened this screen was the last level of a phase.</summary>
        public bool PhaseCompleted { get; private set; }

        private Sequence _seq;
        private Tween _idle;
        private bool _ctaLocked;
        // authored layout (FTUE), restored after a result-mode win
        private bool _layoutCaptured;
        private Vector2 _ctaMin, _ctaMax, _secMin, _secMax, _homePos, _ctaPos, _ctaSize;
        private const float PairWidth = 420f, PairGap = 36f;

        private void CaptureLayout()
        {
            if (_layoutCaptured) return;
            _layoutCaptured = true;
            _ctaMin = ctaRoot.anchorMin; _ctaMax = ctaRoot.anchorMax; _ctaPos = ctaRoot.anchoredPosition; _ctaSize = ctaRoot.sizeDelta;
            if (secondaryRoot != null) { _secMin = secondaryRoot.anchorMin; _secMax = secondaryRoot.anchorMax; }
            if (homeButton != null) _homePos = ((RectTransform)homeButton.transform).anchoredPosition;
        }

        /// <summary>Result mode: no reward card, so the buttons move up under the subtitle; REPLAY and HOME side by side, same style.</summary>
        private void ApplyLayout(bool result)
        {
            CaptureLayout();
            const float lift = 0.1f; // the reward card's slot
            var up = new Vector2(0f, result ? lift : 0f);
            ctaRoot.anchorMin = _ctaMin + up; ctaRoot.anchorMax = _ctaMax + up;
            if (secondaryRoot != null) { secondaryRoot.anchorMin = _secMin + up; secondaryRoot.anchorMax = _secMax + up; }
            bool pair = result && homeCtaRoot != null;
            if (replayButton != null) replayButton.gameObject.SetActive(!result);
            if (homeButton != null) ((RectTransform)homeButton.transform).anchoredPosition = result ? new Vector2(0f, _homePos.y) : _homePos;
            if (secondaryRoot != null) secondaryRoot.gameObject.SetActive(!pair); // the small icon row only without the pair
            float half = (PairWidth + PairGap) * 0.5f;
            ctaRoot.sizeDelta = pair ? new Vector2(PairWidth, _ctaSize.y) : _ctaSize;
            ctaRoot.anchoredPosition = pair ? new Vector2(_ctaPos.x - half, _ctaPos.y) : _ctaPos;
            if (homeCtaRoot != null)
            {
                homeCtaRoot.gameObject.SetActive(pair);
                homeCtaRoot.anchorMin = ctaRoot.anchorMin; homeCtaRoot.anchorMax = ctaRoot.anchorMax; homeCtaRoot.pivot = ctaRoot.pivot;
                homeCtaRoot.sizeDelta = new Vector2(PairWidth, _ctaSize.y);
                homeCtaRoot.anchoredPosition = new Vector2(_ctaPos.x + half, _ctaPos.y);
                if (homeCtaLabel != null) homeCtaLabel.text = UIText.Normalize(PotionPals.Core.Loc.Line("HOME"));
            }
        }

        private void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            ctaButton.onClick.AddListener(() => { if (!RevealComplete || _ctaLocked) return; _ctaLocked = true; CtaPressed?.Invoke(); });
            if (replayButton != null) replayButton.onClick.AddListener(() => { if (_ctaLocked) return; _ctaLocked = true; ReplayPressed?.Invoke(); });
            if (homeButton != null) homeButton.onClick.AddListener(() => { if (_ctaLocked) return; _ctaLocked = true; HomePressed?.Invoke(); });
            if (homeCtaButton != null) homeCtaButton.onClick.AddListener(() => { if (_ctaLocked) return; _ctaLocked = true; HomePressed?.Invoke(); });
            if (skipCatcher != null) skipCatcher.onClick.AddListener(Skip);
        }

        private void OnDisable() { _seq?.Kill(); _idle?.Kill(); if (victoryCat != null) victoryCat.Stop(); StopFireworks(); }

        public void HideImmediate()
        {
            _seq?.Kill(); _idle?.Kill(); StopFireworks();
            if (victoryCat != null) victoryCat.Stop();
            IsVisible = false;
            gameObject.SetActive(false);
        }

        public void Hide(float duration = 0.25f)
        {
            if (!IsVisible) return;
            IsVisible = false;
            _seq?.Kill(); _idle?.Kill(); StopFireworks();
            if (victoryCat != null) victoryCat.Exit(); // arms drop, light and VFX fade with the panel (never delays navigation)
            group.interactable = false;
            group.DOFade(0f, duration).SetUpdate(true).SetLink(gameObject).OnComplete(() => gameObject.SetActive(false));
            if (confetti != null) confetti.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Fast-forward the decorative reveal (progression is already saved).</summary>
        public void Skip()
        {
            if (_seq != null && _seq.IsActive() && !RevealComplete) _seq.Complete(true);
        }

        private SideFireworks _fireworks;

        /// <summary>
        /// Every win: continuous fireworks — rockets launch from the two outer ends of the ribbon, arc outwards and burst, left /
        /// right, for as long as the screen is shown. Drawn on the Overlay layer (above this screen), materials reused from the
        /// existing confetti / victory-burst effects.
        /// </summary>
        private void AddSideFireworks()
        {
            if (fireworksFx == null)
            {
                var fb = FindFirstObjectByType<PotionPals.Presentation.GameFeedbackController>(FindObjectsInactive.Include);
                if (fb != null) fireworksFx = fb.VictoryBurstFx;
            }
            Material star = null, bloom = null, glow = null; string layer = "Overlay"; int order = 20;
            if (confetti != null)
                foreach (var r in confetti.GetComponentsInChildren<ParticleSystemRenderer>(true))
                {
                    if (r.name == "Stars") star = r.sharedMaterial;
                    if (r.name == "Confetti") { layer = r.sortingLayerName; order = r.sortingOrder + 10; }
                }
            if (fireworksFx != null)
                foreach (var r in fireworksFx.GetComponentsInChildren<ParticleSystemRenderer>(true))
                {
                    if (r.name == "Fireworks") bloom = r.sharedMaterial;
                    else if (r.name == "Glow") glow = r.sharedMaterial;
                }
            if (star == null) star = glow;
            if (star == null || glow == null) return;
            _fireworks = SideFireworks.Ensure((RectTransform)transform, ribbon, star, bloom, glow, layer, order);
            _fireworks.Begin(0.35f);
        }

        private void StopFireworks() { if (_fireworks != null) _fireworks.Stop(); }

        public void Show(Info info)
        {
            Current = info;
            _ctaLocked = false;
            RevealComplete = false;
            IsVisible = true;
            gameObject.SetActive(true);
            _seq?.Kill(); _idle?.Kill();

            title.text = UIText.Normalize(PotionPals.Core.Loc.Line("MAGICAL!"));
            subtitle.text = UIText.Normalize(PotionPals.Core.Loc.Line(info.Subtitle));
            ctaLabel.text = UIText.Normalize(PotionPals.Core.Loc.Line(info.CtaLabel));
            ApplyLayout(info.ResultMode);
            rewardGroup.gameObject.SetActive(info.ShowRewardProgress);
            if (info.ShowRewardProgress) rewardProgress.SetImmediate(info.PreviousRewardProgress);

            RewardMilestone = info.ShowRewardProgress && info.RewardProgress >= rewardTrackLength && info.PreviousRewardProgress < rewardTrackLength;
            PhaseCompleted = !info.ResultMode && info.Level > 0 && info.Level % Mathf.Max(1, levelsPerPhase) == 0;
            bool rigged = victoryCat != null;

            // initial pose
            group.alpha = 0f; group.interactable = true; group.blocksRaycasts = true;
            branches.localScale = rigged ? Vector3.one : Vector3.zero;
            cat.localScale = rigged ? Vector3.one : Vector3.zero; cat.localRotation = Quaternion.identity;
            ribbon.localScale = new Vector3(0f, 1f, 1f);
            title.alpha = 0f; title.rectTransform.localScale = Vector3.one * 1.6f;
            subtitle.alpha = 0f;
            potion.localScale = Vector3.zero;
            rewardGroup.alpha = 0f;
            ctaRoot.localScale = Vector3.zero;
            if (homeCtaRoot != null) homeCtaRoot.localScale = Vector3.zero;
            if (secondaryRoot != null) secondaryRoot.localScale = Vector3.zero;
            if (rays != null) rays.localScale = Vector3.zero;

            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(group.DOFade(1f, 0.3f))                                                               // background transition
                .Insert(0.45f, ribbon.DOScaleX(1f, 0.4f).SetEase(Ease.OutBack, 1.8f))                          // ribbon unrolls
                .Insert(0.65f, DOTween.To(() => title.alpha, a => title.alpha = a, 1f, 0.15f))
                .Insert(0.65f, title.rectTransform.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 3f))                // title punch
                .Insert(0.85f, DOTween.To(() => subtitle.alpha, a => subtitle.alpha = a, 1f, 0.3f))
                .Insert(0.95f, potion.DOScale(1f, 0.45f).SetEase(Ease.OutBack, 2.6f))                          // potion reveal
                .InsertCallback(0.2f, () => { audioManager?.Play(Sfx.VictoryJingle); if (playConfetti && confetti != null) { confetti.Clear(true); confetti.Play(true); } })
                .InsertCallback(0.95f, () => audioManager?.Play(Sfx.RewardReveal, 0.7f));
            if (rigged)
            {
                // the rigged cat: anticipation → entrance (laurels open with it) → celebration / burst or phase completed
                if (info.ShowRewardProgress) victoryCat.ChestTarget = rewardProgress != null ? rewardProgress.Chest : null;
                victoryCat.Begin(RewardMilestone, PhaseCompleted);
            }
            else
            {
                _seq.Insert(0.15f, branches.DOScale(1f, 0.5f).SetEase(Ease.OutBack, 1.6f));                     // golden branches
                _seq.Insert(0.25f, cat.DOScale(1f, 0.55f).SetEase(Ease.OutBack, 2.4f));                          // cat bounce
            }
            if (rays != null) _seq.Insert(0.25f, rays.DOScale(1f, 0.6f).SetEase(Ease.OutCubic));
            StopFireworks();
            AddSideFireworks(); // every win (levels 1–4 and 5+): continuous fireworks from the ribbon ends
            if (info.ShowRewardProgress)
            {
                _seq.Insert(1.15f, rewardGroup.DOFade(1f, 0.25f));
                _seq.Insert(1.3f, rewardProgress.AnimateTo(info.PreviousRewardProgress, info.RewardProgress));
            }
            float ctaAt = info.ShowRewardProgress ? 1.3f + 0.7f * Mathf.Max(1, info.RewardProgress - info.PreviousRewardProgress) + 0.1f : 1.25f;
            _seq.Insert(ctaAt, ctaRoot.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2.4f));
            if (secondaryRoot != null) _seq.Insert(ctaAt + 0.1f, secondaryRoot.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f));
            if (homeCtaRoot != null && homeCtaRoot.gameObject.activeSelf) _seq.Insert(ctaAt + 0.08f, homeCtaRoot.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2.4f));
            _seq.OnComplete(() =>
            {
                RevealComplete = true;
                // gentle idle: CTA breathes, cat sways
                _idle = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).SetLoops(-1, LoopType.Yoyo)
                    .Join(ctaRoot.DOScale(1.05f, 0.8f).SetEase(Ease.InOutSine));
                if (!rigged) ((Sequence)_idle).Join(cat.DOLocalRotate(new Vector3(0, 0, 3f), 0.8f).SetEase(Ease.InOutSine)); // the rigged cat has its own idle
                if (homeCtaRoot != null && homeCtaRoot.gameObject.activeSelf) ((Sequence)_idle).Join(homeCtaRoot.DOScale(1.05f, 0.8f).SetEase(Ease.InOutSine));
            });
        }
    }
}

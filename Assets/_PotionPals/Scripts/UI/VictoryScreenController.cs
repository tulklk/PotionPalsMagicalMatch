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
        [SerializeField] private ParticleSystem confetti;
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

        private void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            ctaButton.onClick.AddListener(() => { if (!RevealComplete || _ctaLocked) return; _ctaLocked = true; CtaPressed?.Invoke(); });
            if (replayButton != null) replayButton.onClick.AddListener(() => { if (_ctaLocked) return; _ctaLocked = true; ReplayPressed?.Invoke(); });
            if (homeButton != null) homeButton.onClick.AddListener(() => { if (_ctaLocked) return; _ctaLocked = true; HomePressed?.Invoke(); });
            if (skipCatcher != null) skipCatcher.onClick.AddListener(Skip);
        }

        private void OnDisable() { _seq?.Kill(); _idle?.Kill(); if (victoryCat != null) victoryCat.Stop(); }

        public void HideImmediate()
        {
            _seq?.Kill(); _idle?.Kill();
            if (victoryCat != null) victoryCat.Stop();
            IsVisible = false;
            gameObject.SetActive(false);
        }

        public void Hide(float duration = 0.25f)
        {
            if (!IsVisible) return;
            IsVisible = false;
            _seq?.Kill(); _idle?.Kill();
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
            rewardGroup.gameObject.SetActive(info.ShowRewardProgress);
            if (info.ShowRewardProgress) rewardProgress.SetImmediate(info.PreviousRewardProgress);

            RewardMilestone = info.ShowRewardProgress && info.RewardProgress >= rewardTrackLength && info.PreviousRewardProgress < rewardTrackLength;
            PhaseCompleted = info.Level > 0 && info.Level % Mathf.Max(1, levelsPerPhase) == 0;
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
            if (secondaryRoot != null) secondaryRoot.localScale = Vector3.zero;
            if (rays != null) rays.localScale = Vector3.zero;

            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(group.DOFade(1f, 0.3f))                                                               // background transition
                .Insert(0.45f, ribbon.DOScaleX(1f, 0.4f).SetEase(Ease.OutBack, 1.8f))                          // ribbon unrolls
                .Insert(0.65f, DOTween.To(() => title.alpha, a => title.alpha = a, 1f, 0.15f))
                .Insert(0.65f, title.rectTransform.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 3f))                // title punch
                .Insert(0.85f, DOTween.To(() => subtitle.alpha, a => subtitle.alpha = a, 1f, 0.3f))
                .Insert(0.95f, potion.DOScale(1f, 0.45f).SetEase(Ease.OutBack, 2.6f))                          // potion reveal
                .InsertCallback(0.2f, () => { audioManager?.Play(Sfx.VictoryJingle); if (confetti != null) { confetti.Clear(true); confetti.Play(true); } })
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
            if (info.ShowRewardProgress)
            {
                _seq.Insert(1.15f, rewardGroup.DOFade(1f, 0.25f));
                _seq.Insert(1.3f, rewardProgress.AnimateTo(info.PreviousRewardProgress, info.RewardProgress));
            }
            float ctaAt = info.ShowRewardProgress ? 1.3f + 0.7f * Mathf.Max(1, info.RewardProgress - info.PreviousRewardProgress) + 0.1f : 1.25f;
            _seq.Insert(ctaAt, ctaRoot.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2.4f));
            if (secondaryRoot != null) _seq.Insert(ctaAt + 0.1f, secondaryRoot.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f));
            _seq.OnComplete(() =>
            {
                RevealComplete = true;
                // gentle idle: CTA breathes, cat sways
                _idle = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).SetLoops(-1, LoopType.Yoyo)
                    .Join(ctaRoot.DOScale(1.05f, 0.8f).SetEase(Ease.InOutSine));
                if (!rigged) ((Sequence)_idle).Join(cat.DOLocalRotate(new Vector3(0, 0, 3f), 0.8f).SetEase(Ease.InOutSine)); // the rigged cat has its own idle
            });
        }
    }
}

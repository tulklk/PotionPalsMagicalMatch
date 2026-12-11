using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PotionPals.Core;

namespace PotionPals.UI
{
    /// <summary>
    /// Home screen presentation: staged entrance, PLAY idle "breathing", settings popup.
    /// Only animates containers; looping decor lives in UIIdleMotion components on child visuals.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HomeScreenController : MonoBehaviour
    {
        [Header("Groups")]
        [SerializeField] private CanvasGroup screenGroup;
        [SerializeField] private RectTransform logo;
        [SerializeField] private RectTransform titlePlate;
        [SerializeField] private RectTransform mascot;
        [SerializeField] private RectTransform cauldron;
        [SerializeField] private CanvasGroup tagline;
        [SerializeField] private RectTransform playButtonRoot;
        /// <summary>The LEVEL (play) button: rewards fly into it.</summary>
        public RectTransform PlayButtonRoot => playButtonRoot;
        [SerializeField] private RectTransform settingsButtonRoot;

        [Header("Interaction")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private UIPopup settingsPopup;
        [Tooltip("Redesigned settings: opened from Home without the Home button, primary CTA = DONE.")]
        [SerializeField] private SettingsController settingsController;

        [Header("Polish")]
        [SerializeField] private TextMeshProUGUI versionText;
        [Tooltip("Masked shine that sweeps across the golden LEVEL button every few seconds (never continuous).")]
        [SerializeField] private RectTransform playShine;
        [SerializeField] private float shineInterval = 4.2f;

        [Header("Timing")]
        [SerializeField] private float playIdleScale = 1.045f;

        /// <summary>Raised when PLAY is pressed. The Game Flow Controller (Phase 2) subscribes to this.</summary>
        public event Action PlayRequested;

        private Sequence _entrance;
        private Tween _playIdle;
        private Sequence _shine;
        private Vector2 _logoPos, _platePos, _playPos;

        private void Awake()
        {
            _logoPos = logo.anchoredPosition;
            _platePos = titlePlate.anchoredPosition;
            _playPos = playButtonRoot.anchoredPosition;
            if (playButton != null) playButton.onClick.AddListener(OnPlay);
            if (settingsButton != null) settingsButton.onClick.AddListener(OpenSettings);
            Loc.Changed += RefreshPlayLabel;
        }

        private void OnDestroy() => Loc.Changed -= RefreshPlayLabel;

        private void OpenSettings()
        {
            if (settingsController != null) settingsController.Open(false);
            else if (settingsPopup != null) settingsPopup.Show();
        }

        private void OnEnable()
        {
            RefreshPlayLabel();
            if (versionText != null) versionText.text = "v" + Application.version; // real build version, never hardcoded
            PlayEntrance();
        }

        /// <summary>PLAY names the level it will start ("LEVEL 3"), so returning Home mid-progress reads as "continue".</summary>
        public void RefreshPlayLabel()
        {
            if (playButton == null) return;
            var label = playButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label == null) return;
            int n = ProgressRules.LevelToPlay(PlayerProgressService.Load());
            label.text = UIText.Normalize(Loc.T("level_n", n));
        }

        private void OnDisable()
        {
            _entrance?.Kill();
            _playIdle?.Kill();
            _shine?.Kill();
        }

        public void PlayEntrance()
        {
            _entrance?.Kill();
            _playIdle?.Kill();

            screenGroup.alpha = 0f;
            logo.anchoredPosition = _logoPos + new Vector2(0, 260f);
            logo.localScale = Vector3.one * 0.9f;
            titlePlate.localScale = new Vector3(0f, 1f, 1f);
            mascot.localScale = Vector3.zero;
            cauldron.localScale = Vector3.zero;
            tagline.alpha = 0f;
            playButtonRoot.localScale = Vector3.zero;
            settingsButtonRoot.localScale = Vector3.zero;

            _entrance = DOTween.Sequence().SetLink(gameObject)
                .Append(screenGroup.DOFade(1f, 0.35f))
                .Insert(0.10f, logo.DOAnchorPos(_logoPos, 0.7f).SetEase(Ease.OutBack, 1.2f))
                .Insert(0.10f, logo.DOScale(1f, 0.7f).SetEase(Ease.OutBack))
                .Insert(0.45f, titlePlate.DOScaleX(1f, 0.45f).SetEase(Ease.OutBack, 1.8f))
                .Insert(0.55f, cauldron.DOScale(1f, 0.5f).SetEase(Ease.OutBack, 2f))
                .Insert(0.65f, mascot.DOScale(1f, 0.55f).SetEase(Ease.OutBack, 2.2f))
                .Insert(0.90f, tagline.DOFade(1f, 0.6f))
                .Insert(0.95f, playButtonRoot.DOScale(1f, 0.5f).SetEase(Ease.OutBack, 2.5f))
                .Insert(1.10f, settingsButtonRoot.DOScale(1f, 0.4f).SetEase(Ease.OutBack, 2f))
                .OnComplete(StartPlayIdle);
        }

        private void StartPlayIdle()
        {
            _playIdle = playButtonRoot.DOScale(playIdleScale, 0.9f).SetEase(Ease.InOutSine)
                                      .SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
            StartShine();
        }

        private void StartShine()
        {
            _shine?.Kill();
            if (playShine == null || playShine.parent == null) return;
            float w = ((RectTransform)playShine.parent).rect.width * 0.5f + playShine.rect.width;
            playShine.anchoredPosition = new Vector2(-w, 0f);
            _shine = DOTween.Sequence().SetLink(gameObject).AppendInterval(0.8f)
                .Append(playShine.DOAnchorPosX(w, 0.75f).From(new Vector2(-w, 0f)).SetEase(Ease.InOutQuad))
                .AppendInterval(shineInterval).SetLoops(-1);
        }

        private void OnPlay()
        {
            _playIdle?.Kill();
            playButtonRoot.localScale = Vector3.one;
            playButtonRoot.DOPunchScale(Vector3.one * 0.12f, 0.35f, 5, 0.5f).SetLink(gameObject)
                          .OnComplete(StartPlayIdle);
            PlayRequested?.Invoke();
            if (PlayRequested == null) Debug.Log("[PotionPals] PLAY pressed – gameplay flow arrives in Phase 2.");
        }
    }
}

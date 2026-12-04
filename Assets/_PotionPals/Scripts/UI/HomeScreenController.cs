using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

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
        [SerializeField] private RectTransform settingsButtonRoot;

        [Header("Interaction")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private UIPopup settingsPopup;

        [Header("Timing")]
        [SerializeField] private float playIdleScale = 1.045f;

        /// <summary>Raised when PLAY is pressed. The Game Flow Controller (Phase 2) subscribes to this.</summary>
        public event Action PlayRequested;

        private Sequence _entrance;
        private Tween _playIdle;
        private Vector2 _logoPos, _platePos, _playPos;

        private void Awake()
        {
            _logoPos = logo.anchoredPosition;
            _platePos = titlePlate.anchoredPosition;
            _playPos = playButtonRoot.anchoredPosition;
            if (playButton != null) playButton.onClick.AddListener(OnPlay);
            if (settingsButton != null && settingsPopup != null) settingsButton.onClick.AddListener(settingsPopup.Show);
        }

        private void OnEnable() => PlayEntrance();

        private void OnDisable()
        {
            _entrance?.Kill();
            _playIdle?.Kill();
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

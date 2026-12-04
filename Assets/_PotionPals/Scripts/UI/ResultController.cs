using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Victory / Defeat popup with a staged reveal: panel → icon pop (+ golden rays on victory, droop on defeat)
    /// → title punch → message fade → buttons pop. Raises Replay / Home; never touches game state itself.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultController : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private TextMeshProUGUI message;
        [SerializeField] private Image icon;
        [SerializeField] private RectTransform iconGroup;
        [SerializeField] private Image rays;
        [SerializeField] private Sprite victoryIcon;
        [SerializeField] private Sprite defeatIcon;
        [SerializeField] private Button replayButton;
        [SerializeField] private Button homeButton;
        [Header("Production art: full-screen backdrop + celebration")]
        [SerializeField] private Image background;
        [SerializeField] private Sprite victoryBackground;
        [SerializeField] private Sprite defeatBackground;
        [SerializeField] private ParticleSystem victoryConfetti;

        public event Action ReplayRequested;
        public event Action HomeRequested;
        public bool IsVisible => popup != null && popup.IsOpen;
        public bool LastWasVictory { get; private set; }

        private Sequence _reveal;

        private void Awake()
        {
            replayButton.onClick.AddListener(() => ReplayRequested?.Invoke());
            homeButton.onClick.AddListener(() => HomeRequested?.Invoke());
        }

        private void OnDisable() => _reveal?.Kill();

        public void ShowVictory() => Show(true, "Magical!", "Potion Complete!", victoryIcon);
        public void ShowDefeat() => Show(false, "Try Again!", "Your tray is full!", defeatIcon);

        private void Show(bool victory, string t, string m, Sprite s)
        {
            LastWasVictory = victory;
            title.text = t;
            message.text = m;
            if (icon != null && s != null) icon.sprite = s;
            if (background != null)
            {
                var bg = victory ? victoryBackground : defeatBackground;
                if (bg != null) background.sprite = bg;
            }
            popup.Show();
            if (victoryConfetti != null)
            {
                if (victory) { victoryConfetti.Clear(true); victoryConfetti.Play(true); }
                else victoryConfetti.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            PlayReveal(victory);
        }

        private void PlayReveal(bool victory)
        {
            _reveal?.Kill();
            var target = iconGroup != null ? iconGroup : icon.rectTransform;
            target.localScale = Vector3.zero;
            target.localRotation = Quaternion.identity;
            message.alpha = 0f;
            var replayRt = (RectTransform)replayButton.transform;
            var homeRt = (RectTransform)homeButton.transform;
            replayRt.localScale = homeRt.localScale = Vector3.zero;
            if (rays != null) { rays.gameObject.SetActive(victory); var rc = rays.color; rc.a = 0f; rays.color = rc; }

            _reveal = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Insert(0.18f, target.DOScale(1f, 0.45f).SetEase(Ease.OutBack, 2.4f))
                .Insert(0.22f, title.rectTransform.DOPunchScale(Vector3.one * 0.18f, 0.4f, 6, 0.6f))
                .Insert(0.4f, DOTween.To(() => message.alpha, a => message.alpha = a, 1f, 0.3f))
                .Insert(0.55f, replayRt.DOScale(1f, 0.32f).SetEase(Ease.OutBack, 2.2f))
                .Insert(0.65f, homeRt.DOScale(1f, 0.32f).SetEase(Ease.OutBack, 2.2f));
            if (victory && rays != null) _reveal.Insert(0.25f, rays.DOFade(0.85f, 0.5f));
            if (!victory) _reveal.Insert(0.6f, target.DOLocalRotate(new Vector3(0, 0, -6f), 0.5f).SetEase(Ease.OutBack));
        }

        public void HideImmediate()
        {
            if (popup == null) return;
            popup.gameObject.SetActive(false);
        }

        public void Hide() => popup.Hide();
    }
}

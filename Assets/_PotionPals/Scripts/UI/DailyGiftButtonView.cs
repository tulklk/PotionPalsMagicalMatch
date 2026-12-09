using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// One mystery gift (or Grand Chest on day 7): a big touch target, layered body + lid so it can really open,
    /// a highlight ring for the tap, and a gentle idle (float, tiny tilt, breath) that each gift runs with its own delay.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyGiftButtonView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform visual;
        [SerializeField] private Image body;
        [SerializeField] private RectTransform lid;
        [SerializeField] private Image lidImage;
        [SerializeField] private Image ring;
        [SerializeField] private Image glow;
        [SerializeField] private Image shadow;
        [SerializeField] private int index;

        public int Index => index;
        public RectTransform Visual => visual;
        public RectTransform Lid => lid;
        public Image Body => body;
        public Image Ring => ring;
        public Image Glow => glow;
        public CanvasGroup Group => group;
        public RectTransform Rect => (RectTransform)transform;
        public event Action<DailyGiftButtonView> Clicked;

        private Vector2 _home;
        private bool _homeKnown;
        private Vector2 _lidHome;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            Remember();
        }

        private void Remember()
        {
            if (_homeKnown) return;
            _home = Rect.anchoredPosition;
            if (lid != null) _lidHome = lid.anchoredPosition;
            _homeKnown = true;
        }

        /// <summary>Back to the closed, resting look (new offer / panel reopened).</summary>
        public void ResetLook(Sprite bodySprite, Sprite lidSprite)
        {
            Remember();
            KillTweens();
            Rect.anchoredPosition = _home;
            Rect.localScale = Vector3.one;
            Rect.localRotation = Quaternion.identity;
            visual.anchoredPosition = Vector2.zero; visual.localScale = Vector3.one; visual.localRotation = Quaternion.identity;
            body.sprite = bodySprite;
            if (lid != null)
            {
                lid.gameObject.SetActive(lidSprite != null);
                if (lidImage != null) { lidImage.sprite = lidSprite; lidImage.color = Color.white; }
                lid.anchoredPosition = _lidHome; lid.localRotation = Quaternion.identity; lid.localScale = Vector3.one;
            }
            if (ring != null) { ring.gameObject.SetActive(false); ring.color = new Color(1f, 0.86f, 0.5f, 0f); }
            if (glow != null) glow.color = new Color(1f, 0.8f, 0.45f, 0.22f);
            if (shadow != null) shadow.color = new Color(0.05f, 0.02f, 0.1f, 0.45f);
            group.alpha = 1f;
            SetInteractable(true);
        }

        public void SetInteractable(bool on)
        {
            if (button != null) button.interactable = on;
            group.blocksRaycasts = on;
        }

        public Tween PopIn(float delay)
        {
            Rect.localScale = Vector3.one * 0.6f;
            group.alpha = 0f;
            return DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Insert(delay, Rect.DOScale(1f, 0.32f).SetEase(Ease.OutBack, 2f))
                .Insert(delay, group.DOFade(1f, 0.18f));
        }

        /// <summary>Float 8–15 units, tilt ±2.5°, breathe 1.03 — one owner (the visual), killed before any other motion.</summary>
        public void StartIdle(float delay, float period)
        {
            visual.DOKill();
            visual.anchoredPosition = Vector2.zero; visual.localRotation = Quaternion.identity; visual.localScale = Vector3.one;
            visual.DOAnchorPosY(12f, period * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
            visual.DOLocalRotate(new Vector3(0f, 0f, 2.5f), period * 0.62f).From(new Vector3(0f, 0f, -2.5f)).SetEase(Ease.InOutSine)
                  .SetLoops(-1, LoopType.Yoyo).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
            visual.DOScale(1.03f, period * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetDelay(delay + 0.2f).SetUpdate(true).SetLink(gameObject);
        }

        public void StopIdle()
        {
            visual.DOKill();
            visual.anchoredPosition = Vector2.zero; visual.localRotation = Quaternion.identity; visual.localScale = Vector3.one;
        }

        public void KillTweens()
        {
            Rect.DOKill(); visual.DOKill(); group.DOKill();
            if (lid != null) lid.DOKill();
            if (lidImage != null) lidImage.DOKill();
            if (ring != null) { ring.DOKill(); ring.rectTransform.DOKill(); }
            if (glow != null) { glow.DOKill(); glow.rectTransform.DOKill(); }
        }

        private void OnDisable() => KillTweens();
    }
}

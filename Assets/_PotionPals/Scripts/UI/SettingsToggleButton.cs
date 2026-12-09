using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Round settings switch (Music / Sound / Haptics / Alerts): purple base + cream icon + label, with a state badge in
    /// the bottom-right corner (mint check = on, ruby cross = off). Off softens the icon (still recognisable).
    /// Press 0.94 → release 1.0, badge punch on change; unscaled time, safe while the game is paused.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsToggleButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private RectTransform visual;
        [SerializeField] private Image icon;
        [SerializeField] private Image badge;
        [SerializeField] private Sprite badgeOn, badgeOff;
        [SerializeField] private Color iconOffTint = new Color(0.72f, 0.66f, 0.8f, 1f);

        public event Action<bool> Changed;
        public bool IsOn { get; private set; } = true;
        public Button Button => button;
        public Image Badge => badge;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(Toggle);
        }

        private void OnDisable() { visual?.DOKill(); badge?.rectTransform.DOKill(); }

        /// <summary>Visual state only (no event) — used when syncing from saved settings.</summary>
        public void SetWithoutNotify(bool on)
        {
            IsOn = on;
            if (badge != null) badge.sprite = on ? badgeOn : badgeOff;
            if (icon != null) icon.color = on ? Color.white : iconOffTint;
        }

        public void Toggle() => Set(!IsOn);

        public void Set(bool on)
        {
            bool changed = on != IsOn;
            SetWithoutNotify(on);
            if (badge != null && changed)
            {
                badge.rectTransform.DOKill(true);
                badge.rectTransform.localScale = Vector3.one;
                badge.rectTransform.DOPunchScale(Vector3.one * 0.35f, 0.3f, 6, 0.6f).SetUpdate(true).SetLink(gameObject);
            }
            if (changed) Changed?.Invoke(on);
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (visual == null) return;
            visual.DOKill();
            visual.DOScale(0.94f, 0.07f).SetUpdate(true).SetLink(gameObject);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (visual == null) return;
            visual.DOKill();
            visual.DOScale(1f, 0.16f).SetEase(Ease.OutBack, 2.5f).SetUpdate(true).SetLink(gameObject);
        }
    }
}

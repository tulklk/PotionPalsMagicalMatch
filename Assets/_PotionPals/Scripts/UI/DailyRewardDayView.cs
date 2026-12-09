using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    public enum DailyDayState { Completed, Current, Future }

    /// <summary>One segment of the 7-day track: completed (mint + check), current (gold, slow soft pulse), future (dimmed), Grand Chest.</summary>
    [DisallowMultipleComponent]
    public sealed class DailyRewardDayView : MonoBehaviour
    {
        [SerializeField] private Image background;
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private Image check;
        [SerializeField] private Image chestIcon;
        [SerializeField] private Image glow;
        [SerializeField] private RectTransform visual;
        [SerializeField] private Sprite completedSprite, currentSprite, futureSprite, grandSprite;

        public DailyDayState State { get; private set; }
        public bool IsGrand { get; private set; }
        private Tween _pulse;

        public void Set(int day, DailyDayState state, bool grand, bool nearGoal)
        {
            State = state; IsGrand = grand;
            if (background != null) background.sprite = grand && state != DailyDayState.Completed ? grandSprite : state == DailyDayState.Completed ? completedSprite : state == DailyDayState.Current ? currentSprite : futureSprite;
            if (label != null)
            {
                label.gameObject.SetActive(!grand);
                label.text = Loc.T("day_short", day);
                label.alpha = state == DailyDayState.Future ? 0.72f : 1f;
            }
            if (chestIcon != null)
            {
                chestIcon.gameObject.SetActive(grand);
                chestIcon.color = state == DailyDayState.Future && !nearGoal ? new Color(0.78f, 0.74f, 0.86f, 1f) : Color.white;
            }
            if (check != null) check.gameObject.SetActive(state == DailyDayState.Completed);
            bool glowing = state == DailyDayState.Current || (grand && nearGoal && state != DailyDayState.Completed);
            if (glow != null) { glow.gameObject.SetActive(glowing); glow.color = grand ? new Color(1f, 0.78f, 0.4f, 0.55f) : new Color(1f, 0.85f, 0.45f, 0.45f); }

            _pulse?.Kill();
            if (visual != null) visual.localScale = Vector3.one;
            if (glowing && visual != null && isActiveAndEnabled) // soft and slow: a breath, never a blink
                _pulse = visual.DOScale(1.05f, 0.95f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>Short pop when this day is claimed (or the whole track celebrates the Grand Chest).</summary>
        public void Celebrate(float delay)
        {
            if (visual == null) return;
            _pulse?.Kill();
            visual.localScale = Vector3.one;
            visual.DOPunchScale(Vector3.one * 0.18f, 0.35f, 6, 0.6f).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
        }

        private void OnDisable() { _pulse?.Kill(); if (visual != null) { visual.DOKill(); visual.localScale = Vector3.one; } }
    }
}

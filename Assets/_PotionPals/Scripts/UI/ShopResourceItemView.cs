using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>One resource of the shop bar (coins or a booster): icon + live amount; counts up and pulses when rewards land.</summary>
    [DisallowMultipleComponent]
    public sealed class ShopResourceItemView : MonoBehaviour
    {
        [SerializeField] private RewardKind kind;
        [SerializeField] private Image icon;
        [SerializeField] private TextMeshProUGUI amount;
        [SerializeField] private RectTransform body;

        public RewardKind Kind => kind;
        /// <summary>Value currently displayed (may lag the save while a reward animation is on its way).</summary>
        public int Value { get; private set; } = -1;
        public string Text => amount != null ? amount.text : "";
        public RectTransform Icon => icon != null ? icon.rectTransform : (RectTransform)transform;

        private Tween _count;

        public void Show(int value, bool animate)
        {
            bool changed = Value >= 0 && value != Value;
            _count?.Kill();
            Set(value);
            if (changed && animate) Pulse();
        }

        /// <summary>Counts from the displayed value to <paramref name="value"/> (unscaled: works while gameplay is paused).</summary>
        public void CountTo(int value, float duration)
        {
            _count?.Kill();
            if (Value < 0 || duration <= 0f || !isActiveAndEnabled) { Set(value); return; }
            int from = Value;
            _count = DOTween.To(() => from, x => { from = x; Set(x); }, value, duration).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
        }

        public void Pulse() => ShopAnim.Punch(body != null ? body : transform, 0.14f);

        private void Set(int v)
        {
            Value = v;
            if (amount != null) amount.text = ShopFormat.Group(v);
        }

        private void OnDisable() => _count?.Kill();
    }
}

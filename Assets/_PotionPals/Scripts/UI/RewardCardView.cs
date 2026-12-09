using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// PF_PhaseRewardCard: one reward of the phase completion screen (icon, ×amount, localized name) on a gold-rimmed
    /// deep-purple card. Presentation only: the reward itself is granted elsewhere before the card is ever shown.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class RewardCardView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image background;
        [SerializeField] private Image glow;
        [SerializeField] private Image icon;
        [SerializeField] private TextMeshProUGUI amount;
        [SerializeField] private TextMeshProUGUI rewardName;

        public RectTransform Rect => (RectTransform)transform;
        public RectTransform IconRect => icon != null ? icon.rectTransform : Rect;
        public Image Icon => icon;
        public string AmountText => amount != null ? amount.text : "";
        public string NameText => rewardName != null ? rewardName.text : "";
        public bool Revealed { get; private set; }

        private void Awake() { if (group == null) group = GetComponent<CanvasGroup>(); }

        public void Set(Sprite sprite, int count, string displayName)
        {
            if (icon != null) icon.sprite = sprite;
            if (amount != null) amount.text = "×" + count;
            if (rewardName != null) rewardName.text = UIText.Normalize(displayName);
        }

        /// <summary>Hidden, waiting for its flying icon (the card's own icon stays hidden too: never two icons at once).</summary>
        public void Conceal()
        {
            Kill();
            Revealed = false;
            if (group == null) group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            Rect.localScale = Vector3.one;
            if (icon != null) icon.enabled = false;
            if (glow != null) { var c = glow.color; c.a = 0f; glow.color = c; }
            if (amount != null) amount.transform.localScale = Vector3.one;
        }

        /// <summary>The flying icon landed: the card fades in behind it, the amount punches, the glow flares then settles.</summary>
        public void Reveal(bool animate)
        {
            Kill();
            Revealed = true;
            if (icon != null) icon.enabled = true;
            if (!animate)
            {
                group.alpha = 1f;
                if (glow != null) { var c = glow.color; c.a = 0.35f; glow.color = c; }
                return;
            }
            group.DOFade(1f, 0.2f).SetUpdate(true).SetLink(gameObject);
            if (icon != null) icon.rectTransform.DOPunchScale(Vector3.one * 0.18f, 0.35f, 6, 0.6f).SetUpdate(true).SetLink(gameObject);
            if (amount != null) amount.transform.DOPunchScale(Vector3.one * 0.3f, 0.4f, 6, 0.5f).SetDelay(0.08f).SetUpdate(true).SetLink(gameObject);
            if (glow != null)
                DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                    .Append(glow.DOFade(0.9f, 0.12f)).Append(glow.DOFade(0.35f, 0.5f));
        }

        /// <summary>Gentle shine once the summary is shown (one short loop per card, staggered by the caller).</summary>
        public Tween Shine(float delay)
        {
            if (glow == null) return null;
            return glow.DOFade(0.6f, 1.1f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
        }

        public void Kill()
        {
            if (group != null) group.DOKill();
            if (icon != null) icon.rectTransform.DOKill(true);
            if (amount != null) amount.transform.DOKill(true);
            if (glow != null) glow.DOKill();
        }
    }
}

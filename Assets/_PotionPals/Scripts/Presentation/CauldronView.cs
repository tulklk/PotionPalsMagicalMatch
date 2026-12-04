using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>
    /// The cauldron reacts to Magic Progress. The sprite is flat (no liquid layer), so progress is expressed with
    /// an additive glow (alpha, scale, mint → gold), bubble emission rate and pulses.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CauldronView : MonoBehaviour
    {
        [SerializeField] private RectTransform visual;
        [SerializeField] private Image glow;
        [SerializeField] private ParticleSystem bubbles;
        [SerializeField] private Color lowColor = new Color32(0x75, 0xD9, 0xB5, 0xFF);
        [SerializeField] private Color highColor = new Color32(0xFF, 0xC6, 0x6D, 0xFF);
        [SerializeField] private Vector2 glowAlpha = new Vector2(0.35f, 0.95f);
        [SerializeField] private Vector2 glowScale = new Vector2(1f, 1.4f);
        [SerializeField] private Vector2 bubbleRate = new Vector2(2f, 16f);

        public float Progress { get; private set; }
        public float BubbleRate => bubbles != null ? bubbles.emission.rateOverTimeMultiplier : 0f;
        public RectTransform Visual => visual;

        private void Awake() => ResetState();

        public void ResetState()
        {
            visual.DOKill(); glow.DOKill(); glow.rectTransform.DOKill();
            visual.localScale = Vector3.one; visual.localRotation = Quaternion.identity;
            SetProgress(0f, false);
        }

        public void SetProgress(float p, bool animate)
        {
            Progress = Mathf.Clamp01(p);
            var c = Color.Lerp(lowColor, highColor, Mathf.Pow(Progress, 1.5f));
            c.a = Mathf.Lerp(glowAlpha.x, glowAlpha.y, Progress);
            float s = Mathf.Lerp(glowScale.x, glowScale.y, Progress);
            glow.DOKill(); glow.rectTransform.DOKill();
            if (animate)
            {
                glow.DOColor(c, 0.4f).SetLink(gameObject);
                glow.rectTransform.DOScale(s, 0.45f).SetEase(Ease.OutBack).SetLink(gameObject);
            }
            else { glow.color = c; glow.rectTransform.localScale = Vector3.one * s; }
            if (bubbles != null)
            {
                var em = bubbles.emission; em.rateOverTimeMultiplier = Mathf.Lerp(bubbleRate.x, bubbleRate.y, Progress);
                var main = bubbles.main; var bc = c; bc.a = 1f; main.startColor = bc;
            }
        }

        /// <summary>Energy arrived: squash-stretch gulp + glow flash.</summary>
        public Sequence Pulse()
        {
            visual.DOKill(true);
            var flash = glow.color; flash.a = 1f;
            var restore = glow.color;
            return DOTween.Sequence().SetLink(gameObject)
                .Append(visual.DOScale(new Vector3(1.14f, 0.88f, 1f), 0.08f).SetEase(Ease.OutQuad))
                .Append(visual.DOScale(Vector3.one, 0.35f).SetEase(Ease.OutElastic, 1.1f, 0.4f))
                .Insert(0f, glow.DOColor(flash, 0.08f))
                .Insert(0.1f, glow.DOColor(restore, 0.4f));
        }

        /// <summary>Final charge before the victory burst (anticipation).</summary>
        public Sequence Charge(float duration)
        {
            visual.DOKill(true);
            return DOTween.Sequence().SetLink(gameObject)
                .Append(visual.DOScale(new Vector3(0.9f, 1.12f, 1f), duration * 0.7f).SetEase(Ease.InQuad))
                .Join(visual.DOShakeRotation(duration * 0.7f, new Vector3(0, 0, 8f), 18, 0f))
                .Join(glow.rectTransform.DOScale(glowScale.y * 1.25f, duration * 0.7f))
                .Append(visual.DOScale(Vector3.one * 1.18f, duration * 0.3f).SetEase(Ease.OutBack))
                .Append(visual.DOScale(Vector3.one, 0.4f).SetEase(Ease.OutElastic));
        }
    }
}

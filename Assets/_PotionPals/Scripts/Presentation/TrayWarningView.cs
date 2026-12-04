using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>Tray danger feedback: 0 = calm, 1 = 5 tiles (soft amber breathing), 2 = 6+ tiles (red pulse + nudge).</summary>
    [DisallowMultipleComponent]
    public sealed class TrayWarningView : MonoBehaviour
    {
        [SerializeField] private Image glow;
        [SerializeField] private RectTransform tray;
        [SerializeField] private Color softColor = new Color(1f, 0.72f, 0.3f, 1f);
        [SerializeField] private Color strongColor = new Color(1f, 0.32f, 0.25f, 1f);

        public int Level { get; private set; }
        private Tween _pulse;

        private void Awake() { var c = glow.color; c.a = 0f; glow.color = c; }

        public void SetLevel(int level)
        {
            level = Mathf.Clamp(level, 0, 2);
            if (level == Level && _pulse != null && _pulse.IsActive()) return;
            Level = level;
            _pulse?.Kill(); glow.DOKill();
            if (level == 0) { glow.DOFade(0f, 0.25f).SetLink(gameObject); return; }

            var c = level == 1 ? softColor : strongColor;
            float hi = level == 1 ? 0.45f : 0.85f, lo = level == 1 ? 0.15f : 0.35f, period = level == 1 ? 1.4f : 0.55f;
            c.a = lo; glow.color = c;
            _pulse = glow.DOFade(hi, period * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
            if (level == 2 && tray != null)
            {
                tray.DOKill(true);
                tray.DOShakeAnchorPos(0.35f, new Vector2(10f, 0f), 20, 0f).SetLink(gameObject);
            }
        }

        public void ResetState()
        {
            _pulse?.Kill(); glow.DOKill();
            var c = glow.color; c.a = 0f; glow.color = c;
            Level = 0;
        }
    }
}

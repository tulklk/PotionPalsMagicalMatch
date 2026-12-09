using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Tray danger feedback: 0 = calm, 1 = 5/7 (soft amber breathing + amber outline on the empty slots),
    /// 2 = 6/7 (red pulse + nudge + the last free slot pulses). Tweens are only (re)created when the level or the number
    /// of free slots changes — never per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrayWarningView : MonoBehaviour
    {
        [SerializeField] private Image glow;
        [SerializeField] private RectTransform tray;
        [Tooltip("One outline per tray slot (left → right). Optional.")]
        [SerializeField] private Image[] slotOutlines = new Image[0];
        [SerializeField] private Color softColor = new Color(1f, 0.72f, 0.3f, 1f);
        [SerializeField] private Color strongColor = new Color(1f, 0.32f, 0.25f, 1f);

        public int Level { get; private set; }
        public int WarnedSlots { get; private set; }
        private Tween _pulse;
        private Sequence _slots;
        private int _count = -1;

        private void Awake()
        {
            var c = glow.color; c.a = 0f; glow.color = c;
            HideOutlines();
        }

        private void OnDisable() { _slots?.Kill(); _pulse?.Kill(); }

        /// <summary>Preferred entry point: level from the tray count (capacity 7 → 5 = soft, 6 = strong).</summary>
        public void SetCount(int count, int capacity)
        {
            int level = count >= capacity - 1 ? 2 : count >= capacity - 2 ? 1 : 0;
            bool changed = level != Level || count != _count;
            _count = count;
            SetLevel(level);
            if (changed) UpdateOutlines(level, count);
        }

        public void SetLevel(int level)
        {
            level = Mathf.Clamp(level, 0, 2);
            if (level == Level && (level == 0 || (_pulse != null && _pulse.IsActive()))) return;
            Level = level;
            _pulse?.Kill(); glow.DOKill();
            if (level == 0) { glow.DOFade(0f, 0.25f).SetLink(gameObject); HideOutlines(); return; }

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

        private void UpdateOutlines(int level, int count)
        {
            _slots?.Kill();
            WarnedSlots = 0;
            if (level == 0 || slotOutlines.Length == 0) { HideOutlines(); return; }
            var c = level == 1 ? softColor : strongColor;
            _slots = DOTween.Sequence().SetLink(gameObject).SetLoops(-1, LoopType.Yoyo);
            for (int i = 0; i < slotOutlines.Length; i++)
            {
                var o = slotOutlines[i];
                if (o == null) continue;
                bool empty = i >= count;
                o.DOKill();
                if (!empty) { o.color = new Color(c.r, c.g, c.b, 0f); o.enabled = false; continue; }
                WarnedSlots++;
                o.enabled = true;
                o.color = new Color(c.r, c.g, c.b, level == 1 ? 0.35f : 0.55f);
                _slots.Join(o.DOFade(level == 1 ? 0.8f : 1f, level == 1 ? 0.7f : 0.3f).SetEase(Ease.InOutSine));
                if (level == 2) _slots.Join(o.rectTransform.DOScale(1.08f, 0.3f).SetEase(Ease.InOutSine));
            }
        }

        private void HideOutlines()
        {
            _slots?.Kill();
            WarnedSlots = 0;
            foreach (var o in slotOutlines)
            {
                if (o == null) continue;
                o.DOKill(); o.rectTransform.localScale = Vector3.one;
                var c = o.color; c.a = 0f; o.color = c; o.enabled = false;
            }
        }

        public void ResetState()
        {
            _pulse?.Kill(); glow.DOKill();
            var c = glow.color; c.a = 0f; glow.color = c;
            Level = 0; _count = -1;
            HideOutlines();
        }
    }
}

using DG.Tweening;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// 9-slice friendly progress bar: the fill keeps its rounded caps and is clipped by width (anchorMax.x),
    /// never stretched by Image.fillAmount. Hidden at 0.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIProgressBar : MonoBehaviour
    {
        [SerializeField] private RectTransform fill;
        [SerializeField, Range(0f, 1f)] private float value = 0.6f;
        [Tooltip("Below this normalized width the fill is hidden (caps would overlap).")]
        [SerializeField, Range(0f, 0.3f)] private float minVisible = 0.06f;

        private Tween _tween;

        public float Value => value;

        public void SetValue(float v, float duration = 0f)
        {
            v = Mathf.Clamp01(v);
            _tween?.Kill();
            if (duration <= 0f) { value = v; Apply(); return; }
            _tween = DOTween.To(() => value, x => { value = x; Apply(); }, v, duration)
                            .SetEase(Ease.OutCubic).SetLink(gameObject);
        }

        private void Apply()
        {
            if (fill == null) return;
            bool visible = value >= minVisible;
            if (fill.gameObject.activeSelf != visible) fill.gameObject.SetActive(visible);
            var max = fill.anchorMax;
            max.x = value;
            fill.anchorMax = max;
        }

        private void OnValidate() => Apply();
        private void OnDisable() => _tween?.Kill();
    }
}

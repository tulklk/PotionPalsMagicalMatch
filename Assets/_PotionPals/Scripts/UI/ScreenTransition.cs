using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Full-screen magic wipe (PotionPals/UI/MagicTransition). Owns exactly one runtime material instance,
    /// created in Awake and destroyed in OnDestroy (no leak). Blocks input while visible.
    /// </summary>
    [RequireComponent(typeof(Image))]
    [DisallowMultipleComponent]
    public sealed class ScreenTransition : MonoBehaviour
    {
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");

        private Image _image;
        private Material _material;
        private float _progress;
        private Tween _tween;

        public float Progress => _progress;
        public bool IsVisible => _image != null && _image.enabled;

        private void Awake()
        {
            _image = GetComponent<Image>();
            _material = new Material(_image.material) { name = "MagicTransition (runtime)", hideFlags = HideFlags.DontSave };
            _image.material = _material;
            Set(0f);
        }

        private void OnDestroy()
        {
            _tween?.Kill();
            if (_material != null) Destroy(_material);
        }

        private void Set(float p)
        {
            _progress = p;
            _material.SetFloat(ProgressId, p);
            var r = ((RectTransform)transform).rect;
            if (r.width > 0) _material.SetFloat(AspectId, r.height / r.width);
            bool visible = p > 0.001f;
            _image.enabled = visible;
            _image.raycastTarget = visible;
        }

        public Tween Cover(float duration)
        {
            _tween?.Kill();
            return _tween = DOTween.To(() => _progress, Set, 1f, duration).SetEase(Ease.InQuad).SetUpdate(true).SetLink(gameObject);
        }

        public Tween Reveal(float duration)
        {
            _tween?.Kill();
            return _tween = DOTween.To(() => _progress, Set, 0f, duration).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        }

        public void Clear() { _tween?.Kill(); Set(0f); }
    }
}

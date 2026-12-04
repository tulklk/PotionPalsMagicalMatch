using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Reusable looping idle animation for decor, mascot and glows. Starts on enable, fully killed on disable.
    /// Put it on a child "visual" object when the parent also has entrance animations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIIdleMotion : MonoBehaviour
    {
        public enum Motion { Bob, Sway, Breathe, SquashStretch, FloatUp, Twinkle, Pulse, Spin }

        [SerializeField] private Motion motion = Motion.Bob;
        [Tooltip("Pixels for Bob/FloatUp, degrees for Sway, scale delta for Breathe/Squash/Twinkle, alpha delta for Pulse.")]
        [SerializeField] private float amplitude = 10f;
        [SerializeField] private float duration = 1.6f;
        [SerializeField] private float startDelay;
        [SerializeField] private bool randomizePhase = true;

        private RectTransform _rt;
        private Graphic _graphic;
        private Vector2 _basePos;
        private Vector3 _baseScale;
        private Quaternion _baseRot;
        private float _baseAlpha;
        private bool _captured;
        private Tween _tween;

        private void Awake()
        {
            _rt = (RectTransform)transform;
            _graphic = GetComponent<Graphic>();
        }

        private void OnEnable()
        {
            if (!_captured)
            {
                _basePos = _rt.anchoredPosition;
                _baseScale = _rt.localScale;
                _baseRot = _rt.localRotation;
                _baseAlpha = _graphic != null ? _graphic.color.a : 1f;
                _captured = true;
            }
            float delay = startDelay + (randomizePhase ? Random.Range(0f, duration) : 0f);
            _tween = Build().SetDelay(delay).SetLink(gameObject);
        }

        private void OnDisable()
        {
            _tween?.Kill();
            _rt.DOKill();
            if (_graphic != null) _graphic.DOKill();
            if (!_captured) return;
            _rt.anchoredPosition = _basePos;
            _rt.localScale = _baseScale;
            _rt.localRotation = _baseRot;
            if (_graphic != null) { var c = _graphic.color; c.a = _baseAlpha; _graphic.color = c; }
        }

        private Tween Build()
        {
            switch (motion)
            {
                case Motion.Bob:
                    return _rt.DOAnchorPosY(_basePos.y + amplitude, duration * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
                case Motion.Sway:
                    _rt.localRotation = _baseRot * Quaternion.Euler(0, 0, -amplitude);
                    return _rt.DOLocalRotate(new Vector3(0, 0, amplitude), duration * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
                case Motion.Breathe:
                    return _rt.DOScale(_baseScale * (1f + amplitude), duration * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
                case Motion.SquashStretch:
                    return _rt.DOScale(new Vector3(_baseScale.x * (1f + amplitude), _baseScale.y * (1f - amplitude), 1f), duration * 0.5f)
                              .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
                case Motion.FloatUp:
                {
                    var s = DOTween.Sequence().SetLoops(-1, LoopType.Restart);
                    s.Append(_rt.DOAnchorPosY(_basePos.y + amplitude, duration).From(new Vector2(_basePos.x, _basePos.y)).SetEase(Ease.OutSine));
                    if (_graphic != null)
                    {
                        s.Join(_graphic.DOFade(_baseAlpha, duration * 0.3f).From(0f));
                        s.Insert(duration * 0.6f, _graphic.DOFade(0f, duration * 0.4f));
                    }
                    return s;
                }
                case Motion.Twinkle:
                {
                    var s = DOTween.Sequence().SetLoops(-1, LoopType.Yoyo);
                    s.Append(_rt.DOScale(_baseScale * (1f - amplitude), duration * 0.5f).SetEase(Ease.InOutSine));
                    if (_graphic != null) s.Join(_graphic.DOFade(_baseAlpha * 0.25f, duration * 0.5f).SetEase(Ease.InOutSine));
                    return s;
                }
                case Motion.Pulse:
                    return _graphic != null
                        ? _graphic.DOFade(Mathf.Clamp01(_baseAlpha - amplitude), duration * 0.5f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo)
                        : _rt.DOScale(_baseScale * 1.05f, duration * 0.5f).SetLoops(-1, LoopType.Yoyo);
                default: // Spin
                    return _rt.DOLocalRotate(new Vector3(0, 0, -360f), duration, RotateMode.FastBeyond360).SetEase(Ease.Linear).SetLoops(-1, LoopType.Restart);
            }
        }
    }
}

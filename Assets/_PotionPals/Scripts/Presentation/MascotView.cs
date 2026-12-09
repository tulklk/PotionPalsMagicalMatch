using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Wizard Cat acting: each mood swaps to its expression sprite (all share the same frame, so the Image rect never
    /// moves) and adds a light pose animation (breath, hop, shiver, droop). Pivot at the bottom (0.5, 0).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MascotView : MonoBehaviour
    {
        public enum Mood { Idle, Happy, Worried, Celebrate, Sad, Excited }

        [SerializeField] private RectTransform body;
        [SerializeField] private Image image;
        [Header("Expressions (same canvas size / anchor)")]
        [SerializeField] private Sprite idle;
        [SerializeField] private Sprite happy;
        [SerializeField] private Sprite excited;
        [SerializeField] private Sprite worried;
        [SerializeField] private Sprite sad;

        public Mood Current { get; private set; } = Mood.Idle;
        public Sprite CurrentSprite => image != null ? image.sprite : null;
        private Vector2 _basePos;
        private bool _captured;
        private Sequence _seq;
        private Tween _loop;

        private void Awake() => Capture();
        private void OnEnable() => SetMood(Mood.Idle);
        private void OnDisable() => KillAll();

        private void Capture()
        {
            if (_captured) return;
            _basePos = body.anchoredPosition;
            _captured = true;
        }

        private void KillAll()
        {
            _seq?.Kill(); _loop?.Kill();
            body.DOKill(); image.DOKill();
        }

        private void ResetPose()
        {
            KillAll();
            body.anchoredPosition = _basePos;
            body.localScale = Vector3.one;
            body.localRotation = Quaternion.identity;
            image.color = Color.white;
        }

        private void Face(Sprite s) { if (s != null) image.sprite = s; }

        public void SetMood(Mood mood)
        {
            Capture();
            ResetPose();
            Current = mood;
            switch (mood)
            {
                case Mood.Idle:
                    Face(idle);
                    StartBreathing(2f, 0.025f);
                    break;
                case Mood.Happy:
                    Face(happy);
                    _seq = DOTween.Sequence().SetLink(gameObject)
                        .Append(body.DOScale(new Vector3(1.08f, 0.9f, 1f), 0.08f))                        // anticipation
                        .Append(body.DOJumpAnchorPos(_basePos, 34f, 1, 0.4f))
                        .Join(body.DOScale(new Vector3(0.95f, 1.06f, 1f), 0.16f))                          // stretch in the air
                        .Append(body.DOScale(new Vector3(1.06f, 0.94f, 1f), 0.07f))                        // land squash
                        .Append(body.DOScale(Vector3.one, 0.22f).SetEase(Ease.OutBack))
                        .AppendInterval(0.35f)
                        .OnComplete(() => SetMood(Mood.Idle));
                    break;
                case Mood.Excited:
                    Face(excited);
                    _seq = DOTween.Sequence().SetLink(gameObject)
                        .Append(body.DOPunchScale(new Vector3(0.12f, 0.12f, 0f), 0.45f, 6, 0.6f))
                        .OnComplete(() => StartBreathing(1.1f, 0.04f));
                    break;
                case Mood.Worried:
                    Face(worried);
                    body.localRotation = Quaternion.Euler(0, 0, -4f);
                    _loop = body.DOShakeAnchorPos(0.7f, new Vector2(3f, 1f), 20, 90f, false, false)
                                .SetLoops(-1, LoopType.Restart).SetLink(gameObject);
                    break;
                case Mood.Celebrate:
                    Face(excited);
                    _seq = DOTween.Sequence().SetLink(gameObject)
                        .Append(body.DOJumpAnchorPos(_basePos, 56f, 3, 1.2f))
                        .Join(body.DOPunchRotation(new Vector3(0, 0, 12f), 1.2f, 6, 0.5f))
                        .Join(body.DOPunchScale(new Vector3(0.14f, 0.14f, 0f), 1.2f, 5, 0.6f))
                        .OnComplete(() => StartBreathing(0.9f, 0.04f));
                    break;
                case Mood.Sad:
                    Face(sad);
                    _seq = DOTween.Sequence().SetLink(gameObject)
                        .Append(body.DOScale(new Vector3(1.03f, 0.94f, 1f), 0.5f).SetEase(Ease.OutQuad))
                        .Join(body.DOLocalRotate(new Vector3(0, 0, 5f), 0.5f));
                    break;
            }
        }

        /// <summary>Tense beat on top of the current mood (tray at 6/7): a quick squeeze + stronger tremble.</summary>
        public void Shiver()
        {
            body.DOKill(true);
            _loop?.Kill();
            body.localRotation = Quaternion.Euler(0, 0, -6f);
            _seq = DOTween.Sequence().SetLink(gameObject)
                .Append(body.DOScale(new Vector3(1.06f, 0.92f, 1f), 0.1f))
                .Append(body.DOScale(Vector3.one, 0.25f).SetEase(Ease.OutBack))
                .OnComplete(() => _loop = body.DOShakeAnchorPos(0.5f, new Vector2(5f, 1.5f), 24, 90f, false, false)
                                              .SetLoops(-1, LoopType.Restart).SetLink(gameObject));
        }

        private void StartBreathing(float period, float amount)
        {
            _loop?.Kill();
            body.localScale = Vector3.one;
            _loop = body.DOScale(new Vector3(1f - amount * 0.4f, 1f + amount, 1f), period * 0.5f)
                        .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
        }
    }
}

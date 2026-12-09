using DG.Tweening;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// Premium card idle: a soft light sweeps across the card every few seconds (inside a RectMask2D, behind price and amounts).
    /// One tween per card, alive only while the card's page is shown; killed on disable / destroy.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopCardShine : MonoBehaviour
    {
        [SerializeField] private RectTransform shine;
        [SerializeField] private float travel = 760f;
        [SerializeField] private float duration = 0.9f;
        [SerializeField] private float interval = 4.2f;

        private Sequence _loop;

        private void OnEnable()
        {
            if (shine == null) return;
            _loop?.Kill();
            shine.anchoredPosition = new Vector2(-travel, 0f);
            _loop = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .AppendInterval(0.4f + Mathf.Abs(GetInstanceID() % 97) / 97f * interval) // cards never sweep in sync (no global Random state)
                .Append(shine.DOAnchorPosX(travel, duration).SetEase(Ease.InOutSine))
                .AppendCallback(() => shine.anchoredPosition = new Vector2(-travel, 0f))
                .AppendInterval(interval)
                .SetLoops(-1);
        }

        private void OnDisable() { _loop?.Kill(); _loop = null; }
    }
}

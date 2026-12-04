using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Tactile press feedback: squash the button body on press, spring back with overshoot on release.
    /// Animates a child "Body" so the root stays free for entrance / idle animations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private RectTransform body;
        [SerializeField] private float pressScale = 0.92f;
        [SerializeField] private float pressDuration = 0.08f;
        [SerializeField] private float releaseDuration = 0.18f;

        private Selectable _selectable;
        private bool _pressed;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
            if (body == null) body = (RectTransform)transform;
        }

        private bool Interactable => _selectable == null || _selectable.IsInteractable();

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!Interactable) return;
            _pressed = true;
            body.DOKill();
            body.DOScale(pressScale, pressDuration).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_pressed) return;
            _pressed = false;
            body.DOKill();
            body.DOScale(1f, releaseDuration).SetEase(Ease.OutBack, 3f).SetUpdate(true).SetLink(gameObject);
        }

        private void OnDisable()
        {
            _pressed = false;
            if (body == null) return;
            body.DOKill();
            body.localScale = Vector3.one;
        }
    }
}

using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Base popup: dimmer fade + panel pop (rise + overshoot) + staggered content. Unscaled time, works while paused.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class UIPopup : MonoBehaviour
    {
        [SerializeField] private Graphic dimmer;
        [SerializeField] private RectTransform panel;
        [SerializeField] private Button closeButton;
        [Tooltip("Children of this transform pop in one after another (optional).")]
        [SerializeField] private RectTransform content;
        [SerializeField] private float inDuration = 0.28f;
        [SerializeField] private float outDuration = 0.18f;
        [SerializeField] private float stagger = 0.045f;
        [Tooltip("Panel scale at the start of the open pop (OutBack overshoots to ~1.03 before settling at 1).")]
        [SerializeField] private float startScale = 0.88f;

        public event Action Showing;
        public event Action Opened;
        public event Action Hiding;
        public event Action Closed;
        public bool IsOpen { get; private set; }
        public RectTransform Panel => panel;

        private CanvasGroup _group;
        private float _dimmerAlpha = 1f;
        private Sequence _seq;

        private void Awake()
        {
            if (_group != null) return;
            _group = GetComponent<CanvasGroup>();
            if (dimmer != null) _dimmerAlpha = dimmer.color.a;
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
        }

        public void Show()
        {
            gameObject.SetActive(true); // runs Awake on first activation
            Awake();
            IsOpen = true;
            _seq?.Kill();
            _group.blocksRaycasts = true;
            _group.interactable = true;
            _group.alpha = 1f;
            if (dimmer != null) dimmer.color = WithAlpha(dimmer.color, 0f);
            panel.localScale = Vector3.one * startScale;
            var basePos = panel.anchoredPosition;
            panel.anchoredPosition = basePos + new Vector2(0f, -60f);
            Showing?.Invoke();

            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            if (dimmer != null) _seq.Join(dimmer.DOFade(_dimmerAlpha, inDuration * 0.7f));
            _seq.Join(panel.DOScale(1f, inDuration).SetEase(Ease.OutBack, 1.7f));
            _seq.Join(panel.DOAnchorPos(basePos, inDuration).SetEase(Ease.OutCubic));
            if (content != null)
            {
                for (int i = 0; i < content.childCount; i++)
                {
                    var child = content.GetChild(i) as RectTransform;
                    if (child == null || !child.gameObject.activeSelf) continue;
                    child.localScale = Vector3.one * 0.85f;
                    _seq.Insert(inDuration * 0.45f + i * stagger, child.DOScale(1f, inDuration).SetEase(Ease.OutBack, 2f));
                }
            }
            _seq.OnComplete(() => Opened?.Invoke());
        }

        public void Hide()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _seq?.Kill(true);
            _group.interactable = false;
            Hiding?.Invoke();
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Join(panel.DOScale(0.86f, outDuration).SetEase(Ease.InBack, 1.4f))
                .Join(_group.DOFade(0f, outDuration))
                .OnComplete(() =>
                {
                    _group.blocksRaycasts = false;
                    panel.localScale = Vector3.one;
                    gameObject.SetActive(false);
                    Closed?.Invoke();
                });
        }

        /// <summary>Recolours the full-screen dimmer (its alpha becomes the shown opacity).</summary>
        public void SetDimmerColor(Color c)
        {
            if (dimmer == null) return;
            Awake();
            _dimmerAlpha = c.a;
            dimmer.color = IsOpen ? c : WithAlpha(c, dimmer.color.a);
        }

        private static Color WithAlpha(Color c, float a) { c.a = a; return c; }
    }
}

using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// Tutorial_Hand: glides in, finger presses (scale) with a tap ripple, lifts, pauses, repeats — cycling through the
    /// targets. The root follows the current target's world centre every frame (board ↔ overlay conversion through
    /// world space, never a hard-coded anchoredPosition). The sprite pivot sits on the fingertip.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialHandAnimator : MonoBehaviour
    {
        [SerializeField] private RectTransform root;
        [SerializeField] private RectTransform hand;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform ripple;
        [SerializeField] private Image rippleImage;
        [SerializeField] private Vector2 approachOffset = new Vector2(90f, -110f);
        [SerializeField] private float pauseBetweenTaps = 0.55f;
        [Tooltip("Tap outline for board / tray tiles: T_TileOutline_Glow, derived from the tile's own silhouette on the same canvas, " +
                 "so at the tile rect's size it lies exactly on the tile's edge (corners and thick bottom included).")]
        [SerializeField] private Sprite tileRippleSprite;
        [SerializeField] private float tileRippleScale = 1f; // the outline sprite shares the tile's canvas: same rect = same shape
        [Tooltip("How much the tile outline swells on each tap (1 = none).")]
        [SerializeField] private float tileRipplePulse = 1.04f;

        public bool Visible { get; private set; }
        public RectTransform CurrentTarget => _targets.Count > 0 ? _targets[_index % _targets.Count] : null;
        public int Taps { get; private set; }

        private readonly List<RectTransform> _targets = new List<RectTransform>();
        private int _index;
        private Sequence _loop;

        private Sprite _ringSprite;
        private Vector2 _ringSize;
        private void Awake() { group.alpha = 0f; _ringSprite = rippleImage.sprite; _ringSize = ripple.sizeDelta; }

        /// <summary>Tile target → tile-shaped outline that hugs the tile and swells a little; anything else → round ring.</summary>
        private bool ConfigureRipple()
        {
            var t = CurrentTarget;
            bool tile = tileRippleSprite != null && t != null && t.GetComponent<PotionPals.Presentation.TileView>() != null;
            if (_ringSprite == null) { _ringSprite = rippleImage.sprite; _ringSize = ripple.sizeDelta; }
            rippleImage.sprite = tile ? tileRippleSprite : _ringSprite;
            rippleImage.preserveAspect = !tile;
            rippleImage.type = Image.Type.Simple;
            if (tile)
            {
                float k = ripple.parent != null ? t.lossyScale.x / Mathf.Max(1e-5f, ripple.parent.lossyScale.x) : 1f;
                ripple.sizeDelta = t.rect.size * k * tileRippleScale;
            }
            else ripple.sizeDelta = _ringSize;
            return tile;
        }
        private void OnDisable() { _loop?.Kill(); }

        public void Point(IList<RectTransform> targets)
        {
            _targets.Clear();
            if (targets != null) foreach (var t in targets) if (t != null) _targets.Add(t);
            if (_targets.Count == 0) { Hide(); return; }
            _index = 0;
            Visible = true;
            gameObject.SetActive(true);
            LateUpdate();
            Restart();
        }

        public void SetTargets(IList<RectTransform> targets)
        {
            _targets.Clear();
            if (targets != null) foreach (var t in targets) if (t != null) _targets.Add(t);
            if (_targets.Count == 0) Hide();
        }

        public void Hide()
        {
            Visible = false;
            _loop?.Kill();
            group.DOKill();
            if (gameObject.activeInHierarchy) group.DOFade(0f, 0.15f).SetLink(gameObject); else group.alpha = 0f;
        }

        private void Restart()
        {
            _loop?.Kill();
            hand.anchoredPosition = approachOffset;
            hand.localScale = Vector3.one;
            bool tileRipple = ConfigureRipple();
            ripple.localScale = Vector3.one * (tileRipple ? 1f : 0.3f);
            rippleImage.color = new Color(rippleImage.color.r, rippleImage.color.g, rippleImage.color.b, 0f);
            group.alpha = 0f;
            _loop = DOTween.Sequence().SetLink(gameObject)
                .Append(group.DOFade(1f, 0.2f))
                .Join(hand.DOAnchorPos(Vector2.zero, 0.42f).SetEase(Ease.OutCubic))
                .Append(hand.DOScale(0.84f, 0.12f).SetEase(Ease.OutQuad))                          // press
                .Join(ripple.DOScale(tileRipple ? tileRipplePulse : 1.5f, 0.5f).From(tileRipple ? 1f : 0.3f).SetEase(Ease.OutCubic))
                .Join(rippleImage.DOFade(0f, 0.5f).From(0.9f))
                .Insert(0.54f, hand.DOScale(1f, 0.18f).SetEase(Ease.OutBack, 2f))                    // release
                .AppendInterval(0.35f)
                .Append(group.DOFade(0f, 0.2f))
                .AppendInterval(pauseBetweenTaps)
                .OnComplete(() =>
                {
                    Taps++;
                    if (!Visible) return;
                    _index = _targets.Count > 0 ? (_index + 1) % _targets.Count : 0;
                    Restart();
                });
        }

        private void LateUpdate()
        {
            if (!Visible) return;
            var t = CurrentTarget;
            if (t == null) return;
            var c = t.TransformPoint(t.rect.center);
            root.position = new Vector3(c.x, c.y, root.position.z);
        }
    }
}

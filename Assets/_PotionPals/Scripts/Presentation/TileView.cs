using System;
using DG.Tweening;
using PotionPals.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Visual of one tile (PF_Tile). Pure presentation: it never decides whether it can be picked —
    /// it reports clicks and the GameFlowController asks the GameSession.
    /// Hierarchy: Body{Base, Highlight, Icon, BlockedOverlay}, FXAnchor (Phase 3 VFX parent). The shadow slot is optional (unused).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TileView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private TileDefinition definition;
        [SerializeField] private RectTransform body;
        [SerializeField] private Image baseImage;
        [SerializeField] private Image icon;
        [SerializeField] private Image shadow;
        [SerializeField] private Image blockedOverlay;
        [SerializeField] private Image highlight;
        [SerializeField] private RectTransform fxAnchor;
        [SerializeField, Range(0f, 1f)] private float blockedAlpha = 1f; // overlay = Tile_Base_Blocked (full art swap)
        [Tooltip("Icon tint while covered: dimmed but still recognisable.")]
        [SerializeField] private Color blockedIconTint = new Color(0.66f, 0.62f, 0.72f, 1f);
        [Tooltip("Blocked: opaque Tile_Base tinted ~30 % darker (slightly purple) instead of the glassy blocked art.")]
        [SerializeField] private Color blockedBaseTint = new Color(0.7f, 0.64f, 0.76f, 1f);
        [SerializeField] private bool useBlockedArt;
        [Tooltip("Base, Icon and Shadow share one dissolve material; amount travels in vertex data.")]
        [SerializeField] private PotionPals.VFX.UIDissolveEffect[] dissolveTargets = new PotionPals.VFX.UIDissolveEffect[0];

        private float _dissolve;

        /// <summary>0 = intact, 1 = dissolved. Drives every UIDissolveEffect of the tile (shared material, no instances).</summary>
        public float Dissolve
        {
            get => _dissolve;
            set { _dissolve = value; foreach (var d in dissolveTargets) if (d != null) d.Amount = value; }
        }

        public void SetDissolveEdge(Color hdr)
        {
            foreach (var d in dissolveTargets) if (d != null) d.SetEdge(hdr);
        }

        public Tween DissolveOut(float duration, Color edge)
        {
            SetDissolveEdge(edge);
            return DOTween.To(() => Dissolve, x => Dissolve = x, 1f, duration).SetEase(Ease.InQuad).SetTarget(this).SetLink(gameObject);
        }

        /// <summary>Freed from the layer above: overlay lifts and the tile gives a small happy bounce.</summary>
        public void PlayUnlock(float duration)
        {
            SetBlocked(false, duration);
            body.DOKill(true);
            body.DOPunchScale(Vector3.one * 0.1f, duration * 2f, 5, 0.6f).SetLink(gameObject);
        }

        public event Action<TileView> Clicked;

        public TileDefinition Definition => definition;
        public int TileId { get; private set; } = -1;
        public bool IsBlocked { get; private set; }
        public RectTransform Body => body;
        public RectTransform FXAnchor => fxAnchor;
        public Image Shadow => shadow;

        [Tooltip("Glowing crack lines (T_TileCracks) shown just before the tile shatters.")]
        [SerializeField] private Image crack;

        public Image BaseImage => baseImage;
        public Sprite BaseSprite => baseImage != null ? baseImage.sprite : null;
        public Sprite IconSprite => definition != null ? definition.icon : null;

        /// <summary>Match crack: the fissures flash in (golden glow) — the shatter follows.</summary>
        public Tween ShowCrack(float duration)
        {
            if (crack == null) return DOTween.Sequence();
            crack.DOKill();
            crack.enabled = true;
            var c = crack.color; c.a = 0f; crack.color = c;
            crack.rectTransform.localRotation = Quaternion.Euler(0, 0, UnityEngine.Random.Range(0, 4) * 90f); // vary the pattern
            return crack.DOFade(1f, duration).SetEase(Ease.OutQuad).SetLink(gameObject);
        }

        private float _shadowAlpha = -1f;

        private void Awake() { if (shadow != null) _shadowAlpha = shadow.color.a; }

        /// <summary>Undo: back on the board → full shadow, clickable, no tray highlight.</summary>
        public void RestoreBoardLook()
        {
            KillTweens();
            SetHighlighted(false);
            SetInteractable(true);
            if (shadow != null && _shadowAlpha >= 0f) { var c = shadow.color; c.a = _shadowAlpha; shadow.color = c; }
        }

        /// <summary>Shuffle: swap the ingredient at the midpoint of a squash so the change reads as magic, not a pop.</summary>
        public Sequence PlayRetype(TileDefinition def, float duration, float delay)
        {
            body.DOKill(true);
            return DOTween.Sequence().SetLink(gameObject).SetTarget(this)
                .AppendInterval(delay)
                .Append(body.DOScale(new Vector3(0.55f, 0.55f, 1f), duration * 0.45f).SetEase(Ease.InBack))
                .Join(body.DOLocalRotate(new Vector3(0, 0, 180f), duration * 0.45f, RotateMode.FastBeyond360).SetEase(Ease.InQuad))
                .AppendCallback(() => SetDefinition(def))
                .Append(body.DOScale(Vector3.one, duration * 0.55f).SetEase(Ease.OutBack, 2f))
                .Join(body.DOLocalRotate(new Vector3(0, 0, 360f), duration * 0.55f, RotateMode.FastBeyond360).SetEase(Ease.OutQuad))
                .AppendCallback(() => body.localRotation = Quaternion.identity);
        }

        /// <summary>
        /// Magical Wind Shuffle: when the wind front reaches this tile it lifts a little and tilts (anticipation), turns edge-on
        /// (scale X → 0, Y kept), swaps to the precomputed ingredient while edge-on (never visible as a pop), turns back
        /// (never mirrored), then settles with a small overshoot. Only the tile's own body moves: layer / sorting / place untouched.
        /// </summary>
        /// <param name="lift">Anticipation lift in the body's local units.</param>
        /// <param name="flip">Anticipation + flip out + flip in, seconds.</param>
        /// <param name="onFlipped">Raised when the new face is fully shown (sparkle).</param>
        public Sequence PlayWindFlip(TileDefinition def, float delay, float flip, float lift, float tilt, float settle, float overshoot, Action onFlipped = null)
        {
            body.DOKill(true);
            var home = body.anchoredPosition;
            float up = flip * 0.22f, half = flip * 0.39f;
            return DOTween.Sequence().SetLink(gameObject).SetTarget(this)
                .AppendInterval(delay)
                // A – anticipation: lift, grow a hair, lean into the wind
                .Append(body.DOAnchorPos(home + new Vector2(0f, lift), up).SetEase(Ease.OutQuad))
                .Join(body.DOScale(new Vector3(1.04f, 1.04f, 1f), up).SetEase(Ease.OutQuad))
                .Join(body.DOLocalRotate(new Vector3(0f, 0f, -tilt), up).SetEase(Ease.OutQuad))
                // B – flip out: edge-on
                .Append(body.DOScaleX(0.02f, half).SetEase(Ease.InSine))
                // C – the precomputed ingredient appears while the tile is edge-on
                .AppendCallback(() => SetDefinition(def))
                // D – flip in: the new face, right way round
                .Append(body.DOScaleX(1.04f, half).SetEase(Ease.OutSine))
                .Join(body.DOLocalRotate(Vector3.zero, half).SetEase(Ease.OutQuad))
                .AppendCallback(() => onFlipped?.Invoke())
                // E – settle: back down with a small overshoot
                .Append(body.DOAnchorPos(home, settle).SetEase(Ease.OutBack, 2f))
                .Join(body.DOScale(new Vector3(overshoot, overshoot, 1f), settle * 0.5f).SetEase(Ease.OutQuad))
                .Append(body.DOScale(Vector3.one, settle * 0.5f).SetEase(Ease.InOutSine))
                .AppendCallback(() => { body.anchoredPosition = home; body.localScale = Vector3.one; body.localRotation = Quaternion.identity; });
        }

        public void Bind(int tileId, TileDefinition def)
        {
            TileId = tileId;
            SetDefinition(def);
            name = "Tile_" + tileId.ToString("00") + "_" + (def != null ? def.id : "none");
        }

        public void SetDefinition(TileDefinition def)
        {
            definition = def;
            if (icon == null) return;
            icon.sprite = def != null ? def.icon : null;
            icon.enabled = icon.sprite != null;
        }

        /// <summary>Blocked tiles (covered by an upper-layer tile) get a dark overlay; animated when it changes.</summary>
        public void SetBlocked(bool blocked, float duration = 0f)
        {
            IsBlocked = blocked;
            // solid look: blocked tiles keep the opaque Tile_Base (alpha 100 %) with a gentle dark tint; the glassy
            // Tile_Base_Blocked overlay read as transparent, so it is only used when explicitly enabled
            float a = blocked && useBlockedArt ? blockedAlpha : 0f;
            var tint = blocked ? blockedIconTint : Color.white;
            var baseTint = blocked ? blockedBaseTint : Color.white;
            if (blockedOverlay != null) blockedOverlay.DOKill();
            if (icon != null) icon.DOKill();
            if (baseImage != null) baseImage.DOKill();
            if (duration <= 0f)
            {
                if (blockedOverlay != null) { var c = blockedOverlay.color; c.a = a; blockedOverlay.color = c; }
                if (icon != null) icon.color = tint;
                if (baseImage != null) baseImage.color = baseTint;
            }
            else
            {
                if (blockedOverlay != null) blockedOverlay.DOFade(a, duration).SetLink(gameObject);
                if (icon != null) icon.DOColor(tint, duration).SetLink(gameObject);
                if (baseImage != null) baseImage.DOColor(baseTint, duration).SetLink(gameObject);
            }
        }

        /// <summary>Phase 1 API kept for compatibility.</summary>
        public void SetCovered(bool covered) => SetBlocked(covered);

        public void SetHighlighted(bool on)
        {
            if (highlight != null) highlight.enabled = on;
        }

        public void SetInteractable(bool on)
        {
            if (baseImage != null) baseImage.raycastTarget = on;
        }

        public void PlayBlockedFeedback(float duration)
        {
            body.DOKill(true);
            body.DOShakeAnchorPos(duration, new Vector2(10f, 0f), 18, 0f, false, true).SetLink(gameObject);
        }

        public Tween PlayPop()
        {
            body.DOKill(true);
            return body.DOPunchScale(Vector3.one * 0.15f, 0.3f, 6, 0.6f).SetLink(gameObject);
        }

        /// <summary>Stops every tween on this tile (used on Replay / Home so no stale callback survives).</summary>
        public void KillTweens()
        {
            transform.DOKill();
            DOTween.Kill(this);
            if (body != null) { body.DOKill(); body.localScale = Vector3.one; body.anchoredPosition = Vector2.zero; body.localRotation = Quaternion.identity; }
            if (blockedOverlay != null) blockedOverlay.DOKill();
            if (shadow != null) shadow.DOKill();
            if (crack != null) { crack.DOKill(); crack.enabled = false; }
            Dissolve = 0f;
        }

        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke(this);

        private void OnValidate()
        {
            if (definition != null && icon != null && icon.sprite != definition.icon) SetDefinition(definition);
        }

        private void OnDestroy() => Clicked = null;
    }
}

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
    /// Hierarchy: Shadow, Body{Base, Highlight, Icon, BlockedOverlay}, FXAnchor (Phase 3 VFX parent).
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
        [SerializeField] private Color blockedIconTint = new Color(0.7f, 0.66f, 0.78f, 1f);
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
            if (blockedOverlay == null) return;
            blockedOverlay.DOKill();
            float a = blocked ? blockedAlpha : 0f;
            var tint = blocked ? blockedIconTint : Color.white;
            if (icon != null) icon.DOKill();
            if (duration <= 0f)
            {
                var c = blockedOverlay.color; c.a = a; blockedOverlay.color = c;
                if (icon != null) icon.color = tint;
            }
            else
            {
                blockedOverlay.DOFade(a, duration).SetLink(gameObject);
                if (icon != null) icon.DOColor(tint, duration).SetLink(gameObject);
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

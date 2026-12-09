using DG.Tweening;
using PotionPals.VFX;
using TMPro;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// PF_ComboFeedback: "NICE! / GREAT! / AMAZING! / MAGICAL!" + "COMBO ×N", just below the tray (never over the narrator,
    /// boosters or settings). One reused instance: a new combo replaces the running one. Tier look comes from the shared
    /// Baloo 2 ExtraBold presets in the ComboProfile (vertex colour = face, material = outline) – no material instances.
    /// Pop 0.65 → punch → settle 1, float up, fade: ≈ 0.8 s.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ComboTextView : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private TextMeshProUGUI countLabel;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private float floatDistance = 36f;

        public string LastText { get; private set; }
        public string LastCountText { get; private set; }
        public int LastTier { get; private set; }
        public bool Visible => group != null && group.alpha > 0.01f;

        private Sequence _seq;
        private Vector2 _home;
        private bool _captured;

        private void Awake() { Capture(); if (group != null) group.alpha = 0f; }
        private void OnDisable() { _seq?.Kill(); if (group != null) group.alpha = 0f; }

        private void Capture()
        {
            if (_captured) return;
            _home = ((RectTransform)transform).anchoredPosition;
            _captured = true;
        }

        public void HideImmediate()
        {
            _seq?.Kill();
            if (group != null) group.alpha = 0f;
        }

        public void Show(int tier, string text, int combo = 0, ComboProfile.Tier look = null)
        {
            if (tier <= 0) return;
            Capture();
            LastTier = tier;
            LastText = text;
            label.text = text;
            if (look != null)
            {
                label.color = look.face;
                if (look.textMaterial != null) label.fontSharedMaterial = look.textMaterial;
            }
            if (countLabel != null)
            {
                countLabel.gameObject.SetActive(combo > 1);
                LastCountText = "COMBO ×" + combo;
                countLabel.text = LastCountText;
                if (look != null) countLabel.color = Color.Lerp(look.face, Color.white, 0.35f);
            }
            var rt = (RectTransform)transform;
            _seq?.Kill();
            rt.anchoredPosition = _home;
            rt.localScale = Vector3.one * 0.65f;
            rt.localRotation = Quaternion.Euler(0, 0, -5f);
            group.alpha = 0f;
            float punch = look != null ? look.textPunch : 1.15f;
            float hold = 0.22f + 0.05f * tier;
            _seq = DOTween.Sequence().SetLink(gameObject)
                .Append(group.DOFade(1f, 0.08f))
                .Join(rt.DOScale(punch, 0.2f).SetEase(Ease.OutBack, 2.6f))
                .Join(rt.DOLocalRotate(Vector3.zero, 0.2f).SetEase(Ease.OutBack))
                .Append(rt.DOScale(1f, 0.12f).SetEase(Ease.OutQuad))
                .Insert(0.1f, rt.DOAnchorPosY(_home.y + floatDistance, 0.32f + hold + 0.22f).SetEase(Ease.OutSine))
                .AppendInterval(hold)
                .Append(group.DOFade(0f, 0.22f));
        }
    }
}

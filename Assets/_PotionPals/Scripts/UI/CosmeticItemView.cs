using System;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// One collection card: static portrait (the grid never animates, the big preview does), rarity border + gem, animated
    /// star, NEW badge and a status bar under the art — Owned (purple ✓), Equipped (green ✓) or Purchasable (lock + coin +
    /// price). "Selected" (being previewed) is a separate gold glow, never confused with "Equipped". Unowned art stays visible.
    /// </summary>
    public sealed class CosmeticItemView : MonoBehaviour
    {
        public enum CardState { Owned, Equipped, Purchasable }

        [SerializeField] private Button button;
        [SerializeField] private RectTransform body;
        [SerializeField] private Image border;
        [SerializeField] private Image rarityGem;
        [SerializeField] private ProfileAvatarWidget preview;
        [SerializeField] private GameObject selected;
        [SerializeField] private GameObject animatedTag;
        [SerializeField] private GameObject newBadge;
        [Header("Status bar")]
        [SerializeField] private Image statusBar;
        [SerializeField] private Image statusIcon;
        [SerializeField] private GameObject statusCoin;
        [SerializeField] private TextMeshProUGUI statusLabel;
        [SerializeField] private RectTransform statusLabelRect;
        [SerializeField] private Sprite checkSprite, lockSprite;

        public CosmeticDefinition Item { get; private set; }
        public CardState State { get; private set; }
        public bool IsSelected => selected != null && selected.activeSelf;
        public bool LockVisible => State == CardState.Purchasable;
        public bool EquippedVisible => State == CardState.Equipped;
        public bool NewVisible => newBadge != null && newBadge.activeSelf;
        public string StatusText => statusLabel != null ? statusLabel.text : "";
        public Button Button => button;

        public event Action<CosmeticItemView> Clicked;
        Tween _sel;

        void Awake() { if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this)); }
        void OnDisable() { _sel?.Kill(); if (body != null) body.localScale = Vector3.one; }

        public void Bind(CosmeticDefinition d, CosmeticDefinition partner)
        {
            Item = d;
            gameObject.name = "Card_" + d.id;
            if (preview != null)
            {
                if (d.type == CosmeticType.Avatar) preview.Show(d, null); // an avatar card shows the avatar alone
                else preview.Show(null, d);                                 // a frame card shows the frame alone
            }
            var rc = ProfileStyle.RarityColor(d.rarity);
            if (border != null) border.color = rc;
            if (rarityGem != null) rarityGem.color = rc;
            if (animatedTag != null) animatedTag.SetActive(d.animation != null && d.animation.animated);
        }

        public void SetState(bool owned, bool equipped, bool affordable, bool isNew)
        {
            State = !owned ? CardState.Purchasable : equipped ? CardState.Equipped : CardState.Owned;
            if (newBadge != null) newBadge.SetActive(owned && isNew);
            if (statusBar != null) statusBar.color = State switch
            {
                CardState.Equipped => ProfileStyle.Green,
                CardState.Owned => ProfileStyle.Secondary,
                _ => ProfileStyle.Dark,
            };
            if (statusIcon != null)
            {
                statusIcon.sprite = State == CardState.Purchasable ? lockSprite : checkSprite;
                statusIcon.color = State == CardState.Owned ? ProfileStyle.Lavender : Color.white;
                statusIcon.rectTransform.anchoredPosition = new Vector2(State == CardState.Purchasable ? 30f : 34f, 1f);
            }
            if (statusCoin != null) statusCoin.SetActive(State == CardState.Purchasable);
            if (statusLabel != null && Item != null)
            {
                statusLabel.text = State switch
                {
                    CardState.Equipped => Loc.T("profile_equipped"),
                    CardState.Owned => Loc.T("profile_owned"),
                    _ => ShopFormat.Group(Item.coinPrice),
                };
                statusLabel.color = State == CardState.Purchasable && !affordable ? new Color(1f, 0.66f, 0.66f) : ProfileStyle.Cream;
            }
            if (statusLabelRect != null) statusLabelRect.offsetMin = new Vector2(State == CardState.Purchasable ? 96f : 60f, statusLabelRect.offsetMin.y);
        }

        public void SetSelected(bool on, bool animate)
        {
            if (selected != null) selected.SetActive(on);
            if (body == null) return;
            _sel?.Kill();
            var target = Vector3.one * (on ? 1.04f : 1f);
            if (animate) _sel = body.DOScale(target, 0.18f).SetEase(on ? Ease.OutBack : Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
            else body.localScale = target;
        }
    }

    /// <summary>Profile palette + rarity colours / keys in one place (UI only). Rarity hues are far apart so they read on a phone.</summary>
    public static class ProfileStyle
    {
        public static readonly Color Dark = Hex(0x21143D), Panel = Hex(0x38205F), Secondary = Hex(0x4B3075), Lavender = Hex(0xC5A2F2),
                                     Gold = Hex(0xF4C65C), Cream = Hex(0xFFF1D5), Green = Hex(0x2FA866), Red = Hex(0xE65C69);

        public static Color RarityColor(CosmeticRarity r) => r switch
        {
            CosmeticRarity.Common => Hex(0xB8BDC9),     // silver grey
            CosmeticRarity.Uncommon => Hex(0x3FD178),   // green
            CosmeticRarity.Rare => Hex(0x3C9BFF),       // blue
            CosmeticRarity.Epic => Hex(0xB65CFF),       // bright purple
            CosmeticRarity.Legendary => Hex(0xFFA62B),  // orange gold
            _ => Hex(0xFF3D7F),                         // Mythic: pink red
        };

        public static string RarityKey(CosmeticRarity r) => "rarity_" + r.ToString().ToLowerInvariant();

        /// <summary>Readable text colour on a badge: deep purple on light hues (silver, green, gold), cream on dark ones.</summary>
        public static Color TextOn(Color bg) => 0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b > 0.55f ? Dark : Cream;

        static Color Hex(int v) => new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
    }
}

using System;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Cosmetic purchase confirmation: preview, name, rarity, price and balance. Coins are only spent after Buy (the panel
    /// calls <see cref="ProfileService.Purchase"/>). Without enough coins the same popup explains the gap and offers the Shop.
    /// The buttons lock after the first tap (no double purchase).
    /// </summary>
    public sealed class CosmeticPurchasePopup : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private ProfileAvatarWidget preview;
        [SerializeField] private TextMeshProUGUI itemName;
        [SerializeField] private Image rarityPill;
        [SerializeField] private TextMeshProUGUI rarityLabel;
        [SerializeField] private TextMeshProUGUI price;
        [SerializeField] private TextMeshProUGUI balance;
        [SerializeField] private TextMeshProUGUI message;
        [SerializeField] private Button buyButton;
        [SerializeField] private TextMeshProUGUI buyLabel;
        [SerializeField] private Button getCoinsButton;
        [SerializeField] private Button cancelButton;

        Action _confirm, _getCoins;
        bool _locked;

        public bool IsOpen => popup != null && popup.IsOpen;
        public bool InsufficientMode => getCoinsButton != null && getCoinsButton.gameObject.activeSelf;
        public CosmeticDefinition Item { get; private set; }

        void Awake()
        {
            if (buyButton != null) buyButton.onClick.AddListener(() => Fire(ref _confirm));
            if (getCoinsButton != null) getCoinsButton.onClick.AddListener(() => Fire(ref _getCoins));
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        }

        void Fire(ref Action a)
        {
            if (_locked || !IsOpen) return;
            _locked = true;
            var cb = a; a = null;
            Close();
            cb?.Invoke();
        }

        public void Open(CosmeticDefinition d, CosmeticDefinition partner, int coins, Action confirm, Action getCoins)
        {
            if (d == null || popup == null) return;
            Item = d; _confirm = confirm; _getCoins = getCoins; _locked = false;
            bool afford = coins >= d.coinPrice;
            popup.Show();
            if (preview != null)
            {
                if (d.type == CosmeticType.Avatar) preview.Show(d, partner);
                else preview.Show(partner, d);
            }
            if (itemName != null) itemName.text = Loc.T(d.nameKey);
            var rc = ProfileStyle.RarityColor(d.rarity);
            if (rarityPill != null) rarityPill.color = rc;
            if (rarityLabel != null) { rarityLabel.text = Loc.T(ProfileStyle.RarityKey(d.rarity)); rarityLabel.color = ProfileStyle.TextOn(rc); }
            if (price != null) price.text = ShopFormat.Group(d.coinPrice);
            if (balance != null)
            {
                balance.text = Loc.T("profile_balance", ShopFormat.Group(coins));
                balance.color = afford ? ProfileStyle.Cream : new Color(1f, 0.66f, 0.66f);
            }
            if (message != null)
            {
                message.gameObject.SetActive(!afford);
                message.text = afford ? "" : Loc.T("profile_need_more", ShopFormat.Group(d.coinPrice - coins));
            }
            if (buyButton != null) buyButton.gameObject.SetActive(afford);
            if (buyLabel != null) buyLabel.text = Loc.T("profile_buy");
            if (getCoinsButton != null) getCoinsButton.gameObject.SetActive(!afford);
        }

        public void Close() { if (popup != null) popup.Hide(); }
    }

}

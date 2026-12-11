using System;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// One product card. The four card prefabs (Bundle, Coin, Booster, Offer) share this view and simply leave unused fields empty.
    /// Everything shown comes from the catalog entry + the live save; nothing about a product is baked into the prefab.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopProductCardView : MonoBehaviour
    {
        [SerializeField] private PurchaseButtonView buy;
        [SerializeField] private Image artwork;
        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private TextMeshProUGUI descriptionLabel;
        [SerializeField] private TextMeshProUGUI coinsLabel;
        [Tooltip("Undo, Shuffle, Magic Match amounts (bundle reward panel).")]
        [SerializeField] private TextMeshProUGUI[] boosterCounts = new TextMeshProUGUI[3];
        [SerializeField] private TextMeshProUGUI amountLabel;
        [SerializeField] private GameObject badge;
        [SerializeField] private Image badgeImage;
        [SerializeField] private TextMeshProUGUI badgeLabel;
        [SerializeField] private Sprite popularBadge, bestValueBadge, starterBadge;
        [SerializeField] private GameObject lockOverlay;
        [SerializeField] private TextMeshProUGUI lockLabel;
        [SerializeField] private TextMeshProUGUI statusLabel;
        [SerializeField] private GameObject premiumFx;

        public ShopProductDefinition Definition { get; private set; }
        public PurchaseButtonView BuyButton => buy;
        public bool Locked => lockOverlay != null && lockOverlay.activeSelf;
        public bool BadgeVisible => badge != null && badge.activeSelf;
        public string NameText => nameLabel != null ? nameLabel.text : "";
        public string CoinsText => coinsLabel != null ? coinsLabel.text : "";
        public event Action<ShopProductCardView> BuyClicked;

        private void Awake() { if (buy != null) buy.Clicked += () => BuyClicked?.Invoke(this); }

        public void Bind(ShopProductDefinition d)
        {
            Definition = d;
            name = "Card_" + d.productId;
            if (artwork != null)
            {
                artwork.sprite = d.artwork; artwork.enabled = d.artwork != null;
                artwork.rectTransform.localScale = Vector3.one * (d.artworkScale > 0f ? d.artworkScale : 1f); // tier size
            }
            if (premiumFx != null) premiumFx.SetActive(d.badge == ShopBadge.BestValue || d.Amount(RewardKind.Coins) >= 6000);
        }

        /// <summary>Texts and the buy state from the live save (language, price format, locks, limits, balance).</summary>
        public void Refresh(PlayerProgressData p, bool providerAvailable)
        {
            var d = Definition;
            if (d == null) return;
            if (nameLabel != null) nameLabel.text = Loc.T(d.nameKey);
            if (descriptionLabel != null) descriptionLabel.text = string.IsNullOrEmpty(d.descriptionKey) ? "" : Loc.T(d.descriptionKey);
            if (coinsLabel != null) coinsLabel.text = ShopFormat.Group(d.Amount(RewardKind.Coins));
            if (boosterCounts != null && boosterCounts.Length >= 3)
            {
                Count(boosterCounts[0], d.Amount(RewardKind.Undo));
                Count(boosterCounts[1], d.Amount(RewardKind.Shuffle));
                Count(boosterCounts[2], d.Amount(RewardKind.MagicMatch));
            }
            if (amountLabel != null)
            {
                int n = Math.Max(d.Amount(RewardKind.Undo), Math.Max(d.Amount(RewardKind.Shuffle), d.Amount(RewardKind.MagicMatch)));
                amountLabel.text = n > 0 ? "×" + n : "";
            }
            if (badge != null)
            {
                badge.SetActive(d.badge != ShopBadge.None);
                if (badgeImage != null) badgeImage.sprite = d.badge == ShopBadge.Popular ? popularBadge : d.badge == ShopBadge.BestValue ? bestValueBadge : starterBadge;
                if (badgeLabel != null) badgeLabel.text = Loc.T(d.badge == ShopBadge.Popular ? "shop_badge_popular" : d.badge == ShopBadge.BestValue ? "shop_badge_best" : "shop_badge_starter");
            }

            var status = d.GrantsRewards ? ShopService.Check(p, d) : PurchaseStatus.Ok;
            bool locked = status == PurchaseStatus.Locked;
            if (lockOverlay != null) lockOverlay.SetActive(locked);
            if (lockLabel != null) lockLabel.text = locked ? Loc.T("shop_unlocks_at", ShopService.RequiredLevel(d)) : "";
            if (statusLabel != null) statusLabel.text = "";
            if (buy == null) return;

            switch (d.currency)
            {
                case ShopCurrency.Coins:
                    // grey when it cannot be bought; still tappable when short of coins (explains + links to the Coins tab)
                    buy.Set(ShopFormat.Group(d.coinCost), true, status == PurchaseStatus.Ok, !locked && status != PurchaseStatus.LimitReached);
                    break;
                case ShopCurrency.RealMoney:
                    if (status == PurchaseStatus.LimitReached) { buy.Set(Loc.T("shop_purchased"), false, false, false); if (statusLabel != null) statusLabel.text = Loc.T("shop_purchased"); }
                    else
                    {
                        var label = ShopService.PriceLabel(d, out _); // store metadata when a real store answers, else the catalog price
                        buy.Set(label, false, true, true);            // the price alone: no DEMO tag
                    }
                    break;
                case ShopCurrency.Free:
                    break; // Daily Free Gift: state set by SetDailyGift
                default:
                    if (d.type == ShopProductType.RestorePurchases)
                    {
                        // only a store that can really restore makes this button live (the mock store cannot: no entitlements)
                        bool canRestore = providerAvailable && ShopService.Provider != null && ShopService.Provider.SupportsRestore;
                        buy.Set(Loc.T(canRestore ? "shop_restore_button" : "shop_unavailable"), false, canRestore, true);
                    }
                    else buy.Set(Loc.T("shop_coming_soon"), false, false, true);
                    break;
            }
        }

        /// <summary>Daily Free Gift card: the existing Daily Magic Rewards state (no second reward system).</summary>
        public void SetDailyGift(DailyRewardStatus status, string countdown)
        {
            if (buy == null) return;
            switch (status)
            {
                case DailyRewardStatus.Available: buy.Set(Loc.T("daily_free"), false, true, true); break;
                case DailyRewardStatus.Claimed: buy.Set(countdown, false, false, false); break;
                default: buy.Set(Loc.T("daily_unavailable"), false, false, false); break;
            }
            if (statusLabel != null) statusLabel.text = status == DailyRewardStatus.Claimed ? Loc.T("daily_next_in") : "";
        }

        private static void Count(TextMeshProUGUI t, int n)
        {
            if (t == null) return;
            t.text = "×" + n;
            if (t.transform.parent != null) t.transform.parent.gameObject.SetActive(n > 0);
        }
    }
}

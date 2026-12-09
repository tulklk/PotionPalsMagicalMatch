using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PotionPals.Core
{
    public enum ShopCategory { Offers, Bundles, Coins, Boosters }
    public enum ShopProductType { Bundle, CoinPack, BoosterPack, StarterOffer, DailyGift, RemoveAds, RestorePurchases }
    public enum ShopCurrency { RealMoney, Coins, Free, None }
    public enum ShopBadge { None, Popular, BestValue, Starter }

    /// <summary>One product of the Magic Shop. Names / descriptions are localization keys; nothing is baked into art or prefabs.</summary>
    [Serializable]
    public sealed class ShopProductDefinition
    {
        public string productId = "";
        public ShopProductType type;
        public ShopCategory category;
        public string nameKey = "";
        public string descriptionKey = "";
        public Sprite artwork;
        [Tooltip("Artwork size on its card (tiers grow: a small coin pile < a legendary chest).")]
        [Range(0.4f, 1.5f)] public float artworkScale = 1f;
        public List<RewardItem> rewards = new List<RewardItem>();
        public ShopCurrency currency = ShopCurrency.RealMoney;
        [Tooltip("Price in Coins (currency = Coins).")]
        public int coinCost;
        [Tooltip("Demo price shown for real-money products (VND). No payment is taken in this build.")]
        public long demoPriceVnd;
        [Tooltip("Store SKU for the purchase provider (Unity IAP / mock) — Phase 2.")]
        public string storeProductId = "";
        [Tooltip("Campaign level that must be unlocked to buy (0 = always). Booster packs also require their boosters to be unlocked.")]
        public int unlockLevel;
        [Tooltip("0 = unlimited.")]
        public int purchaseLimit;
        public int sortOrder;
        public ShopBadge badge;
        public bool enabled = true;

        public RewardBundle Reward => new RewardBundle(rewards.Select(r => new RewardItem(r.kind, r.amount)).ToArray());
        public bool GrantsRewards => type == ShopProductType.Bundle || type == ShopProductType.CoinPack || type == ShopProductType.BoosterPack || type == ShopProductType.StarterOffer;
        public int Amount(RewardKind kind) { int n = 0; foreach (var r in rewards) if (r != null && r.kind == kind) n += r.amount; return n; }
    }

    /// <summary>
    /// The Magic Shop catalog (ScriptableObject, edited in the Inspector): bundles, coin packs, booster packs and offers,
    /// sorted per category. Validated before any purchase.
    /// </summary>
    [CreateAssetMenu(menuName = "Potion Pals/Shop Catalog", fileName = "SC_MagicShop")]
    public sealed class ShopCatalog : ScriptableObject
    {
        public List<ShopProductDefinition> products = new List<ShopProductDefinition>();

        public ShopProductDefinition Find(string id) => products.FirstOrDefault(p => p != null && p.productId == id);

        public IEnumerable<ShopProductDefinition> InCategory(ShopCategory c) =>
            products.Where(p => p != null && p.enabled && p.category == c).OrderBy(p => p.sortOrder);

        public bool Validate(out string error)
        {
            error = null;
            var ids = new HashSet<string>();
            foreach (var p in products)
            {
                if (p == null) { error = "null product"; return false; }
                if (string.IsNullOrEmpty(p.productId) || !ids.Add(p.productId)) { error = "missing / duplicate id " + p.productId; return false; }
                if (string.IsNullOrEmpty(p.nameKey)) { error = p.productId + ": no name key"; return false; }
                if (p.GrantsRewards)
                {
                    if (p.rewards == null || p.rewards.Count == 0 || p.rewards.Any(r => r == null || !r.IsValid)) { error = p.productId + ": invalid rewards"; return false; }
                }
                if (p.currency == ShopCurrency.Coins && p.coinCost <= 0) { error = p.productId + ": coin cost must be > 0"; return false; }
                if (p.currency == ShopCurrency.RealMoney && p.GrantsRewards && p.demoPriceVnd <= 0) { error = p.productId + ": price must be > 0"; return false; }
                if (p.purchaseLimit < 0) { error = p.productId + ": negative limit"; return false; }
            }
            return true;
        }

        /// <summary>Coins-equivalent value per 1,000 VND (boosters valued at their in-shop coin price). Used to justify "Best Value".</summary>
        public float ValuePerThousandVnd(ShopProductDefinition p)
        {
            if (p.demoPriceVnd <= 0) return 0f;
            float Each(string id, RewardKind k) { var b = Find(id); int n = b != null ? b.Amount(k) : 0; return b != null && n > 0 ? b.coinCost / (float)n : 0f; }
            float undo = Each("booster_undo", RewardKind.Undo), shuffle = Each("booster_shuffle", RewardKind.Shuffle), magic = Each("booster_magic", RewardKind.MagicMatch);
            float value = p.Amount(RewardKind.Coins) + p.Amount(RewardKind.Undo) * undo + p.Amount(RewardKind.Shuffle) * shuffle + p.Amount(RewardKind.MagicMatch) * magic;
            return value / (p.demoPriceVnd / 1000f);
        }

        /// <summary>The initial catalog (artwork is assigned by the builder).</summary>
        public void ApplyDefaults()
        {
            RewardItem C(int n) => new RewardItem(RewardKind.Coins, n);
            RewardItem U(int n) => new RewardItem(RewardKind.Undo, n);
            RewardItem S(int n) => new RewardItem(RewardKind.Shuffle, n);
            RewardItem M(int n) => new RewardItem(RewardKind.MagicMatch, n);
            ShopProductDefinition P(string id, ShopProductType t, ShopCategory c, int order, string name, string desc, ShopCurrency cur, long vnd, int coins, ShopBadge badge, params RewardItem[] r) =>
                new ShopProductDefinition
                {
                    productId = id, type = t, category = c, sortOrder = order, nameKey = name, descriptionKey = desc, currency = cur, demoPriceVnd = vnd,
                    coinCost = coins, badge = badge, rewards = r.ToList(), storeProductId = cur == ShopCurrency.RealMoney ? "com.potionpals." + id : "",
                };
            products = new List<ShopProductDefinition>
            {
                // ---- offers
                P("offer_starter", ShopProductType.StarterOffer, ShopCategory.Offers, 0, "shop_starter_name", "shop_starter_desc", ShopCurrency.RealMoney, 49000, 0, ShopBadge.Starter, C(800), U(2), S(2), M(2)),
                P("offer_daily_gift", ShopProductType.DailyGift, ShopCategory.Offers, 1, "shop_daily_name", "shop_daily_desc", ShopCurrency.Free, 0, 0, ShopBadge.None),
                P("offer_remove_ads", ShopProductType.RemoveAds, ShopCategory.Offers, 2, "shop_noads_name", "shop_noads_desc", ShopCurrency.None, 79000, 0, ShopBadge.None),
                P("offer_restore", ShopProductType.RestorePurchases, ShopCategory.Offers, 3, "shop_restore_name", "shop_restore_desc", ShopCurrency.None, 0, 0, ShopBadge.None),
                // ---- bundles
                P("bundle_apprentice", ShopProductType.Bundle, ShopCategory.Bundles, 0, "shop_bundle_apprentice", "", ShopCurrency.RealMoney, 149000, 0, ShopBadge.None, C(1200), U(3), S(3), M(3)),
                P("bundle_alchemist", ShopProductType.Bundle, ShopCategory.Bundles, 1, "shop_bundle_alchemist", "", ShopCurrency.RealMoney, 299000, 0, ShopBadge.Popular, C(3000), U(6), S(6), M(6)),
                P("bundle_grand_wizard", ShopProductType.Bundle, ShopCategory.Bundles, 2, "shop_bundle_grand", "", ShopCurrency.RealMoney, 599000, 0, ShopBadge.None, C(6800), U(12), S(12), M(12)),
                P("bundle_legendary", ShopProductType.Bundle, ShopCategory.Bundles, 3, "shop_bundle_legendary", "", ShopCurrency.RealMoney, 999000, 0, ShopBadge.BestValue, C(15000), U(25), S(25), M(25)),
                // ---- coin packs
                P("coin_small", ShopProductType.CoinPack, ShopCategory.Coins, 0, "shop_coin_small", "", ShopCurrency.RealMoney, 19000, 0, ShopBadge.None, C(240)),
                P("coin_medium", ShopProductType.CoinPack, ShopCategory.Coins, 1, "shop_coin_medium", "", ShopCurrency.RealMoney, 59000, 0, ShopBadge.None, C(720)),
                P("coin_large", ShopProductType.CoinPack, ShopCategory.Coins, 2, "shop_coin_large", "", ShopCurrency.RealMoney, 119000, 0, ShopBadge.None, C(1500)),
                P("coin_extra_large", ShopProductType.CoinPack, ShopCategory.Coins, 3, "shop_coin_xl", "", ShopCurrency.RealMoney, 239000, 0, ShopBadge.None, C(3200)),
                P("coin_mega", ShopProductType.CoinPack, ShopCategory.Coins, 4, "shop_coin_mega", "", ShopCurrency.RealMoney, 449000, 0, ShopBadge.None, C(6200)),
                P("coin_legendary", ShopProductType.CoinPack, ShopCategory.Coins, 5, "shop_coin_legendary", "", ShopCurrency.RealMoney, 899000, 0, ShopBadge.None, C(15000)),
                // ---- boosters (in-game coins)
                P("booster_undo", ShopProductType.BoosterPack, ShopCategory.Boosters, 0, "shop_booster_undo", "shop_booster_undo_desc", ShopCurrency.Coins, 0, 150, ShopBadge.None, U(3)),
                P("booster_shuffle", ShopProductType.BoosterPack, ShopCategory.Boosters, 1, "shop_booster_shuffle", "shop_booster_shuffle_desc", ShopCurrency.Coins, 0, 200, ShopBadge.None, S(3)),
                P("booster_magic", ShopProductType.BoosterPack, ShopCategory.Boosters, 2, "shop_booster_magic", "shop_booster_magic_desc", ShopCurrency.Coins, 0, 300, ShopBadge.None, M(3)),
                P("booster_bundle", ShopProductType.BoosterPack, ShopCategory.Boosters, 3, "shop_booster_bundle", "shop_booster_bundle_desc", ShopCurrency.Coins, 0, 550, ShopBadge.None, U(3), S(3), M(3)),
            };
            Find("offer_starter").purchaseLimit = 1;
        }
    }
}

using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// The one place rewards enter the inventory (Shop, Daily Rewards): coins / booster charges, never negative, saturating at
    /// int.MaxValue. Charges of a booster that is still locked are kept for later.
    /// </summary>
    public static class RewardGrants
    {
        public static void Apply(PlayerProgressData p, RewardBundle reward)
        {
            if (reward?.items == null) return;
            foreach (var i in reward.items)
            {
                if (i == null || i.amount <= 0) continue;
                switch (i.kind)
                {
                    case RewardKind.Coins: p.coins = (int)Math.Min(int.MaxValue, (long)Math.Max(0, p.coins) + i.amount); break;
                    case RewardKind.Undo: Add(p, BoosterType.Undo, i.amount); break;
                    case RewardKind.Shuffle: Add(p, BoosterType.Shuffle, i.amount); break;
                    case RewardKind.MagicMatch: Add(p, BoosterType.MagicMatch, i.amount); break;
                }
            }
        }

        private static void Add(PlayerProgressData p, BoosterType t, int n) => p.SetCharges(t, (int)Math.Min(int.MaxValue, (long)Math.Max(0, p.Charges(t)) + n));
    }

    /// <summary>How many times a product was bought (purchase limits such as the one-time Starter Offer).</summary>
    [Serializable]
    public sealed class ShopPurchaseRecord
    {
        public string productId = "";
        public int count;
    }

    public enum PurchaseStatus { Ok, Disabled, Locked, LimitReached, NotEnoughCoins, ProviderUnavailable, InvalidProduct, SaveFailed, Cancelled, Failed, Pending, Duplicate, Timeout }

    public readonly struct PurchaseResult
    {
        public readonly PurchaseStatus Status;
        public readonly string ProductId;
        public readonly RewardBundle Reward;
        public readonly string TransactionId;
        public bool Ok => Status == PurchaseStatus.Ok;
        public PurchaseResult(PurchaseStatus s, string id, RewardBundle reward = null, string tx = null) { Status = s; ProductId = id; Reward = reward; TransactionId = tx; }
        public override string ToString() => Status + " " + ProductId + (TransactionId != null ? " (" + TransactionId + ")" : "");
    }

    /// <summary>What a store reports for one purchase attempt. The same transaction id may be reported more than once.</summary>
    public readonly struct ProviderResult
    {
        public readonly PurchaseStatus Status;
        public readonly string TransactionId;
        public ProviderResult(PurchaseStatus status, string transactionId) { Status = status; TransactionId = transactionId; }
    }

    /// <summary>
    /// Store backend for real-money products. Implementations: <see cref="UnavailablePurchaseProvider"/> (no store),
    /// <see cref="MockPurchaseProvider"/> (portfolio demo, never charges), later a Unity IAP adapter (see SHOP_SYSTEM.md).
    /// The shop only fulfils after the provider reports Ok, and fulfils each transaction id once.
    /// </summary>
    public interface IPurchaseProvider
    {
        string Name { get; }
        bool IsAvailable { get; }
        /// <summary>True for simulated stores: the UI must say "Demo purchase — no real payment".</summary>
        bool IsMock { get; }
        bool SupportsRestore { get; }
        /// <summary>Localized price from store metadata (null = unknown: the UI shows the catalog demo price with a DEMO tag).</summary>
        string PriceText(ShopProductDefinition product);
        /// <summary>Calls <paramref name="done"/> with Pending (optional) and then a final status; it may repeat a callback.</summary>
        void Purchase(ShopProductDefinition product, Action<ProviderResult> done);
        void Restore(Action<bool> done);
    }

    /// <summary>No store connected: real-money buttons show the demo price, nothing is charged or granted.</summary>
    public sealed class UnavailablePurchaseProvider : IPurchaseProvider
    {
        public string Name => "No store";
        public bool IsAvailable => false;
        public bool IsMock => false;
        public bool SupportsRestore => false;
        public string PriceText(ShopProductDefinition product) => null;
        public void Purchase(ShopProductDefinition product, Action<ProviderResult> done) => done?.Invoke(new ProviderResult(PurchaseStatus.ProviderUnavailable, null));
        public void Restore(Action<bool> done) => done?.Invoke(false);
    }

    /// <summary>
    /// Simulated store for the portfolio demo: no money, no Google Play UI. Answers after a short unscaled delay with a configurable
    /// outcome; can simulate Pending → Ok and duplicated callbacks (the shop must still grant once).
    /// </summary>
    public sealed class MockPurchaseProvider : IPurchaseProvider
    {
        public PurchaseStatus NextOutcome = PurchaseStatus.Ok;
        public float Latency = 0.6f;
        public bool SimulatePending;
        public bool DuplicateCallback;
        public int Calls { get; private set; }

        public string Name => "Mock (demo, no payment)";
        public bool IsAvailable => true;
        public bool IsMock => true;
        public bool SupportsRestore => false; // no real entitlements exist to restore
        public string PriceText(ShopProductDefinition product) => product != null && product.demoPriceVnd > 0 ? ShopFormat.Vnd(product.demoPriceVnd) : null;

        public void Purchase(ShopProductDefinition product, Action<ProviderResult> done)
        {
            Calls++;
            string tx = "MOCK-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var outcome = NextOutcome;
            void Finish()
            {
                done?.Invoke(new ProviderResult(outcome, tx));
                if (DuplicateCallback) done?.Invoke(new ProviderResult(outcome, tx)); // a store re-delivering the same transaction
            }
            if (SimulatePending) done?.Invoke(new ProviderResult(PurchaseStatus.Pending, tx));
            if (Latency <= 0f) Finish();
            else DOVirtual.DelayedCall(Latency, Finish, true);
        }

        public void Restore(Action<bool> done) => done?.Invoke(false);
    }

    /// <summary>
    /// Magic Shop purchases on top of the single progress save (no new wallet / inventory). Coin purchases and fulfilled store
    /// transactions apply price, rewards, purchase record and transaction id to one data object and write it with
    /// <see cref="PlayerProgressService.TrySave"/> — all or nothing. A transaction id is fulfilled at most once (duplicate store
    /// callbacks, double taps). Local save = demo economy: this is not production anti-cheat.
    /// </summary>
    public static class ShopService
    {
        public const int MaxRememberedTransactions = 64;
        public static IPurchaseProvider Provider { get; set; } = new UnavailablePurchaseProvider();
        public static event Action<PurchaseResult> Purchased;

        public static int PurchaseCount(PlayerProgressData p, string productId)
        {
            if (p.shopPurchases == null) return 0;
            foreach (var r in p.shopPurchases) if (r != null && r.productId == productId) return r.count;
            return 0;
        }

        private static void Record(PlayerProgressData p, string productId, string tx)
        {
            if (p.shopPurchases == null) p.shopPurchases = new List<ShopPurchaseRecord>();
            bool found = false;
            foreach (var r in p.shopPurchases) if (r != null && r.productId == productId) { r.count++; found = true; break; }
            if (!found) p.shopPurchases.Add(new ShopPurchaseRecord { productId = productId, count = 1 });
            if (string.IsNullOrEmpty(tx)) return;
            if (p.shopTransactions == null) p.shopTransactions = new List<string>();
            p.shopTransactions.Add(tx);
            while (p.shopTransactions.Count > MaxRememberedTransactions) p.shopTransactions.RemoveAt(0);
        }

        public static bool IsProcessed(PlayerProgressData p, string tx) => !string.IsNullOrEmpty(tx) && p.shopTransactions != null && p.shopTransactions.Contains(tx);

        /// <summary>Level the product needs (booster packs: the level that introduces their boosters).</summary>
        public static int RequiredLevel(ShopProductDefinition d)
        {
            int level = Mathf.Max(0, d.unlockLevel);
            if (d.type == ShopProductType.BoosterPack)
                foreach (var t in BoostersOf(d)) level = Mathf.Max(level, BoosterLogic.UnlockLevel(t));
            return level;
        }

        public static IEnumerable<BoosterType> BoostersOf(ShopProductDefinition d)
        {
            if (d.Amount(RewardKind.Undo) > 0) yield return BoosterType.Undo;
            if (d.Amount(RewardKind.Shuffle) > 0) yield return BoosterType.Shuffle;
            if (d.Amount(RewardKind.MagicMatch) > 0) yield return BoosterType.MagicMatch;
        }

        public static bool IsUnlocked(PlayerProgressData p, ShopProductDefinition d)
        {
            if (d.type == ShopProductType.BoosterPack)
            {
                foreach (var t in BoostersOf(d)) if (!p.IsBoosterUnlocked(t)) return false;
                return true;
            }
            return d.unlockLevel <= 0 || p.ftueCompleted || p.highestUnlockedLevel >= d.unlockLevel;
        }

        /// <summary>Why a product cannot be bought right now (Ok = it can).</summary>
        public static PurchaseStatus Check(PlayerProgressData p, ShopProductDefinition d)
        {
            if (d == null || !d.GrantsRewards || d.rewards == null || d.rewards.Count == 0) return PurchaseStatus.InvalidProduct;
            if (!d.enabled) return PurchaseStatus.Disabled;
            if (!IsUnlocked(p, d)) return PurchaseStatus.Locked;
            if (d.purchaseLimit > 0 && PurchaseCount(p, d.productId) >= d.purchaseLimit) return PurchaseStatus.LimitReached;
            if (d.currency == ShopCurrency.Coins && p.coins < d.coinCost) return PurchaseStatus.NotEnoughCoins;
            return PurchaseStatus.Ok;
        }

        /// <summary>In-game purchase: coins → rewards, one atomic save. Nothing changes unless the result is Ok.</summary>
        public static PurchaseResult BuyWithCoins(ShopCatalog catalog, string productId, string transactionId = null)
        {
            var d = catalog != null ? catalog.Find(productId) : null;
            if (d == null || d.currency != ShopCurrency.Coins || catalog == null || !catalog.Validate(out _)) return new PurchaseResult(PurchaseStatus.InvalidProduct, productId);
            var p = PlayerProgressService.Load();
            string tx = string.IsNullOrEmpty(transactionId) ? "COIN-" + Guid.NewGuid().ToString("N").Substring(0, 12) : transactionId;
            if (IsProcessed(p, tx)) return new PurchaseResult(PurchaseStatus.Duplicate, productId, null, tx);
            var status = Check(p, d);
            if (status != PurchaseStatus.Ok) return new PurchaseResult(status, productId, null, tx);
            var reward = d.Reward;
            p.coins = Math.Max(0, p.coins - d.coinCost);
            RewardGrants.Apply(p, reward);
            Record(p, productId, tx);
            if (!PlayerProgressService.TrySave(p)) return new PurchaseResult(PurchaseStatus.SaveFailed, productId, null, tx);
            var r = new PurchaseResult(PurchaseStatus.Ok, productId, reward, tx);
            Purchased?.Invoke(r);
            return r;
        }

        /// <summary>
        /// Real-money purchase through the provider. <paramref name="done"/> may be called with Pending first; the final result comes
        /// once. A transaction reported again (duplicate callback) is never granted twice.
        /// </summary>
        public static void BuyWithProvider(ShopCatalog catalog, string productId, Action<PurchaseResult> done)
        {
            var d = catalog != null ? catalog.Find(productId) : null;
            if (d == null || d.currency != ShopCurrency.RealMoney) { done?.Invoke(new PurchaseResult(PurchaseStatus.InvalidProduct, productId)); return; }
            var pre = Check(PlayerProgressService.Load(), d);
            if (pre != PurchaseStatus.Ok) { done?.Invoke(new PurchaseResult(pre, productId)); return; }
            if (Provider == null || !Provider.IsAvailable) { done?.Invoke(new PurchaseResult(PurchaseStatus.ProviderUnavailable, productId)); return; }
            bool finished = false;
            Provider.Purchase(d, r =>
            {
                if (r.Status == PurchaseStatus.Pending) { if (!finished) done?.Invoke(new PurchaseResult(PurchaseStatus.Pending, productId, null, r.TransactionId)); return; }
                var result = Fulfil(d, r);
                if (finished) return; // the caller already has its answer; a repeat is only recorded (never granted twice)
                finished = true;
                done?.Invoke(result);
            });
        }

        /// <summary>Applies a final store result exactly once per transaction id (call it for re-delivered / restored transactions too).</summary>
        public static PurchaseResult Fulfil(ShopProductDefinition d, ProviderResult r)
        {
            if (r.Status != PurchaseStatus.Ok) return new PurchaseResult(r.Status, d.productId, null, r.TransactionId);
            if (string.IsNullOrEmpty(r.TransactionId)) return new PurchaseResult(PurchaseStatus.Failed, d.productId);
            var p = PlayerProgressService.Load();
            if (IsProcessed(p, r.TransactionId)) return new PurchaseResult(PurchaseStatus.Duplicate, d.productId, null, r.TransactionId);
            if (d.purchaseLimit > 0 && PurchaseCount(p, d.productId) >= d.purchaseLimit) return new PurchaseResult(PurchaseStatus.LimitReached, d.productId, null, r.TransactionId);
            var reward = d.Reward;
            RewardGrants.Apply(p, reward);
            Record(p, d.productId, r.TransactionId);
            if (!PlayerProgressService.TrySave(p)) return new PurchaseResult(PurchaseStatus.SaveFailed, d.productId, null, r.TransactionId);
            var ok = new PurchaseResult(PurchaseStatus.Ok, d.productId, reward, r.TransactionId);
            Purchased?.Invoke(ok);
            return ok;
        }

        /// <summary>Price label for a real-money product: store metadata when the provider has it, else the catalog demo price.</summary>
        public static string PriceLabel(ShopProductDefinition d, out bool demo)
        {
            var store = Provider != null && Provider.IsAvailable ? Provider.PriceText(d) : null;
            demo = store == null || Provider.IsMock;
            return store ?? ShopFormat.Vnd(d.demoPriceVnd);
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Purchased = null; Provider = new UnavailablePurchaseProvider(); }
#endif
    }

    /// <summary>Culture-independent number / price formatting for the shop (counts "1,200" / "1.200"; prices "149.000 ₫").</summary>
    public static class ShopFormat
    {
        public static string Group(long value) => Group(value, Loc.Language == Loc.Vietnamese ? '.' : ',');

        public static string Group(long value, char sep)
        {
            var s = Math.Abs(value).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % 3 == 0) sb.Append(sep);
                sb.Append(s[i]);
            }
            return (value < 0 ? "-" : "") + sb;
        }

        /// <summary>
        /// The đồng sign as TMP rich text: an underlined "đ" drawn by the label's own font. The game fonts are static atlases
        /// with "đ" but without U+20AB "₫", which otherwise falls back to LiberationSans (smaller, raised, off-style).
        /// </summary>
        public const string DongSign = "<u>đ</u>";

        /// <summary>Vietnamese đồng as players read it on the store: "199.000 ₫" (dot thousands, the sign after a space), in every language.</summary>
        public static string Vnd(long value) => Group(value, '.') + " " + DongSign;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>Player profile inside the single progress save (same atomic record as coins: a purchase is debit + ownership in one write).</summary>
    [Serializable]
    public sealed class ProfileSaveData
    {
        public const int CurrentVersion = 1;
        /// <summary>0 = never initialised (old save / fresh install); set once the free cosmetics and the default name were granted.</summary>
        public int version;
        public string displayName = "";
        public List<string> ownedAvatars = new List<string>();
        public List<string> ownedFrames = new List<string>();
        public string equippedAvatar = "";
        public string equippedFrame = "";
        /// <summary>Bought but not looked at yet (NEW badge). Cleared when the card is tapped or the item equipped.</summary>
        public List<string> unseen = new List<string>();
        /// <summary>Collection-complete rewards already granted ("avatars" / "frames"): never granted twice.</summary>
        public List<string> claimedRewards = new List<string>();

        public List<string> Owned(CosmeticType t) => t == CosmeticType.Avatar ? ownedAvatars : ownedFrames;
        public string Equipped(CosmeticType t) => t == CosmeticType.Avatar ? equippedAvatar : equippedFrame;
        public void SetEquipped(CosmeticType t, string id) { if (t == CosmeticType.Avatar) equippedAvatar = id; else equippedFrame = id; }
        public bool Owns(CosmeticDefinition d) => d != null && Owned(d.type).Contains(d.id);
    }

    public enum NameError { None, Empty, TooShort, TooLong, InvalidCharacters, SaveFailed }
    public enum CosmeticResult { Ok, InvalidItem, AlreadyOwned, NotOwned, InvalidPrice, NotEnoughCoins, Busy, SaveFailed }

    /// <summary>Pure profile rules on <see cref="PlayerProgressData"/> (no persistence; EditMode-tested).</summary>
    public static class ProfileRules
    {
        public const int MinNameLength = 3, MaxNameLength = 20;
        public const string DefaultNamePrefix = "Apprentice";

        /// <summary>
        /// Idempotent migration / repair: grants every default-owned cosmetic that is missing, creates the default name once,
        /// drops unknown / duplicate ids and falls back to a free cosmetic when an equipped one is invalid. Never removes a
        /// purchase and never touches coins or other progress. Returns true when something changed (caller saves).
        /// </summary>
        public static bool EnsureDefaults(PlayerProgressData p, CosmeticCatalog catalog, Func<int, int, int> randomRange = null)
        {
            if (p.profile == null) p.profile = new ProfileSaveData();
            var pr = p.profile;
            bool changed = false;
            if (pr.ownedAvatars == null) { pr.ownedAvatars = new List<string>(); changed = true; }
            if (pr.ownedFrames == null) { pr.ownedFrames = new List<string>(); changed = true; }
            if (pr.unseen == null) { pr.unseen = new List<string>(); changed = true; }
            if (pr.claimedRewards == null) { pr.claimedRewards = new List<string>(); changed = true; }
            if (catalog != null)
            {
                foreach (var d in catalog.items)
                {
                    if (d == null || !d.defaultOwned || string.IsNullOrEmpty(d.id)) continue;
                    var owned = pr.Owned(d.type);
                    if (!owned.Contains(d.id)) { owned.Add(d.id); changed = true; }
                }
                changed |= Dedupe(pr.ownedAvatars, catalog, CosmeticType.Avatar);
                changed |= Dedupe(pr.ownedFrames, catalog, CosmeticType.Frame);
                foreach (CosmeticType t in new[] { CosmeticType.Avatar, CosmeticType.Frame })
                {
                    var eq = catalog.Find(pr.Equipped(t));
                    if (eq == null || eq.type != t || !pr.Owns(eq))
                    {
                        var fallback = catalog.DefaultOf(t);
                        string id = fallback != null ? fallback.id : "";
                        if (pr.Equipped(t) != id) { pr.SetEquipped(t, id); changed = true; }
                    }
                }
            }
            if (string.IsNullOrWhiteSpace(pr.displayName) || !IsValidName(pr.displayName))
            {
                var rng = randomRange ?? UnityEngine.Random.Range;
                pr.displayName = DefaultNamePrefix + rng(1000, 10000);
                changed = true;
            }
            if (pr.version < ProfileSaveData.CurrentVersion) { pr.version = ProfileSaveData.CurrentVersion; changed = true; }
            return changed;
        }

        /// <summary>Removes duplicates and ids the catalog does not know (a catalog edit must not crash old saves).</summary>
        private static bool Dedupe(List<string> list, CosmeticCatalog catalog, CosmeticType t)
        {
            bool changed = false;
            var seen = new HashSet<string>();
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var d = catalog.Find(list[i]);
                if (d == null || d.type != t || !seen.Add(list[i])) { list.RemoveAt(i); changed = true; }
            }
            return changed;
        }

        /// <summary>Buy = validation + debit + ownership on the same record (the caller persists it in one write).</summary>
        public static CosmeticResult TryBuy(PlayerProgressData p, CosmeticCatalog catalog, string id)
        {
            var d = catalog != null ? catalog.Find(id) : null;
            if (d == null) return CosmeticResult.InvalidItem;
            if (p.profile.Owns(d)) return CosmeticResult.AlreadyOwned;
            if (d.defaultOwned || d.coinPrice <= 0) return CosmeticResult.InvalidPrice; // free items are granted, never sold
            if (p.coins < d.coinPrice) return CosmeticResult.NotEnoughCoins;
            p.coins -= d.coinPrice;
            p.profile.Owned(d.type).Add(d.id);
            if (!p.profile.unseen.Contains(d.id)) p.profile.unseen.Add(d.id);
            return CosmeticResult.Ok;
        }

        public static CosmeticResult TryEquip(PlayerProgressData p, CosmeticCatalog catalog, string id)
        {
            var d = catalog != null ? catalog.Find(id) : null;
            if (d == null) return CosmeticResult.InvalidItem;
            if (!p.profile.Owns(d)) return CosmeticResult.NotOwned;
            p.profile.SetEquipped(d.type, d.id);
            p.profile.unseen.Remove(d.id);
            return CosmeticResult.Ok;
        }

        // ------------------------------------------------------------------ collection reward / rank
        public static string RewardId(CosmeticType t) => t == CosmeticType.Avatar ? "avatars" : "frames";

        public static int OwnedCount(PlayerProgressData p, CosmeticCatalog catalog, CosmeticType t)
        {
            int n = 0;
            if (catalog == null) return 0;
            foreach (var id in p.profile.Owned(t)) { var d = catalog.Find(id); if (d != null && d.type == t) n++; }
            return n;
        }

        public static bool IsComplete(PlayerProgressData p, CosmeticCatalog catalog, CosmeticType t) =>
            catalog != null && catalog.Count(t) > 0 && OwnedCount(p, catalog, t) >= catalog.Count(t);

        /// <summary>
        /// Grants the one-time "collection complete" coins of <paramref name="t"/> when every item is owned (same record as the
        /// purchase that completed it). Returns the coins granted (0 = not complete, already claimed or no reward configured).
        /// </summary>
        public static int ClaimCollectionReward(PlayerProgressData p, CosmeticCatalog catalog, CosmeticType t)
        {
            int amount = catalog == null ? 0 : t == CosmeticType.Avatar ? catalog.avatarCollectionReward : catalog.frameCollectionReward;
            string id = RewardId(t);
            if (amount <= 0 || p.profile.claimedRewards.Contains(id) || !IsComplete(p, catalog, t)) return 0;
            p.profile.claimedRewards.Add(id);
            p.coins = (int)Math.Min(int.MaxValue, (long)p.coins + amount);
            return amount;
        }

        /// <summary>Player title from the whole collection (rank key: profile_rank_0..3).</summary>
        public static int Rank(PlayerProgressData p, CosmeticCatalog catalog)
        {
            int owned = OwnedCount(p, catalog, CosmeticType.Avatar) + OwnedCount(p, catalog, CosmeticType.Frame);
            return owned >= 40 ? 3 : owned >= 25 ? 2 : owned >= 15 ? 1 : 0;
        }

        // ------------------------------------------------------------------ player name
        /// <summary>Trimmed, NFC-normalised name; Vietnamese diacritics count as one character each.</summary>
        public static NameError ValidateName(string raw, out string clean)
        {
            clean = (raw ?? "").Normalize(NormalizationForm.FormC).Trim();
            if (clean.Length == 0) return NameError.Empty;
            foreach (char c in clean)
                if (char.IsControl(c) || c == '<' || c == '>' || char.GetUnicodeCategory(c) == UnicodeCategory.LineSeparator
                    || char.GetUnicodeCategory(c) == UnicodeCategory.ParagraphSeparator || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
                    return NameError.InvalidCharacters;
            int len = new StringInfo(clean).LengthInTextElements;
            if (len < MinNameLength) return NameError.TooShort;
            if (len > MaxNameLength) return NameError.TooLong;
            return NameError.None;
        }

        public static bool IsValidName(string name) => ValidateName(name, out var clean) == NameError.None && clean == name;

        /// <summary>Input filter: blocks control characters, line breaks and rich-text brackets as they are typed.</summary>
        public static bool IsAllowedInputChar(char c) => !char.IsControl(c) && c != '<' && c != '>' && c != '\n' && c != '\r';
    }

    /// <summary>
    /// Profile, cosmetic inventory and cosmetic purchases on top of the single progress save (no new wallet or singleton).
    /// Every change loads the record, applies one rule and writes it with <see cref="PlayerProgressService.TrySave"/> — all or
    /// nothing, so a killed app never keeps the debit without the item. Coins stay the only currency (<see cref="EconomyService"/>
    /// observes the same save). Widgets listen to <see cref="Changed"/>.
    /// </summary>
    public static class ProfileService
    {
        /// <summary>Raised after a persisted profile change (equip, purchase, rename, migration).</summary>
        public static event Action Changed;
        public static event Action<CosmeticDefinition> Purchased;
        public static event Action<CosmeticDefinition> Equipped;
        /// <summary>A purchase completed a collection: (type, coins granted). Raised once per collection.</summary>
        public static event Action<CosmeticType, int> CollectionCompleted;
        /// <summary>Coins granted by the last successful purchase (0 = none).</summary>
        public static int LastCollectionReward { get; private set; }

        public static CosmeticCatalog Catalog { get; private set; }
        private static bool s_Busy;

        /// <summary>Registers the catalog (idempotent) and runs the migration once per session (saved only if something changed).</summary>
        public static void Configure(CosmeticCatalog catalog)
        {
            if (catalog == null || catalog == Catalog) return;
            Catalog = catalog;
            var p = PlayerProgressService.Load();
            if (ProfileRules.EnsureDefaults(p, Catalog) && PlayerProgressService.TrySave(p)) Changed?.Invoke();
        }

        /// <summary>Current profile (migrated in memory if the catalog is known). Read-only use: changes go through this service.</summary>
        public static ProfileSaveData Current
        {
            get
            {
                var p = PlayerProgressService.Load();
                ProfileRules.EnsureDefaults(p, Catalog);
                return p.profile;
            }
        }

        public static bool Owns(string id) { var d = Catalog != null ? Catalog.Find(id) : null; return d != null && Current.Owns(d); }
        public static CosmeticDefinition EquippedItem(CosmeticType t) => Catalog != null ? Catalog.Find(Current.Equipped(t)) : null;

        public static int OwnedCount(CosmeticType t)
        {
            var pr = Current; int n = 0;
            if (Catalog == null) return 0;
            foreach (var id in pr.Owned(t)) { var d = Catalog.Find(id); if (d != null && d.type == t) n++; }
            return n;
        }

        /// <summary>Coin purchase: validation, debit and ownership in one save. Re-entrant calls (double tap) return Busy.</summary>
        public static CosmeticResult Purchase(string id)
        {
            if (s_Busy) return CosmeticResult.Busy;
            s_Busy = true;
            LastCollectionReward = 0;
            try
            {
                var p = PlayerProgressService.Load();
                ProfileRules.EnsureDefaults(p, Catalog);
                var r = ProfileRules.TryBuy(p, Catalog, id);
                if (r != CosmeticResult.Ok) return r;
                var d = Catalog.Find(id);
                int reward = ProfileRules.ClaimCollectionReward(p, Catalog, d.type); // same atomic write as the purchase
                if (!PlayerProgressService.TrySave(p)) return CosmeticResult.SaveFailed; // nothing persisted: no debit, no item
                LastCollectionReward = reward;
                Purchased?.Invoke(d);
                if (reward > 0) CollectionCompleted?.Invoke(d.type, reward);
                Changed?.Invoke();
                return CosmeticResult.Ok;
            }
            finally { s_Busy = false; }
        }

        /// <summary>Clears the NEW badge of <paramref name="id"/> (saved only when it was set).</summary>
        public static void MarkSeen(string id)
        {
            var p = PlayerProgressService.Load();
            ProfileRules.EnsureDefaults(p, Catalog);
            if (!p.profile.unseen.Remove(id)) return;
            if (PlayerProgressService.TrySave(p)) Changed?.Invoke();
        }

        public static bool IsNew(string id) => Current.unseen.Contains(id);
        public static int Rank() { var p = PlayerProgressService.Load(); ProfileRules.EnsureDefaults(p, Catalog); return ProfileRules.Rank(p, Catalog); }

        public static CosmeticResult Equip(string id)
        {
            var p = PlayerProgressService.Load();
            ProfileRules.EnsureDefaults(p, Catalog);
            var d = Catalog != null ? Catalog.Find(id) : null;
            if (d != null && p.profile.Equipped(d.type) == d.id) return CosmeticResult.Ok;
            var r = ProfileRules.TryEquip(p, Catalog, id);
            if (r != CosmeticResult.Ok) return r;
            if (!PlayerProgressService.TrySave(p)) return CosmeticResult.SaveFailed;
            Equipped?.Invoke(d);
            Changed?.Invoke();
            return CosmeticResult.Ok;
        }

        public static NameError Rename(string raw)
        {
            var err = ProfileRules.ValidateName(raw, out var clean);
            if (err != NameError.None) return err;
            var p = PlayerProgressService.Load();
            ProfileRules.EnsureDefaults(p, Catalog);
            if (p.profile.displayName == clean) return NameError.None;
            p.profile.displayName = clean;
            if (!PlayerProgressService.TrySave(p)) return NameError.SaveFailed; // the popup stays open, nothing changed
            Changed?.Invoke();
            return NameError.None;
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Changed = null; Purchased = null; Equipped = null; CollectionCompleted = null; Catalog = null; s_Busy = false; LastCollectionReward = 0; }

        /// <summary>Tests: forget the registered catalog so the next Configure re-runs the migration.</summary>
        public static void ResetForTests() { Catalog = null; s_Busy = false; }
#endif
    }
}

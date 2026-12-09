using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionPals.Core
{
    public enum RewardKind { Coins, Undo, Shuffle, MagicMatch }

    /// <summary>One grant: an amount of coins or booster charges.</summary>
    [Serializable]
    public sealed class RewardItem
    {
        public RewardKind kind;
        public int amount;

        public RewardItem() { }
        public RewardItem(RewardKind kind, int amount) { this.kind = kind; this.amount = amount; }
        public bool IsValid => amount > 0 && Enum.IsDefined(typeof(RewardKind), kind);
        public override string ToString() => kind + " x" + amount;
    }

    /// <summary>What one gift contains (one item, or a bundle such as the Grand Magic Chest).</summary>
    [Serializable]
    public sealed class RewardBundle
    {
        public List<RewardItem> items = new List<RewardItem>();

        public RewardBundle() { }
        public RewardBundle(params RewardItem[] items) { this.items = new List<RewardItem>(items); }

        public bool IsValid
        {
            get
            {
                if (items == null || items.Count == 0) return false;
                foreach (var i in items) if (i == null || !i.IsValid) return false;
                return true;
            }
        }

        public int Amount(RewardKind kind)
        {
            int n = 0;
            if (items != null) foreach (var i in items) if (i != null && i.kind == kind) n += i.amount;
            return n;
        }

        public RewardBundle Clone()
        {
            var b = new RewardBundle();
            if (items != null) foreach (var i in items) if (i != null) b.items.Add(new RewardItem(i.kind, i.amount));
            return b;
        }

        public override string ToString() => items == null ? "(empty)" : string.Join(" + ", items);
    }

    /// <summary>A candidate reward and its relative weight in a day's table.</summary>
    [Serializable]
    public sealed class WeightedRewardEntry
    {
        public RewardBundle reward = new RewardBundle();
        [Min(0)] public int weight = 1;

        public WeightedRewardEntry() { }
        public WeightedRewardEntry(int weight, params RewardItem[] items) { this.weight = weight; reward = new RewardBundle(items); }
    }

    /// <summary>Reward table of one day of the cycle.</summary>
    [Serializable]
    public sealed class DailyRewardDay
    {
        public WeightedRewardEntry[] entries = new WeightedRewardEntry[0];
    }

    /// <summary>
    /// The three gifts offered for one claim. Generated once, persisted before the player sees it, so closing the panel,
    /// restarting the app or switching scenes never rerolls it. Its id doubles as the claim transaction id.
    /// </summary>
    [Serializable]
    public sealed class DailyRewardOffer
    {
        public string offerId = "";
        public long dayKey;
        public int cycleId;
        public int cycleDay;
        public List<RewardBundle> gifts = new List<RewardBundle>();

        public bool IsGrand(int daysPerCycle) => cycleDay >= daysPerCycle;
    }

    /// <summary>Daily Magic Rewards state, stored inside the single progress save (atomic with coins / boosters).</summary>
    [Serializable]
    public sealed class DailyRewardSaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        /// <summary>The feature introduction was shown (first auto-open after unlocking).</summary>
        public bool introduced;
        /// <summary>Increments after each Grand Magic Chest.</summary>
        public int cycleId;
        /// <summary>Days claimed in the current cycle (0 … daysPerCycle − 1).</summary>
        public int completedDays;
        public int totalClaims;
        public int cyclesCompleted;
        /// <summary>Reward-calendar day of the last claim (−1 = never claimed).</summary>
        public long lastClaimDayKey = -1;
        public long lastClaimUtcTicks;
        /// <summary>Latest UTC time this device reported (best-effort clock rollback detection).</summary>
        public long lastObservedUtcTicks;
        public bool hasOffer;
        public DailyRewardOffer offer = new DailyRewardOffer();
        public int lastSelectedGift = -1;
        public string lastTransactionId = "";
        public RewardBundle lastReward = new RewardBundle();
        public int lastRewardCycleDay;
        public bool lastRewardWasGrand;
        /// <summary>A claim was committed but its reveal was not acknowledged yet (app closed mid-animation): show it again, never re-grant.</summary>
        public bool pendingReveal;
        /// <summary>Recent claim transaction ids (bounded): a transaction is applied at most once.</summary>
        public List<string> processedTransactions = new List<string>();
    }
}

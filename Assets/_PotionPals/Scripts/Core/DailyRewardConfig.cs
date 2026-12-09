using System;
using PotionPals.Audio;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// Data for Daily Magic Rewards: unlock, cycle length, reward tables (weights editable in the Inspector), Grand Magic Chest,
    /// reset time zone, auto-open behaviour, animation timings and audio cues. Logic never hardcodes rewards; it validates this
    /// asset before generating an offer or committing a claim.
    /// </summary>
    [CreateAssetMenu(menuName = "Potion Pals/Daily Reward Config", fileName = "DRC_DailyMagicRewards")]
    public sealed class DailyRewardConfig : ScriptableObject
    {
        [Header("Rules")]
        [Tooltip("Unlocks once this many tutorial levels are completed (4 = after Tutorial Level 4).")]
        public int unlockAfterTutorialLevel = 4;
        [Min(1)] public int daysPerCycle = 7;
        [Min(1)] public int giftCount = 3;
        [Tooltip("Reward day boundary as an offset from UTC in minutes (420 = UTC+7, midnight in Vietnam).")]
        public int resetUtcOffsetMinutes = 420;
        [Tooltip("A device clock that goes back further than this is treated as a rollback (no claim until it catches up).")]
        public int rollbackToleranceMinutes = 10;
        [Tooltip("Open the panel by itself on Home when a reward is waiting (never during a level or over another popup).")]
        public bool autoOpen = true;
        [Tooltip("Delay after Home finished its transition before the auto-open check.")]
        public float autoOpenDelay = 0.9f;

        [Header("Reward tables (days 1 … daysPerCycle − 1)")]
        public DailyRewardDay[] days = new DailyRewardDay[0];

        [Header("Grand Magic Chest (last day)")]
        [Tooltip("Every Grand Chest contains at least this.")]
        public RewardBundle grandChest = new RewardBundle();
        [Tooltip("Optional small bonus added to each Grand Chest (weighted, may be empty).")]
        public WeightedRewardEntry[] grandChestBonus = new WeightedRewardEntry[0];

        [Header("Animation (seconds)")]
        public float selectFeedback = 0.08f;
        public float moveToCenter = 0.25f;
        public float anticipationShake = 0.26f;
        public float opening = 0.24f;
        public float rewardReveal = 0.34f;
        [Range(1, 12)] public int flyingCoins = 9;
        public float coinFlight = 0.62f;

        [Header("Audio")]
        public Sfx panelOpen = Sfx.Popup;
        public Sfx panelClose = Sfx.PopupClose;
        public Sfx giftTap = Sfx.TilePress;
        public Sfx giftShake = Sfx.ChestCharge;
        public Sfx giftOpen = Sfx.ChestOpen;
        public Sfx magicReveal = Sfx.RewardReveal;
        public Sfx coinCollect = Sfx.MatchSparkle;
        public Sfx boosterReward = Sfx.BoosterUnlock;
        public Sfx grandCelebration = Sfx.VictoryJingle;

        /// <summary>Table of a cycle day (1-based). Null for the Grand Chest day.</summary>
        public DailyRewardDay Day(int cycleDay) => cycleDay >= 1 && cycleDay < daysPerCycle && days != null && cycleDay - 1 < days.Length ? days[cycleDay - 1] : null;

        /// <summary>True when every table can produce a valid reward (claims are refused otherwise).</summary>
        public bool Validate(out string error)
        {
            error = null;
            if (daysPerCycle < 1) { error = "daysPerCycle < 1"; return false; }
            if (giftCount < 1) { error = "giftCount < 1"; return false; }
            if (resetUtcOffsetMinutes < -12 * 60 || resetUtcOffsetMinutes > 14 * 60) { error = "reset offset out of range"; return false; }
            if (days == null || days.Length < daysPerCycle - 1) { error = "missing day tables"; return false; }
            for (int d = 0; d < daysPerCycle - 1; d++)
                if (!ValidTable(days[d]?.entries, false, out var e)) { error = "day " + (d + 1) + ": " + e; return false; }
            if (grandChest == null || !grandChest.IsValid) { error = "grand chest reward invalid"; return false; }
            if (!ValidTable(grandChestBonus, true, out var be)) { error = "grand chest bonus: " + be; return false; }
            return true;
        }

        private static bool ValidTable(WeightedRewardEntry[] entries, bool mayBeEmpty, out string error)
        {
            error = null;
            if (entries == null || entries.Length == 0) { if (mayBeEmpty) return true; error = "no entries"; return false; }
            long total = 0;
            foreach (var e in entries)
            {
                if (e == null || e.weight < 0) { error = "negative weight"; return false; }
                if (e.weight > 0 && (e.reward == null || !e.reward.IsValid)) { error = "invalid reward"; return false; }
                total += e.weight;
            }
            if (total <= 0) { error = "all weights are zero"; return false; }
            if (total > int.MaxValue) { error = "weights too large"; return false; }
            return true;
        }

        /// <summary>The initial balance (also used by the builder when the asset is created).</summary>
        public void ApplyDefaults()
        {
            RewardItem C(int n) => new RewardItem(RewardKind.Coins, n);
            RewardItem U(int n) => new RewardItem(RewardKind.Undo, n);
            RewardItem S(int n) => new RewardItem(RewardKind.Shuffle, n);
            RewardItem M(int n) => new RewardItem(RewardKind.MagicMatch, n);
            WeightedRewardEntry W(int w, RewardItem i) => new WeightedRewardEntry(w, i);
            days = new[]
            {
                new DailyRewardDay { entries = new[] { W(50, C(50)), W(35, C(75)), W(15, C(100)) } },
                new DailyRewardDay { entries = new[] { W(40, C(50)), W(30, C(100)), W(20, C(150)), W(10, U(1)) } },
                new DailyRewardDay { entries = new[] { W(40, C(100)), W(30, C(150)), W(15, C(200)), W(15, S(1)) } },
                new DailyRewardDay { entries = new[] { W(35, C(100)), W(30, C(200)), W(20, C(250)), W(15, M(1)) } },
                new DailyRewardDay { entries = new[] { W(35, C(150)), W(30, C(200)), W(20, C(300)), W(15, U(2)) } },
                new DailyRewardDay { entries = new[] { W(35, C(200)), W(30, C(300)), W(20, C(400)), W(15, S(2)) } },
            };
            grandChest = new RewardBundle(C(500), U(1), S(1), M(1));
            grandChestBonus = new[] { W(60, C(50)), W(25, C(100)), W(15, M(1)) };
        }
    }
}

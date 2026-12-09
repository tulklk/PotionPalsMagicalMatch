using System;
using System.Collections.Generic;

namespace PotionPals.Core
{
    /// <summary>Chest shown on a milestone day of the Daily Magic Streak (None = a progress-only rune day).</summary>
    public enum StreakChestTier { None, Bronze, Silver, Golden, Legendary }

    /// <summary>
    /// A milestone reward the player has EARNED but not yet claimed. Created in the same save as the streak progress, so it can
    /// never be lost (app closed, missed day, new cycle) and its transaction id makes the claim idempotent.
    /// </summary>
    [Serializable]
    public sealed class StreakPendingReward
    {
        public string transactionId = "";
        public int cycleId;
        public int cycleDay;
        public StreakChestTier chest;
        public RewardBundle reward = new RewardBundle();
        /// <summary>Calendar day (reset time zone) on which it was earned.</summary>
        public long earnedDayKey;

        public bool IsValid => !string.IsNullOrEmpty(transactionId) && reward != null && reward.IsValid;

        public StreakPendingReward Clone() => new StreakPendingReward
        {
            transactionId = transactionId, cycleId = cycleId, cycleDay = cycleDay, chest = chest,
            reward = reward != null ? reward.Clone() : new RewardBundle(), earnedDayKey = earnedDayKey,
        };
    }

    /// <summary>
    /// Daily Magic Streak state, stored inside the single progress save (v5) — atomic with coins and booster charges.
    /// Missing in older saves: JsonUtility creates it with these defaults (streak 0, locked until observed), nothing is reset.
    /// </summary>
    [Serializable]
    public sealed class DailyStreakSaveData
    {
        public const int CurrentVersion = 1;
        public const int MaxRememberedTransactions = 64;

        public int version = CurrentVersion;
        /// <summary>The feature was observed unlocked (first Home visit / victory after the unlock level).</summary>
        public bool unlocked;

        // ---- streak
        /// <summary>Consecutive calendar days with an eligible victory, as of <see cref="lastEligibleDayKey"/>.</summary>
        public int currentStreak;
        /// <summary>Lifetime best, never lowered by a reset.</summary>
        public int longestStreak;
        /// <summary>Calendar day (reset time zone) of the last counted victory; −1 = never.</summary>
        public long lastEligibleDayKey = -1;
        public long lastEligibleUtcTicks;
        public int totalEligibleDays;
        /// <summary>The last counted victory started a new journey after a missed day (gentle "begin again" message).</summary>
        public bool lastWinRestarted;

        // ---- 7-day reward cycle
        /// <summary>Increments whenever a new cycle starts (after Day 7, or after a missed day).</summary>
        public int cycleId;
        /// <summary>Days completed in the current cycle (0 … daysPerCycle). Stays at daysPerCycle until the next eligible day.</summary>
        public int cycleDay;
        public int cyclesCompleted;
        public int milestonesEarned;

        // ---- rewards
        /// <summary>Earned, not yet claimed (oldest first). Survive missed days and cycle resets.</summary>
        public List<StreakPendingReward> pending = new List<StreakPendingReward>();
        /// <summary>Claimed transaction ids (bounded): a reward is applied at most once.</summary>
        public List<string> claimedTransactions = new List<string>();
        public int totalClaims;
        /// <summary>The last committed claim, replayed if the app closed during its presentation (never re-granted).</summary>
        public StreakPendingReward lastClaim = new StreakPendingReward();
        public bool pendingReveal;

        // ---- presentation / clock
        /// <summary>Eligible days the popup has already celebrated (the counter animates the difference once).</summary>
        public int presentedEligibleDays;
        /// <summary>Latest UTC time this device reported (best-effort clock rollback detection).</summary>
        public long lastObservedUtcTicks;
    }

    /// <summary>What a victory did to the streak.</summary>
    public enum StreakVictoryStatus { Counted, Locked, NotEligibleLevel, AlreadyCountedToday, ClockRollback, InvalidConfig, SaveFailed }

    public readonly struct StreakVictoryResult
    {
        public readonly StreakVictoryStatus Status;
        public readonly int Streak;
        public readonly int CycleDay;
        public readonly bool Restarted;
        public readonly StreakPendingReward Earned;
        public bool Counted => Status == StreakVictoryStatus.Counted;

        public StreakVictoryResult(StreakVictoryStatus status, int streak = 0, int cycleDay = 0, bool restarted = false, StreakPendingReward earned = null)
        {
            Status = status; Streak = streak; CycleDay = cycleDay; Restarted = restarted; Earned = earned;
        }

        public override string ToString() => Status + " streak=" + Streak + " day=" + CycleDay + (Earned != null ? " earned " + Earned.transactionId : "");
    }

    public enum StreakClaimStatus { Ok, NothingPending, DuplicateTransaction, InvalidReward, SaveFailed }

    public readonly struct StreakClaimResult
    {
        public readonly StreakClaimStatus Status;
        public readonly StreakPendingReward Reward;
        public bool Ok => Status == StreakClaimStatus.Ok;

        public StreakClaimResult(StreakClaimStatus status, StreakPendingReward reward = null) { Status = status; Reward = reward; }
        public override string ToString() => Status + (Reward != null ? " " + Reward.transactionId + " " + Reward.reward : "");
    }
}

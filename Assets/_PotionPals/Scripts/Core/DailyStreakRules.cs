using System;
using System.Collections.Generic;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>What the Daily Magic Streak popup should show (spec states A–G).</summary>
    public enum StreakViewState
    {
        Locked,
        NoProgressToday,  // A
        StreakIncreased,  // B
        RewardAvailable,  // C
        RewardClaimed,    // D (committed claim still being presented)
        CompletedToday,   // E
        CycleCompleted,   // F
        StreakReset,      // G
    }

    /// <summary>
    /// Pure Daily Magic Streak rules on <see cref="PlayerProgressData"/> (no persistence, no UI; EditMode-tested).
    /// <list type="bullet">
    /// <item>Calendar days in the configured zone (UTC+7 by default, the Daily Magic Rewards policy), never "24 hours apart".</item>
    /// <item>Only the first eligible victory of a calendar day counts; a missed full day resets the active streak (and starts a
    /// new reward cycle) before the next victory is counted. Earned rewards are never revoked.</item>
    /// <item>After Day 7 the cycle stays complete until the next eligible day, which starts the next cycle at Day 1.</item>
    /// <item>A milestone becomes a pending reward with a deterministic transaction id (cycle + day) in the same object as the
    /// streak, so the caller saves both atomically; claiming applies it once through the existing inventory.</item>
    /// <item>Clock: a date earlier than the last counted day never counts again, and a device clock that moved backwards beyond
    /// the tolerance is ignored until it catches up. Fully offline, moving the clock forward cannot be prevented.</item>
    /// </list>
    /// </summary>
    public static class DailyStreakRules
    {
        public static long DayKey(DateTime utc, DailyStreakConfig c) => DailyRewardRules.DayKey(utc, c.resetUtcOffsetMinutes);
        public static TimeSpan TimeUntilReset(DateTime utc, DailyStreakConfig c) => DailyRewardRules.TimeUntilReset(utc, c.resetUtcOffsetMinutes);
        public static string TransactionId(int cycleId, int cycleDay) => "DMS-" + cycleId + "-" + cycleDay;

        // ------------------------------------------------------------------ unlock
        /// <summary>The configured unlock level has been completed (or the FTUE is finished and the unlock level lies inside it).</summary>
        public static bool UnlockReached(PlayerProgressData p, DailyStreakConfig c) =>
            p != null && c != null && (c.unlockAfterLevel <= 0 || p.IsLevelCompleted(c.unlockAfterLevel)
                                       || (p.ftueCompleted && c.unlockAfterLevel <= ProgressRules.TutorialLevelCount));

        public static bool IsUnlocked(PlayerProgressData p, DailyStreakConfig c) => p != null && c != null && (p.streak.unlocked || UnlockReached(p, c));

        /// <summary>Persists the unlock once it is reached. True when the save changed.</summary>
        public static bool EnsureUnlocked(PlayerProgressData p, DailyStreakConfig c)
        {
            if (p.streak.unlocked || !UnlockReached(p, c)) return false;
            p.streak.unlocked = true;
            return true;
        }

        // ------------------------------------------------------------------ clock
        public static bool ClockRolledBack(DailyStreakSaveData d, DailyStreakConfig c, DateTime now) =>
            d.lastObservedUtcTicks > 0 && now.Ticks < d.lastObservedUtcTicks - TimeSpan.FromMinutes(Mathf.Max(0, c.rollbackToleranceMinutes)).Ticks;

        /// <summary>Remembers the latest device time. True when the stored value moved forward.</summary>
        public static bool Observe(DailyStreakSaveData d, DateTime now)
        {
            if (now.Ticks <= d.lastObservedUtcTicks) return false;
            d.lastObservedUtcTicks = now.Ticks;
            return true;
        }

        // ------------------------------------------------------------------ derived state
        /// <summary>Today's eligible victory is already counted (also true while the clock shows an earlier day than the last count).</summary>
        public static bool TodayDone(PlayerProgressData p, DailyStreakConfig c, DateTime now) =>
            p.streak.lastEligibleDayKey >= 0 && p.streak.lastEligibleDayKey >= DayKey(now, c);

        /// <summary>At least one full calendar day was missed since the last counted victory.</summary>
        public static bool IsBroken(PlayerProgressData p, DailyStreakConfig c, DateTime now) =>
            p.streak.lastEligibleDayKey >= 0 && DayKey(now, c) > p.streak.lastEligibleDayKey + 1;

        /// <summary>The streak the player has right now (0 after a missed day, before the next victory resets the save).</summary>
        public static int EffectiveStreak(PlayerProgressData p, DailyStreakConfig c, DateTime now) => IsBroken(p, c, now) ? 0 : p.streak.currentStreak;

        /// <summary>Days shown as completed on the 7-day track.</summary>
        public static int TrackCompleted(PlayerProgressData p, DailyStreakConfig c, DateTime now)
        {
            var d = p.streak;
            if (IsBroken(p, c, now)) return 0;                                             // a new journey starts at Day 1
            if (d.cycleDay >= c.daysPerCycle && !TodayDone(p, c, now)) return 0;           // finished cycle: the next day previews a fresh one
            return Mathf.Clamp(d.cycleDay, 0, c.daysPerCycle);
        }

        /// <summary>The slot for "today": the day completed today, or the day the next victory will fill.</summary>
        public static int TodaySlot(PlayerProgressData p, DailyStreakConfig c, DateTime now) =>
            TodayDone(p, c, now) ? Mathf.Clamp(p.streak.cycleDay, 1, c.daysPerCycle) : Mathf.Clamp(TrackCompleted(p, c, now) + 1, 1, c.daysPerCycle);

        public static bool IsPending(DailyStreakSaveData d, string tx) => d.pending != null && d.pending.Exists(r => r != null && r.transactionId == tx);
        public static bool IsClaimed(DailyStreakSaveData d, string tx) => d.claimedTransactions != null && d.claimedTransactions.Contains(tx);

        public static StreakViewState View(PlayerProgressData p, DailyStreakConfig c, DateTime now)
        {
            if (!IsUnlocked(p, c)) return StreakViewState.Locked;
            var d = p.streak;
            if (d.pendingReveal && d.lastClaim != null && d.lastClaim.IsValid) return StreakViewState.RewardClaimed;
            if (d.pending.Count > 0) return StreakViewState.RewardAvailable;
            if (d.totalEligibleDays > d.presentedEligibleDays) return StreakViewState.StreakIncreased;
            if (IsBroken(p, c, now) && (d.currentStreak > 0 || d.cycleDay > 0)) return StreakViewState.StreakReset;
            if (TodayDone(p, c, now)) return d.cycleDay >= c.daysPerCycle ? StreakViewState.CycleCompleted : StreakViewState.CompletedToday;
            return StreakViewState.NoProgressToday;
        }

        /// <summary>Something for the player to see: a chest to claim, an unseen streak increase or an unfinished reveal (Home badge / auto-open).</summary>
        public static bool NeedsAttention(PlayerProgressData p, DailyStreakConfig c) =>
            IsUnlocked(p, c) && (p.streak.pending.Count > 0 || p.streak.pendingReveal || p.streak.totalEligibleDays > p.streak.presentedEligibleDays);

        // ------------------------------------------------------------------ victory
        /// <summary>
        /// Applies one victory to <paramref name="p"/>. Call with the save as it was BEFORE this victory is recorded (the win that
        /// first completes the unlock level unlocks the feature but does not count). Nothing changes unless the result is Counted.
        /// </summary>
        public static StreakVictoryResult RecordVictory(PlayerProgressData p, DailyStreakConfig c, DateTime now, bool guidedTutorial, bool replay)
        {
            if (c == null || !c.Validate(out _)) return new StreakVictoryResult(StreakVictoryStatus.InvalidConfig);
            if (!IsUnlocked(p, c)) return new StreakVictoryResult(StreakVictoryStatus.Locked);
            if ((guidedTutorial && !c.countGuidedTutorialWins) || (replay && !c.countReplays)) return new StreakVictoryResult(StreakVictoryStatus.NotEligibleLevel);
            var d = p.streak;
            if (ClockRolledBack(d, c, now)) return new StreakVictoryResult(StreakVictoryStatus.ClockRollback, d.currentStreak, d.cycleDay);
            long key = DayKey(now, c);
            if (d.lastEligibleDayKey >= 0 && key <= d.lastEligibleDayKey) return new StreakVictoryResult(StreakVictoryStatus.AlreadyCountedToday, d.currentStreak, d.cycleDay);

            // ---- commit (same object as coins / boosters: the caller saves once)
            bool restarted = false;
            if (d.lastEligibleDayKey >= 0 && key > d.lastEligibleDayKey + 1)
            {
                restarted = d.currentStreak > 0 || d.cycleDay > 0;
                d.currentStreak = 0;                                       // missed day(s): the active streak resets first
                if (d.cycleDay > 0) { d.cycleId++; d.cycleDay = 0; }       // …and a new reward cycle begins (pending rewards stay)
            }
            if (d.cycleDay >= c.daysPerCycle) { d.cycleId++; d.cycleDay = 0; } // Day 7 done yesterday: the next cycle starts today
            d.unlocked = true;
            d.currentStreak++;
            d.longestStreak = Mathf.Max(d.longestStreak, d.currentStreak);
            d.cycleDay++;
            d.lastEligibleDayKey = key;
            d.lastEligibleUtcTicks = now.Ticks;
            d.totalEligibleDays++;
            d.lastWinRestarted = restarted;
            Observe(d, now);
            if (d.cycleDay >= c.daysPerCycle) d.cyclesCompleted++;

            StreakPendingReward earned = null;
            var def = c.Day(d.cycleDay);
            if (def != null && def.IsMilestone)
            {
                string tx = TransactionId(d.cycleId, d.cycleDay);
                if (!IsClaimed(d, tx) && !IsPending(d, tx))
                {
                    earned = new StreakPendingReward { transactionId = tx, cycleId = d.cycleId, cycleDay = d.cycleDay, chest = def.chest, reward = def.reward.Clone(), earnedDayKey = key };
                    d.pending.Add(earned);
                    d.milestonesEarned++;
                }
            }
            return new StreakVictoryResult(StreakVictoryStatus.Counted, d.currentStreak, d.cycleDay, restarted, earned?.Clone());
        }

        // ------------------------------------------------------------------ claim
        /// <summary>
        /// Claims the oldest pending reward (or <paramref name="transactionId"/>): grant + bookkeeping in <paramref name="p"/>; the caller
        /// persists it. A transaction already claimed is refused (and dropped from the pending list).
        /// </summary>
        public static StreakClaimResult Claim(PlayerProgressData p, string transactionId = null, bool randomBoosters = false)
        {
            var d = p.streak;
            if (d.pending == null || d.pending.Count == 0)
                return new StreakClaimResult(!string.IsNullOrEmpty(transactionId) && IsClaimed(d, transactionId) ? StreakClaimStatus.DuplicateTransaction : StreakClaimStatus.NothingPending);
            int i = string.IsNullOrEmpty(transactionId) ? 0 : d.pending.FindIndex(r => r != null && r.transactionId == transactionId);
            if (i < 0) return new StreakClaimResult(IsClaimed(d, transactionId) ? StreakClaimStatus.DuplicateTransaction : StreakClaimStatus.NothingPending);
            var r = d.pending[i];
            if (r == null || !r.IsValid) { d.pending.RemoveAt(i); return new StreakClaimResult(StreakClaimStatus.InvalidReward); }
            if (IsClaimed(d, r.transactionId)) { d.pending.RemoveAt(i); return new StreakClaimResult(StreakClaimStatus.DuplicateTransaction); }

            var reward = r.Clone();
            if (randomBoosters) RandomizeBoosters(p, reward);  // decided once, saved with the claim (shown the same way again)
            RewardGrants.Apply(p, reward.reward);              // the single wallet / booster inventory
            d.pending.RemoveAt(i);
            if (d.claimedTransactions == null) d.claimedTransactions = new List<string>();
            d.claimedTransactions.Add(reward.transactionId);
            while (d.claimedTransactions.Count > DailyStreakSaveData.MaxRememberedTransactions) d.claimedTransactions.RemoveAt(0);
            d.totalClaims++;
            d.lastClaim = reward.Clone();
            d.pendingReveal = true;
            return new StreakClaimResult(StreakClaimStatus.Ok, reward);
        }

        /// <summary>
        /// Each booster item becomes a random booster the player has unlocked (coins untouched). Deterministic per transaction
        /// (FNV-1a of its id), so the same claim can never roll twice; nothing unlocked → the configured booster stays.
        /// </summary>
        public static void RandomizeBoosters(PlayerProgressData p, StreakPendingReward r)
        {
            if (r?.reward?.items == null) return;
            var pool = new List<RewardKind>(3);
            if (p.IsBoosterUnlocked(BoosterType.Undo)) pool.Add(RewardKind.Undo);
            if (p.IsBoosterUnlocked(BoosterType.Shuffle)) pool.Add(RewardKind.Shuffle);
            if (p.IsBoosterUnlocked(BoosterType.MagicMatch)) pool.Add(RewardKind.MagicMatch);
            if (pool.Count == 0) return;
            uint h = 2166136261u;
            foreach (char ch in r.transactionId ?? "") { h ^= ch; h *= 16777619u; }
            for (int i = 0; i < r.reward.items.Count; i++)
            {
                var it = r.reward.items[i];
                if (it == null || it.kind == RewardKind.Coins) continue;
                h ^= (uint)(i + 1) * 2654435761u; h *= 16777619u;
                it.kind = pool[(int)(h % (uint)pool.Count)];
            }
        }

        /// <summary>Repairs a save from an older build (null lists) without touching progress.</summary>
        public static void Normalize(DailyStreakSaveData d)
        {
            if (d.pending == null) d.pending = new List<StreakPendingReward>();
            d.pending.RemoveAll(r => r == null);
            if (d.claimedTransactions == null) d.claimedTransactions = new List<string>();
            if (d.lastClaim == null) { d.lastClaim = new StreakPendingReward(); d.pendingReveal = false; }
            d.currentStreak = Mathf.Max(0, d.currentStreak);
            d.longestStreak = Mathf.Max(d.longestStreak, d.currentStreak);
            d.cycleDay = Mathf.Max(0, d.cycleDay);
            d.presentedEligibleDays = Mathf.Clamp(d.presentedEligibleDays, 0, Mathf.Max(0, d.totalEligibleDays));
            if (d.version < DailyStreakSaveData.CurrentVersion) d.version = DailyStreakSaveData.CurrentVersion;
        }
    }

    /// <summary>
    /// Daily Magic Streak on top of the progress save: every change goes through <see cref="PlayerProgressService.TrySave"/>
    /// (one JSON value), so progress, the earned reward and later the claimed reward + coins / boosters land together or not at all.
    /// The clock is injectable (EditMode tests). No MonoBehaviour, no singleton object.
    /// </summary>
    public static class DailyStreakService
    {
        public static IDailyClock Clock { get; set; } = new SystemDailyClock();
        public static DateTime Now => Clock.UtcNow;

        /// <summary>Raised after any persisted change (victory counted, unlock, claim, acknowledgement).</summary>
        public static event Action Changed;
        /// <summary>Raised after a counted victory was saved.</summary>
        public static event Action<StreakVictoryResult> Progressed;

        public static void ResetProviders() => Clock = new SystemDailyClock();

        public static StreakViewState View(DailyStreakConfig c) => DailyStreakRules.View(PlayerProgressService.Load(), c, Now);

        /// <summary>The level victory hook (before the level win itself is recorded). Saves only when something changed.</summary>
        public static StreakVictoryResult RecordVictory(DailyStreakConfig c, bool guidedTutorial, bool replay)
        {
            var p = PlayerProgressService.Load();
            var r = DailyStreakRules.RecordVictory(p, c, Now, guidedTutorial, replay);
            if (!r.Counted) return r;
            if (!PlayerProgressService.TrySave(p)) return new StreakVictoryResult(StreakVictoryStatus.SaveFailed); // nothing persisted: not counted
            Changed?.Invoke();
            Progressed?.Invoke(r);
            return r;
        }

        /// <summary>After the level win was recorded: unlocks the feature the moment the unlock level is completed (not counted).</summary>
        public static void Sync(DailyStreakConfig c)
        {
            if (c == null) return;
            var p = PlayerProgressService.Load();
            bool changed = DailyStreakRules.EnsureUnlocked(p, c);
            if (Now.Ticks - p.streak.lastObservedUtcTicks >= TimeSpan.TicksPerHour) changed |= DailyStreakRules.Observe(p.streak, Now);
            if (changed && PlayerProgressService.TrySave(p)) Changed?.Invoke();
        }

        /// <summary>Validate → grant + bookkeeping → persist → notify. The animation is played by the caller only after Ok.</summary>
        public static StreakClaimResult Claim(string transactionId = null, bool randomBoosters = false)
        {
            var p = PlayerProgressService.Load();
            var r = DailyStreakRules.Claim(p, transactionId, randomBoosters);
            if (!r.Ok)
            {
                if (r.Status == StreakClaimStatus.DuplicateTransaction || r.Status == StreakClaimStatus.InvalidReward) PlayerProgressService.TrySave(p); // drop the stale entry
                return r;
            }
            if (!PlayerProgressService.TrySave(p)) return new StreakClaimResult(StreakClaimStatus.SaveFailed); // in-memory copy dropped: nothing granted
            Changed?.Invoke();
            return r;
        }

        /// <summary>The claim presentation finished (Continue / Close / skip): it is never replayed again.</summary>
        public static void AcknowledgeReveal()
        {
            var p = PlayerProgressService.Load();
            if (!p.streak.pendingReveal) return;
            p.streak.pendingReveal = false;
            if (PlayerProgressService.TrySave(p)) Changed?.Invoke();
        }

        /// <summary>The popup celebrated the latest streak increase.</summary>
        public static void MarkPresented()
        {
            var p = PlayerProgressService.Load();
            if (p.streak.presentedEligibleDays >= p.streak.totalEligibleDays) return;
            p.streak.presentedEligibleDays = p.streak.totalEligibleDays;
            if (PlayerProgressService.TrySave(p)) Changed?.Invoke();
        }

        public static void NotifyChanged() => Changed?.Invoke();

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Changed = null; Progressed = null; ResetProviders(); }
#endif
    }
}

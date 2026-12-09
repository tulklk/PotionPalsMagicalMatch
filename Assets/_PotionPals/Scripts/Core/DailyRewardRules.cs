using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionPals.Core
{
    public enum DailyRewardStatus { Locked, Available, Claimed, ClockRollback }

    public enum ClaimStatus { Ok, Locked, AlreadyClaimed, ClockRollback, NoOffer, OfferMismatch, InvalidGift, InvalidConfig, DuplicateTransaction, SaveFailed }

    public readonly struct ClaimResult
    {
        public readonly ClaimStatus Status;
        public readonly RewardBundle Reward;
        public readonly int CycleDay;
        public readonly bool Grand;
        public readonly string TransactionId;
        public bool Ok => Status == ClaimStatus.Ok;

        public ClaimResult(ClaimStatus status, RewardBundle reward = null, int cycleDay = 0, bool grand = false, string tx = null)
        {
            Status = status; Reward = reward; CycleDay = cycleDay; Grand = grand; TransactionId = tx;
        }

        public override string ToString() => Status + (Reward != null ? " " + Reward : "");
    }

    /// <summary>Time source (UTC). Injected so QA / tests never touch the OS clock.</summary>
    public interface IDailyClock { DateTime UtcNow { get; } }

    public sealed class SystemDailyClock : IDailyClock { public DateTime UtcNow => DateTime.UtcNow; }

    /// <summary>Settable clock for tests and the Editor debug tool.</summary>
    public sealed class FakeDailyClock : IDailyClock
    {
        public DateTime UtcNow { get; set; }
        public FakeDailyClock(DateTime utc) { UtcNow = DateTime.SpecifyKind(utc, DateTimeKind.Utc); }
        public void Advance(TimeSpan t) => UtcNow += t;
    }

    /// <summary>Random source for offers. Never touches UnityEngine.Random (the level generator keeps its own state).</summary>
    public interface IRewardRandom { int Next(int maxExclusive); }

    public sealed class SystemRewardRandom : IRewardRandom
    {
        private readonly System.Random _rng;
        public SystemRewardRandom(int? seed = null) { _rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random(); }
        public int Next(int maxExclusive) => _rng.Next(maxExclusive);
    }

    /// <summary>
    /// Pure Daily Magic Rewards rules on <see cref="PlayerProgressData"/> (no persistence, no UI; EditMode-tested).
    /// <list type="bullet">
    /// <item>A "reward day" is a calendar day in the configured time zone (UTC+7 by default): one claim per day key.</item>
    /// <item>Missing days never resets the cycle and never stacks rewards; after the Grand Chest the next day starts day 1.</item>
    /// <item>The offer (three gifts) is generated once per cycle day and kept until claimed: never rerolled.</item>
    /// <item>A claim applies coins / boosters and the daily progress to the same data object, so the caller saves them atomically.</item>
    /// </list>
    /// </summary>
    public static class DailyRewardRules
    {
        public const int MaxRememberedTransactions = 16;
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // ------------------------------------------------------------------ calendar
        public static long DayKey(DateTime utc, int offsetMinutes)
        {
            long minutes = (long)Math.Floor((utc - Epoch).TotalMinutes) + offsetMinutes;
            return minutes >= 0 ? minutes / 1440 : (minutes - 1439) / 1440; // floor division
        }

        public static DateTime NextResetUtc(DateTime utc, int offsetMinutes) =>
            Epoch.AddMinutes((DayKey(utc, offsetMinutes) + 1) * 1440 - offsetMinutes);

        public static TimeSpan TimeUntilReset(DateTime utc, int offsetMinutes)
        {
            var t = NextResetUtc(utc, offsetMinutes) - utc;
            return t < TimeSpan.Zero ? TimeSpan.Zero : t;
        }

        /// <summary>"HH:mm:ss" without culture-dependent formatting.</summary>
        public static string FormatCountdown(TimeSpan t)
        {
            long s = Math.Max(0L, (long)Math.Ceiling(t.TotalSeconds));
            if (s > 99 * 3600 + 3599) s = 99 * 3600 + 3599;
            return (s / 3600).ToString("00") + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        // ------------------------------------------------------------------ state
        public static bool IsUnlocked(PlayerProgressData p, DailyRewardConfig c) =>
            p != null && c != null && (p.ftueCompleted || p.tutorialLevelsCompleted >= c.unlockAfterTutorialLevel);

        public static int CycleDay(DailyRewardSaveData d, DailyRewardConfig c) => Mathf.Clamp(d.completedDays, 0, c.daysPerCycle - 1) + 1;

        public static bool ClockRolledBack(DailyRewardSaveData d, DailyRewardConfig c, DateTime now) =>
            d.lastObservedUtcTicks > 0 && now.Ticks < d.lastObservedUtcTicks - TimeSpan.FromMinutes(Mathf.Max(0, c.rollbackToleranceMinutes)).Ticks;

        public static DailyRewardStatus Status(PlayerProgressData p, DailyRewardConfig c, DateTime now)
        {
            if (!IsUnlocked(p, c)) return DailyRewardStatus.Locked;
            var d = p.dailyRewards;
            if (ClockRolledBack(d, c, now)) return DailyRewardStatus.ClockRollback;
            return d.lastClaimDayKey >= DayKey(now, c.resetUtcOffsetMinutes) ? DailyRewardStatus.Claimed : DailyRewardStatus.Available;
        }

        /// <summary>Days shown as completed on the track (all seven right after the Grand Chest, until the next cycle starts).</summary>
        public static int CompletedOnTrack(PlayerProgressData p, DailyRewardConfig c, DateTime now)
        {
            var d = p.dailyRewards;
            bool claimedToday = Status(p, c, now) == DailyRewardStatus.Claimed;
            return claimedToday && d.lastRewardWasGrand ? c.daysPerCycle : Mathf.Clamp(d.completedDays, 0, c.daysPerCycle);
        }

        /// <summary>Remembers the latest device time (rollback detection). Returns true when the stored value moved forward.</summary>
        public static bool Observe(DailyRewardSaveData d, DateTime now)
        {
            if (now.Ticks <= d.lastObservedUtcTicks) return false;
            d.lastObservedUtcTicks = now.Ticks;
            return true;
        }

        // ------------------------------------------------------------------ offer
        /// <summary>
        /// The persisted offer for today, created if needed (<paramref name="created"/> = caller must save before showing it).
        /// An unclaimed offer from an earlier day is kept for the same cycle day (re-dated, never rerolled). Null when nothing is claimable.
        /// </summary>
        public static DailyRewardOffer EnsureOffer(PlayerProgressData p, DailyRewardConfig c, DateTime now, IRewardRandom rng, out bool created)
        {
            created = false;
            if (Status(p, c, now) != DailyRewardStatus.Available || !c.Validate(out _)) return null;
            var d = p.dailyRewards;
            long key = DayKey(now, c.resetUtcOffsetMinutes);
            int day = CycleDay(d, c);
            if (d.hasOffer && d.offer != null && d.offer.cycleId == d.cycleId && d.offer.cycleDay == day
                && d.offer.gifts != null && d.offer.gifts.Count == c.giftCount && d.offer.gifts.TrueForAll(g => g != null && g.IsValid))
            {
                if (d.offer.dayKey != key) { d.offer.dayKey = key; created = true; }
                return d.offer;
            }
            var offer = new DailyRewardOffer { dayKey = key, cycleId = d.cycleId, cycleDay = day };
            for (int i = 0; i < c.giftCount; i++) offer.gifts.Add(GiftFor(c, day, rng));
            offer.offerId = "DR-" + d.cycleId + "-" + day + "-" + key + "-" + rng.Next(int.MaxValue).ToString("x8");
            d.offer = offer;
            d.hasOffer = true;
            Observe(d, now);
            created = true;
            return offer;
        }

        private static RewardBundle GiftFor(DailyRewardConfig c, int day, IRewardRandom rng)
        {
            if (day >= c.daysPerCycle)
            {
                var grand = c.grandChest.Clone();
                var bonus = Pick(c.grandChestBonus, rng);
                if (bonus != null) grand.items.AddRange(bonus.items);
                return grand;
            }
            return Pick(c.Day(day).entries, rng);
        }

        /// <summary>Weighted pick (weight 0 = never). Null for an empty / all-zero table.</summary>
        public static RewardBundle Pick(WeightedRewardEntry[] entries, IRewardRandom rng)
        {
            if (entries == null) return null;
            int total = 0;
            foreach (var e in entries) if (e != null && e.weight > 0) total += e.weight;
            if (total <= 0) return null;
            int r = rng.Next(total);
            foreach (var e in entries)
            {
                if (e == null || e.weight <= 0) continue;
                if (r < e.weight) return e.reward.Clone();
                r -= e.weight;
            }
            return null;
        }

        // ------------------------------------------------------------------ claim
        /// <summary>
        /// Validates and applies one claim to <paramref name="p"/> (coins / booster charges + daily progress, all in the same
        /// object). Nothing is changed unless the result is <see cref="ClaimStatus.Ok"/>. The caller persists <paramref name="p"/>.
        /// </summary>
        public static ClaimResult Claim(PlayerProgressData p, DailyRewardConfig c, DateTime now, string offerId, int giftIndex)
        {
            if (c == null || !c.Validate(out _)) return new ClaimResult(ClaimStatus.InvalidConfig);
            var status = Status(p, c, now);
            if (status == DailyRewardStatus.Locked) return new ClaimResult(ClaimStatus.Locked);
            if (status == DailyRewardStatus.ClockRollback) return new ClaimResult(ClaimStatus.ClockRollback);
            if (status == DailyRewardStatus.Claimed) return new ClaimResult(ClaimStatus.AlreadyClaimed);
            var d = p.dailyRewards;
            if (d.processedTransactions != null && d.processedTransactions.Contains(offerId)) return new ClaimResult(ClaimStatus.DuplicateTransaction);
            if (!d.hasOffer || d.offer == null || string.IsNullOrEmpty(d.offer.offerId)) return new ClaimResult(ClaimStatus.NoOffer);
            if (d.offer.offerId != offerId || d.offer.cycleId != d.cycleId || d.offer.cycleDay != CycleDay(d, c)) return new ClaimResult(ClaimStatus.OfferMismatch);
            if (giftIndex < 0 || d.offer.gifts == null || giftIndex >= d.offer.gifts.Count) return new ClaimResult(ClaimStatus.InvalidGift);
            var reward = d.offer.gifts[giftIndex];
            if (reward == null || !reward.IsValid) return new ClaimResult(ClaimStatus.InvalidConfig);

            // ---- commit (same object: coins, boosters and daily progress are saved together)
            reward = reward.Clone();
            Grant(p, reward);
            int day = d.offer.cycleDay;
            bool grand = day >= c.daysPerCycle;
            d.lastClaimDayKey = DayKey(now, c.resetUtcOffsetMinutes);
            d.lastClaimUtcTicks = now.Ticks;
            Observe(d, now);
            d.totalClaims++;
            d.lastSelectedGift = giftIndex;
            d.lastTransactionId = offerId;
            d.lastReward = reward.Clone();
            d.lastRewardCycleDay = day;
            d.lastRewardWasGrand = grand;
            d.pendingReveal = true;
            if (d.processedTransactions == null) d.processedTransactions = new List<string>();
            d.processedTransactions.Add(offerId);
            while (d.processedTransactions.Count > MaxRememberedTransactions) d.processedTransactions.RemoveAt(0);
            d.hasOffer = false;
            d.offer = new DailyRewardOffer();
            if (grand) { d.completedDays = 0; d.cycleId++; d.cyclesCompleted++; }
            else d.completedDays = Mathf.Clamp(d.completedDays + 1, 0, c.daysPerCycle - 1);
            return new ClaimResult(ClaimStatus.Ok, reward, day, grand, offerId);
        }

        /// <summary>Adds a reward to the single inventory (coins / booster charges). Charges of a booster that is still locked are kept for later.</summary>
        public static void Grant(PlayerProgressData p, RewardBundle reward) => RewardGrants.Apply(p, reward);
    }

    /// <summary>
    /// Daily Magic Rewards on top of the progress save: every write goes through <see cref="PlayerProgressService.TrySave"/>
    /// (one JSON value), so a claim either lands completely — reward and "claimed" together — or not at all.
    /// Clock / random are injectable (tests, Editor QA). No MonoBehaviour, no singleton object.
    /// </summary>
    public static class DailyRewardService
    {
        public static IDailyClock Clock { get; set; } = new SystemDailyClock();
        public static IRewardRandom Random { get; set; } = new SystemRewardRandom();
        /// <summary>Raised after any persisted change (claim, offer, acknowledgement, debug edit).</summary>
        public static event Action Changed;

        public static DateTime Now => Clock.UtcNow;

        public static void ResetProviders() { Clock = new SystemDailyClock(); Random = new SystemRewardRandom(); }

        public static DailyRewardStatus GetStatus(DailyRewardConfig c) => DailyRewardRules.Status(PlayerProgressService.Load(), c, Now);

        /// <summary>Today's persisted offer (saved before it is returned). Null when nothing is claimable or the save failed.</summary>
        public static DailyRewardOffer GetOrCreateOffer(DailyRewardConfig c)
        {
            var p = PlayerProgressService.Load();
            var offer = DailyRewardRules.EnsureOffer(p, c, Now, Random, out bool created);
            if (offer == null) return null;
            if (created && !PlayerProgressService.TrySave(p)) return null; // never show gifts that were not persisted (no reroll by force-closing)
            if (created) Changed?.Invoke();
            return offer;
        }

        /// <summary>Validate → commit (reward + progress) → persist → notify. The reveal is played by the caller only after Ok.</summary>
        public static ClaimResult Claim(DailyRewardConfig c, string offerId, int giftIndex)
        {
            var p = PlayerProgressService.Load();
            var r = DailyRewardRules.Claim(p, c, Now, offerId, giftIndex);
            if (!r.Ok) return r;
            if (!PlayerProgressService.TrySave(p)) return new ClaimResult(ClaimStatus.SaveFailed); // in-memory copy dropped: nothing granted
            Changed?.Invoke();
            return r;
        }

        /// <summary>The reveal finished (Continue / Close): a committed reward is never shown as new again.</summary>
        public static void AcknowledgeReveal()
        {
            var p = PlayerProgressService.Load();
            if (!p.dailyRewards.pendingReveal) return;
            p.dailyRewards.pendingReveal = false;
            if (PlayerProgressService.TrySave(p)) Changed?.Invoke();
        }

        public static void MarkIntroduced()
        {
            var p = PlayerProgressService.Load();
            if (p.dailyRewards.introduced) return;
            p.dailyRewards.introduced = true;
            PlayerProgressService.TrySave(p);
        }

        /// <summary>Records the device time on start / resume (rollback detection). Writes at most once per hour of real progress.</summary>
        public static void Observe()
        {
            var p = PlayerProgressService.Load();
            var d = p.dailyRewards;
            if (Now.Ticks - d.lastObservedUtcTicks < TimeSpan.TicksPerHour) return;
            if (DailyRewardRules.Observe(d, Now)) PlayerProgressService.TrySave(p);
        }

        public static void NotifyChanged() => Changed?.Invoke();

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Changed = null; ResetProviders(); }
#endif
    }
}

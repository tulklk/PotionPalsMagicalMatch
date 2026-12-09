using System;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using A = PotionPals.EditorTools.PotionPalsSettingsArt;

namespace PotionPals.Tests
{
    /// <summary>
    /// Daily Magic Streak rules + service: calendar days, eligibility, resets, the 7-day cycle, milestone transactions, claims through
    /// the single inventory, rollback / midnight, save migration and the built assets. Deterministic clock (no OS time).
    /// </summary>
    public class DailyStreakTests
    {
        private DailyStreakConfig _cfg;
        private string _savedJson;
        private bool _hadSave;
        // 10:00 UTC = 17:00 in Vietnam (UTC+7, the default day boundary)
        private static readonly DateTime T0 = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        private static DateTime Day(int n, double hours = 0) => T0.AddDays(n).AddHours(hours);

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<DailyStreakConfig>();
            _cfg.ApplyDefaults();
            _hadSave = PlayerPrefs.HasKey(PlayerProgressService.SaveKey);
            _savedJson = PlayerPrefs.GetString(PlayerProgressService.SaveKey, "");
        }

        [TearDown]
        public void TearDown()
        {
            PlayerProgressService.SaveFaultInjector = null;
            DailyStreakService.ResetProviders();
            if (_hadSave) PlayerPrefs.SetString(PlayerProgressService.SaveKey, _savedJson); else PlayerPrefs.DeleteKey(PlayerProgressService.SaveKey);
            PlayerPrefs.Save();
            UnityEngine.Object.DestroyImmediate(_cfg);
        }

        private static PlayerProgressData Veteran()
        {
            var p = new PlayerProgressData(4, false, false);
            ProgressRules.ClaimApprenticeReward(p); // FTUE done, levels 1–4 completed
            return p;
        }

        private StreakVictoryResult Win(PlayerProgressData p, DateTime now, bool replay = true) => DailyStreakRules.RecordVictory(p, _cfg, now, false, replay);

        // ------------------------------------------------------------------ 1–2: start, first victory, unlock
        [Test]
        public void NewPlayer_StartsAtZero_LockedUntilLevel4()
        {
            var fresh = PlayerProgressData.FreshInstall;
            Assert.AreEqual(0, fresh.streak.currentStreak);
            Assert.AreEqual(0, fresh.streak.longestStreak);
            Assert.AreEqual(StreakViewState.Locked, DailyStreakRules.View(fresh, _cfg, T0));
            for (int l = 0; l < 4; l++)
                Assert.IsFalse(DailyStreakRules.IsUnlocked(new PlayerProgressData(l, false, false), _cfg), "tutorial " + l);
            Assert.AreEqual(StreakVictoryStatus.Locked, Win(new PlayerProgressData(2, false, false), T0, false).Status, "locked: not counted");
            Assert.IsTrue(DailyStreakRules.IsUnlocked(new PlayerProgressData(4, false, false), _cfg), "after completing Level 4");
            Assert.AreEqual(StreakViewState.NoProgressToday, DailyStreakRules.View(Veteran(), _cfg, T0), "state A");
        }

        [Test]
        public void TheVictoryThatCompletesLevel4_UnlocksButDoesNotCount_ThenTheNextOneDoes()
        {
            var p = new PlayerProgressData(3, false, false);                         // Level 4 is the next guided tutorial
            var before = Win(p, T0, false);
            Assert.AreEqual(StreakVictoryStatus.Locked, before.Status, "evaluated on the save before the win");
            ProgressRules.RecordLevelWin(p, 4);                                       // what the FTUE controller does next
            Assert.IsTrue(DailyStreakRules.EnsureUnlocked(p, _cfg));
            Assert.IsTrue(p.streak.unlocked);
            Assert.AreEqual(0, p.streak.currentStreak);
            var r = Win(p, T0.AddHours(1), true);
            Assert.IsTrue(r.Counted, r.ToString());
            Assert.AreEqual(1, r.Streak);
        }

        [Test]
        public void GuidedTutorialWins_DoNotCount_UnlessConfigured()
        {
            var p = Veteran();
            Assert.AreEqual(StreakVictoryStatus.NotEligibleLevel, DailyStreakRules.RecordVictory(p, _cfg, T0, true, false).Status);
            _cfg.countGuidedTutorialWins = true;
            Assert.IsTrue(DailyStreakRules.RecordVictory(p, _cfg, T0, true, false).Counted);
            var q = Veteran(); _cfg.unlockAfterLevel = 5;
            Assert.IsFalse(DailyStreakRules.IsUnlocked(q, _cfg), "the unlock level is configurable");
        }

        [Test]
        public void FirstEligibleVictory_StreakOne_Day1BronzeChestEarned()
        {
            var p = Veteran();
            var r = Win(p, T0);
            Assert.IsTrue(r.Counted);
            Assert.AreEqual(1, p.streak.currentStreak);
            Assert.AreEqual(1, p.streak.longestStreak);
            Assert.AreEqual(1, p.streak.cycleDay);
            Assert.NotNull(r.Earned);
            Assert.AreEqual(StreakChestTier.Bronze, r.Earned.chest);
            Assert.AreEqual(10, r.Earned.reward.Amount(RewardKind.Coins));
            Assert.AreEqual("DMS-0-1", r.Earned.transactionId);
            Assert.AreEqual(StreakViewState.RewardAvailable, DailyStreakRules.View(p, _cfg, T0), "state C");
            Assert.AreEqual(0, p.coins, "earning never grants: the claim does");
        }

        // ------------------------------------------------------------------ 3–8: same day, consecutive, missed, failed, replay
        [Test]
        public void SameDay_MoreVictories_NeitherCountNorDuplicateRewards()
        {
            var p = Veteran();
            Win(p, T0);
            for (int i = 1; i <= 4; i++)
                Assert.AreEqual(StreakVictoryStatus.AlreadyCountedToday, Win(p, T0.AddHours(i * 1.5)).Status);
            Assert.AreEqual(1, p.streak.currentStreak);
            Assert.AreEqual(1, p.streak.pending.Count);
            Assert.AreEqual(1, p.streak.totalEligibleDays);
        }

        [Test]
        public void ConsecutiveCalendarDays_Increase_NotA24HourRule()
        {
            var p = Veteran();
            Win(p, new DateTime(2026, 12, 6, 16, 50, 0, DateTimeKind.Utc));          // 23:50 in Vietnam
            var r = Win(p, new DateTime(2026, 12, 6, 17, 10, 0, DateTimeKind.Utc));  // 00:10 next day, only 20 minutes later
            Assert.IsTrue(r.Counted, "calendar day changed");
            Assert.AreEqual(2, p.streak.currentStreak);
            Assert.IsTrue(Win(p, new DateTime(2026, 12, 8, 2, 0, 0, DateTimeKind.Utc)).Counted, "next day, any hour (09:00 Vietnam)");
            Assert.AreEqual(3, p.streak.currentStreak);
        }

        [TestCase(2)]
        [TestCase(6)]
        public void MissedDays_ResetActiveStreak_BeforeCountingTheNextVictory(int gap)
        {
            var p = Veteran();
            Win(p, Day(0)); Win(p, Day(1)); Win(p, Day(2));
            Assert.AreEqual(3, p.streak.currentStreak);
            Assert.AreEqual(3, DailyStreakRules.EffectiveStreak(p, _cfg, Day(3)), "yesterday counted: still alive today");
            Assert.AreEqual(0, DailyStreakRules.EffectiveStreak(p, _cfg, Day(2 + gap)), "a full day missed: shown as 0");
            Assert.AreEqual(StreakViewState.StreakReset, DailyStreakRules.View(ClaimAll(p), _cfg, Day(2 + gap)), "state G");
            var r = Win(p, Day(2 + gap));
            Assert.IsTrue(r.Counted && r.Restarted);
            Assert.AreEqual(1, p.streak.currentStreak, "reset to 0, then this victory counts");
            Assert.AreEqual(3, p.streak.longestStreak, "longest streak kept");
            Assert.AreEqual(1, p.streak.cycleDay, "a new reward cycle starts at Day 1");
            Assert.AreEqual(1, p.streak.cycleId);
            Assert.IsTrue(p.streak.lastWinRestarted);
        }

        [Test]
        public void NoVictory_NothingChanges_FailedOrAbandonedLevelsNeverCount()
        {
            var p = Veteran();
            var json = JsonUtility.ToJson(p);
            // the streak only moves through RecordVictory (raised by the rules' Victory event): opening, defeat, quit, restart never call it
            Assert.AreEqual(StreakViewState.NoProgressToday, DailyStreakRules.View(p, _cfg, T0));
            Assert.AreEqual(json, JsonUtility.ToJson(p), "reading the state never writes progress");
            Assert.IsFalse(DailyStreakRules.TodayDone(p, _cfg, T0));
        }

        [Test]
        public void ReplayedLevel_Counts_AndAfterEveryLevelIsCompleted_TheStreakContinues()
        {
            var p = Veteran();
            for (int l = 1; l <= ProgressRules.CampaignLevelCount; l++) ProgressRules.RecordLevelWin(p, l);
            for (int d = 0; d < 10; d++) Assert.IsTrue(Win(p, Day(d), replay: true).Counted, "day " + d);
            Assert.AreEqual(10, p.streak.currentStreak);
            _cfg.countReplays = false;
            Assert.AreEqual(StreakVictoryStatus.NotEligibleLevel, Win(p, Day(10), replay: true).Status, "replay eligibility is configurable");
        }

        // ------------------------------------------------------------------ 9–11: milestones, Day 7 once, next cycle
        [Test]
        public void Milestones_OnDays1357_WithTheConfiguredRewards()
        {
            var p = Veteran();
            var earned = Enumerable.Range(0, 7).Select(d => Win(p, Day(d)).Earned).ToArray();
            Assert.AreEqual(new[] { true, false, true, false, true, false, true }, earned.Select(e => e != null).ToArray());
            Assert.AreEqual(StreakChestTier.Silver, earned[2].chest); Assert.AreEqual(30, earned[2].reward.Amount(RewardKind.Coins));
            Assert.AreEqual(StreakChestTier.Golden, earned[4].chest); Assert.AreEqual(50, earned[4].reward.Amount(RewardKind.Coins)); Assert.AreEqual(1, earned[4].reward.Amount(RewardKind.Undo));
            var leg = earned[6];
            Assert.AreEqual(StreakChestTier.Legendary, leg.chest);
            Assert.AreEqual(100, leg.reward.Amount(RewardKind.Coins)); Assert.AreEqual(1, leg.reward.Amount(RewardKind.Shuffle)); Assert.AreEqual(1, leg.reward.Amount(RewardKind.MagicMatch));
            Assert.AreEqual(4, p.streak.pending.Count);
            Assert.AreEqual(1, p.streak.cyclesCompleted);
        }

        [Test]
        public void Rewards_AreEditableData_NotCode()
        {
            _cfg.days[1] = new StreakDayDefinition { chest = StreakChestTier.Silver, nameKey = "streak_chest_silver", reward = new RewardBundle(new RewardItem(RewardKind.Shuffle, 2)) };
            _cfg.days[0].reward = new RewardBundle(new RewardItem(RewardKind.Coins, 77));
            var p = Veteran();
            Assert.AreEqual(77, Win(p, Day(0)).Earned.reward.Amount(RewardKind.Coins));
            Assert.AreEqual(2, Win(p, Day(1)).Earned.reward.Amount(RewardKind.Shuffle), "Day 2 became a milestone in the Inspector");
            _cfg.days[2].reward = new RewardBundle();
            Assert.IsFalse(_cfg.Validate(out _), "a chest without a reward is refused");
            Assert.AreEqual(StreakVictoryStatus.InvalidConfig, Win(p, Day(2)).Status);
        }

        [Test]
        public void Day7_GrantedOnlyOnce_NewCycleStartsOnTheNextEligibleDay()
        {
            var p = Veteran();
            for (int d = 0; d < 7; d++) Win(p, Day(d));
            ClaimAll(p);
            int coins = p.coins, shuffle = p.shuffleCharges, magic = p.magicMatchCharges;
            Assert.AreEqual(StreakClaimStatus.NothingPending, DailyStreakRules.Claim(p).Status);
            Assert.AreEqual(StreakClaimStatus.DuplicateTransaction, DailyStreakRules.Claim(p, "DMS-0-7").Status);
            Assert.AreEqual(coins, p.coins); Assert.AreEqual(shuffle, p.shuffleCharges); Assert.AreEqual(magic, p.magicMatchCharges);

            Assert.AreEqual(7, p.streak.cycleDay, "complete until the next eligible day (not reset right after Day 7)");
            Assert.AreEqual(StreakViewState.CycleCompleted, DailyStreakRules.View(p, _cfg, Day(6)), "state F");
            Assert.AreEqual(7, DailyStreakRules.TrackCompleted(p, _cfg, Day(6)));
            Assert.AreEqual(0, DailyStreakRules.TrackCompleted(p, _cfg, Day(7)), "the next day previews a fresh cycle");
            var r = Win(p, Day(7));
            Assert.AreEqual(1, r.CycleDay); Assert.AreEqual(1, p.streak.cycleId);
            Assert.AreEqual(8, p.streak.currentStreak, "the streak itself keeps growing");
            Assert.AreEqual("DMS-1-1", r.Earned.transactionId, "a new cycle has new transactions");
        }

        // ------------------------------------------------------------------ 12–15, 18: persistence, crash, double tap, rollback, balances
        [Test]
        public void Service_PersistsProgress_AcrossRestart_ClaimCommitsRewardAndStateTogether()
        {
            var clock = new FakeDailyClock(Day(0));
            DailyStreakService.Clock = clock;
            var p = Veteran(); p.coins = 5; p.undoCharges = 1;
            PlayerProgressService.Save(p);
            Assert.IsTrue(DailyStreakService.RecordVictory(_cfg, false, true).Counted);
            var loaded = PlayerProgressService.Load();                                   // "restart"
            Assert.AreEqual(1, loaded.streak.currentStreak);
            Assert.AreEqual(1, loaded.streak.pending.Count, "the earned chest is saved with the progress");

            var claim = DailyStreakService.Claim();
            Assert.IsTrue(claim.Ok);
            loaded = PlayerProgressService.Load();
            Assert.AreEqual(15, loaded.coins, "existing balance + exactly the reward");
            Assert.AreEqual(1, loaded.undoCharges, "boosters untouched by a coin-only chest");
            Assert.AreEqual(0, loaded.streak.pending.Count);
            Assert.Contains("DMS-0-1", loaded.streak.claimedTransactions);
            Assert.AreEqual(15, EconomyService.Balance, "the one wallet");
        }

        [Test]
        public void AppKilledDuringRewardAnimation_RewardKept_ShownAgain_NeverRegranted()
        {
            DailyStreakService.Clock = new FakeDailyClock(Day(0));
            var p = Veteran();
            PlayerProgressService.Save(p);
            DailyStreakService.RecordVictory(_cfg, false, true);
            Assert.IsTrue(DailyStreakService.Claim().Ok);                                // committed, then the "app dies" mid-animation
            var after = PlayerProgressService.Load();
            Assert.AreEqual(10, after.coins);
            Assert.IsTrue(after.streak.pendingReveal);
            Assert.AreEqual(StreakViewState.RewardClaimed, DailyStreakRules.View(after, _cfg, Day(0)), "state D replayed on the next open");
            Assert.AreEqual(StreakClaimStatus.NothingPending, DailyStreakService.Claim().Status);
            DailyStreakService.AcknowledgeReveal();
            after = PlayerProgressService.Load();
            Assert.AreEqual(10, after.coins, "acknowledging never grants");
            Assert.IsFalse(after.streak.pendingReveal);
        }

        [Test]
        public void SaveFailure_NothingCounted_NothingGranted_RetryWorks()
        {
            DailyStreakService.Clock = new FakeDailyClock(Day(0));
            PlayerProgressService.Save(Veteran());
            PlayerProgressService.SaveFaultInjector = _ => true;
            Assert.AreEqual(StreakVictoryStatus.SaveFailed, DailyStreakService.RecordVictory(_cfg, false, true).Status);
            PlayerProgressService.SaveFaultInjector = null;
            Assert.AreEqual(0, PlayerProgressService.Load().streak.currentStreak);
            Assert.IsTrue(DailyStreakService.RecordVictory(_cfg, false, true).Counted);
            PlayerProgressService.SaveFaultInjector = _ => true;
            Assert.AreEqual(StreakClaimStatus.SaveFailed, DailyStreakService.Claim().Status);
            PlayerProgressService.SaveFaultInjector = null;
            var p = PlayerProgressService.Load();
            Assert.AreEqual(0, p.coins); Assert.AreEqual(1, p.streak.pending.Count, "the reward is still waiting");
            Assert.IsTrue(DailyStreakService.Claim().Ok);
            Assert.AreEqual(10, PlayerProgressService.Load().coins);
        }

        [Test]
        public void RepeatedClaimTaps_GrantOnce()
        {
            var p = Veteran();
            Win(p, Day(0));
            Assert.IsTrue(DailyStreakRules.Claim(p).Ok);
            for (int i = 0; i < 5; i++) Assert.IsFalse(DailyStreakRules.Claim(p).Ok);
            Assert.AreEqual(10, p.coins);
            Assert.AreEqual(1, p.streak.totalClaims);
        }

        [Test]
        public void DateRollback_CannotRepeatAGrantedReward_OrCountAgain()
        {
            var p = Veteran();
            for (int d = 0; d < 3; d++) Win(p, Day(d));
            ClaimAll(p);
            int coins = p.coins;
            Assert.AreEqual(40, coins, "Bronze 10 + Silver 30");
            // device date set back two days: not counted again, nothing earned again
            var back = Win(p, Day(0, 1));
            Assert.AreEqual(StreakVictoryStatus.ClockRollback, back.Status, "beyond the tolerance of the last observed time");
            p.streak.lastObservedUtcTicks = 0;                                          // even without the observed time…
            Assert.AreEqual(StreakVictoryStatus.AlreadyCountedToday, Win(p, Day(0, 1)).Status, "…an earlier day than the last count never counts");
            Assert.IsTrue(DailyStreakRules.TodayDone(p, _cfg, Day(0)), "a rolled-back date shows as done, not as a new day");
            Assert.AreEqual(0, p.streak.pending.Count);
            Assert.AreEqual(coins, p.coins);
            Assert.AreEqual(3, p.streak.currentStreak, "rollback never resets the streak either");
        }

        [Test]
        public void MidnightRollover_TodayDoneFlips_InTheConfiguredZone()
        {
            var p = Veteran();
            Win(p, new DateTime(2026, 12, 6, 16, 0, 0, DateTimeKind.Utc));            // 23:00 Vietnam
            var before = new DateTime(2026, 12, 6, 16, 59, 59, DateTimeKind.Utc);
            var after = new DateTime(2026, 12, 6, 17, 0, 1, DateTimeKind.Utc);
            Assert.IsTrue(DailyStreakRules.TodayDone(p, _cfg, before));
            Assert.AreEqual("00:00:01", DailyRewardRules.FormatCountdown(DailyStreakRules.TimeUntilReset(before, _cfg)));
            Assert.IsFalse(DailyStreakRules.TodayDone(p, _cfg, after), "new day at midnight UTC+7");
            Assert.AreEqual(1, DailyStreakRules.EffectiveStreak(p, _cfg, after), "still alive");
            Assert.AreEqual(2, DailyStreakRules.TodaySlot(p, _cfg, after));
            ClaimAll(p);
            Assert.AreEqual(StreakViewState.NoProgressToday, DailyStreakRules.View(p, _cfg, after));
            Assert.IsTrue(Win(p, after).Counted);
        }

        [Test]
        public void RewardEarnedBeforeMidnight_StaysClaimableAfterMidnight_AndAfterMissedDaysOrResets()
        {
            var p = Veteran();
            Win(p, new DateTime(2026, 12, 6, 16, 55, 0, DateTimeKind.Utc));            // 23:55, Bronze earned
            Assert.AreEqual(StreakViewState.RewardAvailable, DailyStreakRules.View(p, _cfg, Day(1)), "after midnight");
            Win(p, Day(1)); Win(p, Day(2));                                             // Silver earned on day 3
            Assert.AreEqual(2, p.streak.pending.Count);
            var r = Win(p, Day(9));                                                     // a week missed: reset + new cycle (+ new Bronze)
            Assert.IsTrue(r.Restarted);
            Assert.AreEqual(3, p.streak.pending.Count, "pending rewards survive the reset");
            Assert.AreEqual(new[] { "DMS-0-1", "DMS-0-3", "DMS-1-1" }, p.streak.pending.Select(x => x.transactionId).ToArray());
            ClaimAll(p);
            Assert.AreEqual(50, p.coins, "10 + 30 + 10, each once");
        }

        [Test]
        public void BoosterRewards_UseTheExistingInventory_ExactAmounts()
        {
            var p = Veteran();
            int undo = p.undoCharges, shuffle = p.shuffleCharges, magic = p.magicMatchCharges;
            for (int d = 0; d < 7; d++) Win(p, Day(d));
            ClaimAll(p);
            Assert.AreEqual(10 + 30 + 50 + 100, p.coins);
            Assert.AreEqual(undo + 1, p.undoCharges);
            Assert.AreEqual(shuffle + 1, p.shuffleCharges);
            Assert.AreEqual(magic + 1, p.magicMatchCharges);
        }

        // ------------------------------------------------------------------ 17, 19: Daily Magic Rewards, migration
        [Test]
        public void DailyMagicRewards_StaysIndependent_InTheSameSave()
        {
            var daily = ScriptableObject.CreateInstance<DailyRewardConfig>();
            daily.ApplyDefaults();
            try
            {
                var p = Veteran();
                Win(p, T0);
                var offer = DailyRewardRules.EnsureOffer(p, daily, T0, new SystemRewardRandom(5), out _);
                Assert.NotNull(offer);
                var dr = DailyRewardRules.Claim(p, daily, T0, offer.offerId, 0);
                Assert.IsTrue(dr.Ok);
                int afterDaily = p.coins;
                Assert.IsTrue(DailyStreakRules.Claim(p).Ok);
                Assert.AreEqual(afterDaily + 10, p.coins, "both rewards land in the same wallet");
                Assert.AreEqual(1, p.dailyRewards.totalClaims);
                Assert.AreEqual(DailyRewardStatus.Claimed, DailyRewardRules.Status(p, daily, T0));
                Assert.AreEqual(1, p.streak.currentStreak, "claiming the daily gift is not a victory");
            }
            finally { UnityEngine.Object.DestroyImmediate(daily); }
        }

        [Test]
        public void OldSave_v4_MigratesWithoutReset_StreakStartsAtZero_VeteranUnlocked()
        {
            const string v4 = "{\"saveVersion\":4,\"ftueCompleted\":true,\"tutorialLevelsCompleted\":4,\"apprenticeRewardClaimed\":true,\"completedLevelsMask\":62," +
                              "\"highestUnlockedLevel\":5,\"unlockedBoostersMask\":14,\"trialGrantedMask\":14,\"undoCharges\":3,\"shuffleCharges\":2,\"magicMatchCharges\":1," +
                              "\"coins\":1234,\"claimedRewardIds\":[\"FTUE_APPRENTICE_CHEST_V1\"]}";
            PlayerPrefs.SetString(PlayerProgressService.SaveKey, v4);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(PlayerProgressData.CurrentVersion, p.saveVersion);
            Assert.AreEqual(5, PlayerProgressData.CurrentVersion);
            Assert.AreEqual(1234, p.coins); Assert.AreEqual(3, p.undoCharges); Assert.AreEqual(5, p.highestUnlockedLevel, "progress kept");
            Assert.NotNull(p.streak); Assert.NotNull(p.streak.pending); Assert.NotNull(p.streak.claimedTransactions);
            Assert.AreEqual(0, p.streak.currentStreak);
            Assert.AreEqual(-1, p.streak.lastEligibleDayKey);
            Assert.IsTrue(DailyStreakRules.IsUnlocked(p, _cfg), "a veteran does not replay Level 4 to unlock it");
            Assert.IsTrue(Win(p, T0).Counted);
        }

        // ------------------------------------------------------------------ 20: localization, assets
        [Test]
        public void Localization_EnglishAndVietnamese_ForEveryStreakKey()
        {
            string[] keys =
            {
                "streak_title", "streak_continue", "streak_claim", "streak_claim_next", "streak_next_reward", "streak_day", "streak_longest", "streak_tomorrow",
                "streak_days", "streak_next_day_in", "streak_reward_ready", "streak_retry", "streak_dialog_start", "streak_dialog_continue", "streak_dialog_grow",
                "streak_dialog_treasure", "streak_dialog_ready", "streak_dialog_done", "streak_dialog_cycle", "streak_dialog_reset",
                "streak_chest_bronze", "streak_chest_silver", "streak_chest_golden", "streak_chest_legendary",
            };
            string lang = GameSettings.Language;
            try
            {
                Loc.SetLanguage(Loc.English);
                var en = keys.ToDictionary(k => k, k => Loc.T(k));
                Assert.AreEqual("Daily Magic Streak", en["streak_title"]);
                Assert.AreEqual("Day 3", Loc.T("streak_day", 3));
                Assert.AreEqual("Amazing! You discovered a magical treasure!", en["streak_dialog_treasure"]);
                Loc.SetLanguage(Loc.Vietnamese);
                Assert.AreEqual("Chuỗi phép thuật mỗi ngày", Loc.T("streak_title"));
                Assert.AreEqual("Ngày 3", Loc.T("streak_day", 3));
                Assert.AreEqual("Hãy quay lại vào ngày mai!", Loc.T("streak_tomorrow"));
                Assert.AreEqual("Hoàn thành một màn chơi hôm nay để duy trì chuỗi phép thuật!", Loc.T("streak_dialog_continue"));
                foreach (var k in keys)
                {
                    var vi = Loc.T(k);
                    Assert.IsFalse(string.IsNullOrEmpty(vi) || vi == k, k + " missing in Vietnamese");
                    Assert.AreNotEqual(en[k], vi, k + " not translated");
                    Assert.AreEqual(vi.Normalize(System.Text.NormalizationForm.FormC), vi, k + " NFC");
                }
            }
            finally { Loc.SetLanguage(string.IsNullOrEmpty(lang) ? Loc.English : lang); }
        }

        [Test]
        public void BuiltAssets_ConfigValid_PrefabsWired_PopupFitsSmallPhones()
        {
            var cfg = PotionPalsDailyStreakBuilder.LoadConfig();
            Assert.NotNull(cfg, PotionPalsDailyStreakBuilder.ConfigPath);
            Assert.IsTrue(cfg.Validate(out var err), err);
            foreach (var d in cfg.days.Where(d => d.chest != StreakChestTier.None)) Assert.NotNull(d.chestSprite, d.nameKey + " chest art");
            foreach (var path in A.StreakAll)
            {
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.NotNull(imp, path);
                Assert.AreEqual(TextureImporterType.Sprite, imp.textureType, path);
                Assert.AreEqual(SpriteImportMode.Single, imp.spriteImportMode, path);
                Assert.IsFalse(imp.mipmapEnabled, path);
            }
            var popup = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsDailyStreakBuilder.PopupPrefab);
            Assert.NotNull(popup);
            var ctrl = popup.GetComponent<DailyStreakPopupController>();
            Assert.NotNull(ctrl);
            Assert.AreEqual(7, ctrl.Slots.Count);
            Assert.IsTrue(ctrl.Slots.All(s => PrefabUtility.GetCorrespondingObjectFromSource(s.gameObject) != null), "day slots are nested prefabs");
            var panel = (RectTransform)popup.transform.Find("Panel");
            Assert.LessOrEqual(panel.sizeDelta.y + 120f, 1920f - 60f, "fits a 16:9 phone (1080×1920 canvas) with its header");
            foreach (var s in ctrl.Slots)
            {
                var rt = (RectTransform)s.transform;
                float half = rt.sizeDelta.x * rt.localScale.x * 0.5f;
                Assert.LessOrEqual(Mathf.Abs(rt.anchoredPosition.x) + half, panel.sizeDelta.x * 0.5f - 20f, s.name + " inside the panel");
                Assert.GreaterOrEqual(rt.sizeDelta.x, 110f, "touch target / icon size");
            }
            // the diorama is the rigged Wizard Cat (no sprite-sheet loop any more)
            var anim = new SerializedObject(popup.GetComponentInChildren<DailyStreakAnimationController>(true));
            Assert.AreEqual(0, anim.FindProperty("cookingFrames").arraySize, "no frame-by-frame cat");
            var wizard = anim.FindProperty("wizardCat").objectReferenceValue as PotionPals.WizardCat.WizardCatAnimator;
            Assert.NotNull(wizard, "the popup drives the rigged Wizard Cat");
            Assert.NotNull(new SerializedObject(wizard.GetComponentInChildren<PotionPals.WizardCat.WizardCatVfx>(true)).FindProperty("streakTarget").objectReferenceValue, "the streak star flies to the counter");
            var homeButton = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsDailyStreakBuilder.ButtonPrefab);
            StringAssert.Contains("Streak_Flame", homeButton.transform.Find("Visual/Icon").GetComponentInChildren<Image>(true).sprite.name, "Home shows the flame + streak number");
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsDailyStreakBuilder.ButtonPrefab)?.GetComponent<DailyStreakHomeButton>());
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsDailyStreakBuilder.TooltipPrefab)?.GetComponent<DailyStreakRewardTooltip>());
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsDailyStreakBuilder.SlotPrefab)?.GetComponent<DailyStreakDaySlot>());
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsDailyStreakBuilder.ChestPrefab));
        }

        private static PlayerProgressData ClaimAll(PlayerProgressData p)
        {
            while (DailyStreakRules.Claim(p).Ok) { }
            p.streak.pendingReveal = false;
            p.streak.presentedEligibleDays = p.streak.totalEligibleDays; // the popup already celebrated
            return p;
        }

        [Test]
        public void RandomBoosters_UnlockedOnly_DeterministicPerTransaction_CoinsUntouched()
        {
            var p = Veteran();
            p.unlockedBoostersMask = 7; // Undo (bit 0), Shuffle (bit 1), Magic (bit 2) unlocked
            var r = new StreakPendingReward { transactionId = "DMS-3-7", cycleId = 3, cycleDay = 7, chest = StreakChestTier.Legendary,
                reward = new RewardBundle(new RewardItem(RewardKind.Coins, 100), new RewardItem(RewardKind.Shuffle, 1), new RewardItem(RewardKind.MagicMatch, 1)) };
            var a = r.Clone(); DailyStreakRules.RandomizeBoosters(p, a);
            var b = r.Clone(); DailyStreakRules.RandomizeBoosters(p, b);
            Assert.AreEqual(100, a.reward.Amount(RewardKind.Coins), "coins unchanged");
            for (int i = 0; i < 3; i++) Assert.AreEqual(a.reward.items[i].kind, b.reward.items[i].kind, "same transaction → same boosters");
            Assert.AreEqual(2, a.reward.Amount(RewardKind.Undo) + a.reward.Amount(RewardKind.Shuffle) + a.reward.Amount(RewardKind.MagicMatch));
            // only Undo unlocked → every booster becomes Undo
            var q = Veteran(); q.unlockedBoostersMask = 1 << (int)PotionPals.Gameplay.BoosterType.Undo;
            var c = r.Clone(); DailyStreakRules.RandomizeBoosters(q, c);
            Assert.AreEqual(2, c.reward.Amount(RewardKind.Undo));
            // nothing unlocked → the configured boosters stay
            q.unlockedBoostersMask = 0; var d = r.Clone(); DailyStreakRules.RandomizeBoosters(q, d);
            Assert.AreEqual(1, d.reward.Amount(RewardKind.Shuffle)); Assert.AreEqual(1, d.reward.Amount(RewardKind.MagicMatch));
            // across many transactions every unlocked kind shows up
            var seen = new System.Collections.Generic.HashSet<RewardKind>();
            for (int k = 0; k < 40; k++) { var e = r.Clone(); e.transactionId = "DMS-" + k + "-7"; DailyStreakRules.RandomizeBoosters(p, e); foreach (var it in e.reward.items) if (it.kind != RewardKind.Coins) seen.Add(it.kind); }
            Assert.AreEqual(3, seen.Count, "random over Undo / Shuffle / Magic");
        }
    }
}

using System;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.Gameplay;
using UnityEditor;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>Daily Magic Rewards: calendar, unlock, offers, weighted tables, safe claim transaction, migration, assets.</summary>
    public class DailyRewardTests
    {
        private DailyRewardConfig _cfg;
        private string _savedJson;
        private bool _hadSave;
        // 10:00 UTC = 17:00 in Vietnam (UTC+7, the default reset zone)
        private static readonly DateTime T0 = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);

        [SetUp]
        public void SetUp()
        {
            _cfg = ScriptableObject.CreateInstance<DailyRewardConfig>();
            _cfg.ApplyDefaults();
            _hadSave = PlayerPrefs.HasKey(PlayerProgressService.SaveKey);
            _savedJson = PlayerPrefs.GetString(PlayerProgressService.SaveKey, "");
        }

        [TearDown]
        public void TearDown()
        {
            PlayerProgressService.SaveFaultInjector = null;
            DailyRewardService.ResetProviders();
            if (_hadSave) PlayerPrefs.SetString(PlayerProgressService.SaveKey, _savedJson); else PlayerPrefs.DeleteKey(PlayerProgressService.SaveKey);
            PlayerPrefs.Save();
            UnityEngine.Object.DestroyImmediate(_cfg);
        }

        private static PlayerProgressData Veteran()
        {
            var p = new PlayerProgressData(4, false, false);
            ProgressRules.ClaimApprenticeReward(p);
            return p;
        }

        private ClaimResult ClaimToday(PlayerProgressData p, DateTime now, int gift = 0, int seed = 3)
        {
            var offer = DailyRewardRules.EnsureOffer(p, _cfg, now, new SystemRewardRandom(seed), out _);
            Assert.NotNull(offer, "an offer exists when a reward is available");
            return DailyRewardRules.Claim(p, _cfg, now, offer.offerId, gift);
        }

        // ------------------------------------------------------------------ unlock / migration
        [Test]
        public void Locked_UntilTutorialLevel4_ThenUnlocked()
        {
            for (int l = 0; l < 4; l++)
                Assert.AreEqual(DailyRewardStatus.Locked, DailyRewardRules.Status(new PlayerProgressData(l, false, false), _cfg, T0), "tutorial " + l);
            Assert.AreEqual(DailyRewardStatus.Available, DailyRewardRules.Status(new PlayerProgressData(4, false, false), _cfg, T0), "after Tutorial Level 4");
            Assert.AreEqual(DailyRewardStatus.Available, DailyRewardRules.Status(Veteran(), _cfg, T0));
            Assert.IsNull(DailyRewardRules.EnsureOffer(new PlayerProgressData(2, false, false), _cfg, T0, new SystemRewardRandom(1), out _), "no gifts while locked");
        }

        [Test]
        public void OldSave_v2_MigratesWithoutReset_StartsAtDay1()
        {
            const string v2 = "{\"saveVersion\":2,\"ftueCompleted\":true,\"tutorialLevelsCompleted\":4,\"apprenticeRewardClaimed\":true,\"completedLevelsMask\":62," +
                              "\"highestUnlockedLevel\":5,\"unlockedBoostersMask\":14,\"trialGrantedMask\":14,\"undoCharges\":3,\"shuffleCharges\":2,\"magicMatchCharges\":1," +
                              "\"apprenticeBadgeUnlocked\":true,\"claimedRewardIds\":[\"FTUE_APPRENTICE_CHEST_V1\"]}";
            PlayerPrefs.SetString(PlayerProgressService.SaveKey, v2);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(PlayerProgressData.CurrentVersion, p.saveVersion);
            Assert.IsTrue(p.ftueCompleted); Assert.AreEqual(5, p.highestUnlockedLevel); Assert.AreEqual(3, p.undoCharges, "progress kept");
            Assert.AreEqual(0, p.coins);
            Assert.NotNull(p.dailyRewards);
            Assert.AreEqual(DailyRewardStatus.Available, DailyRewardRules.Status(p, _cfg, T0), "veteran is unlocked without replaying the tutorial");
            Assert.AreEqual(1, DailyRewardRules.CycleDay(p.dailyRewards, _cfg), "cycle starts at day 1");
        }

        // ------------------------------------------------------------------ offers
        [Test]
        public void Offer_HasThreeGifts_PersistsAcrossReopenAndRestart_NeverRerolls()
        {
            var p = Veteran();
            var a = DailyRewardRules.EnsureOffer(p, _cfg, T0, new SystemRewardRandom(1), out bool created);
            Assert.IsTrue(created);
            Assert.AreEqual(3, a.gifts.Count);
            Assert.IsTrue(a.gifts.All(g => g.IsValid));
            var b = DailyRewardRules.EnsureOffer(p, _cfg, T0.AddHours(3), new SystemRewardRandom(99), out created);
            Assert.IsFalse(created, "reopening the panel keeps the offer");
            Assert.AreEqual(a.offerId, b.offerId);
            var restarted = JsonUtility.FromJson<PlayerProgressData>(JsonUtility.ToJson(p)); // app restart = reload from JSON
            ProgressRules.Normalize(restarted);
            var c = DailyRewardRules.EnsureOffer(restarted, _cfg, T0.AddHours(4), new SystemRewardRandom(1234), out _);
            Assert.AreEqual(a.offerId, c.offerId);
            CollectionAssert.AreEqual(a.gifts.Select(g => g.ToString()).ToArray(), c.gifts.Select(g => g.ToString()).ToArray(), "same gifts after a restart");
            // an unclaimed offer seen again on a later day is the same offer (re-dated), never a reroll
            var later = DailyRewardRules.EnsureOffer(restarted, _cfg, T0.AddDays(2), new SystemRewardRandom(77), out _);
            Assert.AreEqual(a.offerId, later.offerId);
            Assert.AreEqual(DailyRewardRules.DayKey(T0.AddDays(2), _cfg.resetUtcOffsetMinutes), later.dayKey);
        }

        // ------------------------------------------------------------------ claim transaction
        [Test]
        public void Claim_GrantsOnce_OneGiftOnly_OncePerDay()
        {
            var p = Veteran();
            int coins = p.coins, undo = p.undoCharges;
            var offer = DailyRewardRules.EnsureOffer(p, _cfg, T0, new SystemRewardRandom(5), out _);
            var gift = offer.gifts[1].Clone();
            var r = DailyRewardRules.Claim(p, _cfg, T0, offer.offerId, 1);
            Assert.IsTrue(r.Ok, r.ToString());
            Assert.AreEqual(gift.ToString(), r.Reward.ToString(), "the selected gift, unchanged after selection");
            Assert.AreEqual(coins + gift.Amount(RewardKind.Coins), p.coins);
            Assert.AreEqual(undo + gift.Amount(RewardKind.Undo), p.undoCharges);
            Assert.IsTrue(p.dailyRewards.pendingReveal);
            Assert.AreEqual(1, p.dailyRewards.completedDays);
            int after = p.coins;
            Assert.AreEqual(ClaimStatus.AlreadyClaimed, DailyRewardRules.Claim(p, _cfg, T0, offer.offerId, 1).Status, "double tap");
            Assert.AreEqual(ClaimStatus.AlreadyClaimed, DailyRewardRules.Claim(p, _cfg, T0, offer.offerId, 2).Status, "second gift");
            Assert.AreEqual(ClaimStatus.AlreadyClaimed, DailyRewardRules.Claim(p, _cfg, T0.AddHours(6), offer.offerId, 0).Status, "same reward day later");
            Assert.AreEqual(after, p.coins, "nothing granted twice");
            Assert.AreEqual(DailyRewardStatus.Claimed, DailyRewardRules.Status(p, _cfg, T0.AddHours(6)));
            // the old transaction can never be replayed on a later day
            Assert.AreEqual(ClaimStatus.DuplicateTransaction, DailyRewardRules.Claim(p, _cfg, T0.AddDays(1), offer.offerId, 0).Status);
            Assert.AreEqual(ClaimStatus.InvalidGift, DailyRewardRules.Claim(p, _cfg, T0.AddDays(1), DailyRewardRules.EnsureOffer(p, _cfg, T0.AddDays(1), new SystemRewardRandom(2), out _).offerId, 3).Status);
        }

        [Test]
        public void NextDay_Claimable_MissedDays_KeepCycle_NoStacking()
        {
            var p = Veteran();
            Assert.IsTrue(ClaimToday(p, T0).Ok);
            Assert.IsTrue(ClaimToday(p, T0.AddDays(1)).Ok);
            Assert.IsTrue(ClaimToday(p, T0.AddDays(2)).Ok);
            Assert.AreEqual(3, p.dailyRewards.completedDays);
            var back = T0.AddDays(5); // two days missed
            Assert.AreEqual(DailyRewardStatus.Available, DailyRewardRules.Status(p, _cfg, back));
            Assert.AreEqual(4, DailyRewardRules.CycleDay(p.dailyRewards, _cfg), "continues with day 4, no reset");
            Assert.IsTrue(ClaimToday(p, back).Ok);
            Assert.AreEqual(DailyRewardStatus.Claimed, DailyRewardRules.Status(p, _cfg, back), "missed days are not paid out together");
            Assert.AreEqual(4, p.dailyRewards.totalClaims);
        }

        [Test]
        public void Day7_GrandMagicChest_ThenNewCycleFromDay1()
        {
            var p = Veteran();
            for (int d = 0; d < 6; d++) Assert.IsTrue(ClaimToday(p, T0.AddDays(d), d % 3).Ok, "day " + (d + 1));
            int coins = p.coins, undo = p.undoCharges, shuffle = p.shuffleCharges, magic = p.magicMatchCharges;
            var day7 = T0.AddDays(6);
            var offer = DailyRewardRules.EnsureOffer(p, _cfg, day7, new SystemRewardRandom(8), out _);
            Assert.IsTrue(offer.IsGrand(_cfg.daysPerCycle));
            Assert.AreEqual(3, offer.gifts.Count, "three Grand Magic Chests to pick from");
            foreach (var g in offer.gifts)
                foreach (var baseItem in _cfg.grandChest.items)
                    Assert.GreaterOrEqual(g.Amount(baseItem.kind), baseItem.amount, "every chest guarantees the milestone reward");
            var r = DailyRewardRules.Claim(p, _cfg, day7, offer.offerId, 2);
            Assert.IsTrue(r.Ok && r.Grand);
            Assert.GreaterOrEqual(p.coins - coins, 500); Assert.GreaterOrEqual(p.undoCharges - undo, 1);
            Assert.GreaterOrEqual(p.shuffleCharges - shuffle, 1); Assert.GreaterOrEqual(p.magicMatchCharges - magic, 1);
            Assert.AreEqual(1, p.dailyRewards.cyclesCompleted);
            Assert.AreEqual(7, DailyRewardRules.CompletedOnTrack(p, _cfg, day7), "track shows all seven days until tomorrow");
            Assert.AreEqual(DailyRewardStatus.Claimed, DailyRewardRules.Status(p, _cfg, day7.AddHours(1)), "next cycle waits for the next reward day");
            Assert.AreEqual(1, DailyRewardRules.CycleDay(p.dailyRewards, _cfg));
            Assert.AreEqual(0, DailyRewardRules.CompletedOnTrack(p, _cfg, day7.AddDays(1)));
            var next = DailyRewardRules.EnsureOffer(p, _cfg, day7.AddDays(1), new SystemRewardRandom(9), out _);
            Assert.AreEqual(1, next.cycleDay); Assert.AreEqual(1, next.cycleId);
        }

        [Test]
        public void ClockRollback_NeverGrantsTwice_AndRecovers()
        {
            var p = Veteran();
            Assert.IsTrue(ClaimToday(p, T0).Ok);
            int coins = p.coins;
            var past = T0.AddDays(-2);
            Assert.AreEqual(DailyRewardStatus.ClockRollback, DailyRewardRules.Status(p, _cfg, past));
            Assert.IsNull(DailyRewardRules.EnsureOffer(p, _cfg, past, new SystemRewardRandom(1), out _));
            Assert.AreEqual(ClaimStatus.ClockRollback, DailyRewardRules.Claim(p, _cfg, past, "anything", 0).Status);
            Assert.AreEqual(coins, p.coins);
            Assert.AreEqual(1, p.dailyRewards.totalClaims, "claimed data kept, nothing erased");
            Assert.AreEqual(DailyRewardStatus.Claimed, DailyRewardRules.Status(p, _cfg, T0.AddMinutes(5)), "clock back to normal: same day stays claimed");
            Assert.AreEqual(DailyRewardStatus.Available, DailyRewardRules.Status(p, _cfg, T0.AddDays(1)));
        }

        [Test]
        public void Calendar_ResetsAtVietnamMidnight_CountdownExact()
        {
            var beforeMidnight = new DateTime(2026, 12, 6, 16, 59, 59, DateTimeKind.Utc); // 23:59:59 UTC+7
            var midnight = beforeMidnight.AddSeconds(1);
            Assert.AreEqual(DailyRewardRules.DayKey(beforeMidnight, 420) + 1, DailyRewardRules.DayKey(midnight, 420));
            Assert.AreEqual("00:00:01", DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(beforeMidnight, 420)));
            Assert.AreEqual("24:00:00", DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(midnight, 420)));
            Assert.AreEqual(midnight, DailyRewardRules.NextResetUtc(beforeMidnight, 420));
            Assert.AreEqual("06:59:00", DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(new DateTime(2026, 12, 6, 10, 1, 0, DateTimeKind.Utc), 420)));
            var p = Veteran();
            Assert.IsTrue(ClaimToday(p, beforeMidnight).Ok);
            Assert.AreEqual(DailyRewardStatus.Available, DailyRewardRules.Status(p, _cfg, midnight), "a new reward day begins exactly at midnight");
        }

        // ------------------------------------------------------------------ reward tables
        [Test]
        public void WeightedTable_FollowsWeights_ZeroWeightNeverPicked()
        {
            var rng = new SystemRewardRandom(2026);
            var table = _cfg.Day(1).entries; // 50 / 35 / 15
            var counts = new int[3];
            const int n = 30000;
            for (int i = 0; i < n; i++)
            {
                int coins = DailyRewardRules.Pick(table, rng).Amount(RewardKind.Coins);
                counts[coins == 50 ? 0 : coins == 75 ? 1 : 2]++;
            }
            Assert.AreEqual(0.50, counts[0] / (double)n, 0.02); Assert.AreEqual(0.35, counts[1] / (double)n, 0.02); Assert.AreEqual(0.15, counts[2] / (double)n, 0.02);
            var zero = new[] { new WeightedRewardEntry(0, new RewardItem(RewardKind.Coins, 999)), new WeightedRewardEntry(5, new RewardItem(RewardKind.Coins, 1)) };
            for (int i = 0; i < 200; i++) Assert.AreEqual(1, DailyRewardRules.Pick(zero, rng).Amount(RewardKind.Coins));
            Assert.IsNull(DailyRewardRules.Pick(new WeightedRewardEntry[0], rng));
        }

        [Test]
        public void InvalidConfig_IsRefused_BeforeAnythingIsGranted()
        {
            Assert.IsTrue(_cfg.Validate(out var err), err);
            var p = Veteran();
            var offer = DailyRewardRules.EnsureOffer(p, _cfg, T0, new SystemRewardRandom(1), out _);
            int coins = p.coins;
            _cfg.days[0].entries[0].weight = -5;
            Assert.IsFalse(_cfg.Validate(out _));
            Assert.AreEqual(ClaimStatus.InvalidConfig, DailyRewardRules.Claim(p, _cfg, T0, offer.offerId, 0).Status);
            Assert.AreEqual(coins, p.coins);
            _cfg.ApplyDefaults();
            _cfg.days[2].entries[1].reward.items[0].amount = 0;
            Assert.IsFalse(_cfg.Validate(out _), "zero / negative amounts rejected");
            _cfg.ApplyDefaults();
            _cfg.grandChest = new RewardBundle();
            Assert.IsFalse(_cfg.Validate(out _));
        }

        [Test]
        public void BoosterReward_ForLockedBooster_IsKeptInInventory()
        {
            var p = new PlayerProgressData(4, false, false); // unlocked Daily Rewards, Magic Match not unlocked yet in some flows
            int before = p.Charges(BoosterType.MagicMatch);
            DailyRewardRules.Grant(p, new RewardBundle(new RewardItem(RewardKind.MagicMatch, 2), new RewardItem(RewardKind.Coins, 40)));
            Assert.AreEqual(before + 2, p.Charges(BoosterType.MagicMatch), "never lost: stored until the booster can be used");
            Assert.AreEqual(40, p.coins);
        }

        // ------------------------------------------------------------------ persistence (service, real save path)
        [Test]
        public void Service_SaveFailure_IsNotASuccess_AndCanBeRetried()
        {
            PlayerProgressService.Save(Veteran());
            DailyRewardService.Clock = new FakeDailyClock(T0);
            DailyRewardService.Random = new SystemRewardRandom(4);
            var offer = DailyRewardService.GetOrCreateOffer(_cfg);
            Assert.NotNull(offer);
            int coins = EconomyService.Balance;
            PlayerProgressService.SaveFaultInjector = _ => true;
            var failed = DailyRewardService.Claim(_cfg, offer.offerId, 0);
            Assert.AreEqual(ClaimStatus.SaveFailed, failed.Status);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(coins, p.coins, "no coins without a persisted claim");
            Assert.AreEqual(0, p.dailyRewards.totalClaims);
            Assert.AreEqual(offer.offerId, p.dailyRewards.offer.offerId, "same offer kept for the retry");
            PlayerProgressService.SaveFaultInjector = null;
            var ok = DailyRewardService.Claim(_cfg, offer.offerId, 0);
            Assert.IsTrue(ok.Ok);
            Assert.AreEqual(coins + ok.Reward.Amount(RewardKind.Coins), EconomyService.Balance);
        }

        [Test]
        public void Service_ForceCloseBeforeOrAfterCommit_NeitherLosesNorDuplicates()
        {
            PlayerProgressService.Save(Veteran());
            DailyRewardService.Clock = new FakeDailyClock(T0);
            DailyRewardService.Random = new SystemRewardRandom(11);
            var offer = DailyRewardService.GetOrCreateOffer(_cfg);
            // "force close" before choosing: the offer is already persisted, a restart shows the same gifts
            DailyRewardService.Random = new SystemRewardRandom(999);
            Assert.AreEqual(offer.offerId, DailyRewardService.GetOrCreateOffer(_cfg).offerId);
            int coins = EconomyService.Balance;
            var r = DailyRewardService.Claim(_cfg, offer.offerId, 1);
            Assert.IsTrue(r.Ok);
            // "force close" after the commit, before the reveal finished: the reward is in the save, shown again, not granted again
            var reloaded = PlayerProgressService.Load();
            Assert.IsTrue(reloaded.dailyRewards.pendingReveal);
            Assert.AreEqual(r.Reward.ToString(), reloaded.dailyRewards.lastReward.ToString());
            Assert.AreEqual(coins + r.Reward.Amount(RewardKind.Coins), reloaded.coins);
            Assert.AreEqual(ClaimStatus.AlreadyClaimed, DailyRewardService.Claim(_cfg, offer.offerId, 1).Status);
            Assert.IsNull(DailyRewardService.GetOrCreateOffer(_cfg), "nothing else to claim today");
            DailyRewardService.AcknowledgeReveal();
            Assert.IsFalse(PlayerProgressService.Load().dailyRewards.pendingReveal);
            Assert.AreEqual(coins + r.Reward.Amount(RewardKind.Coins), EconomyService.Balance);
        }

        [Test]
        public void Economy_AddSpend_PersistInTheProgressSave()
        {
            PlayerProgressService.Save(Veteran());
            int seen = -1;
            Action<int> h = b => seen = b;
            EconomyService.BalanceChanged += h;
            try
            {
                Assert.IsTrue(EconomyService.Add(120));
                Assert.AreEqual(120, EconomyService.Balance);
                Assert.AreEqual(120, seen);
                Assert.IsFalse(EconomyService.TrySpend(500), "cannot overspend");
                Assert.IsTrue(EconomyService.TrySpend(20));
                Assert.AreEqual(100, PlayerProgressService.Load().coins);
                Assert.IsFalse(EconomyService.Add(-5));
            }
            finally { EconomyService.BalanceChanged -= h; }
        }

        // ------------------------------------------------------------------ assets
        [Test]
        public void ConfigAsset_ArtAndLocalization_AreReady()
        {
            var cfg = PotionPalsDailyRewardBuilder.LoadConfig();
            Assert.NotNull(cfg, "run Tools/Potion Pals/Daily Rewards/Build");
            Assert.IsTrue(cfg.Validate(out var err), err);
            Assert.AreEqual(7, cfg.daysPerCycle); Assert.AreEqual(3, cfg.giftCount); Assert.AreEqual(4, cfg.unlockAfterTutorialLevel);
            foreach (var path in PotionPalsSettingsArt.DailyAll)
            {
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.NotNull(imp, path);
                Assert.AreEqual(TextureImporterType.Sprite, imp.textureType, path);
                Assert.IsTrue(imp.alphaIsTransparency, path); Assert.IsFalse(imp.mipmapEnabled, path);
                Assert.NotNull(AssetDatabase.LoadAssetAtPath<Sprite>(path), path);
            }
            foreach (var k in new[] { "daily_title", "day_n", "daily_choose", "daily_your_reward", "daily_grand", "daily_claimed", "daily_next_in",
                                      "daily_continue", "daily_free", "daily_tomorrow", "daily_grand_sub", "daily_unavailable" })
            {
                Assert.IsTrue(Loc.HasKey(k), k); Assert.IsTrue(Loc.HasVietnamese(k), k);
            }
        }
    }
}

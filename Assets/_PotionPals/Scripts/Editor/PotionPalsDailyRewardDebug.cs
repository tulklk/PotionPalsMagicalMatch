using System;
using PotionPals.Core;
using PotionPals.UI;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Editor-only QA for Daily Magic Rewards (never in a build: Editor assembly). Every action edits ONLY the daily-reward part of the
    /// save (coins, boosters and level progress are untouched) — no OS clock changes, no PlayerPrefs.DeleteAll. In Play Mode the Home
    /// button / panel refresh immediately.
    /// </summary>
    public static class PotionPalsDailyRewardDebug
    {
        const string M = "Tools/Potion Pals/Daily Rewards/QA/";

        static DailyRewardConfig Cfg => PotionPalsDailyRewardBuilder.LoadConfig();
        static long Today => DailyRewardRules.DayKey(DailyRewardService.Now, Cfg.resetUtcOffsetMinutes);

        static void Edit(string what, Action<DailyRewardSaveData> change)
        {
            if (Cfg == null) { Debug.LogWarning("[PotionPals] Build Daily Rewards first (config missing)."); return; }
            var p = PlayerProgressService.Load();
            change(p.dailyRewards);
            bool ok = PlayerProgressService.TrySave(p);
            DailyRewardHomeButton.ResetAutoOpenMemory();
            DailyRewardService.NotifyChanged();
            Debug.Log($"[PotionPals] Daily Rewards QA: {what} ({(ok ? "saved" : "SAVE FAILED")}) → {Describe(PlayerProgressService.Load())}");
        }

        [MenuItem(M + "Open Daily Reward Panel (Play Mode)", priority = 150)]
        static void OpenPanel()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[PotionPals] Enter Play Mode first."); return; }
            var panel = UnityEngine.Object.FindFirstObjectByType<DailyRewardPanel>(FindObjectsInactive.Include);
            if (panel != null) panel.Open();
        }

        [MenuItem(M + "Simulate Reward Available (next day)", priority = 151)]
        static void NextDay() => Edit("next reward day", d => { d.lastClaimDayKey = Today - 1; d.lastObservedUtcTicks = 0; });

        [MenuItem(M + "Simulate Missed Days (3)", priority = 152)]
        static void Missed() => Edit("missed 3 days (cycle kept)", d => { d.lastClaimDayKey = Today - 3; d.lastObservedUtcTicks = 0; });

        [MenuItem(M + "Simulate Day/Day 1", priority = 160)] static void D1() => Day(1);
        [MenuItem(M + "Simulate Day/Day 2", priority = 161)] static void D2() => Day(2);
        [MenuItem(M + "Simulate Day/Day 3", priority = 162)] static void D3() => Day(3);
        [MenuItem(M + "Simulate Day/Day 4", priority = 163)] static void D4() => Day(4);
        [MenuItem(M + "Simulate Day/Day 5", priority = 164)] static void D5() => Day(5);
        [MenuItem(M + "Simulate Day/Day 6", priority = 165)] static void D6() => Day(6);
        [MenuItem(M + "Simulate Day/Day 7 (Grand Magic Chest)", priority = 166)] static void D7() => Day(7);

        static void Day(int day) => Edit("day " + day + " available", d =>
        {
            d.completedDays = Mathf.Clamp(day - 1, 0, Cfg.daysPerCycle - 1);
            d.lastClaimDayKey = Today - 1;
            d.hasOffer = false; d.offer = new DailyRewardOffer(); d.pendingReveal = false; d.lastObservedUtcTicks = 0;
        });

        [MenuItem(M + "Simulate Device Clock Rollback", priority = 170)]
        static void Rollback() => Edit("device clock looks 2 days behind", d => d.lastObservedUtcTicks = DailyRewardService.Now.AddDays(2).Ticks);

        [MenuItem(M + "Reset Daily Rewards Only", priority = 171)]
        static void ResetDaily()
        {
            if (!EditorUtility.DisplayDialog("Reset Daily Rewards", "Reset only the Daily Magic Rewards state (coins, boosters and level progress are kept)?", "Reset", "Cancel")) return;
            Edit("daily rewards reset", d =>
            {
                var fresh = new DailyRewardSaveData();
                d.version = fresh.version; d.introduced = false; d.cycleId = 0; d.completedDays = 0; d.totalClaims = 0; d.cyclesCompleted = 0;
                d.lastClaimDayKey = -1; d.lastClaimUtcTicks = 0; d.lastObservedUtcTicks = 0; d.hasOffer = false; d.offer = new DailyRewardOffer();
                d.lastSelectedGift = -1; d.lastTransactionId = ""; d.lastReward = new RewardBundle(); d.lastRewardCycleDay = 0; d.lastRewardWasGrand = false;
                d.pendingReveal = false; d.processedTransactions.Clear();
            });
        }

        [MenuItem(M + "Inspect State + Persisted Offer", priority = 180)]
        static void Inspect()
        {
            var p = PlayerProgressService.Load();
            Debug.Log("[PotionPals] Daily Rewards: " + Describe(p) + "\n" + JsonUtility.ToJson(p.dailyRewards, true));
        }

        [MenuItem(M + "Test Duplicate Claim (in memory, nothing saved)", priority = 181)]
        static void DuplicateClaim()
        {
            var cfg = Cfg;
            var p = PlayerProgressService.Load();
            var now = DailyRewardService.Now;
            var offer = DailyRewardRules.EnsureOffer(p, cfg, now, new SystemRewardRandom(1), out _);
            if (offer == null) { Debug.Log("[PotionPals] No claimable offer now (status " + DailyRewardRules.Status(p, cfg, now) + "). Use 'Simulate Reward Available'."); return; }
            int coins = p.coins;
            var first = DailyRewardRules.Claim(p, cfg, now, offer.offerId, 0);
            var again = DailyRewardRules.Claim(p, cfg, now, offer.offerId, 0);
            var other = DailyRewardRules.Claim(p, cfg, now, offer.offerId, 1);
            Debug.Log($"[PotionPals] Duplicate-claim check: first={first}, same gift again={again.Status}, other gift={other.Status}, coins {coins}→{p.coins} (in memory only)");
        }

        static string Describe(PlayerProgressData p)
        {
            var c = Cfg;
            var d = p.dailyRewards;
            var now = DailyRewardService.Now;
            return $"status={DailyRewardRules.Status(p, c, now)}, cycleDay={DailyRewardRules.CycleDay(d, c)}, completed={d.completedDays}, cycle={d.cycleId}, " +
                   $"claims={d.totalClaims}, offer={(d.hasOffer ? d.offer.offerId : "none")}, pendingReveal={d.pendingReveal}, coins={p.coins}, " +
                   $"next reset in {DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(now, c.resetUtcOffsetMinutes))}";
        }
    }
}

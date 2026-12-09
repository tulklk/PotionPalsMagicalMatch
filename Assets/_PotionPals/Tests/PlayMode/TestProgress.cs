using PotionPals.Core;

namespace PotionPals.Tests
{
    /// <summary>
    /// Saves the developer's real progress before a test and restores it afterwards (only the progress record is
    /// touched; settings are handled by each fixture). Phase 1–3 gameplay tests run as a returning player so the
    /// FTUE never gates their taps.
    /// </summary>
    public static class TestProgress
    {
        private static PlayerProgressData s_Saved;
        private static bool s_Had;

        public static void Push(PlayerProgressData preset)
        {
            s_Had = true;
            s_Saved = PlayerProgressService.Load();
            PotionPals.UI.DailyStreakHomeButton.AutoOpenEnabled = false; // a won level may count for the streak: never pop over what a test taps
            QuietDailyRewards(preset);
            PlayerProgressService.Save(preset);
        }

        /// <summary>
        /// Presets count as "today's daily reward already claimed" (any reset time zone), so gameplay / FTUE tests get a quiet Home
        /// without the Daily Magic Rewards auto-open. Daily reward tests set up their own state after Push.
        /// </summary>
        public static void QuietDailyRewards(PlayerProgressData p)
        {
            var d = p.dailyRewards;
            d.lastClaimDayKey = DailyRewardRules.DayKey(DailyRewardService.Now, 14 * 60) + 1;
            d.pendingReveal = false; d.hasOffer = false; d.introduced = true;
        }

        public static void Pop()
        {
            PotionPals.UI.DailyStreakHomeButton.AutoOpenEnabled = true;
            if (!s_Had) return;
            s_Had = false;
            PlayerProgressService.Save(s_Saved);
        }

        /// <summary>FTUE finished and the chest claimed (Level 5 unlocked, all boosters with charges).</summary>
        public static PlayerProgressData ReturningPlayer()
        {
            var p = new PlayerProgressData(4, false, false);
            ProgressRules.ClaimApprenticeReward(p);
            return p;
        }

        /// <summary>Level <paramref name="level"/> is the next guided tutorial (earlier boosters granted once).</summary>
        public static PlayerProgressData TutorialNext(int level)
        {
            var p = new PlayerProgressData(level - 1, false, false);
            for (int l = 2; l <= level - 1; l++) ProgressRules.UnlockBoostersForLevel(p, l);
            return p;
        }
    }
}

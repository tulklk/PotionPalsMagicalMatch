using System;
using PotionPals.Audio;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>One day of the 7-day reward cycle: a chest milestone (reward + art) or a progress-only rune day.</summary>
    [Serializable]
    public sealed class StreakDayDefinition
    {
        [Tooltip("None = progress only (rune node). Any other tier makes this day a chest milestone.")]
        public StreakChestTier chest = StreakChestTier.None;
        [Tooltip("Granted once when the chest is claimed (coins and / or booster charges through the existing inventory).")]
        public RewardBundle reward = new RewardBundle();
        [Tooltip("Chest art on the track, in the diorama and in the tooltip.")]
        public Sprite chestSprite;
        [Tooltip("Optional open-chest art for the claim animation (the closed art pops open with a burst when empty).")]
        public Sprite chestOpenSprite;
        [Tooltip("Multiplied with the chest art (e.g. warm bronze over the silver chest).")]
        public Color chestTint = Color.white;
        [Tooltip("Localization key of the chest name.")]
        public string nameKey = "";

        public bool IsMilestone => chest != StreakChestTier.None && reward != null && reward.IsValid;
    }

    /// <summary>
    /// Daily Magic Streak data: unlock, eligibility, calendar policy, the 7 days (rewards, chest art, names), presentation timings
    /// and audio. Logic never hardcodes a reward: it validates this asset and copies the reward into the pending transaction.
    /// </summary>
    [CreateAssetMenu(menuName = "Potion Pals/Daily Streak Config", fileName = "DSC_DailyMagicStreak")]
    public sealed class DailyStreakConfig : ScriptableObject
    {
        [Header("Rewards")]
        [Tooltip("A chest's booster items become random boosters the player has unlocked (decided once per claim; coins unchanged).")]
        public bool randomBoosters = true;

        [Header("Unlock & eligibility")]
        [Tooltip("The streak unlocks once this level is completed (4 = after Level 4). The victory that unlocks it does not count yet.")]
        [Min(0)] public int unlockAfterLevel = 4;
        [Tooltip("Guided tutorial victories (FTUE levels still being learned) count toward the streak.")]
        public bool countGuidedTutorialWins = false;
        [Tooltip("Replaying an already completed level counts (one per day anyway).")]
        public bool countReplays = true;

        [Header("Calendar")]
        [Min(1)] public int daysPerCycle = 7;
        [Tooltip("Day boundary as an offset from UTC in minutes (420 = UTC+7, midnight in Vietnam) — the same policy as Daily Magic Rewards.")]
        public int resetUtcOffsetMinutes = 420;
        [Tooltip("A device clock that goes back further than this is treated as a rollback: victories do not count until it catches up.")]
        public int rollbackToleranceMinutes = 10;

        [Header("Days (index 0 = Day 1)")]
        public StreakDayDefinition[] days = new StreakDayDefinition[0];

        [Header("Home")]
        [Tooltip("Open the popup on Home after a counted victory or when a chest waits (never during a level or over another popup).")]
        public bool autoOpen = true;
        [Tooltip("Delay after Home is ready (after Daily Magic Rewards had its chance to open first).")]
        public float autoOpenDelay = 1.6f;

        [Header("Animation (seconds)")]
        public float counterPunch = 0.45f;
        public float trackFill = 0.6f;
        public float chestAppear = 0.55f;
        public float chestShake = 0.4f;
        public float chestOpen = 0.3f;
        public float rewardPop = 0.32f;
        public float flight = 0.65f;
        [Range(1, 12)] public int flyingCoins = 8;

        [Header("Audio")]
        public Sfx popupOpen = Sfx.Popup;
        public Sfx popupClose = Sfx.PopupClose;
        public Sfx streakUp = Sfx.MagicWand;
        public Sfx nodeLight = Sfx.MatchSparkle;
        public Sfx chestAppearSfx = Sfx.RewardReveal;
        public Sfx chestShakeSfx = Sfx.ChestCharge;
        public Sfx chestOpenSfx = Sfx.ChestOpen;
        public Sfx coinCollect = Sfx.MatchSparkle;
        public Sfx boosterCollect = Sfx.BoosterUnlock;
        public Sfx legendary = Sfx.VictoryJingle;
        public Sfx tooltip = Sfx.TilePress;

        /// <summary>Definition of a cycle day (1-based); null outside the cycle.</summary>
        public StreakDayDefinition Day(int cycleDay) => days != null && cycleDay >= 1 && cycleDay <= days.Length && cycleDay <= daysPerCycle ? days[cycleDay - 1] : null;

        public bool IsMilestone(int cycleDay) { var d = Day(cycleDay); return d != null && d.IsMilestone; }

        /// <summary>First milestone after <paramref name="completedDays"/> (wraps into the next cycle); 0 when there is none.</summary>
        public int NextMilestoneDay(int completedDays)
        {
            for (int i = 1; i <= daysPerCycle; i++)
            {
                int day = (completedDays + i - 1) % daysPerCycle + 1;
                if (IsMilestone(day)) return day;
            }
            return 0;
        }

        public bool Validate(out string error)
        {
            error = null;
            if (daysPerCycle < 1) { error = "daysPerCycle < 1"; return false; }
            if (resetUtcOffsetMinutes < -12 * 60 || resetUtcOffsetMinutes > 14 * 60) { error = "reset offset out of range"; return false; }
            if (days == null || days.Length < daysPerCycle) { error = "missing day definitions"; return false; }
            for (int i = 0; i < daysPerCycle; i++)
            {
                var d = days[i];
                if (d == null) { error = "day " + (i + 1) + " missing"; return false; }
                if (d.chest != StreakChestTier.None && (d.reward == null || !d.reward.IsValid)) { error = "day " + (i + 1) + ": chest without a valid reward"; return false; }
            }
            return true;
        }

        /// <summary>The design defaults (also applied by the builder when the asset is first created). Sprites are wired by the builder.</summary>
        public void ApplyDefaults()
        {
            RewardItem C(int n) => new RewardItem(RewardKind.Coins, n);
            RewardItem U(int n) => new RewardItem(RewardKind.Undo, n);
            RewardItem S(int n) => new RewardItem(RewardKind.Shuffle, n);
            RewardItem M(int n) => new RewardItem(RewardKind.MagicMatch, n);
            StreakDayDefinition Rune() => new StreakDayDefinition();
            StreakDayDefinition Chest(StreakChestTier t, string key, params RewardItem[] items) =>
                new StreakDayDefinition { chest = t, nameKey = key, reward = new RewardBundle(items) };
            daysPerCycle = 7;
            days = new[]
            {
                Chest(StreakChestTier.Bronze, "streak_chest_bronze", C(10)),
                Rune(),
                Chest(StreakChestTier.Silver, "streak_chest_silver", C(30)),
                Rune(),
                Chest(StreakChestTier.Golden, "streak_chest_golden", C(50), U(1)),
                Rune(),
                Chest(StreakChestTier.Legendary, "streak_chest_legendary", C(100), S(1), M(1)),
            };
            days[0].chestTint = new Color(1f, 0.74f, 0.5f, 1f); // warm bronze over the silver chest art
        }
    }
}

using System;
using System.Collections.Generic;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// The player's persistent progress (single save record). Serialized as ONE JSON PlayerPrefs value, so a reward grant
    /// and its "claimed" flag are always written together (no half-applied transaction if the app is killed).
    /// Version 1 (Expansion Phase 1) stored three separate int keys; <see cref="PlayerProgressService.Load"/> migrates them.
    /// </summary>
    [Serializable]
    public sealed class PlayerProgressData
    {
        public const int CurrentVersion = 5; // v3: coins + Daily Magic Rewards; v4: player profile + cosmetics (granted by ProfileRules.EnsureDefaults); v5: Daily Magic Streak

        public int saveVersion = CurrentVersion;
        public bool ftueCompleted;
        /// <summary>Tutorial levels 1..4 completed in order (the FTUE cursor = CurrentTutorialLevel - 1).</summary>
        public int tutorialLevelsCompleted;
        public bool apprenticeRewardClaimed;
        /// <summary>Bit n = campaign level n completed at least once.</summary>
        public int completedLevelsMask;
        public int highestUnlockedLevel = 1;
        /// <summary>Bit (int)BoosterType = unlocked.</summary>
        public int unlockedBoostersMask;
        /// <summary>Bit (int)BoosterType = tutorial trial charges already granted (never granted twice).</summary>
        public int trialGrantedMask;
        public int undoCharges, shuffleCharges, magicMatchCharges;
        public bool apprenticeBadgeUnlocked;
        public List<string> claimedRewardIds = new List<string>();
        /// <summary>Soft currency (Economy). Lives in the same record as boosters and daily progress: one atomic write per claim.</summary>
        public int coins;
        public DailyRewardSaveData dailyRewards = new DailyRewardSaveData();
        /// <summary>Magic Shop purchase counts (purchase limits). Same atomic record as coins and boosters.</summary>
        public List<ShopPurchaseRecord> shopPurchases = new List<ShopPurchaseRecord>();
        /// <summary>Fulfilled shop transaction ids (bounded): a store re-delivering a transaction never grants twice.</summary>
        public List<string> shopTransactions = new List<string>();
        /// <summary>Name, owned / equipped avatars and frames (v4). Old saves get it empty; ProfileRules.EnsureDefaults fills it once.</summary>
        public ProfileSaveData profile = new ProfileSaveData();
        /// <summary>Daily Magic Streak (v5): streak, 7-day cycle, earned / claimed chests. Older saves get it at streak 0 (nothing reset).</summary>
        public DailyStreakSaveData streak = new DailyStreakSaveData();

        public PlayerProgressData() { }

        /// <summary>Compact constructor (tests / QA): derived fields follow the FTUE rules.</summary>
        public PlayerProgressData(int tutorialLevelsCompleted, bool apprenticeRewardClaimed, bool ftueCompleted)
        {
            this.tutorialLevelsCompleted = Mathf.Clamp(tutorialLevelsCompleted, 0, ProgressRules.TutorialLevelCount);
            this.apprenticeRewardClaimed = apprenticeRewardClaimed;
            this.ftueCompleted = ftueCompleted;
            ProgressRules.Normalize(this);
        }

        public static PlayerProgressData FreshInstall => new PlayerProgressData(0, false, false);

        // read-only views kept from Phase 1 (routing contract)
        public int TutorialLevelsCompleted => tutorialLevelsCompleted;
        public bool ApprenticeRewardClaimed => apprenticeRewardClaimed;
        public bool FtueCompleted => ftueCompleted;
        public int CurrentTutorialLevel => Mathf.Min(tutorialLevelsCompleted + 1, ProgressRules.TutorialLevelCount);

        public bool IsLevelCompleted(int level) => level > 0 && level < 31 && (completedLevelsMask >> level & 1) != 0;
        public bool IsBoosterUnlocked(BoosterType t) => t != BoosterType.None && (unlockedBoostersMask >> (int)t & 1) != 0;
        public bool HasClaimed(string rewardId) => claimedRewardIds != null && claimedRewardIds.Contains(rewardId);

        public int Charges(BoosterType t) => t switch
        {
            BoosterType.Undo => undoCharges, BoosterType.Shuffle => shuffleCharges, BoosterType.MagicMatch => magicMatchCharges, _ => 0,
        };

        public void SetCharges(BoosterType t, int v)
        {
            v = Mathf.Max(0, v);
            switch (t)
            {
                case BoosterType.Undo: undoCharges = v; break;
                case BoosterType.Shuffle: shuffleCharges = v; break;
                case BoosterType.MagicMatch: magicMatchCharges = v; break;
            }
        }

        public PlayerProgressData Clone() => JsonUtility.FromJson<PlayerProgressData>(JsonUtility.ToJson(this));
        public override string ToString() => $"tutorial={tutorialLevelsCompleted}, reward={apprenticeRewardClaimed}, ftue={ftueCompleted}, " +
                                             $"highest={highestUnlockedLevel}, boosters={unlockedBoostersMask}, charges={undoCharges}/{shuffleCharges}/{magicMatchCharges}";
    }

    /// <summary>
    /// Pure progression rules on <see cref="PlayerProgressData"/> (no persistence; EditMode-tested).
    /// Booster policy: one inventory. Each booster grants its tutorial trial charges once, when it unlocks (guarded by a
    /// per-booster flag, so resume / restart never re-grants); the Apprentice Chest adds to the same inventory.
    /// </summary>
    public static class ProgressRules
    {
        public const int TutorialLevelCount = 4;
        public const int CampaignLevelCount = 5;
        public const int TrialCharges = 2;
        public const string ApprenticeRewardId = "FTUE_APPRENTICE_CHEST_V1";
        public const int ApprenticeRewardCharges = 2;

        /// <summary>Repairs derived fields (migration, QA presets). Never lowers real progress.</summary>
        public static void Normalize(PlayerProgressData p)
        {
            p.saveVersion = PlayerProgressData.CurrentVersion;
            if (p.claimedRewardIds == null) p.claimedRewardIds = new List<string>();
            if (p.dailyRewards == null) p.dailyRewards = new DailyRewardSaveData();
            if (p.shopPurchases == null) p.shopPurchases = new List<ShopPurchaseRecord>();
            if (p.shopTransactions == null) p.shopTransactions = new List<string>();
            if (p.profile == null) p.profile = new ProfileSaveData();
            if (p.profile.ownedAvatars == null) p.profile.ownedAvatars = new List<string>();
            if (p.profile.ownedFrames == null) p.profile.ownedFrames = new List<string>();
            p.undoCharges = Mathf.Max(0, p.undoCharges); p.shuffleCharges = Mathf.Max(0, p.shuffleCharges); p.magicMatchCharges = Mathf.Max(0, p.magicMatchCharges);
            if (p.dailyRewards.processedTransactions == null) p.dailyRewards.processedTransactions = new List<string>();
            if (p.dailyRewards.offer == null) { p.dailyRewards.offer = new DailyRewardOffer(); p.dailyRewards.hasOffer = false; }
            if (p.dailyRewards.lastReward == null) p.dailyRewards.lastReward = new RewardBundle();
            if (p.streak == null) p.streak = new DailyStreakSaveData();
            DailyStreakRules.Normalize(p.streak);
            p.coins = Mathf.Max(0, p.coins);
            p.tutorialLevelsCompleted = Mathf.Clamp(p.tutorialLevelsCompleted, 0, TutorialLevelCount);
            for (int l = 1; l <= p.tutorialLevelsCompleted; l++) p.completedLevelsMask |= 1 << l;
            if (p.apprenticeRewardClaimed && !p.claimedRewardIds.Contains(ApprenticeRewardId)) p.claimedRewardIds.Add(ApprenticeRewardId);
            if (p.ftueCompleted)
            {
                for (int l = 1; l <= TutorialLevelCount; l++) p.completedLevelsMask |= 1 << l;
                p.tutorialLevelsCompleted = TutorialLevelCount;
            }
            int highest = p.ftueCompleted ? TutorialLevelCount + 1 : p.tutorialLevelsCompleted + 1;
            p.highestUnlockedLevel = Mathf.Clamp(Mathf.Max(p.highestUnlockedLevel, highest), 1, CampaignLevelCount);
            // boosters introduced by levels the player has reached are unlocked (trial grants stay explicit)
            foreach (var t in BoosterLogic.All)
                if (p.ftueCompleted || BoosterLogic.UnlockLevel(t) <= Mathf.Min(p.tutorialLevelsCompleted, TutorialLevelCount))
                    p.unlockedBoostersMask |= 1 << (int)t;
        }

        /// <summary>Entering <paramref name="level"/> unlocks its booster and grants the trial charges once. Returns the newly unlocked boosters.</summary>
        public static List<BoosterType> UnlockBoostersForLevel(PlayerProgressData p, int level)
        {
            var fresh = new List<BoosterType>();
            foreach (var t in BoosterLogic.All)
            {
                if (BoosterLogic.UnlockLevel(t) > level) continue;
                int bit = 1 << (int)t;
                if ((p.unlockedBoostersMask & bit) == 0) { p.unlockedBoostersMask |= bit; fresh.Add(t); }
                if ((p.trialGrantedMask & bit) == 0)
                {
                    p.trialGrantedMask |= bit;
                    p.SetCharges(t, p.Charges(t) + TrialCharges);
                    if (!fresh.Contains(t)) fresh.Add(t);
                }
            }
            return fresh;
        }

        /// <summary>
        /// Records a won level. FTUE progress only advances when the next tutorial level is won (replays never count).
        /// Returns true when the FTUE cursor moved.
        /// </summary>
        public static bool RecordLevelWin(PlayerProgressData p, int level)
        {
            if (level <= 0) return false;
            if (level < 31) p.completedLevelsMask |= 1 << level;
            p.highestUnlockedLevel = Mathf.Clamp(Mathf.Max(p.highestUnlockedLevel, level + 1), 1, CampaignLevelCount);
            if (p.ftueCompleted || level != p.tutorialLevelsCompleted + 1 || level > TutorialLevelCount) return false;
            p.tutorialLevelsCompleted = level;
            return true;
        }

        public static bool TryConsume(PlayerProgressData p, BoosterType t)
        {
            if (!p.IsBoosterUnlocked(t) || p.Charges(t) <= 0) return false;
            p.SetCharges(t, p.Charges(t) - 1);
            return true;
        }

        /// <summary>
        /// The Apprentice Chest transaction: grants are applied exactly once per reward id, together with FTUE completion.
        /// Returns false (and changes nothing) if the reward was already claimed or the tutorial is not finished.
        /// </summary>
        public static bool ClaimApprenticeReward(PlayerProgressData p)
        {
            if (p.HasClaimed(ApprenticeRewardId) || p.tutorialLevelsCompleted < TutorialLevelCount) return false;
            p.claimedRewardIds.Add(ApprenticeRewardId);
            foreach (var t in BoosterLogic.All)
            {
                p.unlockedBoostersMask |= 1 << (int)t;
                p.SetCharges(t, p.Charges(t) + ApprenticeRewardCharges);
            }
            p.apprenticeBadgeUnlocked = true;
            p.apprenticeRewardClaimed = true;
            p.ftueCompleted = true;
            Normalize(p); // levels 1–4 completed, level 5 unlocked
            return true;
        }

        /// <summary>Level the Home PLAY button starts: the FTUE level while onboarding, else the highest unlocked level.</summary>
        public static int LevelToPlay(PlayerProgressData p) =>
            !p.ftueCompleted && p.tutorialLevelsCompleted < TutorialLevelCount ? p.tutorialLevelsCompleted + 1
                                                                                : Mathf.Clamp(p.highestUnlockedLevel, 1, CampaignLevelCount);

        /// <summary>True when <paramref name="level"/> is the guided tutorial the player still has to finish.</summary>
        public static bool IsGuidedTutorial(PlayerProgressData p, int level) =>
            !p.ftueCompleted && level <= TutorialLevelCount && level == p.tutorialLevelsCompleted + 1;
    }

    /// <summary>
    /// The project's single save system for player progress. One JSON value (atomic write) + migration from v1 keys.
    /// Never calls PlayerPrefs.DeleteAll; reset only removes this service's own keys.
    /// </summary>
    public static class PlayerProgressService
    {
        public const string SaveKey = "potionpals.progress.v2";
        // v1 keys (Expansion Phase 1) – read once for migration, then removed
        public const string TutorialKey = "potionpals.progress.tutorialLevelsCompleted";
        public const string RewardKey = "potionpals.progress.apprenticeRewardClaimed";
        public const string FtueKey = "potionpals.progress.ftueCompleted";

        public static event Action<PlayerProgressData> Saved;

        public static PlayerProgressData Load()
        {
            var json = PlayerPrefs.GetString(SaveKey, null);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var data = JsonUtility.FromJson<PlayerProgressData>(json);
                    if (data != null) { ProgressRules.Normalize(data); return data; }
                }
                catch (Exception e) { Debug.LogWarning("[PotionPals] Progress save unreadable, keeping a fresh profile in memory: " + e.Message); }
                return PlayerProgressData.FreshInstall; // corrupt value is left untouched for inspection
            }
            if (PlayerPrefs.HasKey(TutorialKey) || PlayerPrefs.HasKey(RewardKey) || PlayerPrefs.HasKey(FtueKey))
            {
                var migrated = new PlayerProgressData(PlayerPrefs.GetInt(TutorialKey, 0), PlayerPrefs.GetInt(RewardKey, 0) == 1, PlayerPrefs.GetInt(FtueKey, 0) == 1);
                Save(migrated); // v1 → v2, legacy keys removed
                return migrated;
            }
            return PlayerProgressData.FreshInstall;
        }

        public static void Save(PlayerProgressData data) => TrySave(data);

        /// <summary>QA / tests only: return true to make the next writes fail (save-failure handling). Null in the game.</summary>
        public static Func<PlayerProgressData, bool> SaveFaultInjector;

        /// <summary>
        /// Writes the whole record as one value and verifies it. False = nothing new was persisted (the caller must not report
        /// success: e.g. a reward claim is dropped and can be retried).
        /// </summary>
        public static bool TrySave(PlayerProgressData data)
        {
            if (data == null) return false;
            ProgressRules.Normalize(data);
            try
            {
                if (SaveFaultInjector != null && SaveFaultInjector(data)) return false;
                var json = JsonUtility.ToJson(data);
                PlayerPrefs.SetString(SaveKey, json);
                PlayerPrefs.DeleteKey(TutorialKey);
                PlayerPrefs.DeleteKey(RewardKey);
                PlayerPrefs.DeleteKey(FtueKey);
                PlayerPrefs.Save();
                if (PlayerPrefs.GetString(SaveKey, null) != json) return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PotionPals] Progress save failed: " + e.Message);
                return false;
            }
            Saved?.Invoke(data);
            EconomyService.OnSaved(data);
            return true;
        }

        /// <summary>Only this service's own keys (never PlayerPrefs.DeleteAll). Settings are untouched.</summary>
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.DeleteKey(TutorialKey);
            PlayerPrefs.DeleteKey(RewardKey);
            PlayerPrefs.DeleteKey(FtueKey);
            PlayerPrefs.Save();
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Saved = null; SaveFaultInjector = null; }
#endif
    }

    /// <summary>
    /// Coins (soft currency). The balance lives in the progress save — this is the only API to read or change it; UI text is
    /// never a source of truth. No shop / IAP in this phase.
    /// </summary>
    public static class EconomyService
    {
        /// <summary>New balance after any persisted change.</summary>
        public static event Action<int> BalanceChanged;
        private static int s_Known = -1;

        public static int Balance => PlayerProgressService.Load().coins;

        public static bool Add(int amount)
        {
            if (amount <= 0) return false;
            var p = PlayerProgressService.Load();
            p.coins = (int)Math.Min(int.MaxValue, (long)p.coins + amount);
            return PlayerProgressService.TrySave(p);
        }

        public static bool TrySpend(int amount)
        {
            if (amount <= 0) return false;
            var p = PlayerProgressService.Load();
            if (p.coins < amount) return false;
            p.coins -= amount;
            return PlayerProgressService.TrySave(p);
        }

        internal static void OnSaved(PlayerProgressData p)
        {
            if (p.coins == s_Known) return;
            s_Known = p.coins;
            BalanceChanged?.Invoke(p.coins);
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { BalanceChanged = null; s_Known = -1; }
#endif
    }
}

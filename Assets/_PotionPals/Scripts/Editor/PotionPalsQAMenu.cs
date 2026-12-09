using PotionPals.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Editor-only QA shortcuts (this assembly is Editor-only, so none of it ships in a Release build).
    /// Every preset writes the single progress record; only the progress keys are touched (settings and everything else
    /// stay as they are, PlayerPrefs.DeleteAll is never used). "Start" presets enter Play Mode from SCN_Loading.
    /// </summary>
    public static class PotionPalsQAMenu
    {
        private const string M = "Tools/Potion Pals/QA/";

        [MenuItem(M + "Reset FTUE (progress keys only)", priority = 100)]
        public static void ResetFtue() { PlayerProgressService.ResetProgress(); Debug.Log("[PotionPals QA] Progress reset (fresh install). Settings untouched."); }

        [MenuItem(M + "Start Tutorial Level 1", priority = 111)] public static void StartL1() => StartTutorial(1);
        [MenuItem(M + "Start Tutorial Level 2", priority = 112)] public static void StartL2() => StartTutorial(2);
        [MenuItem(M + "Start Tutorial Level 3", priority = 113)] public static void StartL3() => StartTutorial(3);
        [MenuItem(M + "Start Tutorial Level 4", priority = 114)] public static void StartL4() => StartTutorial(4);

        [MenuItem(M + "Simulate Returning Player", priority = 121)]
        public static void ReturningPlayer()
        {
            var p = PresetTutorial(4);
            ProgressRules.ClaimApprenticeReward(p);
            Apply(p, "Returning player (FTUE complete, reward claimed, Level 5 unlocked)");
        }

        [MenuItem(M + "Simulate Pending Apprentice Reward", priority = 122)]
        public static void PendingReward() => Apply(PresetTutorial(4), "Pending Apprentice Reward (4/4 levels, chest not claimed)");

        [MenuItem(M + "Validate Tutorial Definitions", priority = 131)]
        public static void Validate()
        {
            var errors = PotionPalsFtueBuilder.ValidateTutorials();
            if (errors.Count == 0) Debug.Log("[PotionPals QA] Tutorial definitions valid (levels 1–4, targets, gates, Level 1 guided match, Level 4 Magic Match).");
            else Debug.LogWarning("[PotionPals QA] Tutorial definition problems:\n" + string.Join("\n", errors));
        }

        /// <summary>Progress where Level <paramref name="level"/> is the next guided tutorial (boosters of earlier levels granted once).</summary>
        public static PlayerProgressData PresetTutorial(int level)
        {
            var p = new PlayerProgressData(level - 1, false, false);
            for (int l = 2; l <= level - 1; l++) ProgressRules.UnlockBoostersForLevel(p, l);
            return p;
        }

        private static void StartTutorial(int level)
        {
            Apply(PresetTutorial(level), "Tutorial Level " + level + " is next");
            if (EditorApplication.isPlaying) { Debug.Log("[PotionPals QA] Stop Play Mode and choose the menu again to boot from SCN_Loading."); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(PotionPalsPaths.LoadingScene);
            EditorApplication.playModeStateChanged += ClearStartScene;
            EditorApplication.EnterPlaymode();
        }

        private static void ClearStartScene(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            EditorSceneManager.playModeStartScene = null;
            EditorApplication.playModeStateChanged -= ClearStartScene;
        }

        private static void Apply(PlayerProgressData p, string what)
        {
            PlayerProgressService.Save(p);
            Debug.Log("[PotionPals QA] " + what + " → " + PlayerProgressService.Load() + " → route " + StartupRouter.Resolve(PlayerProgressService.Load()));
        }
    }
}

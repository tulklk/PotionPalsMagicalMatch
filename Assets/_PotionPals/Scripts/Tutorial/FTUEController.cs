using System.Collections.Generic;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.UI;
using UnityEngine;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// First Time User Experience orchestrator (Systems object in SCN_Main, no singleton):
    /// Loading → Tutorial L1 → Victory → L2 → … → L4 → Victory → Apprentice Chest → Home.
    /// <list type="bullet">
    /// <item>Startup routing (<see cref="IStartupRouteHandler"/>): opens the right level / reward before Home is ever drawn.</item>
    /// <item>Progress is committed on the rules' Victory event (not in an animation callback); replays never advance it.</item>
    /// <item>Booster unlock + trial grant happen when the guided level starts (saved once, never re-granted).</item>
    /// </list>
    /// The tutorial state lives in the save + this controller, never in the views.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FTUEController : MonoBehaviour, IStartupRouteHandler, IVictoryPresenter
    {
        [SerializeField] private GameFlowController flow;
        [SerializeField] private TutorialController tutorial;
        [SerializeField] private BoosterBarController boosters;
        [SerializeField] private VictoryScreenController victory;
        [SerializeField] private ApprenticeChestController chest;
        [Tooltip("Campaign levels 1..5 (index 0 = Level 1).")]
        [SerializeField] private LevelDefinition[] levels = new LevelDefinition[0];
        [Tooltip("Guided tutorials for levels 1..4 (index 0 = Level 1).")]
        [SerializeField] private TutorialDefinition[] tutorials = new TutorialDefinition[0];
        [Tooltip("Daily Magic Streak: a win that counts for today (Level 5+) opens it first, then the Victory screen. Found in the scene when empty.")]
        [SerializeField] private DailyStreakPopupController streakPopup;
        [SerializeField] private DailyStreakTracker streakTracker;

        public int LastWonLevel { get; private set; }
        public bool LastWinWasTutorial { get; private set; }
        public int RewardProgressBefore { get; private set; }
        public int RewardProgressAfter { get; private set; }
        public IReadOnlyList<LevelDefinition> Levels => levels;

        private static readonly string[] Subtitles =
        {
            "Your first spell is complete!", "You're becoming a wonderful wizard!", "Amazing work, potion apprentice!", "You're ready for a magical adventure!",
        };

        private void Awake()
        {
            if (streakPopup == null) streakPopup = FindFirstObjectByType<DailyStreakPopupController>(FindObjectsInactive.Include);
            if (streakTracker == null) streakTracker = FindFirstObjectByType<DailyStreakTracker>(FindObjectsInactive.Include);
            flow.PlayLevelProvider = () => PlayableLevel(ProgressRules.LevelToPlay(PlayerProgressService.Load()));
            flow.VictoryPresenter = this;
            flow.LevelStarted += OnLevelStarted;
            flow.Victory += OnVictory;
            flow.StateChanged += s =>
            {
                if (s == FlowState.Home && victory.IsVisible) victory.HideImmediate();
                if (s == FlowState.Home || s == FlowState.Victory || s == FlowState.Defeat) boosters.ReleaseHeld();
            };
            victory.CtaPressed += OnCta;
            victory.ReplayPressed += () => { victory.Hide(); flow.Replay(); };
            victory.HomePressed += () => { victory.Hide(); flow.GoHome(); };
            chest.ClaimHandler = Claim;
            chest.Continue += OnChestContinue;
        }

        private void Start()
        {
            victory.HideImmediate();
            if (!chest.IsVisible) chest.HideImmediate();
        }

        public LevelDefinition Level(int number)
        {
            if (levels.Length == 0) return flow.Level;
            return levels[Mathf.Clamp(number, 1, levels.Length) - 1];
        }

        /// <summary>
        /// Board to play for level <paramref name="number"/>: while it is the guided FTUE level, the tutorial's teaching board
        /// (3-tile L1, 9-tile L2) when one is authored; otherwise the campaign definition (mandatory 24-tile Level 1 kept).
        /// </summary>
        public LevelDefinition PlayableLevel(int number)
        {
            var def = Tutorial(number);
            if (def != null && def.level != null && ProgressRules.IsGuidedTutorial(PlayerProgressService.Load(), number)) return def.level;
            return Level(number);
        }

        public TutorialDefinition Tutorial(int number) =>
            number >= 1 && number <= tutorials.Length ? tutorials[number - 1] : null;

        // ================================================================== startup
        public bool TryHandle(StartupRoute route)
        {
            switch (route.Kind)
            {
                case StartupRouteKind.Tutorial:
                    flow.StartLevelImmediate(PlayableLevel(route.TutorialLevel));
                    return true;
                case StartupRouteKind.ApprenticeReward:
                    flow.SetHomeVisible(false);
                    chest.Show(alreadyClaimed: false);
                    return true;
                default:
                    return false;
            }
        }

        // ================================================================== levels
        private void OnLevelStarted()
        {
            var p = PlayerProgressService.Load();
            int n = flow.Level.levelNumber;
            if (ProgressRules.IsGuidedTutorial(p, n))
            {
                var fresh = ProgressRules.UnlockBoostersForLevel(p, n);
                if (fresh.Count > 0) PlayerProgressService.Save(p); // checkpoint: unlock + trial charges (granted once)
                boosters.ReleaseHeld();
                // a booster introduced by this level stays visually locked until its guided reveal (also after a retry)
                var def = Tutorial(n);
                var reveal = new List<BoosterType>();
                if (def != null && def.unlockBooster != BoosterType.None) reveal.Add(def.unlockBooster);
                boosters.HoldLocked(reveal);
                tutorial.Begin(def, reveal);
            }
            else
            {
                tutorial.Stop();
                boosters.ReleaseHeld();
            }
        }

        /// <summary>Raised by the rules the moment the board is cleared: progression is saved here, before any presentation.</summary>
        private void OnVictory()
        {
            var p = PlayerProgressService.Load();
            int n = flow.Level.levelNumber;
            LastWonLevel = n;
            LastWinWasTutorial = ProgressRules.IsGuidedTutorial(p, n);
            RewardProgressBefore = p.tutorialLevelsCompleted;
            ProgressRules.RecordLevelWin(p, n);
            PlayerProgressService.Save(p);
            RewardProgressAfter = p.tutorialLevelsCompleted;
        }

        public bool TryPresentVictory()
        {
            int n = LastWonLevel;
            if (!LastWinWasTutorial)
            {
                // the win counted for today's Daily Magic Streak: the streak screen opens first (the chest opens by itself),
                // its Continue leads on to the Victory screen
                if (ShouldOpenStreak() && streakPopup.TryOpenAfterVictory(ShowResultVictory)) return true;
                ShowResultVictory();
                return true;
            }
            victory.Show(new VictoryScreenController.Info
            {
                Level = n,
                Subtitle = Tutorial(n) != null && !string.IsNullOrEmpty(Tutorial(n).victorySubtitle) ? Tutorial(n).victorySubtitle
                                                                                                      : Subtitles[Mathf.Clamp(n - 1, 0, Subtitles.Length - 1)],
                PreviousRewardProgress = RewardProgressBefore,
                RewardProgress = RewardProgressAfter,
                CtaLabel = n < ProgressRules.TutorialLevelCount ? "LEVEL " + (n + 1) : "CLAIM REWARD",
                ShowRewardProgress = true,
            });
            return true;
        }

        private bool ShouldOpenStreak() =>
            streakPopup != null && streakTracker != null && streakTracker.LastResult.Counted && LastWonLevel >= 5
            && DailyStreakHomeButton.AutoOpenEnabled && (streakPopup.Config == null || streakPopup.Config.autoOpen);

        /// <summary>Campaign / replay wins: the same celebration screen (rigged cat, dark backdrop), with REPLAY + Home.</summary>
        private void ShowResultVictory()
        {
            if (flow.State != FlowState.Victory) return; // left the result meanwhile (Home / Replay)
            int n = LastWonLevel;
            victory.Show(new VictoryScreenController.Info
            {
                Level = n, Subtitle = "Potion Complete!", CtaLabel = "REPLAY", ShowRewardProgress = false, ResultMode = true,
                PreviousRewardProgress = RewardProgressAfter, RewardProgress = RewardProgressAfter,
            });
        }

        private void OnCta()
        {
            victory.Hide();
            if (victory.Current.ResultMode) { flow.Replay(); return; } // Level 5+: the CTA is REPLAY
            if (LastWonLevel < ProgressRules.TutorialLevelCount) flow.GoToLevel(PlayableLevel(LastWonLevel + 1));
            else chest.Show(alreadyClaimed: PlayerProgressService.Load().HasClaimed(ProgressRules.ApprenticeRewardId));
        }

        // ================================================================== reward
        /// <summary>Atomic, idempotent claim (reward id). Returns false when it was already claimed.</summary>
        private bool Claim()
        {
            var p = PlayerProgressService.Load();
            if (!ProgressRules.ClaimApprenticeReward(p)) return false;
            PlayerProgressService.Save(p);
            return true;
        }

        private void OnChestContinue()
        {
            chest.Hide();
            if (flow.State == FlowState.Home) flow.SetHomeVisible(true);
            else flow.GoHome();
        }
    }
}

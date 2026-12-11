using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// Daily Magic Streak victory hook (Systems object in SCN_Main, no singleton). Subscribes to the rules' Victory event —
    /// raised once when the board is cleared, never for defeats, quits or restarts — and records it through
    /// <see cref="DailyStreakService"/>. Runs before the FTUE controller records the level win (execution order −100), so it sees
    /// the save as it was before this victory: the win that first completes the unlock level unlocks the feature but does not count,
    /// and "replay" means the level had been completed before.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class DailyStreakTracker : MonoBehaviour
    {
        [SerializeField] private DailyStreakConfig config;
        [SerializeField] private GameFlowController flow;

        public DailyStreakConfig Config => config;
        public StreakVictoryResult LastResult { get; private set; }

        private void Awake()
        {
            if (flow == null) return;
            flow.Victory += OnVictory;
            flow.StateChanged += OnState;
        }

        private void OnDestroy()
        {
            if (flow == null) return;
            flow.Victory -= OnVictory;
            flow.StateChanged -= OnState;
        }

        private void Start() => DailyStreakService.Sync(config);

        private void OnVictory()
        {
            LastResult = default; // never re-use the previous win's result
            if (config == null || flow.Level == null) return;
            var p = PlayerProgressService.Load();
            int n = flow.Level.levelNumber;
            LastResult = DailyStreakService.RecordVictory(config, ProgressRules.IsGuidedTutorial(p, n), p.IsLevelCompleted(n));
        }

        // the level win is recorded by the FTUE controller after this hook: unlock (if reached) once the player is back Home
        private void OnState(FlowState s) { if (s == FlowState.Home) DailyStreakService.Sync(config); }
    }
}

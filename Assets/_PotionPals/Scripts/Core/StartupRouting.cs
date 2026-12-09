namespace PotionPals.Core
{
    public enum StartupRouteKind { Home, Tutorial, ApprenticeReward }

    /// <summary>Where SCN_Main should open after loading.</summary>
    public readonly struct StartupRoute
    {
        public readonly StartupRouteKind Kind;
        public readonly int TutorialLevel; // 1-based, only for Kind == Tutorial

        private StartupRoute(StartupRouteKind kind, int level) { Kind = kind; TutorialLevel = level; }
        public static StartupRoute Home => new StartupRoute(StartupRouteKind.Home, 0);
        public static StartupRoute Tutorial(int level) => new StartupRoute(StartupRouteKind.Tutorial, level);
        public static StartupRoute ApprenticeReward => new StartupRoute(StartupRouteKind.ApprenticeReward, 0);
        public override string ToString() => Kind == StartupRouteKind.Tutorial ? "Tutorial L" + TutorialLevel : Kind.ToString();
    }

    /// <summary>Pure routing rules (FTUE contract). Tested in EditMode.</summary>
    public static class StartupRouter
    {
        public const int TutorialLevelCount = 4;

        public static StartupRoute Resolve(PlayerProgressData p)
        {
            if (p.FtueCompleted) return StartupRoute.Home;
            if (p.TutorialLevelsCompleted < TutorialLevelCount) return StartupRoute.Tutorial(p.TutorialLevelsCompleted + 1);
            if (!p.ApprenticeRewardClaimed) return StartupRoute.ApprenticeReward;
            return StartupRoute.Home;
        }
    }

    /// <summary>
    /// Hand-off from SCN_Loading to SCN_Main (static data only, no scene objects are referenced).
    /// SCN_Main consumes it once, before its first frame is shown.
    /// </summary>
    public static class StartupContext
    {
        private static StartupRoute s_Route;
        public static bool HasRoute { get; private set; }

        public static void Set(StartupRoute route) { s_Route = route; HasRoute = true; }

        public static bool TryConsume(out StartupRoute route)
        {
            route = s_Route;
            if (!HasRoute) return false;
            HasRoute = false;
            return true;
        }

#if UNITY_EDITOR
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => HasRoute = false;
#endif
    }

    /// <summary>
    /// Phase 2 implements this (Tutorial / Apprentice Reward) and assigns it to GameFlowController.startupRouteHandler.
    /// Return true when the route was handled — the Home entrance is then never shown (no flicker).
    /// </summary>
    public interface IStartupRouteHandler
    {
        bool TryHandle(StartupRoute route);
    }
}

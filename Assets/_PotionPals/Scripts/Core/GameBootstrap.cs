using DG.Tweening;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// Lightweight scene bootstrap. The single owner of frame-rate and DOTween initialisation.
    /// Lives on the "Systems" object in SCN_Main. No singleton, no DontDestroyOnLoad.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class GameBootstrap : MonoBehaviour
    {
        public const int TargetFrameRate = 60;

        [Tooltip("Initial DOTween pool capacity (tweeners, sequences). Avoids runtime growth allocations.")]
        [SerializeField] private int tweenerCapacity = 200;
        [SerializeField] private int sequenceCapacity = 50;

        private static bool s_DOTweenInitialised;

        private void Awake()
        {
            // Only place in the project that sets the target frame rate.
            // vSyncCount is 0 in the Medium quality level, so targetFrameRate is honoured on Android.
            Application.targetFrameRate = TargetFrameRate;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            InitialiseDOTween();
            Application.lowMemory += OnLowMemory;
        }

        private void OnDestroy() => Application.lowMemory -= OnLowMemory;

        // Android trims background-killable apps first when RAM runs short; dropping assets nothing references any more
        // (closed popups' art, the loading scene's leftovers) keeps the game off the low-memory-killer list on 3–4 GB phones.
        private static float s_LastTrim = -999f;
        private static void OnLowMemory()
        {
            if (Time.unscaledTime - s_LastTrim < 10f) return; // the OS can fire this repeatedly; one sweep is enough
            s_LastTrim = Time.unscaledTime;
            Resources.UnloadUnusedAssets();
        }

        private void InitialiseDOTween()
        {
            if (s_DOTweenInitialised) return;
            s_DOTweenInitialised = true;

            // Safe mode guards against tweens whose target was destroyed. Recycling stays off
            // so tween references held by gameplay code never point at a reused instance.
            DOTween.Init(recycleAllByDefault: false, useSafeMode: true, logBehaviour: LogBehaviour.ErrorsOnly)
                   .SetCapacity(tweenerCapacity, sequenceCapacity);
        }

#if UNITY_EDITOR
        // Supports "Enter Play Mode" with domain reload disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_DOTweenInitialised = false;
#endif
    }
}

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

using System;
using DG.Tweening;
using PotionPals.Core;
using UnityEngine;

namespace PotionPals.LastChance
{
    public enum LastChanceState { Hidden, Entering, CountingDown, RevivePending, ReviveConfirmed, Reviving, Restarting, NavigatingHome, Closed }

    /// <summary>How the REVIVE button pays. Free by default; Coins uses the existing wallet; RewardedAd needs a real ad service.</summary>
    public enum ReviveMode { Free, Coins, RewardedAd }

    [Serializable]
    public sealed class LastChanceSettings
    {
        [Tooltip("Active decision time in seconds (starts once the panel is in and REVIVE is interactable).")]
        [Min(1f)] public float countdownSeconds = 8f; // long enough for the slow crying beats (sob, look at the player)
        [Tooltip("Tray tiles a revive sends back to the board (most recent unmatched picks first).")]
        [Range(1, 7)] public int tilesRestored = 3;
        public ReviveMode reviveMode = ReviveMode.Free;
        [Min(1)] public int coinCost = 100;
        [Tooltip("Seconds before a pending provider (ad) is treated as failed and the countdown resumes.")]
        [Min(1f)] public float providerTimeout = 30f;
        [Tooltip("Editor / Development builds only: RewardedAd mode uses a simulated ad when no real ad service is registered. Never in release builds.")]
        public bool simulateAdInDevelopment = true;

        [Header("Timing")]
        public float entranceDuration = 0.45f;
        public float exitDuration = 0.3f;
        [Tooltip("Seconds between the revive tiles taking off (0.08–0.12).")]
        public float reviveStagger = 0.1f;
        [Tooltip("Countdown colour shifts lavender → warm gold below this many seconds.")]
        public float warmBelow = 2f;
    }

    /// <summary>
    /// Five-second decision countdown on a monotonic deadline (independent of Time.timeScale and FPS). Pausable for app
    /// background / pending ads; resumes with the exact time that was left. Pure C#: the caller passes the clock.
    /// </summary>
    public sealed class LastChanceCountdown
    {
        public float Duration { get; }
        public bool IsRunning { get; private set; }
        public bool IsPaused { get; private set; }

        private double _deadline;
        private double _pausedRemaining;

        public LastChanceCountdown(float duration) { Duration = Mathf.Max(0.01f, duration); }

        public void Start(double now)
        {
            _deadline = now + Duration;
            IsRunning = true;
            IsPaused = false;
        }

        public void Pause(double now)
        {
            if (!IsRunning || IsPaused) return;
            _pausedRemaining = Math.Max(0.0, _deadline - now);
            IsPaused = true;
        }

        public void Resume(double now)
        {
            if (!IsRunning || !IsPaused) return;
            _deadline = now + _pausedRemaining;
            IsPaused = false;
        }

        public void Stop() { IsRunning = false; IsPaused = false; }

        public float Remaining(double now)
        {
            if (!IsRunning) return 0f;
            return (float)(IsPaused ? _pausedRemaining : Math.Max(0.0, _deadline - now));
        }

        /// <summary>5 → 4 → 3 → 2 → 1 → 0 (ceil of the time left).</summary>
        public int DisplaySeconds(double now) => Mathf.CeilToInt(Remaining(now) - 1e-4f);

        /// <summary>remaining / duration, continuous (for the radial ring).</summary>
        public float Fraction(double now) => Mathf.Clamp01(Remaining(now) / Duration);

        public bool Expired(double now) => IsRunning && !IsPaused && now >= _deadline;
    }

    // ------------------------------------------------------------------ revive providers
    public enum RewardedAdResult { Rewarded, Skipped, Failed }

    /// <summary>Adapter for a real rewarded-ads SDK (not integrated yet). The reward callback must fire at most once.</summary>
    public interface IRewardedAdService
    {
        bool IsReady { get; }
        void Show(string placement, Action<RewardedAdResult> done);
    }

    /// <summary>Pays for a revive. <see cref="Request"/> calls back exactly once; it never grants the revive itself.</summary>
    public interface IReviveProvider
    {
        ReviveMode Mode { get; }
        bool IsAvailable { get; }
        /// <summary>Coins for <see cref="ReviveMode.Coins"/>, else 0.</summary>
        int Cost { get; }
        void Request(Action<bool> done);
        /// <summary>Gives back what <see cref="Request"/> took when the revive could not be committed afterwards.</summary>
        void Refund();
    }

    public sealed class FreeReviveProvider : IReviveProvider
    {
        public ReviveMode Mode => ReviveMode.Free;
        public bool IsAvailable => true;
        public int Cost => 0;
        public void Request(Action<bool> done) => done?.Invoke(true);
        public void Refund() { }
    }

    /// <summary>Spends coins once through the existing wallet (<see cref="EconomyService"/>).</summary>
    public sealed class CoinReviveProvider : IReviveProvider
    {
        private readonly int _cost;
        private bool _charged;
        public CoinReviveProvider(int cost) { _cost = Mathf.Max(1, cost); }
        public ReviveMode Mode => ReviveMode.Coins;
        public bool IsAvailable => EconomyService.Balance >= _cost;
        public int Cost => _cost;

        public void Request(Action<bool> done)
        {
            _charged = EconomyService.TrySpend(_cost);
            done?.Invoke(_charged);
        }

        public void Refund()
        {
            if (!_charged) return;
            _charged = false;
            EconomyService.Add(_cost);
        }
    }

    /// <summary>Revive only on a valid reward callback (an opened / skipped / failed ad never revives; duplicates ignored).</summary>
    public sealed class RewardedAdReviveProvider : IReviveProvider
    {
        private readonly IRewardedAdService _ads;
        public RewardedAdReviveProvider(IRewardedAdService ads) { _ads = ads; }
        public ReviveMode Mode => ReviveMode.RewardedAd;
        public bool IsAvailable => _ads != null && _ads.IsReady;
        public int Cost => 0;

        public void Request(Action<bool> done)
        {
            if (!IsAvailable) { done?.Invoke(false); return; }
            bool answered = false;
            _ads.Show("last_chance_revive", r =>
            {
                if (answered) return; // a second callback from the SDK is ignored
                answered = true;
                done?.Invoke(r == RewardedAdResult.Rewarded);
            });
        }

        public void Refund() { }
    }

    /// <summary>Unavailable mode (e.g. RewardedAd without an ad service): REVIVE shows "Revive unavailable".</summary>
    public sealed class UnavailableReviveProvider : IReviveProvider
    {
        private readonly ReviveMode _mode;
        public UnavailableReviveProvider(ReviveMode mode) { _mode = mode; }
        public ReviveMode Mode => _mode;
        public bool IsAvailable => false;
        public int Cost => 0;
        public void Request(Action<bool> done) => done?.Invoke(false);
        public void Refund() { }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>Editor / Development builds only: a simulated rewarded ad (never compiled into release builds).</summary>
    public sealed class DevelopmentRewardedAdService : IRewardedAdService
    {
        private readonly MonoBehaviour _host;
        public RewardedAdResult NextResult = RewardedAdResult.Rewarded;
        public float Latency = 0.8f;
        public DevelopmentRewardedAdService(MonoBehaviour host) { _host = host; }
        public bool IsReady => _host != null;

        public void Show(string placement, Action<RewardedAdResult> done)
        {
            var result = NextResult;
            DOVirtual.DelayedCall(Latency, () => done?.Invoke(result)).SetUpdate(true).SetLink(_host.gameObject);
        }
    }
#endif
}

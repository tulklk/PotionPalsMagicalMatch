using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Presentation;
using UnityEngine;

namespace PotionPals.LastChance
{
    /// <summary>
    /// Last Chance – Magic Revival. Replaces the defeat popup (IDefeatPresenter): the board freezes under a dark purple veil,
    /// the crying wizard cat appears and a 5-second magical countdown starts once REVIVE is interactable.
    /// <list type="bullet">
    /// <item>REVIVE → countdown stops, button locks (no double tap), RevivePending: the plan (tray tiles back to their board
    /// slots) is validated BEFORE the provider charges; only a successful provider result confirms. A failed / cancelled
    /// provider resumes the countdown with the exact time that was left.</item>
    /// <item>Confirmed → the cat wipes its tears, smiles, swings its wand; on the "Cast" cue the rules commit the revive and
    /// the tiles fly back on curves; play resumes on the same level.</item>
    /// <item>Countdown at 0 → Restarting: REVIVE disabled at once, the same level restarts (fresh attempt), the panel fades.</item>
    /// </list>
    /// Exactly one of revive / timeout wins (single state machine; every async callback carries the attempt token and a
    /// request id). The countdown runs on a monotonic deadline (independent of timeScale / FPS) and pauses while the app is
    /// in the background. The Animator only presents; it never grants a revive or restarts a level.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LastChanceController : MonoBehaviour, IDefeatPresenter
    {
        [SerializeField] private GameFlowController flow;
        [SerializeField] private LastChanceView view;
        [SerializeField] private CryingWizardCatController cat;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private LastChanceSettings settings = new LastChanceSettings();

        public LastChanceState State { get; private set; } = LastChanceState.Hidden;
        public LastChanceSettings Settings => settings;
        public LastChanceView View => view;
        public CryingWizardCatController Cat => cat;
        public bool IsOpen => State != LastChanceState.Hidden && State != LastChanceState.Closed;
        /// <summary>Real rewarded-ad adapter (none integrated yet). RewardedAd mode without it = revive unavailable.</summary>
        public IRewardedAdService AdService { get; set; }
        /// <summary>Overrides the provider chosen from the settings (tests, future store).</summary>
        public IReviveProvider ProviderOverride { get; set; }
        /// <summary>Monotonic clock in seconds (unscaled). Injectable for tests / preview.</summary>
        public Func<double> Clock { get; set; }

        public event Action<LastChanceState> StateChanged;

        // diagnostics (tests / QA)
        public int PresentCount { get; private set; }
        public int ReviveCount { get; private set; }
        public int RestartCount { get; private set; }
        public int ProviderRequests { get; private set; }
        public float Remaining => _countdown != null ? _countdown.Remaining(Now) : 0f;
        public LastChanceCountdown Countdown => _countdown;
        public IReviveProvider Provider => _provider;
        public int[] Plan => _plan;

        private LastChanceCountdown _countdown;
        private IReviveProvider _provider;
        private int[] _plan;
        private int _attempt = -1;
        private int _request;
        private int _lastShown = -1;
        private double _pendingSince;
        private bool _appPaused, _heavyDone, _lookDone, _committed;
        private Sequence _seq;
        private readonly List<TileView> _glowing = new List<TileView>();
        private readonly List<TileView> _flying = new List<TileView>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private DevelopmentRewardedAdService _devAds;
#endif

        private double Now => Clock != null ? Clock() : Time.unscaledTimeAsDouble;

        private void Awake()
        {
            if (flow != null)
            {
                flow.DefeatPresenter = this;
                flow.StateChanged += OnFlowState;
            }
            if (view != null)
            {
                view.ReviveClicked += OnReviveClicked;
                view.HomeClicked += OnHomeClicked;
                view.HideImmediate();
            }
            if (cat != null)
            {
                cat.Cue += OnCatCue;
                cat.Hide();
            }
        }

        private void OnDestroy()
        {
            _seq?.Kill();
            if (flow != null)
            {
                if (ReferenceEquals(flow.DefeatPresenter, this)) flow.DefeatPresenter = null;
                flow.StateChanged -= OnFlowState;
            }
            if (cat != null) cat.Cue -= OnCatCue;
        }

        // ================================================================== entry
        public bool TryPresentDefeat()
        {
            if (flow == null || view == null || cat == null) return false;
            if (IsOpen) return true; // one Last Chance panel per defeat, never stacked
            _seq?.Kill();
            _attempt = flow.SessionToken;
            _request++;
            _committed = _heavyDone = _lookDone = false;
            _countdown = new LastChanceCountdown(settings.countdownSeconds);
            _plan = flow.PlanRevive(settings.tilesRestored);
            _provider = _plan != null ? ResolveProvider() : null;
            bool canRevive = _plan != null && _provider != null && _provider.IsAvailable;
            view.Prepare(flow.Level != null ? flow.Level.levelNumber : 1, flow.TilesCleared, flow.TotalTiles,
                canRevive ? _provider.Mode : (ReviveMode?)null, _provider?.Cost ?? 0, settings.countdownSeconds);
            PresentCount++;
            SetState(LastChanceState.Entering);
            float d = view.Show(settings.entranceDuration);
            cat.Show();
            Play(Sfx.LastChanceAppear);
            Haptics.Play(Haptics.Strength.Light);
            int attempt = _attempt;
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).AppendInterval(d).AppendCallback(() =>
            {
                if (attempt != _attempt || State != LastChanceState.Entering) return;
                _countdown.Start(Now);
                _lastShown = -1;
                SetState(LastChanceState.CountingDown);
                view.SetReviveInteractable(true);
            });
            return true;
        }

        private IReviveProvider ResolveProvider()
        {
            if (ProviderOverride != null) return ProviderOverride;
            switch (settings.reviveMode)
            {
                case ReviveMode.Coins: return new CoinReviveProvider(settings.coinCost);
                case ReviveMode.RewardedAd:
                    if (AdService != null) return new RewardedAdReviveProvider(AdService);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (settings.simulateAdInDevelopment)
                    {
                        _devAds ??= new DevelopmentRewardedAdService(this);
                        return new RewardedAdReviveProvider(_devAds);
                    }
#endif
                    return new UnavailableReviveProvider(ReviveMode.RewardedAd);
                default: return new FreeReviveProvider();
            }
        }

        // ================================================================== countdown
        private void Update() => Tick(Time.unscaledDeltaTime);

        /// <summary>One step (Update; also driven by the editor preview while paused).</summary>
        public void Tick(float dt)
        {
            if (State == LastChanceState.Reviving && cat != null)
                foreach (var v in _flying) if (v != null) cat.TrailAt(v.transform.position, dt); // purple & gold trail behind each tile

            if (_countdown == null || !_countdown.IsRunning) return;
            if (State != LastChanceState.CountingDown && State != LastChanceState.RevivePending) return;
            double now = Now;
            if (State == LastChanceState.CountingDown && !_appPaused && _countdown.Expired(now)) { Timeout(); return; }
            float remaining = _countdown.Remaining(now);
            int seconds = _countdown.DisplaySeconds(now);
            view.SetCountdown(_countdown.Fraction(now), seconds, remaining <= settings.warmBelow);
            if (seconds != _lastShown)
            {
                if (_lastShown >= 0) { view.PunchNumber(); Play(Sfx.CountdownTick); }
                _lastShown = seconds;
            }
            if (State == LastChanceState.CountingDown)
            {
                float elapsed = _countdown.Duration - remaining;
                // emotional beats scale with the countdown: a big sob about a third in, a pleading look past halfway
                float dur = _countdown.Duration;
                if (!_heavyDone && elapsed >= dur * 0.36f) { _heavyDone = true; cat.HeavySob(); }
                if (!_lookDone && elapsed >= dur * 0.62f && remaining > 1.4f) { _lookDone = true; cat.LookAtPlayer(); }
            }
            else if (now - _pendingSince > settings.providerTimeout)
            {
                OnProviderResult(_attempt, _request, false); // a provider that never answers is a failure
            }
        }

        private void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            if (_countdown == null) return;
            if (paused) _countdown.Pause(Now);
            else if (State == LastChanceState.CountingDown) _countdown.Resume(Now);
        }

        /// <summary>Test hook: same as the OS pausing / resuming the app.</summary>
        public void SimulateApplicationPause(bool paused) => OnApplicationPause(paused);

        // ================================================================== revive
        private void OnReviveClicked()
        {
            if (State != LastChanceState.CountingDown) return; // double tap / after timeout / while pending: ignored
            double now = Now;
            if (_countdown.Expired(now)) { Timeout(); return; } // tapped on the last frame: the timeout wins
            if (_plan == null || _provider == null || !_provider.IsAvailable)
            {
                RestartNow(); // TRY AGAIN (no revive possible this time)
                return;
            }
            _countdown.Pause(now);
            SetState(LastChanceState.RevivePending);
            view.SetReviveInteractable(false);
            Play(Sfx.ReviveConfirm);
            Haptics.Play(Haptics.Strength.Light);
            cat.RequestRevive();
            var fresh = flow.PlanRevive(settings.tilesRestored); // validate again right before anything is charged
            if (!SamePlan(fresh, _plan)) { FailPending(); return; }
            int attempt = _attempt, req = ++_request;
            _pendingSince = now;
            ProviderRequests++;
            _provider.Request(ok => OnProviderResult(attempt, req, ok));
        }

        private void OnProviderResult(int attempt, int req, bool ok)
        {
            if (attempt != _attempt || req != _request || State != LastChanceState.RevivePending) return; // late / duplicate
            if (flow == null || attempt != flow.SessionToken) return;
            _request++; // any further callback for this request is ignored
            if (!ok) { FailPending(); return; }
            SetState(LastChanceState.ReviveConfirmed);
            _countdown.Stop();
            RunRevival();
        }

        private void FailPending()
        {
            SetState(LastChanceState.CountingDown);
            _countdown.Resume(Now);
            view.SetReviveInteractable(true);
            view.ShowNotice(Core.Loc.T("lc_unavailable"));
            cat.ReviveFailed();
        }

        private void RunRevival()
        {
            int attempt = _attempt;
            cat.ReviveSucceeded();
            Play(Sfx.HopeChime);
            view.PlayReviveOutro(0f, 0.3f);
            // the tray tiles that will come back glow while the cat gets ready
            _glowing.Clear();
            foreach (var id in _plan)
            {
                var v = flow.Tray.Peek(id);
                if (v != null) { v.SetHighlighted(true); _glowing.Add(v); }
            }
            _seq?.Kill();
            // the swing's "Cast" cue commits; a fallback keeps the flow safe if the Animator is disabled
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).AppendInterval(1.6f).AppendCallback(() =>
            {
                if (attempt == _attempt && State == LastChanceState.ReviveConfirmed) Commit();
            });
        }

        private void OnCatCue(string id)
        {
            if (id == "Charge" && State == LastChanceState.ReviveConfirmed) view.PlayCastLayout(0.22f, 0.4f); // the veil thins as the wand charges
            if (id == "Cast" && State == LastChanceState.ReviveConfirmed) Commit();
        }

        private void Commit()
        {
            if (_committed) return;
            _committed = true;
            int attempt = _attempt;
            SetState(LastChanceState.Reviving);
            Play(Sfx.ReviveCast);
            bool ok = flow.TryRevive(_plan, settings.reviveStagger, (tile, i) =>
            {
                if (attempt != _attempt) return;
                if (tile != null && !_flying.Contains(tile)) _flying.Add(tile);
                if (i == 0) Play(Sfx.Transition, 0.5f);
            }, () => OnRevived(attempt));
            if (!ok)
            {
                // the session changed under us (should not happen while frozen): give back what was paid and restart
                _provider?.Refund();
                ClearGlow();
                RestartNow();
                return;
            }
            flow.TileReturned += OnTileReturned;
        }

        private void OnTileReturned(TileView v)
        {
            if (v == null) return;
            _flying.Remove(v);
            v.SetHighlighted(false);
            cat.SparkleAt(v.transform.position, 12);
            var t = v.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * 0.08f, 0.28f, 6, 0.7f).SetUpdate(true).SetLink(v.gameObject); // a soft settle
        }

        private void OnRevived(int attempt)
        {
            flow.TileReturned -= OnTileReturned;
            if (attempt != _attempt || State != LastChanceState.Reviving) return;
            ClearGlow();
            ReviveCount++;
            Play(Sfx.ReviveSuccess);
            view.ShowNotice(Core.Loc.T("lc_restored"), 0.6f);
            cat.DisappearBurst(); // golden sparkles + purple magic dust where the cat stood
            CloseAnimated();
        }

        // ================================================================== timeout / restart / home
        private void Timeout()
        {
            if (State != LastChanceState.CountingDown) return;
            _countdown.Stop();
            view.SetCountdown(0f, 0, true);
            RestartNow();
        }

        private void RestartNow()
        {
            if (State != LastChanceState.CountingDown && State != LastChanceState.Reviving && State != LastChanceState.ReviveConfirmed) return;
            SetState(LastChanceState.Restarting);
            _request++; // a provider answering now is ignored
            view.SetReviveInteractable(false);
            _countdown?.Stop();
            ClearGlow();
            cat.CountdownExpired();
            RestartCount++;
            flow.RestartCurrentLevel(); // same level, fresh attempt; no extra popup, the panel fades over the new board
            CloseAnimated();
        }

        private void OnHomeClicked()
        {
            if (State != LastChanceState.CountingDown) return;
            SetState(LastChanceState.NavigatingHome);
            _request++;
            _countdown?.Stop();
            view.SetReviveInteractable(false);
            flow.GoHome();
            CloseAnimated();
        }

        private void CloseAnimated()
        {
            int attempt = _attempt;
            _seq?.Kill();
            float d = view.PlayExit(settings.exitDuration);
            float a0 = cat.Alpha;
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Join(DOTween.To(() => a0, x => { a0 = x; cat.Alpha = x; }, 0f, d).SetEase(Ease.InQuad))
                .AppendCallback(() => { if (attempt == _attempt) Close(); });
        }

        private void Close()
        {
            _seq?.Kill();
            ClearGlow();
            if (flow != null) flow.TileReturned -= OnTileReturned;
            view.HideImmediate();
            cat.Hide();
            _countdown = null;
            _plan = null;
            _provider = null;
            SetState(LastChanceState.Closed);
            SetState(LastChanceState.Hidden);
        }

        private void OnFlowState(FlowState s)
        {
            // someone else left the level or restarted it (Home / Replay from elsewhere): never leave a panel / countdown behind
            if (!IsOpen) return;
            bool ours = State == LastChanceState.Restarting || State == LastChanceState.NavigatingHome || State == LastChanceState.Reviving;
            if (s == FlowState.Home || (!ours && flow.SessionToken != _attempt)) { _request++; Close(); }
        }

        private void ClearGlow()
        {
            _flying.Clear();
            foreach (var v in _glowing) if (v != null) v.SetHighlighted(false);
            _glowing.Clear();
        }

        private void SetState(LastChanceState s)
        {
            if (State == s) return;
            State = s;
            StateChanged?.Invoke(s);
        }

        private void Play(Sfx sfx, float volume = 1f) { if (audioManager != null) audioManager.Play(sfx, volume); }

        private static bool SamePlan(int[] a, int[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}

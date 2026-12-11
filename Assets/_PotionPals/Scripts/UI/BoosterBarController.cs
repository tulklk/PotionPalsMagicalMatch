using System;
using System.Collections.Generic;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.VFX;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// The three Magic Boosters under the tray. Reads unlocks / charges from the single save
    /// (<see cref="PlayerProgressService"/>), asks the GameFlowController to run the booster, and consumes exactly one
    /// charge only after the rules accepted it. One transaction at a time: double taps and duplicate callbacks are ignored.
    /// Idle hint: when the player has not matched for a while (playing, no tutorial step), a booster they can use right now is
    /// suggested (its button breathes, hops and shows "Try me!") and stays until the player matches or uses a booster
    /// (hidden while paused / in a popup, back on resume).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoosterBarController : MonoBehaviour
    {
        [SerializeField] private GameFlowController flow;
        [SerializeField] private BoosterButtonView[] buttons = new BoosterButtonView[0];
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private VfxPool pool;
        [SerializeField] private VfxEffect unlockBurst;
        [SerializeField] private Color burstColor = new Color(1f, 0.8f, 0.4f, 1f);
        [Header("Idle hint (suggest a booster)")]
        [Tooltip("Seconds of play without a match before a usable booster is suggested; the hint then stays until a match or a booster.")]
        [SerializeField, Min(3f)] private float idleHintSeconds = 10f;

        public event Action<BoosterType> Consumed;
        /// <summary>A booster was suggested after the player stayed too long without a match.</summary>
        public event Action<BoosterType> HintShown;
        /// <summary>The booster currently suggested (null when no hint shows).</summary>
        public BoosterType? Hinted => _hinting != null ? _hinting.Type : (BoosterType?)null;
        public float IdleSeconds => _idle;
        public bool Busy { get; private set; }
        public int ConsumeCount { get; private set; }

        private readonly HashSet<BoosterType> _presentingUnlock = new HashSet<BoosterType>();
        private readonly HashSet<BoosterType> _held = new HashSet<BoosterType>();

        /// <summary>Newly unlocked boosters keep their locked look until the tutorial reveals them (no premature glow).</summary>
        public void HoldLocked(IEnumerable<BoosterType> types)
        {
            if (types != null) foreach (var t in types) _held.Add(t);
            Refresh();
        }

        public void ReleaseHeld()
        {
            if (_held.Count == 0) return;
            _held.Clear();
            Refresh();
        }

        public bool IsHeld(BoosterType t) => _held.Contains(t);

        private void Awake()
        {
            foreach (var b in buttons)
            {
                if (b == null) continue;
                b.Configure(b.Type, BoosterLogic.UnlockLevel(b.Type));
                b.Clicked += OnClicked;
            }
            flow.StateChanged += _ => Refresh();
            flow.TrayCountChanged += _ =>
            {
                Refresh();
                if (_queued != null && flow.PendingMoves == 0) { var q = _queued; _queued = null; OnClicked(q); }
            };
            flow.StateChanged += s => { if (s != FlowState.Playing && s != FlowState.ResolvingMove) _queued = null; };
            flow.LevelStarted += () => { Busy = false; _queued = null; ResetIdle(); Refresh(); };
            flow.MatchResolved += (_, __) => ResetIdle();
            flow.BoosterUsed += _ => ResetIdle();
            _onSaved = _ => Refresh();
            PlayerProgressService.Saved += _onSaved;
        }

        private Action<PlayerProgressData> _onSaved;
        private BoosterButtonView _queued; // booster pressed while picks were still animating
        /// <summary>An unlocked booster with no charges was tapped (the Magic Shop offers more).</summary>
        public event Action<BoosterType> OutOfCharges;
        private void OnDestroy() => PlayerProgressService.Saved -= _onSaved;

        private void OnEnable() => Refresh();

        public BoosterButtonView Button(BoosterType t)
        {
            foreach (var b in buttons) if (b != null && b.Type == t) return b;
            return null;
        }

        public void Refresh()
        {
            if (flow == null || flow.Session == null) return;
            var p = PlayerProgressService.Load();
            foreach (var b in buttons)
            {
                if (b == null || _presentingUnlock.Contains(b.Type)) continue;
                int count = p.Charges(b.Type);
                BoosterVisualState s;
                if (!p.IsBoosterUnlocked(b.Type) || _held.Contains(b.Type)) s = BoosterVisualState.Locked;
                else if (count <= 0) s = BoosterVisualState.OutOfCharges;
                else if (Busy && flow.State == FlowState.BoosterActivating) s = b.State == BoosterVisualState.Activating ? BoosterVisualState.Activating : BoosterVisualState.Disabled;
                // the tutorial gate never greys a button out (it only refuses the tap); visuals follow the rules
                else if (flow.State != FlowState.Playing) s = b.State == BoosterVisualState.Locked ? BoosterVisualState.Available : b.State;
                else s = flow.CanUseBooster(b.Type, respectGate: false) ? BoosterVisualState.Available : BoosterVisualState.Disabled;
                if (!b.HasState || s != b.State || count != b.Count) b.SetState(s, count);
            }
        }

        /// <summary>Unlock presentation (lock shake → gold burst → count). Data was already saved by the caller.</summary>
        public void PlayUnlock(BoosterType t)
        {
            var b = Button(t);
            if (b == null) return;
            _held.Remove(t);
            _presentingUnlock.Add(t);
            int count = PlayerProgressService.Load().Charges(t);
            b.PlayUnlock(count, () =>
            {
                audioManager?.Play(Sfx.BoosterUnlock);
                if (pool != null && unlockBurst != null) pool.Spawn(unlockBurst, b.transform.position, burstColor);
            }, () => { _presentingUnlock.Remove(t); Refresh(); });
        }

        // ================================================================== idle hint
        private float _idle;
        private BoosterButtonView _hinting;

        private void Update()
        {
            if (flow == null || flow.Session == null) return;
            bool playing = (flow.State == FlowState.Playing || flow.State == FlowState.ResolvingMove)
                           && flow.InputGate == null && !Busy && _presentingUnlock.Count == 0;
            if (!playing) { if (_hinting != null) StopHint(); return; } // paused / popup / tutorial: the timer just waits
            float dt = Time.unscaledDeltaTime;
            if (_hinting != null)
            {
                // stays until a match / booster; if this booster can no longer be used, another one takes over
                // (a short Disabled while tiles are still flying is not a reason to drop the hint)
                if (_hinting.State == BoosterVisualState.OutOfCharges || _hinting.State == BoosterVisualState.Locked) StopHint();
                return;
            }
            _idle += dt;
            if (_idle < idleHintSeconds) return;
            var b = PickHint();
            if (b == null) return; // nothing usable right now: checked again next frame (e.g. after buying a charge)
            _hinting = b;
            b.ShowHint(Loc.T("booster_hint"));
            audioManager?.Play(Sfx.DialoguePop); // a soft cue, not an alarm
            HintShown?.Invoke(b.Type);
        }

        /// <summary>A booster the player can use right now: Undo first when the tray is nearly full, otherwise Magic, then Shuffle.</summary>
        private BoosterButtonView PickHint()
        {
            var p = PlayerProgressService.Load();
            bool nearlyFull = flow.Session.Tray.Count >= flow.Session.Layout.TrayCapacity - 2;
            var order = nearlyFull
                ? new[] { BoosterType.Undo, BoosterType.MagicMatch, BoosterType.Shuffle }
                : new[] { BoosterType.MagicMatch, BoosterType.Shuffle, BoosterType.Undo };
            foreach (var t in order)
            {
                var b = Button(t);
                if (b == null || !p.IsBoosterUnlocked(t) || _held.Contains(t) || p.Charges(t) <= 0) continue;
                if (b.State != BoosterVisualState.Available || !flow.CanUseBooster(t)) continue;
                return b;
            }
            return null;
        }

        private void StopHint()
        {
            if (_hinting != null) _hinting.HideHint();
            _hinting = null;
        }

        /// <summary>A match or a booster: the hint ends and the 10 s clock starts again.</summary>
        private void ResetIdle()
        {
            StopHint();
            _idle = 0f;
        }

        /// <summary>Tests / tools: run the idle clock as if this much play time passed without a match.</summary>
        public void AdvanceIdle(float seconds) { _idle += seconds; }

        private void OnClicked(BoosterButtonView b)
        {
            if (Busy || flow.State != FlowState.Playing) return; // one booster transaction at a time
            var p = PlayerProgressService.Load();
            var t = b.Type;
            if (!p.IsBoosterUnlocked(t) || _held.Contains(t)) { Deny(b); return; }
            if (p.Charges(t) <= 0)
            {
                // the "+" badge: straight into the Magic Shop's Boosters tab (outside guided steps)
                if (flow.InputGate == null && OutOfCharges != null) { b.Pulse(); OutOfCharges(t); }
                else Deny(b);
                return;
            }
            if (_presentingUnlock.Remove(t)) b.CompleteUnlock(); // a tap during the reveal fast-forwards it instead of being lost
            if (flow.InputGate != null && !flow.InputGate.AllowBooster(t)) { Deny(b); return; }
            // tiles tapped just before are still flying / bursting: run the booster the moment they settle (never lost, never early)
            if (flow.PendingMoves > 0) { _queued = b; return; }

            Busy = true;
            b.SetState(BoosterVisualState.Activating, p.Charges(t));
            bool started;
            switch (t)
            {
                case BoosterType.Undo:
                    started = flow.TryUndo();
                    if (started) Commit(t);
                    Busy = false;
                    break;
                case BoosterType.MagicMatch:
                    started = flow.TryMagicMatch();
                    if (started) Commit(t);
                    Busy = false;
                    break;
                case BoosterType.Shuffle:
                    started = flow.TryShuffle(ok =>
                    {
                        if (!Busy) return; // duplicate / stale callback
                        if (ok) Commit(t);
                        Busy = false;
                        Refresh();
                    });
                    if (!started) Busy = false;
                    break;
                default: started = false; Busy = false; break;
            }
            if (started) ResetIdle(); // the player used a booster
            else Deny(b);
            Refresh();
        }

        private void Commit(BoosterType t)
        {
            var p = PlayerProgressService.Load();
            if (!ProgressRules.TryConsume(p, t)) return;
            PlayerProgressService.Save(p);
            ConsumeCount++;
            Consumed?.Invoke(t);
        }

        private void Deny(BoosterButtonView b)
        {
            b.Deny();
            audioManager?.Play(Sfx.BoosterDenied);
        }
    }
}

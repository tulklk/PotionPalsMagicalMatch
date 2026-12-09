using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.UI;
using UnityEngine;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// Runs one <see cref="TutorialDefinition"/> on top of the normal gameplay engine. State lives here (not in the views),
    /// steps advance only on verified gameplay events (tile in tray, match resolved, booster used, tray count) or the
    /// player's tap — never on a timer or an animation ending. Replay / Defeat / Home / level change clean up the gate,
    /// event subscriptions and tweens.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialController : MonoBehaviour
    {
        [SerializeField] private GameFlowController flow;
        [SerializeField] private TutorialOverlayView overlay;
        [SerializeField] private TutorialHandAnimator hand;
        [SerializeField] private TutorialDialogueView dialogue;
        [SerializeField] private BoosterBarController boosters;
        [SerializeField] private AudioManager audioManager;
        [Tooltip("Gameplay mascot hidden while the narrator speaks (two cats would compete).")]
        [SerializeField] private CanvasGroup gameplayMascot;
        [Tooltip("Free play: a soft hand hint after this many seconds without input (never plays for the player).")]
        [SerializeField] private float idleHintDelay = 9f;
        [Tooltip("Gap (UI units) between a guided target and the narrator placed above it: the cat's body reaches below the " +
                 "dialogue rect, so this keeps it clear of the tile. The narrator prefers the closer slot (above when equal-ish).")]
        [SerializeField] private float nearTargetGapAbove = 90f;
        [Tooltip("Gap (UI units) between a guided target and the narrator placed below it: the cat's hat and the bubble's tail " +
                 "reach above the dialogue rect, so a larger gap keeps them clear of the tile.")]
        [SerializeField] private float nearTargetGapBelow = 110f;

        public event Action<TutorialStepDefinition> StepStarted;
        public event Action<TutorialStepDefinition> StepCompleted;
        public event Action Finished;

        public TutorialDefinition Active { get; private set; }
        public TutorialStepDefinition CurrentStep { get; private set; }
        public int StepIndex { get; private set; } = -1;
        public bool IsRunning => Active != null;
        public bool SequenceDone { get; private set; }
        public TutorialInputGate Gate { get; } = new TutorialInputGate();
        public IReadOnlyList<int> TargetTiles => _targetTiles;
        public bool IdleHintVisible { get; private set; }
        /// <summary>The current step is queued until its trigger (picks / tray count) is met.</summary>
        public bool IsWaiting => _waiting;
        public TutorialStepDefinition ActiveWatcher => _activeWatcher;
        public TutorialDialogueView Dialogue => dialogue;
        public TutorialOverlayView Overlay => overlay;
        public TutorialHandAnimator Hand => hand;

        private readonly List<int> _targetTiles = new List<int>();
        private readonly List<RectTransform> _targetRects = new List<RectTransform>();
        private readonly List<TutorialStepDefinition> _watchers = new List<TutorialStepDefinition>();
        private TutorialStepDefinition _activeWatcher;
        private HashSet<BoosterType> _freshUnlocks = new HashSet<BoosterType>();
        private bool _waiting; // current step is waiting for its trigger
        private int _levelMatches;
        private float _idle;
        private bool _subscribed;

        // ================================================================== lifecycle
        public void Begin(TutorialDefinition def, IEnumerable<BoosterType> freshUnlocks = null)
        {
            Stop();
            if (def == null) return;
            Active = def;
            _freshUnlocks = freshUnlocks != null ? new HashSet<BoosterType>(freshUnlocks) : new HashSet<BoosterType>();
            SequenceDone = false;
            _levelMatches = 0;
            _idle = 0f;
            foreach (var s in def.steps) if (s != null && s.parallel) _watchers.Add(s);
            Subscribe(true);
            StepIndex = -1;
            AdvanceTo(NextIndex(-1));
        }

        /// <summary>Removes every restriction / visual and unsubscribes (safe to call repeatedly).</summary>
        public void Stop()
        {
            Subscribe(false);
            Active = null;
            CurrentStep = null;
            _activeWatcher = null;
            StepIndex = -1;
            _waiting = false;
            _watchers.Clear();
            _targetTiles.Clear();
            _targetRects.Clear();
            Gate.Clear();
            if (flow != null && ReferenceEquals(flow.InputGate, Gate)) flow.InputGate = null;
            HideAll();
            StopBoosterAttention();
        }

        private void OnDisable() => Stop();

        private void Subscribe(bool on)
        {
            if (flow == null || on == _subscribed) return;
            _subscribed = on;
            if (on)
            {
                flow.TileSelected += OnTileSelected;
                flow.TileLanded += OnTileLanded;
                flow.MatchResolved += OnMatchResolved;
                flow.BoosterUsed += OnBoosterUsed;
                flow.BoosterFailed += OnBoosterFailed;
                flow.TrayCountChanged += OnTrayCount;
                flow.StateChanged += OnFlowState;
                dialogue.ContinueRequested += OnContinue;
                overlay.Dim.Clicked += OnDimClicked;
            }
            else
            {
                flow.TileSelected -= OnTileSelected;
                flow.TileLanded -= OnTileLanded;
                flow.MatchResolved -= OnMatchResolved;
                flow.BoosterUsed -= OnBoosterUsed;
                flow.BoosterFailed -= OnBoosterFailed;
                flow.TrayCountChanged -= OnTrayCount;
                flow.StateChanged -= OnFlowState;
                dialogue.ContinueRequested -= OnContinue;
                overlay.Dim.Clicked -= OnDimClicked;
            }
        }

        // ================================================================== sequence
        private int NextIndex(int from)
        {
            if (Active == null) return -1;
            for (int i = from + 1; i < Active.steps.Length; i++) if (Active.steps[i] != null && !Active.steps[i].parallel) return i;
            return -1;
        }

        private void AdvanceTo(int index)
        {
            CurrentStep = null;
            _waiting = false;
            if (Active == null) return;
            if (index < 0)
            {
                SequenceDone = true;
                boosters?.ReleaseHeld(); // a reveal that never ran must not leave its booster visually locked for the rest of the level
                StepIndex = Active.steps.Length;
                ClearGate();
                Finished?.Invoke();
                return;
            }
            StepIndex = index;
            var step = Active.steps[index];
            if (TriggerMet(step)) Activate(step); else { _waiting = true; CurrentStep = step; }
        }

        private bool TriggerMet(TutorialStepDefinition s)
        {
            var session = flow.Session;
            return s.trigger switch
            {
                TutorialTrigger.Immediate => true,
                TutorialTrigger.AfterPicks => session.Picks >= s.triggerValue,
                TutorialTrigger.TrayCountAtLeast => session.Tray.Count >= s.triggerValue,
                TutorialTrigger.AfterMatches => _levelMatches >= s.triggerValue,
                _ => true,
            };
        }

        private void Activate(TutorialStepDefinition s)
        {
            if (flow.State != FlowState.Playing && flow.State != FlowState.ResolvingMove && flow.State != FlowState.BoosterActivating && flow.State != FlowState.Paused)
                return;
            _waiting = false;
            CurrentStep = s;
            if (_activeWatcher != null) DismissWatcher();
            HideIdleHint();

            _targetTiles.Clear();
            _targetTiles.AddRange(TutorialTargetResolver.ResolveTiles(s, flow.Session));
            _targetRects.Clear();
            _targetRects.AddRange(TutorialTargetResolver.ResolveRects(s, _targetTiles, flow, boosters));

            if (s.restrictInput)
            {
                Gate.Restrict(s.allowedActions, _targetTiles);
                flow.InputGate = Gate;
            }
            else ClearGate();

            EnsureGuidedCharge(s);
            overlay.Show(s.spotlight, _targetRects, s.restrictInput && s.spotlight != SpotlightMode.None);
            overlay.SetLifted(LiftTargets(s, _targetRects));
            if (s.showHand && _targetRects.Count > 0) hand.Point(FirstTarget()); else hand.Hide();
            ShowDialogue(s);
            if (s.unlockPresentation && s.targetBooster != BoosterType.None && _freshUnlocks.Remove(s.targetBooster))
                boosters.PlayUnlock(s.targetBooster);
            if (s.targetKind == TutorialTargetKind.Booster && (s.allowedActions & TutorialAction.AllBoosters) != 0)
                boosters.Button(s.targetBooster)?.Attention();
            if (s.playCue) audioManager?.Play(s.cue);
            StepStarted?.Invoke(s);
        }

        /// <summary>What stays bright above the dim: the step's own targets; for a "pick any tile" board step, the selectable tiles only.</summary>
        private List<RectTransform> LiftTargets(TutorialStepDefinition s, IList<RectTransform> rects)
        {
            var list = new List<RectTransform>();
            // None: no dim at all; DimAll: everything stays under the dim (e.g. a booster introduced before its guided step)
            if (s == null || s.spotlight != SpotlightMode.Spotlight) return list;
            if (s.targetKind == TutorialTargetKind.Board)
            {
                foreach (var id in flow.Session.SelectableTiles())
                    if (flow.Board.Views.TryGetValue(id, out var v) && v != null) list.Add((RectTransform)v.transform);
                return list;
            }
            if (rects != null) foreach (var r in rects) if (r != null) list.Add(r);
            // the tray's tiles live on their own layer (TrayTiles): lift it right after the tray so they stay on top of it
            if (s.targetKind == TutorialTargetKind.Tray && flow.Tray.TileLayer != null) list.Add(flow.Tray.TileLayer);
            return list;
        }

        /// <summary>
        /// A guided booster step must be completable: trial charges are granted once, so a player who spent them and then
        /// retries the tutorial level (defeat / quit mid-level) would face the step with 0 charges and a refused tap — a
        /// soft-lock. Top the guided booster up to exactly 1 charge in that case (saved; never more than 1).
        /// </summary>
        private void EnsureGuidedCharge(TutorialStepDefinition s)
        {
            if (s.completion != TutorialCompletion.BoosterUsed || s.targetBooster == BoosterType.None) return;
            var p = PlayerProgressService.Load();
            if (!p.IsBoosterUnlocked(s.targetBooster) || p.Charges(s.targetBooster) > 0) return;
            p.SetCharges(s.targetBooster, 1);
            PlayerProgressService.Save(p);
            boosters?.Refresh();
        }

        private void ShowDialogue(TutorialStepDefinition s)
        {
            if (string.IsNullOrEmpty(s.dialogue)) { dialogue.Hide(); SetMascotHidden(false); return; }
            PlaceDialogue(s);
            dialogue.Show(s.dialogue, s.expression, s.completion == TutorialCompletion.TapToContinue);
            SetMascotHidden(true);
            audioManager?.Play(Sfx.DialoguePop);
        }

        private void Complete(TutorialStepDefinition s)
        {
            if (s == null || s != CurrentStep || _waiting) return;
            StopBoosterAttention();
            CurrentStep = null;
            ClearGate();
            StepCompleted?.Invoke(s);
            int next = !string.IsNullOrEmpty(s.nextStepId) ? Active.IndexOf(s.nextStepId) : NextIndex(StepIndex);
            if (next >= 0 && TriggerMet(Active.steps[next]) && Active.steps[next].trigger == TutorialTrigger.Immediate)
            {
                AdvanceTo(next); // seamless: the next step re-targets the overlay without a flash
                return;
            }
            HideAll();
            AdvanceTo(next);
        }

        private void ClearGate()
        {
            Gate.Clear();
            if (ReferenceEquals(flow.InputGate, Gate)) flow.InputGate = null;
        }

        private void HideAll()
        {
            if (overlay != null) overlay.Hide();
            if (hand != null) hand.Hide();
            if (dialogue != null) dialogue.Hide();
            IdleHintVisible = false;
            SetMascotHidden(false);
        }

        /// <summary>The hand teaches one tile at a time (then glides to the next valid one).</summary>
        private RectTransform[] FirstTarget() => _targetRects.Count > 0 ? new[] { _targetRects[0] } : new RectTransform[0];

        private readonly Vector3[] _c = new Vector3[4];

        private Rect LocalRect(RectTransform space, RectTransform r)
        {
            r.GetWorldCorners(_c);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var p = space.InverseTransformPoint(_c[i]);
                x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        /// <summary>Last placement chosen for the narrator (QA / tests).</summary>
        public string DialoguePlacement { get; private set; } = "";

        /// <summary>
        /// The narrator goes where the level leaves room, never over the step's targets: under the board content (classic
        /// cat-below-board), above it, over the HUD next to the tray, or over the booster bar — first candidate that fits.
        /// </summary>
        private void PlaceDialogue(TutorialStepDefinition s)
        {
            var space = (RectTransform)dialogue.Root.parent;
            var screen = space.rect;
            var size = dialogue.Root.rect.size;
            // top of the safe area (notch / status bar) in the dialogue's space: the HUD slot never tucks under a cut-out
            float safeTop = screen.yMax;
            if (Screen.height > 0) safeTop -= (Screen.height - Screen.safeArea.yMax) * screen.height / Screen.height;
            var tray = LocalRect(space, (RectTransform)flow.Tray.transform);
            var bar = boosters != null ? LocalRect(space, (RectTransform)boosters.transform) : Rect.MinMaxRect(screen.xMin, screen.yMin, screen.xMax, screen.yMin + 380f);
            var boardRoot = flow.Board.Root;
            var cr = flow.Board.ContentRectLocal;
            var a = space.InverseTransformPoint(boardRoot.TransformPoint(new Vector3(cr.xMin, cr.yMin)));
            var b = space.InverseTransformPoint(boardRoot.TransformPoint(new Vector3(cr.xMax, cr.yMax)));
            var content = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            var targets = new List<Rect>();
            // a whole-board step targets the tiles themselves (their content bounds), not the board root that spans the whole
            // play area: otherwise only the HUD is "free" and the narrator shrinks to an unreadable size up there
            if (s.targetKind == TutorialTargetKind.Board) targets.Add(content);
            else foreach (var r in TutorialTargetResolver.ResolveRects(s, TutorialTargetResolver.ResolveTiles(s, flow.Session), flow, boosters)) targets.Add(LocalRect(space, r));

            bool Free(Rect r) { foreach (var t in targets) if (r.Overlaps(t)) return false; return true; }
            Rect At(float y, float k) => new Rect(-size.x * k * 0.5f, y - size.y * k * 0.5f, size.x * k, size.y * k);

            var options = new List<(string name, float y, float k, bool needsGap, float gap)>
            {
                ("BelowBoard", (content.yMin + bar.yMax) * 0.5f, 1f, true, content.yMin - bar.yMax),
                ("AboveBoard", (tray.yMin + content.yMax) * 0.5f, 1f, true, tray.yMin - content.yMax),
                // HUD before the booster bar: the bubble takes taps (tap-to-continue), so over the bar it would hide Shuffle / Magic
                // exactly when a tray warning makes them useful; over the level plate it only hides decoration for a moment
                ("Hud", (safeTop + tray.yMax) * 0.5f, Mathf.Clamp((safeTop - tray.yMax) / size.y, 0.55f, 1f), false, 0f),
                ("BoosterBar", bar.center.y, Mathf.Clamp((bar.yMax - screen.yMin) / size.y, 0.6f, 1f), false, 0f),
            };
            // guided (input-restricting) steps: the narrator speaks right next to what it points at — just below or above the
            // target, whichever free slot is closest (everything else is dimmed, so covering other tiles is harmless)
            if (s.restrictInput && targets.Count > 0)
            {
                var tgt = targets[0];
                for (int i = 1; i < targets.Count; i++) tgt = Rect.MinMaxRect(Mathf.Min(tgt.xMin, targets[i].xMin), Mathf.Min(tgt.yMin, targets[i].yMin), Mathf.Max(tgt.xMax, targets[i].xMax), Mathf.Max(tgt.yMax, targets[i].yMax));
                const float gapPx = 18f;
                var near = new List<(string name, float y, float k, bool needsGap, float gap)>
                {
                    ("NearTargetBelow", tgt.yMin - Mathf.Max(gapPx, nearTargetGapBelow) - size.y * 0.5f, 1f, false, 0f),
                    ("NearTargetAbove", tgt.yMax + Mathf.Max(gapPx, nearTargetGapAbove) + size.y * 0.5f, 1f, false, 0f),
                };
                near.AddRange(options);
                string best = null; float bestY = 0f, bestK = 1f, bestD = float.MaxValue;
                foreach (var o in near)
                {
                    if (o.needsGap && o.gap < size.y * 0.92f) continue;
                    var r = At(o.y, o.k);
                    if (!Free(r) || r.yMin < screen.yMin + 8f || r.yMax > safeTop - 4f) continue;
                    float d = Mathf.Abs(o.y - tgt.center.y);
                    if (d < bestD - 0.5f) { best = o.name; bestY = o.y; bestK = o.k; bestD = d; }
                }
                if (best != null)
                {
                    dialogue.PlaceAt(new Vector2(0f, bestY), bestK);
                    DialoguePlacement = best;
                    return;
                }
            }
            foreach (var o in options)
            {
                if (o.needsGap && o.gap < size.y * 0.92f) continue;
                var r = At(o.y, o.k);
                if (!Free(r)) continue;
                dialogue.PlaceAt(new Vector2(0f, o.y), o.k);
                DialoguePlacement = o.name;
                return;
            }
            dialogue.PlaceAt(new Vector2(0f, options[2].y), options[2].k); // HUD fallback (never over the board)
            DialoguePlacement = "Hud";
        }

        private void SetMascotHidden(bool hidden)
        {
            if (gameplayMascot == null) return;
            gameplayMascot.DOKill();
            gameplayMascot.DOFade(hidden ? 0f : 1f, 0.2f).SetLink(gameplayMascot.gameObject);
        }

        private void StopBoosterAttention()
        {
            if (boosters == null) return;
            foreach (var t in BoosterLogic.All) boosters.Button(t)?.StopAttention();
        }

        // ================================================================== watchers (contextual tips)
        private void CheckWatchers()
        {
            if (_activeWatcher != null)
            {
                var w = _activeWatcher;
                if (w.completion == TutorialCompletion.TrayCountBelow && flow.Session.Tray.Count < w.completionValue) DismissWatcher();
                return;
            }
            if (CurrentStep != null && !_waiting) return; // a guided step owns the narrator
            for (int i = 0; i < _watchers.Count; i++)
            {
                var w = _watchers[i];
                if (!TriggerMet(w)) continue;
                _watchers.RemoveAt(i); // fires once
                _activeWatcher = w;
                ShowDialogue(w);
                if (w.playCue) audioManager?.Play(w.cue);
                if (w.spotlight != SpotlightMode.None)
                {
                    var tiles = TutorialTargetResolver.ResolveTiles(w, flow.Session);
                    var wRects = TutorialTargetResolver.ResolveRects(w, tiles, flow, boosters);
                    overlay.Show(w.spotlight, wRects, false);
                    overlay.SetLifted(LiftTargets(w, wRects));
                }
                StepStarted?.Invoke(w);
                return;
            }
        }

        private void DismissWatcher()
        {
            var w = _activeWatcher;
            _activeWatcher = null;
            if (CurrentStep == null || _waiting) HideAll();
            StepCompleted?.Invoke(w);
        }

        // ================================================================== gameplay events
        private void OnTileSelected(TileView v)
        {
            _idle = 0f;
            HideIdleHint();
            var s = CurrentStep;
            if (s != null && !_waiting)
            {
                if (_targetTiles.Remove(v.TileId))
                {
                    Gate.Release(v.TileId);
                    _targetRects.Remove((RectTransform)v.transform);
                    overlay.SetTargets(_targetRects);
                    if (_targetRects.Count > 0 && s.showHand) hand.Point(FirstTarget()); else hand.Hide(); // glide to the next valid tile
                }
                if (s.completeOnAnyPick) Complete(s);
            }
            if (_activeWatcher != null && _activeWatcher.completeOnAnyPick) DismissWatcher();
        }

        private void OnTileLanded(TileView v)
        {
            var s = CurrentStep;
            if (s == null || _waiting || s.completion != TutorialCompletion.TileArrivedInTray) return;
            bool targeted = s.targetKind == TutorialTargetKind.Tiles || s.targetKind == TutorialTargetKind.FirstSelectableTile;
            if (!targeted || _targetTiles.Count == 0) Complete(s);
        }

        private void OnMatchResolved(TileDefinition def, Vector3 pos)
        {
            _levelMatches++;
            var s = CurrentStep;
            if (s != null && !_waiting && s.completion == TutorialCompletion.MatchResolved) Complete(s);
            if (_activeWatcher != null && _activeWatcher.completion == TutorialCompletion.MatchResolved) DismissWatcher();
        }

        private void OnBoosterUsed(BoosterType t)
        {
            _idle = 0f;
            var s = CurrentStep;
            if (s != null && !_waiting && s.completion == TutorialCompletion.BoosterUsed && (s.targetBooster == t || s.targetBooster == BoosterType.None)) Complete(s);
        }

        /// <summary>A verified booster could not run (e.g. no provably solvable shuffle): never softlock the step.</summary>
        private void OnBoosterFailed(BoosterType t)
        {
            var s = CurrentStep;
            if (s != null && !_waiting && s.completion == TutorialCompletion.BoosterUsed && s.targetBooster == t) Complete(s);
        }

        private void OnTrayCount(int count)
        {
            var s = CurrentStep;
            if (s != null && _waiting && TriggerMet(s)) Activate(s);
            else if (s != null && !_waiting && s.completion == TutorialCompletion.TrayCountBelow && count < s.completionValue) Complete(s);
            CheckWatchers();
        }

        private void OnFlowState(FlowState st)
        {
            switch (st)
            {
                case FlowState.Home:
                case FlowState.Transitioning:
                case FlowState.Defeat:
                case FlowState.Victory:
                    Stop(); // retry / next level starts a clean run
                    break;
            }
        }

        private void OnContinue()
        {
            if (_activeWatcher != null && (CurrentStep == null || _waiting)) { DismissWatcher(); return; }
            var s = CurrentStep;
            if (s != null && !_waiting && s.completion == TutorialCompletion.TapToContinue) Complete(s);
        }

        private void OnDimClicked()
        {
            var s = CurrentStep;
            if (s == null || _waiting || s.completion != TutorialCompletion.TapToContinue) return;
            if (!dialogue.FullyShown) { dialogue.RevealAll(); return; }
            Complete(s);
        }

        // ================================================================== idle hint (free play only)
        private void Update()
        {
            if (!IsRunning || flow.State != FlowState.Playing) { _idle = 0f; return; }
            bool freePlay = (CurrentStep == null || _waiting) && _activeWatcher == null;
            if (!freePlay) { _idle = 0f; return; }
            _idle += Time.unscaledDeltaTime;
            if (_idle < idleHintDelay || IdleHintVisible) return;
            int id = TutorialTargetResolver.SuggestTile(flow.Session);
            if (id < 0 || !flow.Board.Views.TryGetValue(id, out var v)) return;
            IdleHintVisible = true;
            hand.Point(new[] { (RectTransform)v.transform });
        }

        private void HideIdleHint()
        {
            if (!IdleHintVisible) return;
            IdleHintVisible = false;
            hand.Hide();
        }
    }
}

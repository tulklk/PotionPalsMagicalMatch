using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Core
{
    // BoosterActivating is appended so existing values keep their numbers
    public enum FlowState { Home, Transitioning, Playing, ResolvingMove, Paused, Victory, Defeat, BoosterActivating, Reviving }

    /// <summary>Logic-level input filter (tutorial). Overlay raycasts are only a visual aid; this is the real gate.</summary>
    public interface IGameplayInputGate
    {
        bool AllowTile(int tileId);
        bool AllowBooster(BoosterType type);
    }

    /// <summary>Replaces the default victory popup (FTUE victory screen). Return false to fall back to the default.</summary>
    public interface IVictoryPresenter
    {
        bool TryPresentVictory();
    }

    /// <summary>
    /// Replaces the default defeat popup (Last Chance – Magic Revival). Return false to fall back to the default popup.
    /// The presenter owns what happens next: <see cref="GameFlowController.TryRevive"/>, <see cref="GameFlowController.RestartCurrentLevel"/>
    /// or <see cref="GameFlowController.GoHome"/>.
    /// </summary>
    public interface IDefeatPresenter
    {
        bool TryPresentDefeat();
    }

    /// <summary>
    /// Owns the screen flow and the GameSession. Each tile pick is one short transaction:
    /// rules resolve instantly in GameSession and the presentation catches up on its own, so the player can keep tapping
    /// while earlier tiles still fly / burst. Input locks (ResolvingMove) only for the move that ends the level, during a
    /// guided tutorial step, or while the tray is visually full. A session token makes callbacks from an old session (Replay / Home / next level) harmless.
    /// Boosters run as their own transaction (BoosterActivating) and report success only after the rules accepted them,
    /// so a failed booster never costs a charge.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameFlowController : MonoBehaviour
    {
        [Header("Data")]
        [SerializeField] private LevelDefinition level;
        [SerializeField] private MotionSettings motion;

        [Header("Screens")]
        [SerializeField] private HomeScreenController home;
        [SerializeField] private CanvasGroup homeScreen;
        [SerializeField] private CanvasGroup gameplayScreen;
        [SerializeField] private CanvasGroup[] homeOnlyDecor = new CanvasGroup[0];

        [Header("Gameplay")]
        [SerializeField] private BoardController board;
        [SerializeField] private TrayController tray;
        [SerializeField] private UIProgressBar progressBar;
        [SerializeField] private TextMeshProUGUI progressLabel;
        [SerializeField] private TextMeshProUGUI levelLabel;
        [SerializeField] private RectTransform cauldron;
        [SerializeField] private Button gameplaySettingsButton;

        [Header("Popups / services")]
        [SerializeField] private SettingsController settings;
        [SerializeField] private ResultController result;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private RectTransform uiRoot;

        [Header("Startup routing (FTUE)")]
        [Tooltip("Component implementing IStartupRouteHandler (Tutorial / Apprentice Reward). Empty = Home fallback.")]
        [SerializeField] private MonoBehaviour startupRouteHandler;

        [Header("Boosters")]
        [Tooltip("Upper bound for the Shuffle solver (worker thread). A timeout keeps the board and costs nothing.")]
        [SerializeField] private float shuffleSearchTimeout = 2.5f;

        /// <summary>Route received from SCN_Loading (or Home when SCN_Main was opened directly).</summary>
        public StartupRoute LastStartupRoute { get; private set; } = StartupRoute.Home;

        // ---- hooks
        public event Action<FlowState> StateChanged;
        public event Action<TileView> TileSelected;
        public event Action<TileView> TileLanded;
        public event Action<TileView> BlockedTileTapped;
        /// <summary>A selectable tile was tapped but the tutorial gate refused it.</summary>
        public event Action<TileView> TileRejectedByGate;
        /// <summary>Board tiles freed by the last pick (for unlock VFX).</summary>
        public event Action<IReadOnlyList<TileView>> TilesUnblocked;
        public event Action<TileDefinition, Vector3> MatchResolved;
        public event Action<int, int> ProgressChanged;
        /// <summary>Tray count once a move / undo is fully resolved (pending matches already removed).</summary>
        public event Action<int> TrayCountChanged;
        /// <summary>Combo count (≥ 2) when a chained match resolves.</summary>
        /// <summary>Clean-match streak (x1, x2 …) when a clean triple resolves.</summary>
        public event Action<int> ComboChanged;
        /// <summary>Matched tray tiles about to be removed (views still valid): cosmetic shatter. finalMatch = this match won the level.</summary>
        public event Action<IReadOnlyList<TileView>, bool, int> TilesShattered;
        public event Action<BoosterType> BoosterActivated;
        public event Action<BoosterType> BoosterUsed;
        public event Action<BoosterType> BoosterFailed;
        /// <summary>Magic Match: the wand targets this tile (beam VFX).</summary>
        public event Action<TileView> MagicTargeted;
        public event Action<TileView> TileReturned;
        public event Action LevelStarted;
        public event Action Victory;
        public event Action Defeat;
        /// <summary>A Last Chance revive was committed (tiles are about to fly back to the board).</summary>
        public event Action Revived;

        public FlowState State { get; private set; } = FlowState.Home;
        public GameSession Session { get; private set; }
        public BoardController Board => board;
        public TrayController Tray => tray;
        public LevelDefinition Level => level;
        public MotionSettings Motion => motion;
        public AudioManager Audio => audioManager;
        public ComboTracker Combo { get; } = new ComboTracker();
        /// <summary>How many times Victory / Defeat fired in the current session (must be ≤ 1).</summary>
        public int VictoryCount { get; private set; }
        public int DefeatCount { get; private set; }
        public int SessionToken => _token;
        /// <summary>Tile picks whose presentation (flight / burst) is still playing.</summary>
        public int PendingMoves => _pendingPicks;

        public IGameplayInputGate InputGate { get; set; }
        public IVictoryPresenter VictoryPresenter { get; set; }
        /// <summary>Last Chance panel (replaces the defeat popup). Null = the default defeat popup.</summary>
        public IDefeatPresenter DefeatPresenter { get; set; }
        /// <summary>True once the current level attempt was revived (one revive per attempt; reset by Replay / a new level).</summary>
        public bool ReviveUsed { get; private set; }
        /// <summary>Tiles matched and cleared in the current attempt (real session data, never an estimate).</summary>
        public int TilesCleared => Session != null ? Session.MatchesCompleted * Session.Layout.MatchSize : 0;
        public int TotalTiles => Session != null ? Session.Layout.TileCount : 0;
        /// <summary>
        /// Shuffle presentation (Magical Wind Shuffle): given the board views and each tile's new, already applied ingredient,
        /// returns the sequence that shows the re-deal. Null = the simple built-in retype. Presentation only.
        /// </summary>
        public Func<IReadOnlyDictionary<int, TileView>, Func<int, TileDefinition>, Sequence> ShufflePresenter { get; set; }
        /// <summary>Seconds of booster charge-up shown while the re-deal is verified (also the minimum before it starts).</summary>
        public float ShuffleChargeTime { get; set; } = 0.45f;
        /// <summary>Magic Booster presentation (Magic Wand – Triple Summoning Spell). Null = the simple built-in sparkle + flights.</summary>
        public IMagicBoosterPresenter MagicPresenter { get; set; }
        /// <summary>Which level the Home PLAY button starts (FTUE / campaign). Null = the serialized level.</summary>
        public Func<LevelDefinition> PlayLevelProvider { get; set; }

        private int _token;
        private Sequence _moveSeq;                                        // booster transaction
        private readonly List<Sequence> _pickSeqs = new List<Sequence>(); // overlapping tile picks
        private int _pendingPicks;
        private MoveOutcome _pendingOutcome = MoveOutcome.Continue;
        private Sequence _screenSeq;
        private bool _resultTriggered;
        private CancellationTokenSource _shuffleCts;
        private Coroutine _shuffleRoutine;

        private void Awake()
        {
            Session = new GameSession(level.ToLayout());
            home.PlayRequested += StartLevel;
            board.TileClicked += OnTileClicked;
            result.ReplayRequested += Replay;
            result.HomeRequested += GoHome;
            gameplaySettingsButton.onClick.AddListener(OpenSettingsInGame);
            settings.LeaveConfirmed += GoHome; // Home → "Leave level?" → Leave (never a direct jump)
            Loc.Changed += OnLanguageChanged;
            settings.Popup.Closed += OnSettingsClosed;

            // one generic click sound for every button / toggle (no per-button wiring)
            if (uiRoot != null && audioManager != null)
            {
                foreach (var b in uiRoot.GetComponentsInChildren<Button>(true)) b.onClick.AddListener(() => audioManager.Play(Sfx.Click));
                foreach (var t in uiRoot.GetComponentsInChildren<Toggle>(true)) t.onValueChanged.AddListener(_ => audioManager.Play(Sfx.Toggle));
            }
            UpdateLevelLabel();
        }

        private void Start()
        {
            gameplayScreen.gameObject.SetActive(false);
            result.HideImmediate();
            if (settings.HomeButton != null) settings.HomeButton.gameObject.SetActive(false);
            SetState(FlowState.Home);
            ApplyStartupRoute();
        }

        /// <summary>
        /// Runs in Start (before the first rendered frame) so the FTUE handler can replace Home without a visible flicker.
        /// Without a handler, non-Home routes fall back to Home and progress is NOT modified.
        /// </summary>
        private void ApplyStartupRoute()
        {
            if (!StartupContext.TryConsume(out var route)) return;
            LastStartupRoute = route;
            if (route.Kind == StartupRouteKind.Home) return;
            if (startupRouteHandler is IStartupRouteHandler handler && handler.TryHandle(route)) return;
            Debug.Log("[PotionPals] Startup route " + route + " has no handler → Home fallback.");
        }

        private void OnDestroy()
        {
            Loc.Changed -= OnLanguageChanged;
            _moveSeq?.Kill();
            _screenSeq?.Kill();
            _shuffleCts?.Cancel();
        }

        // ================================================================== levels
        /// <summary>Switches the level (only outside of a running session). Rebuilds the rules object.</summary>
        public void SetLevel(LevelDefinition def)
        {
            if (def == null) return;
            if (def == level && Session != null) { UpdateLevelLabel(); return; }
            level = def;
            Session = new GameSession(def.ToLayout());
            UpdateLevelLabel();
        }

        private void UpdateLevelLabel()
        {
            if (levelLabel != null && level != null) levelLabel.text = UIText.Normalize(Loc.T("level_n", level.levelNumber));
        }

        // ================================================================== navigation
        public void StartLevel()
        {
            if (State != FlowState.Home) return;
            if (PlayLevelProvider != null) SetLevel(PlayLevelProvider());
            SetState(FlowState.Transitioning);
            _screenSeq?.Kill();
            _screenSeq = DOTween.Sequence().SetLink(gameObject)
                .Append(homeScreen.DOFade(0f, motion.screenFade));
            foreach (var d in homeOnlyDecor) _screenSeq.Join(d.DOFade(0f, motion.screenFade));
            _screenSeq.AppendCallback(() =>
                {
                    homeScreen.gameObject.SetActive(false);
                    gameplayScreen.alpha = 0f;
                    gameplayScreen.gameObject.SetActive(true);
                    ResetSession(true);
                })
                .Append(gameplayScreen.DOFade(1f, motion.screenFade))
                .OnComplete(BeginPlaying);
        }

        /// <summary>
        /// Startup routing: opens a level directly from the Home state in the same frame (Home is never rendered).
        /// </summary>
        public void StartLevelImmediate(LevelDefinition def)
        {
            if (State != FlowState.Home) return;
            SetLevel(def);
            _screenSeq?.Kill();
            homeScreen.gameObject.SetActive(false);
            foreach (var d in homeOnlyDecor) d.alpha = 0f;
            gameplayScreen.alpha = 1f;
            gameplayScreen.gameObject.SetActive(true);
            ResetSession(true);
            BeginPlaying();
        }

        /// <summary>Next level straight from a result screen (no Home in between): magic wipe → new board.</summary>
        public void GoToLevel(LevelDefinition def)
        {
            if (def == null || State == FlowState.Home || State == FlowState.Transitioning) return;
            if (result.IsVisible) result.Hide();
            if (settings.Popup.IsOpen) settings.Popup.Hide();
            SetState(FlowState.Transitioning);
            CancelSession();
            _screenSeq?.Kill();
            _screenSeq = DOTween.Sequence().SetLink(gameObject)
                .AppendInterval(motion.transitionCover)
                .AppendCallback(() =>
                {
                    board.Clear(); tray.Clear();
                    SetLevel(def);
                    ResetSession(true);
                })
                .AppendInterval(motion.screenFade)
                .OnComplete(BeginPlaying);
        }

        private void BeginPlaying()
        {
            SetState(FlowState.Playing);
            LevelStarted?.Invoke();
            TrayCountChanged?.Invoke(Session.Tray.Count);
        }

        public void Replay()
        {
            if (State == FlowState.Home || State == FlowState.Transitioning) return;
            if (result.IsVisible) result.Hide();
            if (settings.Popup.IsOpen) settings.Popup.Hide();
            ResetSession(true);
            BeginPlaying();
        }

        public void GoHome()
        {
            if (State == FlowState.Home || State == FlowState.Transitioning) return;
            if (result.IsVisible) result.Hide();
            if (settings.Popup.IsOpen) settings.Popup.Hide();
            SetState(FlowState.Transitioning);
            CancelSession();
            _screenSeq?.Kill();
            _screenSeq = DOTween.Sequence().SetLink(gameObject)
                .Append(gameplayScreen.DOFade(0f, motion.screenFade))
                .AppendCallback(() =>
                {
                    gameplayScreen.gameObject.SetActive(false);
                    board.Clear();
                    tray.Clear();
                    Session.Reset();
                    homeScreen.alpha = 1f;
                    homeScreen.gameObject.SetActive(true); // HomeScreenController.OnEnable replays the entrance
                    foreach (var d in homeOnlyDecor) d.alpha = 1f;
                })
                .OnComplete(() =>
                {
                    if (settings.HomeButton != null) settings.HomeButton.gameObject.SetActive(false);
                    SetState(FlowState.Home);
                });
        }

        /// <summary>Hides / shows the Home screen while staying in the Home state (reward screen shown at startup).</summary>
        public void SetHomeVisible(bool visible)
        {
            if (State != FlowState.Home) return;
            if (homeScreen.gameObject.activeSelf == visible) return;
            homeScreen.alpha = 1f;
            homeScreen.gameObject.SetActive(visible);
        }

        private void OpenSettingsInGame()
        {
            if (State != FlowState.Playing) return;
            SetState(FlowState.Paused);
            settings.Open(inGame: true);
        }

        private void OnSettingsClosed()
        {
            if (State == FlowState.Paused) SetState(FlowState.Playing);
        }

        /// <summary>
        /// A full-screen overlay (Magic Shop) opened mid-level: input pauses like Settings; board, tray and progress are untouched.
        /// Returns false when not playing (nothing to pause).
        /// </summary>
        public bool PauseForOverlay()
        {
            if (State != FlowState.Playing) return false;
            SetState(FlowState.Paused);
            return true;
        }

        /// <summary>Back to the exact level state the overlay paused.</summary>
        public void ResumeFromOverlay()
        {
            if (State == FlowState.Paused) SetState(FlowState.Playing);
        }

        // ================================================================== session
        /// <summary>Invalidate every pending callback and stop every tween / search of the running session.</summary>
        private void CancelSession()
        {
            _token++;
            _moveSeq?.Kill();
            _moveSeq = null;
            foreach (var q in _pickSeqs) q?.Kill();
            _pickSeqs.Clear();
            _pendingPicks = 0;
            _pendingOutcome = MoveOutcome.Continue;
            _shuffleCts?.Cancel();
            _shuffleCts = null;
            if (_shuffleRoutine != null) { StopCoroutine(_shuffleRoutine); _shuffleRoutine = null; }
        }

        private void ResetSession(bool animate)
        {
            CancelSession();
            tray.Clear();
            board.Clear();
            Session.Reset();
            Combo.Reset();
            VictoryCount = DefeatCount = 0;
            _resultTriggered = false;
            ReviveUsed = false;
            board.Build(level, Session, motion, animate);
            UpdateProgress(0, false);
        }

        // ================================================================== moves
        private void OnTileClicked(TileView view)
        {
            if (State != FlowState.Playing) return; // ResolvingMove / BoosterActivating = input lock; Paused / Victory / Defeat ignore taps
            if (_pendingPicks > 0 && (InputGate != null || tray.VisualCount >= tray.Capacity)) return; // guided step: one pick at a time; tray full on screen

            int id = view.TileId;
            if (Session.IsOnBoard(id) && Session.IsBlocked(id))
            {
                view.PlayBlockedFeedback(motion.blockedShake); // covered tiles always explain themselves, tutorial or not
                BlockedTileTapped?.Invoke(view);
                return;
            }
            if (InputGate != null && !InputGate.AllowTile(id)) { TileRejectedByGate?.Invoke(view); return; }

            var r = Session.Select(id);
            if (!r.Accepted) return;
            bool ends = r.Outcome == MoveOutcome.Victory || r.Outcome == MoveOutcome.Defeat;
            if (ends || InputGate != null) SetState(FlowState.ResolvingMove); // level decided / guided step: no further picks
            if (ends) _pendingOutcome = r.Outcome;
            int combo = Combo.OnPick(r.Type, r.IsMatch); // once per confirmed pick transaction
            var seq = DOTween.Sequence().SetLink(gameObject);
            AppendMove(seq, view, r, combo, _token, immediateStart: true);
            int token = _token;
            _pendingPicks++;
            _pickSeqs.Add(seq);
            seq.OnComplete(() =>
            {
                if (token != _token) return; // a Replay / Home happened meanwhile
                _pickSeqs.Remove(seq);
                _pendingPicks = Mathf.Max(0, _pendingPicks - 1);
                if (_pendingPicks > 0) { TrayCountChanged?.Invoke(Session.Tray.Count); return; }
                var outcome = _pendingOutcome;
                _pendingOutcome = MoveOutcome.Continue;
                FinishMove(outcome); // the result shows only once every pick has finished playing
            });
        }

        /// <summary>Presentation of one accepted pick (shared by taps and Magic Match).</summary>
        private void AppendMove(Sequence seq, TileView view, MoveResult r, int combo, int token, bool immediateStart, TrayController.MagicFlight magic = null)
        {
            void Begin()
            {
                if (token != _token) return;
                board.Detach(view.TileId);
                board.RefreshBlocked(Session, r.Unblocked, motion.unblockDuration);
                if (r.Unblocked.Length > 0 && TilesUnblocked != null)
                {
                    var freed = new List<TileView>(r.Unblocked.Length);
                    foreach (var fid in r.Unblocked) if (board.Views.TryGetValue(fid, out var fv)) freed.Add(fv);
                    TilesUnblocked(freed);
                }
                TileSelected?.Invoke(view);
            }
            if (immediateStart) Begin(); else seq.AppendCallback(Begin);
            seq.Append(tray.AnimateInsert(view, r.TrayAfterInsert, motion, magic));
            seq.AppendCallback(() => { if (token == _token) TileLanded?.Invoke(view); });
            if (r.IsMatch)
            {
                var def = level.tileTypes[r.Type];
                int shattered = 0; // tiles burst left → right, one call each: the golden final-match flourish only on the last one
                seq.Append(tray.AnimateMatch(r.MatchedIds, r.TrayAfterResolve, motion, center =>
                {
                    if (token != _token) return;
                    MatchResolved?.Invoke(def, center);
                    UpdateProgress(r.MatchesCompleted, true);
                    if (combo >= 1) ComboChanged?.Invoke(combo);
                }, views =>
                {
                    if (token != _token) return;
                    shattered += views.Count;
                    bool last = shattered >= r.MatchedIds.Length;
                    TilesShattered?.Invoke(views, last && r.Outcome == MoveOutcome.Victory, combo);
                }));
            }
        }

        private void FinishMove(MoveOutcome outcome)
        {
            switch (outcome)
            {
                case MoveOutcome.Victory: TriggerResult(true); break;
                case MoveOutcome.Defeat: TriggerResult(false); break;
                // only a lock this move set is released: Settings opened while a tile was still flying stays Paused
                default: if (State == FlowState.ResolvingMove || State == FlowState.BoosterActivating) SetState(FlowState.Playing); break;
            }
            TrayCountChanged?.Invoke(Session.Tray.Count);
        }

        private void TriggerResult(bool victory)
        {
            if (_resultTriggered) return; // Victory / Defeat fire exactly once per session
            _resultTriggered = true;
            int token = _token;
            if (victory) { VictoryCount++; SetState(FlowState.Victory); Victory?.Invoke(); }
            else { DefeatCount++; SetState(FlowState.Defeat); Defeat?.Invoke(); }
            DOVirtual.DelayedCall(victory ? motion.victoryRevealDelay : motion.defeatRevealDelay, () =>
            {
                if (token != _token) return;
                if (victory)
                {
                    if (VictoryPresenter == null || !VictoryPresenter.TryPresentVictory()) result.ShowVictory();
                }
                else if (DefeatPresenter == null || !DefeatPresenter.TryPresentDefeat()) result.ShowDefeat();
            }).SetLink(gameObject);
        }

        // ================================================================== Last Chance (revive / restart)
        /// <summary>
        /// Tiles a revive would return right now (most recent unmatched picks first), or null when no revive is possible:
        /// not in the Defeat state, already revived this attempt, or nothing to return. Never changes anything.
        /// </summary>
        public int[] PlanRevive(int maxTiles)
        {
            if (State != FlowState.Defeat || ReviveUsed || Session == null) return null;
            return Session.PlanRevive(maxTiles);
        }

        /// <summary>
        /// Commits a revive (the rules first, then the presentation): the planned tray tiles fly back to their board slots
        /// (staggered curves), the tray closes up and the level resumes. <paramref name="onLaunch"/> fires as each tile
        /// takes off (VFX), <paramref name="done"/> once play resumed. Returns false (nothing changed) for a stale plan.
        /// </summary>
        public bool TryRevive(int[] plan, float stagger, Action<TileView, int> onLaunch = null, Action done = null)
        {
            if (State != FlowState.Defeat || ReviveUsed || plan == null) return false;
            var res = Session.Revive(plan);
            if (res == null) return false;
            ReviveUsed = true;
            _resultTriggered = false; // the attempt goes on: a later defeat opens the Last Chance panel again (without revive)
            _pendingOutcome = MoveOutcome.Continue;
            Combo.Break();
            SetState(FlowState.Reviving);
            Revived?.Invoke();
            int token = _token;
            var seq = DOTween.Sequence().SetLink(gameObject);
            for (int i = 0; i < res.Returned.Length; i++)
            {
                var u = res.Returned[i];
                var view = tray.Peek(u.TileId);
                int index = i;
                float at = i * Mathf.Max(0f, stagger);
                var fly = tray.AnimateReturn(u.TileId, board.HomeWorldPosition(u.TileId), board.TileSize, motion, magic: true);
                seq.InsertCallback(at, () => { if (token == _token) onLaunch?.Invoke(view, index); });
                seq.Insert(at, fly);
                seq.InsertCallback(at + fly.Duration(), () =>
                {
                    if (token != _token) return;
                    board.Reattach(view, Session);
                    board.RefreshBlocked(Session, u.Reblocked, motion.unblockDuration);
                    TileReturned?.Invoke(view);
                });
            }
            seq.Insert(0f, tray.Reorder(res.TrayAfter, motion)); // after the returns left the tray bookkeeping (as Undo)
            seq.OnComplete(() =>
            {
                if (token != _token) return;
                _moveSeq = null;
                board.RefreshAllBlocked(Session, motion.unblockDuration);
                SetState(FlowState.Playing);
                TrayCountChanged?.Invoke(Session.Tray.Count);
                done?.Invoke();
            });
            _moveSeq = seq;
            return true;
        }

        /// <summary>Last Chance timeout: a fresh attempt of the same level (same layout, no Home, no extra popup).</summary>
        public void RestartCurrentLevel() => Replay();

        private void OnLanguageChanged()
        {
            UpdateLevelLabel();
            if (Session != null && progressLabel != null) progressLabel.text = UIText.Normalize(Loc.T("magic_progress", Session.MatchesCompleted, Session.TotalMatches));
        }

        private void UpdateProgress(int matches, bool animate)
        {
            int total = Session.TotalMatches;
            if (progressLabel != null) progressLabel.text = UIText.Normalize(Loc.T("magic_progress", matches, total));
            if (progressBar != null) progressBar.SetValue(total > 0 ? matches / (float)total : 0f, animate ? motion.progressFill : 0f);
            if (animate && cauldron != null)
            {
                cauldron.DOKill(true);
                cauldron.DOPunchScale(Vector3.one * 0.12f, 0.35f, 6, 0.6f).SetLink(gameObject);
            }
            ProgressChanged?.Invoke(matches, total);
        }

        private void SetState(FlowState s)
        {
            if (State == s) return;
            State = s;
            StateChanged?.Invoke(s);
        }

        // ================================================================== boosters
        private bool GateBooster(BoosterType t) => InputGate == null || InputGate.AllowBooster(t);

        /// <summary>True when the booster would do something right now (used to grey the button, never to consume).</summary>
        public bool CanUseBooster(BoosterType t, bool respectGate = true)
        {
            if (State != FlowState.Playing || (respectGate && !GateBooster(t))) return false;
            return t switch
            {
                BoosterType.Undo => Session.CanUndo,
                BoosterType.Shuffle => Session.RemainingOnBoard >= 2,
                BoosterType.MagicMatch => BoosterLogic.PlanMagicMatch(Session) != null,
                _ => false,
            };
        }

        /// <summary>Undo the last unmatched pick. Returns true when the rules accepted it (caller consumes a charge).</summary>
        public bool TryUndo()
        {
            if (State != FlowState.Playing || _pendingPicks > 0 || !GateBooster(BoosterType.Undo) || !Session.CanUndo) return false;
            var u = Session.Undo();
            if (u == null) return false;
            SetState(FlowState.BoosterActivating);
            BoosterActivated?.Invoke(BoosterType.Undo);
            Combo.Break();
            int token = _token;
            var view = tray.Peek(u.TileId);
            var seq = DOTween.Sequence().SetLink(gameObject);
            seq.Append(tray.AnimateReturn(u.TileId, board.HomeWorldPosition(u.TileId), board.TileSize, motion));
            seq.Join(tray.Reorder(u.TrayAfter, motion));
            seq.OnComplete(() =>
            {
                if (token != _token) return;
                _moveSeq = null;
                board.Reattach(view, Session);
                board.RefreshBlocked(Session, u.Reblocked, motion.unblockDuration);
                TileReturned?.Invoke(view);
                SetState(FlowState.Playing);
                TrayCountChanged?.Invoke(Session.Tray.Count);
                BoosterUsed?.Invoke(BoosterType.Undo);
            });
            _moveSeq = seq;
            return true;
        }

        /// <summary>
        /// Magic Match: completes one triple with tray tiles + selectable board tiles (never covered ones), respecting tray
        /// capacity. All picks go through the normal rules. Returns false (no charge) when no legal match exists.
        /// </summary>
        public bool TryMagicMatch()
        {
            if (State != FlowState.Playing || _pendingPicks > 0 || !GateBooster(BoosterType.MagicMatch)) return false;
            var ids = BoosterLogic.PlanMagicMatch(Session);
            if (ids == null) return false;
            var views = new List<TileView>(ids.Length);
            foreach (var id in ids) { if (!board.Views.TryGetValue(id, out var v)) return false; views.Add(v); }

            SetState(FlowState.BoosterActivating);
            BoosterActivated?.Invoke(BoosterType.MagicMatch);
            Combo.Break();
            int token = _token;
            var seq = DOTween.Sequence().SetLink(gameObject);
            MoveOutcome outcome = MoveOutcome.Continue;
            var mp = MagicPresenter;
            if (mp != null && !mp.Available) mp = null;
            if (mp == null)
            {
                seq.AppendInterval(0.25f); // wand sparkle
                for (int i = 0; i < ids.Length; i++)
                {
                    var r = Session.Select(ids[i]);
                    if (!r.Accepted) { Debug.LogWarning("[PotionPals] Magic Match plan rejected by rules at tile " + ids[i]); break; }
                    const int combo = 0; // boosters never feed the clean-match streak
                    var v = views[i];
                    seq.AppendCallback(() => { if (token == _token) MagicTargeted?.Invoke(v); });
                    seq.AppendInterval(0.12f);
                    AppendMove(seq, v, r, combo, token, immediateStart: false);
                    outcome = r.Outcome;
                }
            }
            else
            {
                // the rules commit every pick now (same plan, same order); the wand only presents it: summon → swing → one
                // spell bolt per tile → each tile levitates and flies its own curve into the tray (overlapping, staggered)
                float lockAt = mp.Begin(views);
                float end = 0f;
                for (int i = 0; i < ids.Length; i++)
                {
                    var r = Session.Select(ids[i]);
                    if (!r.Accepted) { Debug.LogWarning("[PotionPals] Magic Match plan rejected by rules at tile " + ids[i]); break; }
                    const int combo = 0; // boosters never feed the clean-match streak
                    var v = views[i];
                    int index = i;
                    float tLock = lockAt + i * mp.TargetStagger;
                    seq.InsertCallback(tLock, () => { if (token != _token) return; mp.Lock(v, index); MagicTargeted?.Invoke(v); });
                    var move = DOTween.Sequence();
                    var flight = mp.FlightFor(i, ids.Length);
                    AppendMove(move, v, r, combo, token, immediateStart: false, flight);
                    float tFly = tLock + mp.LockToFlight;
                    seq.Insert(tFly, move);
                    end = Mathf.Max(end, tFly + flight.levitate + flight.fly);
                    outcome = r.Outcome;
                }
                seq.InsertCallback(end, () => { if (token == _token) mp.End(); }); // the wand bows out as the last tile lands
            }
            seq.OnComplete(() =>
            {
                if (token != _token) return;
                _moveSeq = null;
                BoosterUsed?.Invoke(BoosterType.MagicMatch);
                FinishMove(outcome);
            });
            _moveSeq = seq;
            return true;
        }

        /// <summary>
        /// Shuffle: a verified-winnable re-deal of the board, searched on a worker thread. <paramref name="done"/> gets
        /// true only when the board actually changed (charge consumed by the caller then).
        /// Returns false when the shuffle could not even start.
        /// </summary>
        public bool TryShuffle(Action<bool> done, int? seed = null)
        {
            if (State != FlowState.Playing || _pendingPicks > 0 || !GateBooster(BoosterType.Shuffle) || Session.RemainingOnBoard < 2) return false;
            SetState(FlowState.BoosterActivating);
            BoosterActivated?.Invoke(BoosterType.Shuffle);
            _shuffleCts?.Cancel();
            _shuffleCts = new CancellationTokenSource();
            _shuffleRoutine = StartCoroutine(ShuffleRoutine(done, seed ?? Environment.TickCount, _token, _shuffleCts));
            return true;
        }

        private IEnumerator ShuffleRoutine(Action<bool> done, int seed, int token, CancellationTokenSource cts)
        {
            var layout = Session.Layout.WithTypes(Session.Layout.Types);
            var onBoard = Session.OnBoardSnapshot();
            var ct = cts.Token;
            var task = Task.Run(() => BoosterLogic.PlanShuffle(layout, onBoard, seed, ct: ct), ct);
            float t = 0f;
            float minSwirl = Mathf.Max(0.05f, ShuffleChargeTime); // the charge-up reads even when the search is instant
            while ((!task.IsCompleted || t < minSwirl) && t < shuffleSearchTimeout) { t += Time.unscaledDeltaTime; yield return null; }
            if (!task.IsCompleted) cts.Cancel();
            int[] plan = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
            _shuffleRoutine = null;
            if (token != _token) yield break;

            if (plan == null || !Session.ApplyBoardTypes(plan))
            {
                SetState(FlowState.Playing);
                BoosterFailed?.Invoke(BoosterType.Shuffle);
                done?.Invoke(false);
                yield break;
            }
            // the re-deal is already applied (all tiles at once, never half): the sequence only presents it
            Sequence seq;
            if (ShufflePresenter != null)
                seq = ShufflePresenter(board.Views, id => level.tileTypes[Session.Layout.Types[id]]) ?? DOTween.Sequence();
            else
            {
                seq = DOTween.Sequence();
                int k = 0;
                foreach (var kv in board.Views)
                    seq.Insert(0f, kv.Value.PlayRetype(level.tileTypes[Session.Layout.Types[kv.Key]], 0.5f, (k++ % 12) * 0.025f));
            }
            seq.SetLink(gameObject);
            seq.OnComplete(() =>
            {
                if (token != _token) return;
                _moveSeq = null;
                board.RebindTypes(level, Session);
                // Shuffle keeps the combo streak (it never makes a match by itself)
                SetState(FlowState.Playing);
                BoosterUsed?.Invoke(BoosterType.Shuffle);
                done?.Invoke(true);
            });
            _moveSeq = seq;
        }
    }
}

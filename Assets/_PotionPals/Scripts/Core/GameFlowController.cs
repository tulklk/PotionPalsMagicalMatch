using System;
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
    public enum FlowState { Home, Transitioning, Playing, ResolvingMove, Paused, Victory, Defeat }

    /// <summary>
    /// Owns the screen flow and the GameSession. Each tile pick is one short transaction:
    /// rules resolve instantly in GameSession, input is locked (ResolvingMove) while the presentation catches up,
    /// and a session token makes callbacks from an old session (Replay / Home) harmless.
    /// Events below are the hooks for Phase 3 VFX / SFX — core logic never needs to change for them.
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

        // ---- hooks (Phase 3)
        public event Action<FlowState> StateChanged;
        public event Action<TileView> TileSelected;
        public event Action<TileView> TileLanded;
        public event Action<TileView> BlockedTileTapped;
        /// <summary>Board tiles freed by the last pick (for unlock VFX).</summary>
        public event Action<System.Collections.Generic.IReadOnlyList<TileView>> TilesUnblocked;
        public event Action<TileDefinition, Vector3> MatchResolved;
        public event Action<int, int> ProgressChanged;
        public event Action LevelStarted;
        public event Action Victory;
        public event Action Defeat;

        public FlowState State { get; private set; } = FlowState.Home;
        public GameSession Session { get; private set; }
        public BoardController Board => board;
        public TrayController Tray => tray;
        public LevelDefinition Level => level;
        /// <summary>How many times Victory / Defeat fired in the current session (must be ≤ 1).</summary>
        public int VictoryCount { get; private set; }
        public int DefeatCount { get; private set; }
        public int SessionToken => _token;

        private int _token;
        private Sequence _moveSeq;
        private Sequence _screenSeq;
        private bool _resultTriggered;

        private void Awake()
        {
            Session = new GameSession(level.ToLayout());
            home.PlayRequested += StartLevel;
            board.TileClicked += OnTileClicked;
            result.ReplayRequested += Replay;
            result.HomeRequested += GoHome;
            gameplaySettingsButton.onClick.AddListener(OpenSettingsInGame);
            if (settings.HomeButton != null) settings.HomeButton.onClick.AddListener(GoHome);
            settings.Popup.Closed += OnSettingsClosed;

            // one generic click sound for every button / toggle (no per-button wiring)
            if (uiRoot != null && audioManager != null)
            {
                foreach (var b in uiRoot.GetComponentsInChildren<Button>(true)) b.onClick.AddListener(() => audioManager.Play(Sfx.Click));
                foreach (var t in uiRoot.GetComponentsInChildren<Toggle>(true)) t.onValueChanged.AddListener(_ => audioManager.Play(Sfx.Toggle));
            }
            if (levelLabel != null) levelLabel.text = "LEVEL " + level.levelNumber;
        }

        private void Start()
        {
            gameplayScreen.gameObject.SetActive(false);
            result.HideImmediate();
            if (settings.HomeButton != null) settings.HomeButton.gameObject.SetActive(false);
            SetState(FlowState.Home);
        }

        private void OnDestroy()
        {
            _moveSeq?.Kill();
            _screenSeq?.Kill();
        }

        // ================================================================== navigation
        public void StartLevel()
        {
            if (State != FlowState.Home) return;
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
                .OnComplete(() => { SetState(FlowState.Playing); LevelStarted?.Invoke(); });
        }

        public void Replay()
        {
            if (State == FlowState.Home || State == FlowState.Transitioning) return;
            if (result.IsVisible) result.Hide();
            if (settings.Popup.IsOpen) settings.Popup.Hide();
            ResetSession(true);
            SetState(FlowState.Playing);
            LevelStarted?.Invoke();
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
                    homeScreen.gameObject.SetActive(true); // HomeScreenController.OnEnable replays the entrance
                    foreach (var d in homeOnlyDecor) d.alpha = 1f;
                })
                .OnComplete(() =>
                {
                    if (settings.HomeButton != null) settings.HomeButton.gameObject.SetActive(false);
                    SetState(FlowState.Home);
                });
        }

        private void OpenSettingsInGame()
        {
            if (State != FlowState.Playing) return;
            SetState(FlowState.Paused);
            settings.Open(showHomeButton: true);
        }

        private void OnSettingsClosed()
        {
            if (State == FlowState.Paused) SetState(FlowState.Playing);
        }

        // ================================================================== session
        /// <summary>Invalidate every pending callback and stop every tween of the running session.</summary>
        private void CancelSession()
        {
            _token++;
            _moveSeq?.Kill();
            _moveSeq = null;
        }

        private void ResetSession(bool animate)
        {
            CancelSession();
            tray.Clear();
            board.Clear();
            Session.Reset();
            VictoryCount = DefeatCount = 0;
            _resultTriggered = false;
            board.Build(level, Session, motion, animate);
            UpdateProgress(0, false);
        }

        // ================================================================== moves
        private void OnTileClicked(TileView view)
        {
            if (State != FlowState.Playing) return; // ResolvingMove = input lock; Paused / Victory / Defeat ignore taps

            var r = Session.Select(view.TileId);
            if (!r.Accepted)
            {
                if (r.Reject == RejectReason.Blocked)
                {
                    view.PlayBlockedFeedback(motion.blockedShake);
                    BlockedTileTapped?.Invoke(view);
                }
                return;
            }

            SetState(FlowState.ResolvingMove);
            int token = _token;
            board.Detach(view.TileId);
            board.RefreshBlocked(Session, r.Unblocked, motion.unblockDuration);
            if (r.Unblocked.Length > 0 && TilesUnblocked != null)
            {
                var freed = new System.Collections.Generic.List<TileView>(r.Unblocked.Length);
                foreach (var id in r.Unblocked) if (board.Views.TryGetValue(id, out var fv)) freed.Add(fv);
                TilesUnblocked(freed);
            }
            TileSelected?.Invoke(view);

            var seq = DOTween.Sequence().SetLink(gameObject);
            seq.Append(tray.AnimateInsert(view, r.TrayAfterInsert, motion));
            seq.AppendCallback(() => { if (token == _token) TileLanded?.Invoke(view); });
            if (r.IsMatch)
            {
                var def = level.tileTypes[r.Type];
                seq.Append(tray.AnimateMatch(r.MatchedIds, r.TrayAfterResolve, motion, center =>
                {
                    if (token != _token) return;
                    MatchResolved?.Invoke(def, center);
                    UpdateProgress(r.MatchesCompleted, true);
                }));
            }
            seq.OnComplete(() =>
            {
                if (token != _token) return; // a Replay / Home happened meanwhile
                _moveSeq = null;
                FinishMove(r.Outcome);
            });
            _moveSeq = seq;
        }

        private void FinishMove(MoveOutcome outcome)
        {
            switch (outcome)
            {
                case MoveOutcome.Victory: TriggerResult(true); break;
                case MoveOutcome.Defeat: TriggerResult(false); break;
                default: SetState(FlowState.Playing); break;
            }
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
                if (victory) result.ShowVictory(); else result.ShowDefeat();
            }).SetLink(gameObject);
        }

        private void UpdateProgress(int matches, bool animate)
        {
            int total = Session.TotalMatches;
            if (progressLabel != null) progressLabel.text = "MAGIC PROGRESS " + matches + "/" + total;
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
    }
}

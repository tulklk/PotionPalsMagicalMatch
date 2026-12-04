using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.UI;
using PotionPals.VFX;
using UnityEngine;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Phase 3 "juice" layer. Listens to GameFlowController hooks only — game rules never call it.
    /// Owns VFX (pooled), cauldron progression, mascot acting, tray warnings, audio cues and the magic screen transition.
    /// Every delayed callback is guarded by the flow's session token so Replay / Home can never be affected by an old session.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameFeedbackController : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] private GameFlowController flow;
        [SerializeField] private MotionSettings motion;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private VfxPool pool;
        [SerializeField] private CauldronView cauldron;
        [SerializeField] private MascotView mascot;
        [SerializeField] private TrayWarningView trayWarning;
        [SerializeField] private ScreenTransition transition;
        [SerializeField] private RectTransform trayRect;
        [SerializeField] private UIPopup settingsPopup;
        [SerializeField] private UIPopup resultPopup;

        [Header("VFX prefabs")]
        [SerializeField] private VfxEffect tileSelect;
        [SerializeField] private VfxEffect tileTrail;
        [SerializeField] private VfxEffect tileLanding;
        [SerializeField] private VfxEffect tileUnlock;
        [SerializeField] private VfxEffect matchBurst;
        [SerializeField] private VfxEffect energyTransfer;
        [SerializeField] private VfxEffect victoryBurst;
        [SerializeField] private VfxEffect defeatSmoke;

        [Header("Colours")]
        [SerializeField, ColorUsage(true, true)] private Color unlockColor = new Color(0.9f, 0.82f, 1f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color gold = new Color(1f, 0.78f, 0.4f, 1f);
        [SerializeField] private Color smokeColor = new Color(0.78f, 0.72f, 0.9f, 1f);

        private readonly Dictionary<TileView, VfxEffect> _trails = new Dictionary<TileView, VfxEffect>();
        private Sequence _transitionSeq;
        private Sequence _victorySeq;

        public int WarningLevel => trayWarning != null ? trayWarning.Level : 0;
        public CauldronView Cauldron => cauldron;
        public MascotView Mascot => mascot;
        public VfxPool Pool => pool;

        private void Awake()
        {
            flow.StateChanged += OnStateChanged;
            flow.LevelStarted += OnLevelStarted;
            flow.TileSelected += OnTileSelected;
            flow.TileLanded += OnTileLanded;
            flow.TilesUnblocked += OnTilesUnblocked;
            flow.BlockedTileTapped += _ => audioManager.Play(Sfx.Blocked);
            flow.MatchResolved += OnMatchResolved;
            flow.Victory += OnVictory;
            flow.Defeat += OnDefeat;
            if (settingsPopup != null) { settingsPopup.Showing += () => audioManager.Play(Sfx.Popup); settingsPopup.Hiding += () => audioManager.Play(Sfx.PopupClose); }
        }

        private void OnDestroy()
        {
            _transitionSeq?.Kill();
            _victorySeq?.Kill();
        }

        // ================================================================== flow
        private void OnStateChanged(FlowState s)
        {
            if (s == FlowState.Transitioning && transition != null)
            {
                // magic wipe: cover while the flow swaps screens, then reveal (independent of the flow's own fades)
                audioManager.Play(Sfx.Transition);
                _transitionSeq?.Kill();
                _transitionSeq = DOTween.Sequence().SetLink(gameObject).SetUpdate(true)
                    .Append(transition.Cover(motion.transitionCover))
                    .AppendInterval(Mathf.Max(0f, motion.screenFade * 2f - motion.transitionCover))
                    .Append(transition.Reveal(motion.transitionReveal));
            }
            else if (s == FlowState.Home)
            {
                ResetPresentation();
                audioManager.SetAmbient(false);
                audioManager.PlayHomeMusic();
            }
        }

        private void OnLevelStarted()
        {
            ResetPresentation();
            audioManager.PlayGameplayMusic();
            audioManager.SetAmbient(true);
        }

        private void ResetPresentation()
        {
            _victorySeq?.Kill();
            foreach (var t in _trails.Values) if (t != null) t.Release();
            _trails.Clear();
            pool.StopAll();
            cauldron.ResetState();
            mascot.SetMood(MascotView.Mood.Idle);
            trayWarning.ResetState();
        }

        // ================================================================== tiles
        // particles are tinted through vertex colours (clamped to 1): use the LDR theme colour; HDR comes from the material intensity
        private static Color VfxColor(TileView v) => v != null && v.Definition != null ? v.Definition.themeColor : Color.white;

        private void OnTileSelected(TileView v)
        {
            var c = VfxColor(v);
            pool.Spawn(tileSelect, v.transform.position, c);
            var trail = pool.Spawn(tileTrail, v.transform.position, c);
            if (trail != null) { trail.Follow(v.transform); _trails[v] = trail; }
            audioManager.Play(Sfx.Select);
        }

        private void OnTileLanded(TileView v)
        {
            if (_trails.TryGetValue(v, out var trail)) { trail.StopAndRelease(0.45f); _trails.Remove(v); }
            pool.Spawn(tileLanding, v.transform.position, VfxColor(v));
            audioManager.Play(Sfx.Landing);
            UpdateWarning();
        }

        private void OnTilesUnblocked(IReadOnlyList<TileView> freed)
        {
            foreach (var v in freed)
            {
                if (v == null) continue;
                pool.Spawn(tileUnlock, v.transform.position, unlockColor);
                v.PlayUnlock(motion.unblockDuration);
            }
        }

        private void UpdateWarning()
        {
            int n = flow.Session.Tray.Count; // already resolved by the rules (a pending match is not counted)
            int level = n >= flow.Session.Layout.TrayCapacity - 1 ? 2 : n >= flow.Session.Layout.TrayCapacity - 2 ? 1 : 0;
            int previous = trayWarning.Level;
            trayWarning.SetLevel(level);
            if (level == 2 && previous < 2) { audioManager.Play(Sfx.Warning); mascot.SetMood(MascotView.Mood.Worried); }
            else if (level < 2 && mascot.Current == MascotView.Mood.Worried) mascot.SetMood(MascotView.Mood.Idle);
        }

        // ================================================================== match → energy → cauldron
        private void OnMatchResolved(TileDefinition def, Vector3 worldPos)
        {
            int token = flow.SessionToken;
            var c = def != null ? def.themeColor : gold;
            pool.Spawn(matchBurst, worldPos, c);
            audioManager.Play(Sfx.Match);
            DOVirtual.DelayedCall(0.06f, () => { if (token == flow.SessionToken) audioManager.Play(Sfx.MatchSparkle); }).SetLink(gameObject);

            var orb = pool.Spawn(energyTransfer, worldPos, c);
            if (orb == null) return;
            audioManager.Play(Sfx.EnergyCharge, 0.8f);
            var target = cauldron.Visual.position;
            var a = worldPos;
            float dist = Vector3.Distance(a, target);
            var b = a + new Vector3((target.x - a.x) * 0.1f - dist * 0.35f, dist * 0.2f, 0f);
            var d = target;
            var c2 = d + new Vector3(dist * 0.25f, dist * 0.35f, 0f);
            Bezier.WorldPath(orb.transform, a, b, c2, d, motion.energyFlight).SetEase(Ease.InOutCubic).SetLink(orb.gameObject)
                .OnComplete(() =>
                {
                    orb.StopAndRelease(0.3f);
                    if (token != flow.SessionToken) return;
                    OnEnergyArrived();
                });
            UpdateWarning();
        }

        private void OnEnergyArrived()
        {
            var s = flow.Session;
            cauldron.Pulse();
            cauldron.SetProgress(s.MatchesCompleted / (float)s.TotalMatches, true);
            audioManager.Play(Sfx.CauldronPlop);
            if (s.State == SessionStatus.Won) PlayVictorySequence();
            else if (trayWarning.Level < 2) mascot.SetMood(s.MatchesCompleted >= s.TotalMatches - 2 ? MascotView.Mood.Excited : MascotView.Mood.Happy);
        }

        // ================================================================== result
        private void OnVictory()
        {
            trayWarning.SetLevel(0);
            audioManager.DuckMusic(0.35f, 2.5f);
        }

        private void PlayVictorySequence()
        {
            int token = flow.SessionToken;
            _victorySeq?.Kill();
            _victorySeq = DOTween.Sequence().SetLink(gameObject)
                .Append(cauldron.Charge(motion.cauldronCharge))
                .InsertCallback(motion.cauldronCharge * 0.75f, () =>
                {
                    if (token != flow.SessionToken) return;
                    pool.Spawn(victoryBurst, cauldron.Visual.position, gold);
                    audioManager.Play(Sfx.Victory);
                    audioManager.Play(Sfx.VictoryJingle);
                    mascot.SetMood(MascotView.Mood.Celebrate);
                });
        }

        private void OnDefeat()
        {
            int token = flow.SessionToken;
            trayWarning.SetLevel(2);
            mascot.SetMood(MascotView.Mood.Sad);
            audioManager.DuckMusic(0.3f, 2.5f);
            DOVirtual.DelayedCall(0.25f, () =>
            {
                if (token != flow.SessionToken) return;
                pool.Spawn(defeatSmoke, trayRect.position, smokeColor);
                audioManager.Play(Sfx.Smoke);
                audioManager.Play(Sfx.DefeatJingle);
            }).SetLink(gameObject);
        }
    }
}

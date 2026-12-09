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
        [SerializeField] private Color shuffleColor = new Color(0.72f, 0.45f, 1f, 1f);
        [SerializeField] private Color mintColor = new Color(0.49f, 0.9f, 0.7f, 1f);
        [SerializeField] private Color trailPurple = new Color(0.71f, 0.49f, 0.89f, 1f);

        [Header("Expansion Phase 2")]
        [SerializeField] private ComboTextView comboText;

        [Header("Game feel: shatter + combo tiers")]
        [SerializeField] private TileFragmentPool fragments;
        [SerializeField] private ComboProfile comboProfile;
        [SerializeField] private VfxEffect confetti;

        private readonly Dictionary<TileView, VfxEffect> _trails = new Dictionary<TileView, VfxEffect>();
        private Sequence _transitionSeq;
        private Sequence _victorySeq;

        public int WarningLevel => trayWarning != null ? trayWarning.Level : 0;
        public CauldronView Cauldron => cauldron;
        /// <summary>The gameplay header can hide the cauldron badge: its progress logic keeps running, only the flights to it stop.</summary>
        private bool CauldronShown => cauldron != null && cauldron.isActiveAndEnabled && cauldron.gameObject.activeInHierarchy;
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
            flow.BoosterActivated += OnBoosterActivated;
            flow.BoosterFailed += _ => audioManager.Play(Sfx.BoosterDenied);
            flow.MagicTargeted += OnMagicTargeted;
            flow.TileReturned += OnTileReturned;
            flow.ComboChanged += OnCombo;
            flow.TilesShattered += OnTilesShattered;
            flow.TileRejectedByGate += v => { if (v != null) v.PlayBlockedFeedback(motion.blockedShake * 0.6f); };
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
            audioManager.PlayGameplayMusic(flow.Level != null ? flow.Level.levelNumber : 1); // one track per phase of 4 levels
            audioManager.SetAmbient(true);
        }

        private void ResetPresentation()
        {
            _victorySeq?.Kill();
            foreach (var t in _trails.Values) if (t != null) t.Release();
            _trails.Clear();
            pool.StopAll();
            if (fragments != null) fragments.StopAll();
            if (comboText != null) comboText.HideImmediate();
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
            // magic trail: lilac body with golden stars (purple + gold, whatever the ingredient)
            var trail = pool.Spawn(tileTrail, v.transform.position, trailPurple);
            if (trail != null)
            {
                var stars = trail.transform.Find("Stars");
                if (stars != null && stars.TryGetComponent<ParticleSystem>(out var ps)) { var main = ps.main; main.startColor = gold; }
                trail.Follow(v.transform); _trails[v] = trail;
            }
            audioManager.Play(Sfx.TilePress, 0.8f);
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
            if (freed.Count > 0) audioManager.Play(Sfx.TileUnblock); // cooldown keeps chained reveals from stacking
        }

        private void UpdateWarning()
        {
            int n = flow.Session.Tray.Count; // already resolved by the rules (a pending match is not counted)
            int previous = trayWarning.Level;
            trayWarning.SetCount(n, flow.Session.Layout.TrayCapacity);
            int level = trayWarning.Level;
            if (level == previous) return; // no audio / mood spam while the level is unchanged
            if (level == 1 && previous == 0) { audioManager.Play(Sfx.WarningSoft); mascot.SetMood(MascotView.Mood.Worried); }
            else if (level == 2) { audioManager.Play(Sfx.Warning); mascot.SetMood(MascotView.Mood.Worried); mascot.Shiver(); }
            else if (level == 0 && mascot.Current == MascotView.Mood.Worried) mascot.SetMood(MascotView.Mood.Idle);
        }

        // ================================================================== boosters / combo (Expansion Phase 2)
        private void OnBoosterActivated(BoosterType t)
        {
            Haptics.Play(Haptics.Strength.Medium);
            var boardPos = flow.Board.Root.position;
            switch (t)
            {
                case BoosterType.Undo:
                    audioManager.Play(Sfx.Rewind);
                    break;
                case BoosterType.Shuffle:
                    audioManager.Play(Sfx.ShuffleSwirl);
                    pool.Spawn(matchBurst, boardPos, shuffleColor);
                    pool.Spawn(tileUnlock, boardPos, mintColor);
                    break;
                case BoosterType.MagicMatch:
                    audioManager.Play(Sfx.MagicWand);
                    break;
            }
        }

        private void OnMagicTargeted(TileView v)
        {
            if (v == null) return;
            var c = VfxColor(v);
            pool.Spawn(tileUnlock, v.transform.position, gold);
            if (!CauldronShown) { audioManager.Play(Sfx.MatchSparkle, 0.6f); return; } // no beam from a hidden cauldron
            var beam = pool.Spawn(tileTrail, cauldron.Visual.position, c);
            if (beam == null) return;
            var a = cauldron.Visual.position; var d = v.transform.position;
            float dist = Vector3.Distance(a, d);
            Bezier.WorldPath(beam.transform, a, a + new Vector3(dist * 0.3f, dist * 0.25f, 0f), d + new Vector3(-dist * 0.2f, dist * 0.3f, 0f), d, 0.22f)
                  .SetEase(Ease.InOutSine).SetLink(beam.gameObject).OnComplete(() => beam.StopAndRelease(0.3f));
            audioManager.Play(Sfx.MatchSparkle, 0.6f);
        }

        private void OnTileReturned(TileView v)
        {
            if (v == null) return;
            pool.Spawn(tileLanding, v.transform.position, mintColor);
            UpdateWarning();
        }

        /// <summary>Clean-match streak resolved (x1 …). Tier data drives text, audio layers and the magical burst.</summary>
        private void OnCombo(int combo)
        {
            int tier = ComboTracker.Tier(combo);
            var t = comboProfile != null ? comboProfile.For(combo) : null;
            // combo flourish where the group actually burst (not the tray centre: a lone orb over an empty slot read as a ghost)
            var at = _hasMatchPos ? _lastMatchPos : flow.Tray.transform.position;
            if (t != null)
            {
                if (t.playSfx) audioManager.Play(t.sfx, 1f, t.pitch);
                if (t.sparkles > 0) pool.Spawn(tileUnlock, at, t.vfxColor);
                if (t.shockwave) pool.Spawn(matchBurst, at, t.vfxColor);
                if (t.extraTrails) pool.Spawn(energyTransfer, at, t.vfxColor);
                if (t.burstScale > 1.2f) pool.Spawn(victoryBurst, at, t.vfxColor);
                if (t.confetti && confetti != null) pool.Spawn(confetti, comboText != null ? comboText.transform.position : at, t.vfxColor);
                if (t.mascotExcited && trayWarning.Level < 2) mascot.SetMood(MascotView.Mood.Excited);
            }
            if (tier <= 0) return; // x1: basic shatter only, no text
            audioManager.Play(Sfx.Combo, 0.6f, 0.08f * (tier - 1));
            if (comboText != null) comboText.Show(tier, ComboTracker.Label(tier), combo, t);
        }

        /// <summary>The matched tray tiles break into ceramic shards (final match: golden, stronger).</summary>
        private void OnTilesShattered(IReadOnlyList<TileView> views, bool finalMatch, int combo)
        {
            if (fragments == null || views == null) return;
            var t = comboProfile != null ? comboProfile.For(Mathf.Max(1, combo)) : null;
            float power = finalMatch && comboProfile != null ? comboProfile.finalMatchPower : t != null ? t.shatterPower : 1f;
            foreach (var v in views)
            {
                if (v == null) continue;
                var rim = finalMatch ? gold : VfxColor(v);
                // break from the tile's real place and size, so the shards come out of what the player sees
                fragments.Shatter(v.Body != null ? v.Body : (RectTransform)v.transform, v.BaseSprite, v.IconSprite, power, rim);
                // per tile: a small shockwave ring (0.3 s) + 8 magic sparkles, tinted between the ingredient and gold (pooled)
                pool.Spawn(tileSelect, v.transform.position, Color.Lerp(VfxColor(v), gold, 0.45f));
            }
            audioManager.Play(Sfx.TileCrack, 0.8f);
            audioManager.Play(Sfx.TileShatter, finalMatch ? 1f : 0.85f, combo > 1 ? 0.03f * Mathf.Min(4, combo) : 0f);
            if (finalMatch)
            {
                audioManager.Play(Sfx.FinalMatch);
                pool.Spawn(victoryBurst, flow.Tray.transform.position, gold);
            }
        }

        // ================================================================== match → energy → cauldron
        private Vector3 _lastMatchPos;
        private bool _hasMatchPos;

        private void OnMatchResolved(TileDefinition def, Vector3 worldPos)
        {
            _lastMatchPos = worldPos; _hasMatchPos = true;
            Haptics.Play(Haptics.Strength.Light); // gated by Settings → Haptics
            int token = flow.SessionToken;
            var c = def != null ? def.themeColor : gold;
            // a plain match stays light (per-tile ring + sparkles); the big burst is kept for GREAT! and above (OnCombo)
            audioManager.Play(Sfx.Match);
            DOVirtual.DelayedCall(0.06f, () => { if (token == flow.SessionToken) audioManager.Play(Sfx.MatchSparkle); }).SetLink(gameObject);

            if (!CauldronShown)
            {
                // no cauldron on screen: the progress / victory step follows the match directly (same timing, no orb flight)
                DOVirtual.DelayedCall(motion.energyFlight * 0.5f, () => { if (token == flow.SessionToken) OnEnergyArrived(); }).SetLink(gameObject);
                UpdateWarning();
                return;
            }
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
            Haptics.Play(Haptics.Strength.Strong);
            OnVictoryVisuals();
        }

        private void OnVictoryVisuals()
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
                    pool.Spawn(victoryBurst, CauldronShown ? cauldron.Visual.position : (_hasMatchPos ? _lastMatchPos : flow.Board.Root.position), gold);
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

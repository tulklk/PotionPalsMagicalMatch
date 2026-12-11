using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Tutorial;
using PotionPals.UI;
using PotionPals.VFX;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>
    /// Expansion Phase 2 end-to-end: startup routing, guided tutorial levels 1–4 (gate, targets, completion events),
    /// boosters (unlock, single consume, Undo / Shuffle / Magic Match), victory reward progress, Apprentice Chest claim
    /// (once), save / resume. An "autopilot" plays free-play phases with the solver from the live state.
    /// Screenshots of the key checkpoints are written to Docs/Screenshots/FTUE_*.png.
    /// </summary>
    public class FtueFlowTests
    {
        private GameFlowController _flow;
        private FTUEController _ftue;
        private TutorialController _tut;
        private BoosterBarController _bar;
        private VictoryScreenController _victory;
        private ApprenticeChestController _chest;
        private ResultController _result;
        private bool _music, _sound;
        private string _language;

        [SetUp]
        public void SetUp()
        {
            _music = GameSettings.MusicEnabled; _sound = GameSettings.SoundEnabled; _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English); // assertions read English copy
            Time.timeScale = 3f;
        }

        [TearDown]
        public void TearDown()
        {
            TestProgress.Pop();
            StartupContext.TryConsume(out _);
            Time.timeScale = 1f;
            GameSettings.MusicEnabled = _music; GameSettings.SoundEnabled = _sound;
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        // ================================================================== helpers
        private IEnumerator Boot(PlayerProgressData preset, StartupRoute route)
        {
            TestProgress.Push(preset);
            StartupContext.Set(route);
            SceneManager.LoadScene("SCN_Main");
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "SCN_Main" && Object.FindFirstObjectByType<GameFlowController>() != null);
            yield return null;
            _flow = Object.FindFirstObjectByType<GameFlowController>();
            _ftue = Object.FindFirstObjectByType<FTUEController>();
            _tut = Object.FindFirstObjectByType<TutorialController>();
            _bar = Object.FindFirstObjectByType<BoosterBarController>(FindObjectsInactive.Include);
            _victory = Object.FindFirstObjectByType<VictoryScreenController>(FindObjectsInactive.Include);
            _chest = Object.FindFirstObjectByType<ApprenticeChestController>(FindObjectsInactive.Include);
            _result = Object.FindFirstObjectByType<ResultController>(FindObjectsInactive.Include);
        }

        private static IEnumerator WaitFor(System.Func<bool> cond, float timeout = 15f, string what = "condition")
        {
            float t = 0;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private static IEnumerator Wait(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

        private void Tap(int id) => _flow.Board.Views[id].OnPointerClick(null);
        private string Step => _tut.CurrentStep != null && !_tut.IsWaiting ? _tut.CurrentStep.stepId : null;
        private IEnumerator WaitStep(string id) => WaitFor(() => Step == id, 15f, "step " + id);
        private void Continue() { _tut.Dialogue.Tap(); _tut.Dialogue.Tap(); } // 1st reveals the full line, 2nd continues
        private void Press(BoosterType t) => _bar.Button(t).Button.onClick.Invoke();

        private int[] TypeCounts()
        {
            var l = _flow.Session.Layout;
            var c = new int[l.TypeCount];
            for (int i = 0; i < l.TileCount; i++) if (_flow.Session.IsOnBoard(i)) c[l.Types[i]]++;
            foreach (var t in _flow.Session.Tray) c[l.Types[t]]++;
            return c;
        }

        private int[] SolveFromHere()
        {
            var s = _flow.Session;
            var res = BoardSolver.Solve(s.Layout.WithTypes(s.Layout.Types), s.OnBoardSnapshot(), 300000);
            Assert.IsTrue(res.IsSolved, "board still solvable from the live state: " + res);
            return res.Sequence;
        }

        /// <summary>Plays until Victory / Defeat: follows guided steps exactly, free play uses the solver.</summary>
        private IEnumerator AutoPlay(float timeout = 120f)
        {
            float t = 0f;
            while (_flow.State != FlowState.Victory && _flow.State != FlowState.Defeat)
            {
                Assert.Less(t, timeout, "autopilot timed out in state " + _flow.State + " step " + Step);
                t += Time.unscaledDeltaTime;
                if (_flow.State != FlowState.Playing || _flow.PendingMoves > 0) { yield return null; continue; }
                var s = _tut.IsRunning && !_tut.IsWaiting ? _tut.CurrentStep : null;
                if (s != null && s.restrictInput && s.completion == TutorialCompletion.TapToContinue) { Continue(); yield return null; continue; }
                if (s != null && s.completion == TutorialCompletion.BoosterUsed)
                {
                    var before = s;
                    Press(s.targetBooster);
                    yield return WaitFor(() => _tut.CurrentStep != before || _flow.State == FlowState.Victory, 10f, "booster step " + s.stepId);
                    continue;
                }
                if (s != null && s.restrictInput && _tut.TargetTiles.Count > 0) { Tap(_tut.TargetTiles[0]); yield return null; continue; }
                Tap(SolveFromHere()[0]);
                yield return null;
            }
        }

        private IEnumerator ShowVictoryFully()
        {
            yield return WaitFor(() => _victory.IsVisible, 15f, "victory screen");
            yield return Wait(0.3f);
            _victory.Skip();
            yield return WaitFor(() => _victory.RevealComplete, 5f, "victory reveal");
        }

        /// <summary>
        /// Renders the main camera (all Screen Space–Camera canvases). By default at the running screen size, so the
        /// capture matches the live layout (safe area, fitted board, tray tiles placed in world space); pass a size to
        /// force a re-layout at another phone resolution.
        /// </summary>
        private static IEnumerator Capture(string name, int w = 0, int h = 0)
        {
            var cam = Camera.main;
            if (w <= 0 || h <= 0) { w = Screen.width; h = Screen.height; }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            foreach (var s in Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None)) { s.enabled = false; s.enabled = true; }
            yield return null; yield return null; // layout + LateUpdate followers (overlay hole, hand) settle at the capture size
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = prev;
            foreach (var s in Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None)) { s.enabled = false; s.enabled = true; }
            Directory.CreateDirectory("Docs/Screenshots");
            File.WriteAllBytes("Docs/Screenshots/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release(); Object.Destroy(rt);
            yield return null;
        }

        // ================================================================== Level 1 (teaching board: 3 identical tiles)
        [UnityTest]
        public IEnumerator Level1_ThreeLargeTiles_OneMatchWins_HandFollows_Shatters()
        {
            yield return Boot(PlayerProgressData.FreshInstall, StartupRoute.Tutorial(1));
            Assert.AreEqual(1, _flow.Level.levelNumber);
            Assert.AreEqual(3, _flow.Session.Layout.TileCount, "exactly three tiles (the 24-tile campaign Level 1 stays untouched)");
            Assert.AreEqual(1, _flow.Session.Layout.Types.Distinct().Count());
            Assert.AreEqual(FlowState.Playing, _flow.State, "opened straight into the level (no Home in between)");
            Assert.GreaterOrEqual(_flow.Board.TileSizePx, 190f, "large tiles");
            yield return WaitStep("first_match");
            yield return Wait(0.9f);
            var board = _flow.Board.Root;
            var fracs = Enumerable.Range(0, 3).Select(i => (board.InverseTransformPoint(_flow.Board.Views[i].transform.position).x - board.rect.xMin) / board.rect.width).OrderBy(x => x).ToArray();
            Assert.AreEqual(0.15f, fracs[0], 0.04f); Assert.AreEqual(0.5f, fracs[1], 0.04f); Assert.AreEqual(0.85f, fracs[2], 0.04f);
            Assert.AreSame(_flow.Board.Views[0].transform, _tut.Hand.CurrentTarget, "hand on the first tile");
            StringAssert.StartsWith("NearTarget", _tut.DialoguePlacement, "guided step: the narrator speaks right next to the tiles it points at");
            foreach (var bt in BoosterLogic.All)
            {
                Assert.AreEqual(BoosterVisualState.Locked, _bar.Button(bt).State, bt + " locked in L1");
                Assert.IsTrue(_bar.Button(bt).LockVisible, bt + " shows the small corner lock");
                Assert.IsFalse(_bar.Button(bt).CountBadgeVisible, bt + ": no stale prefab count badge on a locked booster");
            }
            yield return Capture("GF_L1_Tutorial");

            Tap(2); // any of the three is fine
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.Session.Tray.Count == 1);
            Assert.AreNotSame(_flow.Board.Views.ContainsKey(2) ? _flow.Board.Views[2].transform : null, _tut.Hand.CurrentTarget, "hand moved to a remaining tile");
            Tap(0);
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            var pool = Object.FindFirstObjectByType<TileFragmentPool>();
            int spawned = pool.SpawnCount;
            Tap(1);
            yield return WaitFor(() => pool.SpawnCount >= spawned + 3, 5f, "three tiles shatter");
            yield return Wait(0.06f);
            Assert.Greater(pool.ActiveCount, 0, "shards in flight");
            yield return Capture("GF_Shatter");
            yield return WaitFor(() => _flow.State == FlowState.Victory, 5f, "one Match 3 wins Level 1");
            yield return WaitFor(() => pool.ActiveCount == 0, 3f, "every shard returned to the pool");
            Assert.AreEqual(1, PlayerProgressService.Load().tutorialLevelsCompleted, "progress committed on the rules' victory");
            yield return ShowVictoryFully();
            Assert.AreEqual("LEVEL 2", _victory.CtaText);
            Assert.AreEqual(1, _victory.Current.RewardProgress);

            // replaying a finished tutorial level never advances the FTUE and is not guided again
            _victory.GetComponentsInChildren<Button>(true).First(b => b.name == "ReplayButton").onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Assert.IsFalse(_tut.IsRunning, "replay is free play");
            yield return AutoPlay();
            yield return WaitFor(() => _victory.IsVisible && _victory.Current.ResultMode, 10f, "celebration screen (result mode) for a replay win");
            Assert.AreEqual(1, PlayerProgressService.Load().tutorialLevelsCompleted, "replay did not count twice");
            LogAssert.NoUnexpectedReceived();
        }

        // ================================================================== Level 2 (teaching board: 9 tiles, 2 layers)
        [UnityTest]
        public IEnumerator Level2_LayeredClusters_UncoverThenGuidedUndo_ConsumesOnce()
        {
            yield return Boot(TestProgress.TutorialNext(2), StartupRoute.Tutorial(2));
            Assert.AreEqual(9, _flow.Session.Layout.TileCount, "three stacked clusters");
            Assert.AreEqual(BoosterVisualState.Locked, _bar.Button(BoosterType.Undo).State, "revealed by the tutorial, not before");
            Assert.AreEqual(2, PlayerProgressService.Load().undoCharges, "trial charges granted on entering Level 2");
            yield return WaitStep("uncover");
            CollectionAssert.AreEquivalent(new[] { 6, 7, 8 }, _tut.TargetTiles.ToArray(), "the three top tiles are highlighted");
            int covered = 0;
            Tap(covered);
            yield return null;
            Assert.AreEqual(0, _flow.Session.Tray.Count, "covered tiles cannot be picked");
            yield return Wait(0.8f);
            yield return Capture("GF_L2_Layered");
            foreach (var id in new[] { 6, 7, 8 })
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
                Tap(id);
            }
            yield return WaitStep("undo_unlocked");
            Assert.AreEqual(1, _flow.Session.MatchesCompleted);
            Assert.AreEqual(6, _flow.Session.SelectableTiles().Count(), "the hidden ingredients are revealed");
            yield return Wait(1.6f);
            Assert.AreNotEqual(BoosterVisualState.Locked, _bar.Button(BoosterType.Undo).State, "revealed (Disabled while the tray is empty: nothing to undo yet)");
            Assert.AreEqual(2, _bar.Button(BoosterType.Undo).Count);
            yield return Capture("FTUE_L2_UndoUnlock");
            Continue();
            yield return WaitStep("pick_any");
            int picked = _flow.Session.SelectableTiles().First();
            Tap(picked);
            yield return WaitStep("guided_undo");
            Press(BoosterType.Shuffle); // locked: denied
            Press(BoosterType.Undo);
            Press(BoosterType.Undo);    // double tap inside the same transaction
            yield return WaitFor(() => Step != "guided_undo", 10f, "undo completes the step");
            Assert.AreEqual(0, _flow.Session.Tray.Count, "tile left the tray");
            Assert.IsTrue(_flow.Session.IsOnBoard(picked) && _flow.Board.Views.ContainsKey(picked) && _flow.Session.IsSelectable(picked), "back on its board slot");
            Assert.AreEqual(1, PlayerProgressService.Load().undoCharges, "exactly one charge used");
            yield return AutoPlay();
            Assert.AreEqual(FlowState.Victory, _flow.State);
            yield return ShowVictoryFully();
            Assert.AreEqual("LEVEL 3", _victory.CtaText);
            Assert.AreEqual(2, PlayerProgressService.Load().tutorialLevelsCompleted);
            LogAssert.NoUnexpectedReceived();
        }

        // ================================================================== Level 3
        [UnityTest]
        public IEnumerator Level3_GuidedShuffle_KeepsCountsAndSolvable_ThenTrayWarning()
        {
            yield return Boot(TestProgress.TutorialNext(3), StartupRoute.Tutorial(3));
            Assert.AreEqual(48, _flow.Session.Layout.TileCount, "Butterfly layout");
            yield return WaitStep("tray_capacity");
            Continue();
            // four picks of different ingredients (no match) → the shuffle lesson starts
            for (int k = 0; k < 4; k++)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
                var inTray = new HashSet<int>(_flow.Session.Tray.Select(id => _flow.Session.Layout.Types[id]));
                var pick = _flow.Session.SelectableTiles().First(id => !inTray.Contains(_flow.Session.Layout.Types[id]));
                Tap(pick);
                yield return null;
            }
            yield return WaitStep("guided_shuffle");
            var countsBefore = TypeCounts();
            var trayBefore = _flow.Session.Tray.ToArray();
            int boardTile = _flow.Session.SelectableTiles().First();
            Tap(boardTile);
            yield return null;
            Assert.AreEqual(trayBefore.Length, _flow.Session.Tray.Count, "gate: only the shuffle is allowed now");

            Press(BoosterType.Shuffle);
            Press(BoosterType.Shuffle);
            yield return WaitFor(() => Step != "guided_shuffle" && _flow.State == FlowState.Playing, 10f, "shuffle");
            CollectionAssert.AreEqual(countsBefore, TypeCounts(), "every ingredient count kept");
            CollectionAssert.AreEqual(trayBefore, _flow.Session.Tray.ToArray(), "tray untouched");
            SolveFromHere();
            Assert.AreEqual(1, PlayerProgressService.Load().shuffleCharges, "one charge for one shuffle");
            // "A fresh board!" tip: everything dims except the narrator; tap the bubble to carry on
            yield return WaitStep("free_play");
            Assert.IsNotNull(_flow.InputGate, "the tip holds the board until tapped");
            Continue();
            yield return WaitFor(() => Step != "free_play", 5f, "tip dismissed");

            // push the tray to 6/7 with different ingredients → strong warning + contextual tip
            for (int guard = 0; guard < 10 && _flow.Session.Tray.Count < 6; guard++)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
                var inTray = new HashSet<int>(_flow.Session.Tray.Select(id => _flow.Session.Layout.Types[id]));
                var options = _flow.Session.SelectableTiles().Where(id => !inTray.Contains(_flow.Session.Layout.Types[id])).ToList();
                if (options.Count == 0) break;
                Tap(options[0]);
                yield return null;
            }
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Assume.That(_flow.Session.Tray.Count, Is.GreaterThanOrEqualTo(6), "board offered six different ingredients");
            var fb = Object.FindFirstObjectByType<PotionPals.Presentation.GameFeedbackController>();
            Assert.AreEqual(2, fb.WarningLevel);
            yield return WaitFor(() => _tut.ActiveWatcher != null && _tut.ActiveWatcher.stepId == "tray_warning", 5f, "tray tip");
            StringAssert.Contains("Don't fill your tray", _tut.Dialogue.CurrentText);
            yield return Wait(0.6f);
            yield return Capture("FTUE_L3_TrayWarning");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator Level3_Victory_ShowsThreeOfFour()
        {
            yield return Boot(TestProgress.TutorialNext(3), StartupRoute.Tutorial(3));
            Assert.AreEqual(48, _flow.Session.Layout.TileCount);
            yield return WaitStep("tray_capacity");
            Continue();
            yield return Wait(0.6f);
            Assert.GreaterOrEqual(_flow.Board.TileSizePx, 170f, "compact Butterfly with large tiles");
            yield return Capture("GF_L3_Board");
            yield return AutoPlay();
            Assert.AreEqual(FlowState.Victory, _flow.State);
            yield return ShowVictoryFully();
            Assert.AreEqual(3, _victory.Current.RewardProgress);
            Assert.AreEqual(2, _victory.Current.PreviousRewardProgress);
            Assert.AreEqual("LEVEL 4", _victory.CtaText);
            Assert.AreEqual("Just 1 more level!", RewardProgressView.Describe(3));
            var cat = _victory.VictoryCat;
            Assert.NotNull(cat, "rigged victory wizard cat wired into Screen_Victory");
            Assert.IsTrue(cat.Running, "the cat animates while the win panel is shown");
            Assert.IsFalse(_victory.RewardMilestone, "3 of 4: no chest milestone yet");
            Assert.IsFalse(_victory.PhaseCompleted, "level 3 does not end a phase");
            yield return Wait(0.4f);
            yield return Capture("FTUE_Victory_3of4");
            yield return Capture("FTUE_Victory_3of4_1080x2400", 1080, 2400);
            LogAssert.NoUnexpectedReceived();
        }

        // ================================================================== Level 4 → chest → Home
        [UnityTest]
        public IEnumerator Level4_MagicMatch_ThenChestClaimedOnce_ThenHome()
        {
            yield return Boot(TestProgress.TutorialNext(4), StartupRoute.Tutorial(4));
            Assert.AreEqual(60, _flow.Session.Layout.TileCount, "Pyramid layout");
            yield return WaitStep("magic_unlocked");
            yield return Wait(1.6f);
            Continue();
            yield return WaitStep("guided_magic");
            yield return Wait(0.8f);
            yield return Capture("FTUE_L4_MagicMatch");
            int magicBefore = PlayerProgressService.Load().magicMatchCharges;
            Press(BoosterType.MagicMatch);
            Press(BoosterType.MagicMatch);
            yield return WaitFor(() => Step != "guided_magic" && _flow.State == FlowState.Playing, 10f, "magic match");
            yield return Wait(0.5f);
            Assert.GreaterOrEqual(_flow.Board.TileSizePx, 150f, "dense Pyramid, still large tiles");
            yield return Capture("GF_L4_Board");
            Assert.AreEqual(1, _flow.Session.MatchesCompleted, "wand completed exactly one triple");
            Assert.AreEqual(magicBefore - 1, PlayerProgressService.Load().magicMatchCharges);

            yield return AutoPlay();
            Assert.AreEqual(FlowState.Victory, _flow.State);
            yield return ShowVictoryFully();
            Assert.AreEqual("CLAIM REWARD", _victory.CtaText);
            Assert.AreEqual(4, _victory.Current.RewardProgress);
            Assert.IsTrue(_victory.RewardMilestone, "4 of 4: chest milestone → the cat plays its special reward celebration");
            Assert.IsTrue(_victory.PhaseCompleted, "level 4 ends phase 1");
            Assert.IsTrue(_victory.VictoryCat.Running);
            var beforeClaim = PlayerProgressService.Load();
            Assert.IsFalse(beforeClaim.ftueCompleted, "FTUE only completes with the claim");
            Assert.AreEqual(StartupRouteKind.ApprenticeReward, StartupRouter.Resolve(beforeClaim).Kind, "a restart here resumes the chest");

            _victory.Cta.onClick.Invoke();
            yield return WaitFor(() => _chest.IsVisible, 5f, "chest");
            yield return WaitFor(() => !_victory.VictoryCat.Running, 3f, "the victory cat stops (exit) once the win panel closes");
            yield return Wait(1.2f);
            yield return Capture("FTUE_ApprenticeChest");
            _chest.ChestButton.onClick.Invoke();
            _chest.ChestButton.onClick.Invoke(); // double tap
            var claimed = PlayerProgressService.Load();
            Assert.IsTrue(claimed.ftueCompleted && claimed.apprenticeRewardClaimed && claimed.apprenticeBadgeUnlocked, "saved before any animation");
            Assert.AreEqual(beforeClaim.undoCharges + 2, claimed.undoCharges);
            Assert.AreEqual(beforeClaim.shuffleCharges + 2, claimed.shuffleCharges);
            Assert.AreEqual(beforeClaim.magicMatchCharges + 2, claimed.magicMatchCharges);
            Assert.AreEqual(5, claimed.highestUnlockedLevel);
            for (int l = 1; l <= 4; l++) Assert.IsTrue(claimed.IsLevelCompleted(l));
            Assert.AreEqual(1, _chest.ClaimAttempts);
            // the rewards are summoned from inside the open chest and fly to their slots
            yield return WaitFor(() => _chest.State == PhaseRewardState.RewardFlying, 3f, "rewards flying");
            yield return Wait(0.15f);
            Assert.Greater(_chest.ActiveFlyers, 0, "rewards in flight");
            yield return Capture("FTUE_ApprenticeChest_Flying");
            _chest.Skip();
            yield return Wait(0.3f);
            Assert.AreEqual(PhaseRewardState.Completed, _chest.State);
            Assert.IsTrue(_chest.ChestGone, "the chest is gone (no ghost, no gap)");
            Assert.AreEqual(0, _chest.ActiveFlyers, "nothing left in flight");
            Assert.IsTrue(_chest.HasTitle, "Apprentice Wizard title");
            Assert.AreEqual(3, _chest.RewardCount);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(_chest.Cards[i].Revealed && _chest.Cards[i].gameObject.activeInHierarchy, "card " + i);
                Assert.AreEqual("×2", _chest.Cards[i].AmountText, "the real amount");
            }
            Assert.AreEqual(claimed.undoCharges, PlayerProgressService.Load().undoCharges, "presentation never grants anything");
            yield return Capture("FTUE_ApprenticeChest_Open");

            _chest.ContinueButton.onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Home && Object.FindFirstObjectByType<HomeScreenController>() != null, 10f, "home");
            yield return Wait(1.8f);
            yield return Capture("FTUE_Home_AfterFTUE");
            Assert.AreEqual(5, ProgressRules.LevelToPlay(PlayerProgressService.Load()));
            LogAssert.NoUnexpectedReceived();
        }

        // ================================================================== resume / returning player
        [UnityTest]
        public IEnumerator PendingReward_Startup_OpensChestWithoutHome_AndRestartDoesNotDuplicate()
        {
            yield return Boot(new PlayerProgressData(4, false, false), StartupRoute.ApprenticeReward);
            Assert.IsTrue(_chest.IsVisible);
            Assert.IsNull(Object.FindFirstObjectByType<HomeScreenController>(), "Home hidden behind the reward");
            yield return Wait(1f);
            _chest.ChestButton.onClick.Invoke();
            var after = PlayerProgressService.Load();
            Assert.IsTrue(after.ftueCompleted);
            int undo = after.undoCharges;

            // "app restart" mid-animation: the route is Home now and nothing is granted again
            StartupContext.Set(StartupRouter.Resolve(PlayerProgressService.Load()));
            SceneManager.LoadScene("SCN_Main");
            yield return WaitFor(() => Object.FindFirstObjectByType<GameFlowController>() != null && Object.FindFirstObjectByType<GameFlowController>() != _flow);
            yield return null;
            _flow = Object.FindFirstObjectByType<GameFlowController>();
            Assert.AreEqual(StartupRouteKind.Home, _flow.LastStartupRoute.Kind);
            Assert.AreEqual(undo, PlayerProgressService.Load().undoCharges, "no duplicate reward");
            Assert.IsFalse(ProgressRules.ClaimApprenticeReward(PlayerProgressService.Load()), "reward id already claimed");
        }

        [UnityTest]
        public IEnumerator ReturningPlayer_GoesHome_PlayStartsLevel5_WithBoostersReady()
        {
            yield return Boot(TestProgress.ReturningPlayer(), StartupRoute.Home);
            Assert.AreEqual(FlowState.Home, _flow.State);
            Assert.NotNull(Object.FindFirstObjectByType<HomeScreenController>());
            yield return Wait(0.5f);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Assert.AreEqual(5, _flow.Level.levelNumber);
            Assert.AreEqual(72, _flow.Session.Layout.TileCount, "Magic Star layout");
            Assert.IsFalse(_tut.IsRunning, "no guided tutorial after the FTUE");
            yield return Wait(0.3f);
            foreach (var t in BoosterLogic.All) Assert.AreNotEqual(BoosterVisualState.Locked, _bar.Button(t).State, t.ToString());
        }

        [UnityTest]
        public IEnumerator TutorialDefeat_RetriesSameLevel_CleansUp_KeepsProgress()
        {
            // Levels 1–2 cannot be lost (≤ 3 ingredients); Level 3 can: pass its guided steps, then fill the tray on purpose
            yield return Boot(TestProgress.TutorialNext(3), StartupRoute.Tutorial(3));
            for (int guard = 0; guard < 60 && _flow.State != FlowState.Defeat; guard++)
            {
                yield return WaitFor(() => (_flow.State == FlowState.Playing && _flow.PendingMoves == 0) || _flow.State == FlowState.Defeat);
                if (_flow.State == FlowState.Defeat) break;
                var s = _tut.IsRunning && !_tut.IsWaiting ? _tut.CurrentStep : null;
                if (s != null && s.restrictInput && s.completion == TutorialCompletion.TapToContinue) { Continue(); yield return null; continue; }
                if (s != null && s.completion == TutorialCompletion.BoosterUsed)
                {
                    var before = s; Press(s.targetBooster);
                    yield return WaitFor(() => _tut.CurrentStep != before, 10f, "booster step");
                    continue;
                }
                var inTray = new HashSet<int>(_flow.Session.Tray.Select(id => _flow.Session.Layout.Types[id]));
                var opts = _flow.Session.SelectableTiles().Where(id => !inTray.Contains(_flow.Session.Layout.Types[id])).ToList();
                Tap(opts.Count > 0 ? opts[0] : _flow.Session.SelectableTiles().First());
                yield return null;
            }
            Assume.That(_flow.State, Is.EqualTo(FlowState.Defeat), "a losing line existed");
            Assert.IsNull(_flow.InputGate, "no input restriction leaks into the result");
            Assert.IsFalse(_tut.Overlay.Visible);
            Assert.AreEqual(2, PlayerProgressService.Load().tutorialLevelsCompleted, "a defeat never changes progress");
            // Last Chance: the countdown runs out (no tap) → the same tutorial level restarts by itself
            var lc = Object.FindFirstObjectByType<PotionPals.LastChance.LastChanceController>(FindObjectsInactive.Include);
            lc.Settings.countdownSeconds = 1f;
            yield return WaitFor(() => lc.State == PotionPals.LastChance.LastChanceState.CountingDown, 10f, "last chance panel");
            Assert.IsFalse(_result.IsVisible, "no old defeat popup on top");
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0 && !lc.IsOpen, 10f, "auto restart");
            Assert.AreEqual(3, _flow.Level.levelNumber, "retry the same tutorial level");
            yield return WaitStep("tray_capacity");
            LogAssert.NoUnexpectedReceived();
        }

        // ================================================================== Magic Combo (clean matches, tiers)
        [UnityTest]
        public IEnumerator CleanMatches_BuildTheComboTiers_GreatAndMagical()
        {
            yield return Boot(TestProgress.ReturningPlayer(), StartupRoute.Home);
            yield return Wait(0.4f);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            yield return Wait(1.2f); // spawn animation
            var combo = Object.FindFirstObjectByType<ComboTextView>(FindObjectsInactive.Include);
            for (int n = 1; n <= 5; n++)
            {
                var plan = BoosterLogic.PlanMagicMatch(_flow.Session); // with an empty tray: three free tiles of one ingredient
                Assume.That(plan != null && plan.Length == 3, "board offers a clean triple");
                foreach (var id in plan)
                {
                    yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
                    Tap(id);
                }
                yield return WaitFor(() => _flow.Session.MatchesCompleted == n && _flow.Combo.Combo == n, 5f, "clean match " + n);
                if (n == 3 || n == 5)
                {
                    yield return WaitFor(() => combo.LastTier == ComboTracker.Tier(n) && combo.Visible, 3f, "combo text tier");
                    Assert.AreEqual(n == 3 ? "GREAT!" : "MAGICAL!", combo.LastText);
                    Assert.AreEqual("COMBO ×" + n, combo.LastCountText);
                    yield return Wait(0.12f);
                    var comboCanvas = combo.GetComponent<Canvas>();
                    Assert.IsTrue(comboCanvas.overrideSorting && comboCanvas.sortingOrder == 45, "combo word sorts above the burst VFX at runtime");
                    yield return Capture(n == 3 ? "GF_Combo_x3_GREAT" : "GF_Combo_x5_MAGICAL");
                }
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            }
            Assert.AreEqual(5, _flow.Combo.Best);
            // mixing ingredients between matches no longer breaks the streak (forgiving combo window)
            var types = _flow.Session.SelectableTiles().GroupBy(i => _flow.Session.Layout.Types[i]).Where(g => g.Count() >= 1).Take(2).Select(g => g.First()).ToArray();
            Assume.That(types.Length == 2);
            Tap(types[0]); yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Tap(types[1]); yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Assert.AreEqual(5, _flow.Combo.Combo, "two other picks in between keep the streak");
            LogAssert.NoUnexpectedReceived();
        }
    }
}

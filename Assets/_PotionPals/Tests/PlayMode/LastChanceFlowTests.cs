using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.LastChance;
using PotionPals.Presentation;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace PotionPals.Tests
{
    /// <summary>Last Chance – Magic Revival in the real SCN_Main (Level 1 board, time ×4; the countdown itself is real time).</summary>
    public class LastChanceFlowTests
    {
        private GameFlowController _flow;
        private LastChanceController _lc;
        private string _language;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English);
            Time.timeScale = 4f;
            TestProgress.Push(TestProgress.ReturningPlayer());
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            _flow = Object.FindFirstObjectByType<GameFlowController>();
            _lc = Object.FindFirstObjectByType<LastChanceController>(FindObjectsInactive.Include);
            Assert.NotNull(_lc, "LastChanceController in SCN_Main");
            _flow.PlayLevelProvider = null;
            yield return new WaitForSecondsRealtime(0.2f);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
        }

        [TearDown]
        public void TearDown()
        {
            TestProgress.Pop();
            Time.timeScale = 1f;
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private IEnumerator WaitFor(Func<bool> cond, float timeout = 10f, string what = "condition")
        {
            float t = 0;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private IEnumerator LoseLevel()
        {
            var seq = LevelSolver.Analyze(_flow.Session.Layout, randomPlayouts: 0).LosingSequence;
            foreach (var id in seq)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 10f, "ready");
                _flow.Board.Views[id].OnPointerClick(null);
                yield return WaitFor(() => _flow.State != FlowState.ResolvingMove && _flow.PendingMoves == 0, 10f, "resolved");
                if (_flow.State == FlowState.Defeat) break;
            }
            yield return WaitFor(() => _lc.State == LastChanceState.CountingDown, 10f, "last chance countdown");
        }

        [UnityTest]
        public IEnumerator Defeat_OpensLastChance_WithRealProgress_FiveSeconds_AndBlocksTheBoard()
        {
            yield return LoseLevel();
            Assert.AreEqual(1, _lc.PresentCount);
            Assert.IsTrue(_lc.View.IsVisible);
            Assert.IsFalse(Object.FindFirstObjectByType<ResultController>(FindObjectsInactive.Include).IsVisible, "no old defeat popup");
            float d = _lc.Settings.countdownSeconds;
            Assert.AreEqual(Mathf.CeilToInt(d).ToString(), _lc.View.CountdownString);
            Assert.IsTrue(_lc.View.ReviveInteractable);
            Assert.IsFalse(_lc.View.RetryMode);
            Assert.AreEqual(_flow.TilesCleared + " / " + _flow.TotalTiles, _lc.View.ProgressString, "real tiles cleared");
            Assert.AreEqual(ReviveMode.Free, _lc.Provider.Mode);
            Assert.IsTrue(_lc.Cat.IsShown, "the crying cat is animating");
            var plan = _lc.Plan;
            Assert.AreEqual(3, plan.Length);
            float f0 = _lc.View.RadialFill;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.Less(_lc.View.RadialFill, f0, "the radial ring shrinks continuously");
            Assert.That(_lc.Remaining, Is.InRange(d - 1.1f, d - 0.3f));
            // a tap on the frozen board does nothing
            _flow.Board.Views.Values.First().OnPointerClick(null);
            yield return null;
            Assert.AreEqual(7, _flow.Session.Tray.Count);
        }

        [UnityTest]
        public IEnumerator Revive_ReturnsThreeTiles_ResumesSameLevel_OncePerAttempt()
        {
            yield return LoseLevel();
            int level = _flow.Level.levelNumber, cleared = _flow.TilesCleared;
            var plan = _lc.Plan.ToArray();
            int token = _flow.SessionToken;
            _lc.View.ReviveButton.onClick.Invoke();
            _lc.View.ReviveButton.onClick.Invoke(); // double tap
            Assert.AreEqual(1, _lc.ProviderRequests, "double tap requests once");
            yield return WaitFor(() => _flow.State == FlowState.Playing && !_lc.IsOpen, 10f, "revived");
            Assert.AreEqual(1, _lc.ReviveCount);
            Assert.AreEqual(token, _flow.SessionToken, "same attempt continues");
            Assert.AreEqual(level, _flow.Level.levelNumber);
            Assert.AreEqual(cleared, _flow.TilesCleared, "matches kept");
            Assert.AreEqual(4, _flow.Session.Tray.Count);
            Assert.AreEqual(4, _flow.Tray.Count);
            foreach (var id in plan)
            {
                Assert.IsTrue(_flow.Session.IsOnBoard(id), "tile " + id + " back on the board");
                Assert.IsTrue(_flow.Board.Views.ContainsKey(id), "view " + id + " reattached");
            }
            Assert.AreEqual(24 - _flow.TilesCleared - 4, _flow.Board.Views.Count, "no tile lost or duplicated");
            Assert.AreEqual(24 - _flow.TilesCleared, Object.FindObjectsByType<TileView>(FindObjectsSortMode.None).Length);
            Assert.IsTrue(_flow.ReviveUsed);
            Assert.IsNull(_flow.PlanRevive(3), "one revive per attempt");

            // losing again: the panel opens without a revive (TRY AGAIN) and the countdown restarts the level
            _lc.Settings.countdownSeconds = 1f;
            for (int guard = 0; guard < 40 && _flow.State != FlowState.Defeat; guard++)
            {
                yield return WaitFor(() => (_flow.State == FlowState.Playing && _flow.PendingMoves == 0) || _flow.State == FlowState.Defeat, 10f, "ready");
                if (_flow.State == FlowState.Defeat) break;
                var inTray = _flow.Session.Tray.Select(t => _flow.Session.Layout.Types[t]).ToList();
                var pick = _flow.Session.SelectableTiles().OrderBy(t => inTray.Count(x => x == _flow.Session.Layout.Types[t])).FirstOrDefault();
                _flow.Board.Views[pick].OnPointerClick(null);
                yield return WaitFor(() => _flow.State != FlowState.ResolvingMove && _flow.PendingMoves == 0, 10f, "resolved");
            }
            Assume.That(_flow.State, Is.EqualTo(FlowState.Defeat), "lost again");
            yield return WaitFor(() => _lc.State == LastChanceState.CountingDown, 10f, "second panel");
            Assert.IsTrue(_lc.View.RetryMode, "no second revive");
            yield return WaitFor(() => _flow.State == FlowState.Playing && !_lc.IsOpen, 10f, "restarted");
            Assert.IsFalse(_flow.ReviveUsed, "a fresh attempt gets its revive back");
            Assert.AreEqual(0, _flow.Session.Tray.Count);
        }

        [UnityTest]
        public IEnumerator Timeout_RestartsSameLevel_ReviveTapAfterTheDeadlineLoses()
        {
            double clock = 1000.0;
            _lc.Clock = () => clock;
            yield return LoseLevel();
            int level = _flow.Level.levelNumber;
            clock += _lc.Settings.countdownSeconds; // the deadline is reached …
            _lc.View.ReviveButton.onClick.Invoke(); // … and the tap lands on the same frame: the timeout wins
            Assert.AreEqual(LastChanceState.Restarting, _lc.State);
            Assert.AreEqual(0, _lc.ProviderRequests, "no revive after the deadline");
            Assert.IsFalse(_lc.View.ReviveInteractable);
            yield return WaitFor(() => _flow.State == FlowState.Playing && !_lc.IsOpen, 10f, "restarted");
            Assert.AreEqual(1, _lc.RestartCount);
            Assert.AreEqual(level, _flow.Level.levelNumber, "the same level, not Home / next");
            Assert.AreEqual(24, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Session.MatchesCompleted);
            Assert.AreEqual(0, _lc.ReviveCount);
        }

        [UnityTest]
        public IEnumerator Countdown_PausesInBackground_AndFailedProviderResumesIt()
        {
            double clock = 50.0;
            _lc.Clock = () => clock;
            _lc.ProviderOverride = new FailingProvider(); // e.g. an ad that was cancelled
            yield return LoseLevel();
            float d = _lc.Settings.countdownSeconds;
            clock += 1.5;
            yield return null;
            _lc.SimulateApplicationPause(true);
            clock += 60.0; // a minute in the background
            yield return null; yield return null;
            Assert.AreEqual(LastChanceState.CountingDown, _lc.State, "no restart while in the background");
            _lc.SimulateApplicationPause(false);
            yield return null;
            Assert.That(_lc.Remaining, Is.EqualTo(d - 1.5f).Within(0.05f), "resumes with the time that was left");

            // the provider fails: the countdown resumes from the same time, nothing is granted, REVIVE works again
            int token = _flow.SessionToken;
            _lc.View.ReviveButton.onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, _lc.ProviderRequests);
            Assert.AreEqual(LastChanceState.CountingDown, _lc.State);
            Assert.That(_lc.Remaining, Is.EqualTo(d - 1.5f).Within(0.05f));
            Assert.IsTrue(_lc.View.ReviveInteractable);
            Assert.AreEqual(FlowState.Defeat, _flow.State);
            Assert.AreEqual(token, _flow.SessionToken);
            Assert.AreEqual(7, _flow.Session.Tray.Count);
            clock += d - 1.4f;
            yield return WaitFor(() => _flow.State == FlowState.Playing && !_lc.IsOpen, 10f, "restarted after the resumed countdown");
            Assert.AreEqual(0, _lc.ReviveCount);
        }

        [UnityTest]
        public IEnumerator Coins_Mode_ChargesExactlyOnce()
        {
            var p = PlayerProgressService.Load(); p.coins = 500; PlayerProgressService.TrySave(p);
            _lc.Settings.reviveMode = ReviveMode.Coins;
            _lc.Settings.coinCost = 120;
            yield return LoseLevel();
            Assert.AreEqual(ReviveMode.Coins, _lc.Provider.Mode);
            _lc.View.ReviveButton.onClick.Invoke();
            _lc.View.ReviveButton.onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Playing && !_lc.IsOpen, 10f, "revived");
            Assert.AreEqual(380, EconomyService.Balance);
        }

        [UnityTest]
        public IEnumerator Home_FromLastChance_GoesHome_AndClosesEverything()
        {
            yield return LoseLevel();
            _lc.View.HomeButton.onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Home, 10f, "home");
            yield return WaitFor(() => !_lc.IsOpen, 5f, "closed");
            Assert.IsFalse(_lc.Cat.IsShown, "Animator / particles stopped");
            Assert.IsFalse(_lc.View.IsVisible);
            LogAssert.NoUnexpectedReceived();
        }

        private sealed class FailingProvider : IReviveProvider
        {
            public ReviveMode Mode => ReviveMode.RewardedAd;
            public bool IsAvailable => true;
            public int Cost => 0;
            public void Request(Action<bool> done) => done(false);
            public void Refund() { }
        }
    }
}

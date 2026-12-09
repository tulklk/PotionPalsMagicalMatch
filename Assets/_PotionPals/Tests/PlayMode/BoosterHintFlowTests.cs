using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PotionPals.Tests
{
    /// <summary>
    /// Idle booster hint in SCN_Main: after 10 s without a match a usable booster is suggested ("Try me!") and stays until a
    /// match or a booster; no hint without charges; picking a tile keeps it.
    /// </summary>
    public class BoosterHintFlowTests
    {
        private string _language;
        private GameFlowController _flow;
        private BoosterBarController _bar;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English);
            var p = TestProgress.ReturningPlayer();
            for (int l = 2; l <= 4; l++) ProgressRules.UnlockBoostersForLevel(p, l);
            p.undoCharges = 2; p.shuffleCharges = 2; p.magicMatchCharges = 2;
            TestProgress.Push(p);
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            yield return null;
            _flow = Find<GameFlowController>();
            _bar = Find<BoosterBarController>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            TestProgress.Pop();
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private static T Find<T>() where T : UnityEngine.Object => UnityEngine.Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);

        private static IEnumerator WaitFor(Func<bool> cond, float timeout = 8f, string what = "condition")
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private IEnumerator StartPlaying()
        {
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 8f, "level playing");
            Assert.IsNull(_flow.InputGate, "a free level (no tutorial step)");
        }

        [UnityTest]
        public IEnumerator NoMatchForAWhile_SuggestsAUsableBooster_UsingItEndsTheHint()
        {
            yield return StartPlaying();
            Assert.IsNull(_bar.Hinted, "no hint right away");
            Assert.Less(_bar.IdleSeconds, 10f);
            _bar.AdvanceIdle(10.5f);
            yield return WaitFor(() => _bar.Hinted != null, 2f, "booster suggested after the idle delay");
            var b = _bar.Button(_bar.Hinted.Value);
            Assert.IsTrue(b.Hinting);
            Assert.AreEqual("Try me!", b.HintText);
            Assert.AreEqual(BoosterVisualState.Available, b.State, "only a booster that can be used right now");
            yield return new WaitForSecondsRealtime(12f);
            Assert.IsTrue(b.Hinting, "the hint stays (no time-out) until a match or a booster");

            b.Button.onClick.Invoke();
            Assert.IsNull(_bar.Hinted, "tapping a booster ends the hint");
            Assert.IsFalse(b.Hinting);
        }

        [UnityTest]
        public IEnumerator NoCharges_NoHint_OneCharge_HintStaysUntilAMatch()
        {
            var p = PlayerProgressService.Load(); p.undoCharges = 0; p.shuffleCharges = 0; p.magicMatchCharges = 0; PlayerProgressService.Save(p);
            yield return StartPlaying();
            _bar.AdvanceIdle(60f);
            yield return null; yield return null;
            Assert.IsNull(_bar.Hinted, "nothing to suggest without charges");

            p = PlayerProgressService.Load(); p.shuffleCharges = 1; PlayerProgressService.Save(p);
            _bar.AdvanceIdle(60f);
            yield return WaitFor(() => _bar.Hinted == BoosterType.Shuffle, 2f, "the one booster with a charge");
            _flow.Board.Views[_flow.Session.SelectableTiles().First()].OnPointerClick(null); // picking a tile is not a match
            yield return null;
            Assert.AreEqual(BoosterType.Shuffle, _bar.Hinted, "the hint stays until a match / booster");
        }
    }
}

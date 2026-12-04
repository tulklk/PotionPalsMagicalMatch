using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>End-to-end flow in the real SCN_Main (time scaled ×4 to keep the suite short).</summary>
    public class GameFlowTests
    {
        private GameFlowController _flow;
        private bool _music, _sound;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _music = GameSettings.MusicEnabled; _sound = GameSettings.SoundEnabled;
            Time.timeScale = 4f;
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            _flow = Object.FindFirstObjectByType<GameFlowController>();
            Assert.NotNull(_flow);
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            GameSettings.MusicEnabled = _music; GameSettings.SoundEnabled = _sound;
        }

        private IEnumerator WaitFor(System.Func<bool> cond, float timeout = 10f)
        {
            float t = 0;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), "condition timed out");
        }

        private IEnumerator StartLevel()
        {
            yield return new WaitForSecondsRealtime(0.2f);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing);
        }

        private void Tap(int id) => _flow.Board.Views[id].OnPointerClick(null);

        private IEnumerator Play(int[] seq)
        {
            foreach (var id in seq)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing);
                Tap(id);
                yield return WaitFor(() => _flow.State != FlowState.ResolvingMove);
            }
        }

        private int[] Win() => LevelSolver.Analyze(_flow.Session.Layout, randomPlayouts: 0).WinningSequence;
        private int[] Lose() => LevelSolver.Analyze(_flow.Session.Layout, randomPlayouts: 0).LosingSequence;
        private static T Find<T>() where T : Object => Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);

        [UnityTest]
        public IEnumerator Play_StartsLevel_With24Tiles_EmptyTray()
        {
            Assert.AreEqual(FlowState.Home, _flow.State);
            yield return StartLevel();
            Assert.AreEqual(24, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Tray.Count);
            Assert.AreEqual(16, _flow.Board.Views.Values.Count(v => v.IsBlocked), "bottom layer starts blocked");
        }

        [UnityTest]
        public IEnumerator WinningSequence_ReachesVictory_ExactlyOnce()
        {
            yield return StartLevel();
            yield return Play(Win());
            yield return WaitFor(() => Find<ResultController>().IsVisible);
            Assert.AreEqual(FlowState.Victory, _flow.State);
            Assert.AreEqual(1, _flow.VictoryCount);
            Assert.AreEqual(0, _flow.DefeatCount);
            Assert.IsTrue(Find<ResultController>().LastWasVictory);
            Assert.AreEqual(8, _flow.Session.MatchesCompleted);
            Assert.AreEqual(0, _flow.Tray.Count);
            Assert.AreEqual(0, _flow.Board.Views.Count);
        }

        [UnityTest]
        public IEnumerator LosingSequence_ReachesDefeat_ExactlyOnce_AndIgnoresFurtherTaps()
        {
            yield return StartLevel();
            yield return Play(Lose());
            yield return WaitFor(() => Find<ResultController>().IsVisible);
            Assert.AreEqual(FlowState.Defeat, _flow.State);
            Assert.AreEqual(1, _flow.DefeatCount);
            Assert.AreEqual(7, _flow.Tray.Count);
            Assert.IsFalse(Find<ResultController>().LastWasVictory);
            var any = _flow.Board.Views.Values.First(v => !v.IsBlocked);
            any.OnPointerClick(null);
            yield return null;
            Assert.AreEqual(7, _flow.Session.Tray.Count);
            Assert.AreEqual(1, _flow.DefeatCount);
        }

        [UnityTest]
        public IEnumerator DoubleTap_And_RapidTaps_OnlyFirstIsAccepted()
        {
            yield return StartLevel();
            // hold the view objects (a real double tap hits the same view even after it left the board)
            var free = _flow.Session.SelectableTiles().Take(2).Select(id => _flow.Board.Views[id]).ToArray();
            free[0].OnPointerClick(null); free[0].OnPointerClick(null); free[1].OnPointerClick(null); // same frame
            Assert.AreEqual(1, _flow.Session.Tray.Count);
            yield return WaitFor(() => _flow.State == FlowState.Playing);
            Assert.AreEqual(1, _flow.Tray.Count);
            Assert.AreEqual(23, _flow.Board.Views.Count);
        }

        [UnityTest]
        public IEnumerator Replay_MidMove_ResetsEverything_WithoutStaleCallbacks()
        {
            yield return StartLevel();
            yield return Play(Win().Take(5).ToArray());
            Tap(_flow.Session.SelectableTiles().First()); // a move is in flight
            int token = _flow.SessionToken;
            _flow.Replay();
            Assert.Greater(_flow.SessionToken, token);
            yield return new WaitForSecondsRealtime(0.6f); // longer than any move animation
            Assert.AreEqual(FlowState.Playing, _flow.State);
            Assert.AreEqual(24, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Tray.Count);
            Assert.AreEqual(0, _flow.Session.Tray.Count);
            Assert.AreEqual(0, _flow.Session.MatchesCompleted);
            Assert.AreEqual(0, _flow.VictoryCount + _flow.DefeatCount);
            Assert.AreEqual(24, Object.FindObjectsByType<TileView>(FindObjectsSortMode.None).Length, "no orphan tile views");
        }

        [UnityTest]
        public IEnumerator Result_Replay_And_Home_Buttons_Work()
        {
            yield return StartLevel();
            yield return Play(Lose());
            var result = Find<ResultController>();
            yield return WaitFor(() => result.IsVisible);
            result.transform.Find("Panel/Content/ReplayButton").GetComponent<Button>().onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Playing && !result.IsVisible);
            Assert.AreEqual(24, _flow.Board.Views.Count);

            yield return Play(Lose());
            yield return WaitFor(() => result.IsVisible);
            result.transform.Find("Panel/Content/HomeButton").GetComponent<Button>().onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Home);
            Assert.IsFalse(Find<HomeScreenController>() == null);
            Assert.IsTrue(Find<HomeScreenController>().gameObject.activeInHierarchy);
            Assert.AreEqual(0, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Tray.Count);
            Assert.AreEqual(1, Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Count(c => c.isRootCanvas));
            Assert.AreEqual(1, Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length);
            Assert.AreEqual(1, Object.FindObjectsByType<AudioManager>(FindObjectsSortMode.None).Length);
        }

        [UnityTest]
        public IEnumerator SettingsPopup_PausesAndBlocksTileInput()
        {
            yield return StartLevel();
            var settings = Find<SettingsController>();
            GameObject.Find("Screen_Gameplay/SettingsButton").GetComponent<Button>().onClick.Invoke();
            yield return WaitFor(() => settings.Popup.IsOpen);
            Assert.AreEqual(FlowState.Paused, _flow.State);
            Assert.IsTrue(settings.Popup.GetComponent<CanvasGroup>().blocksRaycasts);
            Assert.IsTrue(settings.transform.Find("Dimmer").GetComponent<Image>().raycastTarget, "dimmer swallows taps behind the popup");
            Assert.IsTrue(settings.HomeButton.gameObject.activeSelf, "in-game settings offer Home");
            Tap(_flow.Session.SelectableTiles().First());
            Assert.AreEqual(0, _flow.Session.Tray.Count, "taps while paused are ignored");
            settings.Popup.Hide();
            yield return WaitFor(() => _flow.State == FlowState.Playing);
        }

        [UnityTest]
        public IEnumerator SettingsToggles_ControlAudio_AndPersist()
        {
            var settings = Find<SettingsController>();
            var audio = Find<AudioManager>();
            settings.Open(false); // from Home: no in-game Home button
            yield return WaitFor(() => settings.Popup.IsOpen);
            Assert.IsFalse(settings.HomeButton.gameObject.activeSelf);
            settings.MusicToggle.isOn = false;
            settings.SoundToggle.isOn = false;
            yield return null;
            Assert.IsTrue(audio.MusicSource.mute);
            Assert.IsTrue(audio.SfxSource.mute);
            Assert.IsFalse(GameSettings.MusicEnabled);
            Assert.IsFalse(GameSettings.SoundEnabled);
            settings.MusicToggle.isOn = true;
            settings.SoundToggle.isOn = true;
            yield return null;
            Assert.IsFalse(audio.MusicSource.mute);
            Assert.IsTrue(audio.MusicSource.isPlaying, "BGM is playing");
            audio.Play(Sfx.Match);
            Assert.AreEqual(Sfx.Match, audio.LastPlayed);
        }

        [UnityTest]
        public IEnumerator Home_FromSettings_ReturnsToCleanHome_AndCanPlayAgain()
        {
            yield return StartLevel();
            yield return Play(Win().Take(4).ToArray());
            var settings = Find<SettingsController>();
            GameObject.Find("Screen_Gameplay/SettingsButton").GetComponent<Button>().onClick.Invoke();
            yield return WaitFor(() => settings.Popup.IsOpen);
            settings.HomeButton.onClick.Invoke();
            yield return WaitFor(() => _flow.State == FlowState.Home);
            Assert.AreEqual(0, _flow.Board.Views.Count);
            yield return StartLevel();
            Assert.AreEqual(24, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Session.MatchesCompleted);
            LogAssert.NoUnexpectedReceived();
        }
    }
}

using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.LastChance;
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
        private bool _music, _sound, _haptics;
        private string _language;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _music = GameSettings.MusicEnabled; _sound = GameSettings.SoundEnabled; _haptics = GameSettings.HapticsEnabled; _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English); // assertions read English copy
            Time.timeScale = 4f;
            TestProgress.Push(TestProgress.ReturningPlayer()); // FTUE done: no guided gate on the Level 1 rules tests
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            _flow = Object.FindFirstObjectByType<GameFlowController>();
            Assert.NotNull(_flow);
            _flow.PlayLevelProvider = null; // PLAY keeps the serialized Level 1 (the test's 24-tile board)
        }

        [TearDown]
        public void TearDown()
        {
            TestProgress.Pop();
            Time.timeScale = 1f;
            GameSettings.MusicEnabled = _music; GameSettings.SoundEnabled = _sound; GameSettings.HapticsEnabled = _haptics;
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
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
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
        }

        private void Tap(int id) => _flow.Board.Views[id].OnPointerClick(null);

        private IEnumerator Play(int[] seq)
        {
            foreach (var id in seq)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
                Tap(id);
                yield return WaitFor(() => _flow.State != FlowState.ResolvingMove && _flow.PendingMoves == 0);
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
            // a campaign win opens the celebration screen (rigged cat, dark backdrop) in result mode: REPLAY + Home
            var victory = Find<VictoryScreenController>();
            yield return WaitFor(() => victory.IsVisible);
            Assert.IsTrue(victory.Current.ResultMode);
            Assert.IsFalse(Find<ResultController>().IsVisible, "the old result popup stays for defeats only");
            Assert.AreEqual(FlowState.Victory, _flow.State);
            Assert.AreEqual(1, _flow.VictoryCount);
            Assert.AreEqual(0, _flow.DefeatCount);
            Assert.IsTrue(victory.GetComponentsInChildren<Button>(true).Any(b => b.name == "HomeCTA" && b.gameObject.activeInHierarchy), "a big HOME button next to REPLAY");
            Assert.AreEqual(8, _flow.Session.MatchesCompleted);
            Assert.AreEqual(0, _flow.Tray.Count);
            Assert.AreEqual(0, _flow.Board.Views.Count);
        }

        [UnityTest]
        public IEnumerator LosingSequence_ReachesDefeat_ExactlyOnce_AndIgnoresFurtherTaps()
        {
            yield return StartLevel();
            yield return Play(Lose());
            var lc = Find<LastChanceController>();
            yield return WaitFor(() => lc.State == LastChanceState.CountingDown);
            Assert.IsFalse(Find<ResultController>().IsVisible, "the Last Chance panel replaces the old defeat popup");
            Assert.AreEqual(FlowState.Defeat, _flow.State);
            Assert.AreEqual(1, _flow.DefeatCount);
            Assert.AreEqual(7, _flow.Tray.Count);
            Assert.AreEqual(1, lc.PresentCount);
            var any = _flow.Board.Views.Values.First(v => !v.IsBlocked);
            any.OnPointerClick(null);
            yield return null;
            Assert.AreEqual(7, _flow.Session.Tray.Count);
            Assert.AreEqual(1, _flow.DefeatCount);
        }

        [UnityTest]
        public IEnumerator DoubleTap_CountsOnce_AndRapidTapsOnOtherTiles_AreAccepted()
        {
            yield return StartLevel();
            // hold the view objects (a real double tap hits the same view even after it left the board)
            var free = _flow.Session.SelectableTiles().Take(2).Select(id => _flow.Board.Views[id]).ToArray();
            free[0].OnPointerClick(null); free[0].OnPointerClick(null); free[1].OnPointerClick(null); // same frame
            Assert.AreEqual(2, _flow.Session.Tray.Count, "the double tap counts once; the next tile does not wait for the flight");
            Assert.AreEqual(FlowState.Playing, _flow.State, "no input lock between picks");
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Assert.AreEqual(2, _flow.Tray.Count);
            Assert.AreEqual(22, _flow.Board.Views.Count);
        }

        [UnityTest]
        public IEnumerator RapidTaps_WithoutWaiting_KeepTrayAligned_AndWinOnce()
        {
            yield return StartLevel();
            var win = Win();
            float t = 0f;
            for (int k = 0; k < win.Length; k++)
            {
                int id = win[k];
                // one tap per frame, no waiting for flights / bursts (a tap is only refused while the tray is visually full)
                while (_flow.Session.IsOnBoard(id))
                {
                    Assert.Less(t, 20f, "rapid tapping got stuck at pick " + k + " in state " + _flow.State);
                    if (_flow.State == FlowState.Playing) Tap(id);
                    t += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (k == 4)
                {
                    yield return WaitFor(() => _flow.PendingMoves == 0);
                    yield return new WaitForSecondsRealtime(0.4f); // cosmetic tray slides may finish a moment after the last pick
                    int i = 0;
                    foreach (var tid in _flow.Session.Tray)
                    {
                        var rt = (RectTransform)_flow.Tray.Tiles[tid].transform;
                        Assert.Less(Vector2.Distance(rt.anchoredPosition, _flow.Tray.SlotPosition(i)), 0.5f, "slot " + i + " after rapid taps");
                        i++;
                    }
                    Assert.AreEqual(_flow.Session.Tray.Count, _flow.Tray.Count, "view tray matches the rules");
                    // no ghost tile after the bursts, no two tiles stacked on one slot
                    var live = _flow.Tray.TileLayer.GetComponentsInChildren<TileView>(false);
                    Assert.AreEqual(_flow.Session.Tray.Count, live.Length, "no ghost tile left in the tray layer");
                    var spots = live.Select(v => ((RectTransform)v.transform).anchoredPosition).ToArray();
                    for (int a = 0; a < spots.Length; a++)
                        for (int b = a + 1; b < spots.Length; b++)
                            Assert.Greater(Vector2.Distance(spots[a], spots[b]), 20f, "two tray tiles overlap");
                }
            }
            yield return WaitFor(() => _flow.State == FlowState.Victory, 15f);
            Assert.AreEqual(1, _flow.VictoryCount, "victory fires exactly once");
            Assert.AreEqual(0, _flow.PendingMoves);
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
        public IEnumerator LastChance_Timeout_RestartsTheLevel_And_Home_Works()
        {
            yield return StartLevel();
            var lc = Find<LastChanceController>();
            lc.Settings.countdownSeconds = 1f; // short decision window for the suite
            yield return Play(Lose());
            yield return WaitFor(() => lc.State == LastChanceState.CountingDown);
            yield return WaitFor(() => _flow.State == FlowState.Playing && !lc.IsOpen, 10f); // no tap: the same level restarts
            Assert.AreEqual(1, lc.RestartCount);
            Assert.AreEqual(24, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Tray.Count);
            Assert.IsFalse(Find<ResultController>().IsVisible);

            yield return Play(Lose());
            yield return WaitFor(() => lc.State == LastChanceState.CountingDown);
            lc.View.HomeButton.onClick.Invoke();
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
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
        }

        [UnityTest]
        public IEnumerator Settings_OpenedMidFlight_StaysPaused_TileStillLands_ThenResumes()
        {
            yield return StartLevel();
            var settings = Find<SettingsController>();
            int id = _flow.Session.SelectableTiles().First();
            Tap(id);
            Assert.AreEqual(1, _flow.PendingMoves, "the tile is in the air");
            GameObject.Find("Screen_Gameplay/SettingsButton").GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(FlowState.Paused, _flow.State, "Settings can open mid-animation");
            yield return WaitFor(() => _flow.PendingMoves == 0);
            yield return null;
            Assert.AreEqual(FlowState.Paused, _flow.State, "the finished pick does not unpause the game behind Settings");
            Assert.AreEqual(1, _flow.Tray.Count);
            var rt = (RectTransform)_flow.Tray.Tiles[id].transform;
            Assert.Less(Vector2.Distance(rt.anchoredPosition, _flow.Tray.SlotPosition(0)), 0.5f, "the tile still landed exactly on its slot");
            settings.Popup.Hide();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            Tap(_flow.Session.SelectableTiles().First());
            Assert.AreEqual(2, _flow.Session.Tray.Count, "input works again after closing Settings");
            yield return WaitFor(() => _flow.PendingMoves == 0);
        }

        [UnityTest]
        public IEnumerator SettingsSwitches_ControlAudioAndHaptics_AndPersist()
        {
            var settings = Find<SettingsController>();
            var audio = Find<AudioManager>();
            settings.Open(false); // from Home: no Home button, primary CTA = DONE
            yield return WaitFor(() => settings.Popup.IsOpen);
            Assert.IsFalse(settings.HomeButton.gameObject.activeSelf);
            Assert.AreEqual("done", settings.PrimaryKey);
            Assert.IsFalse(settings.Alerts.gameObject.activeSelf, "no notification system: Alerts is hidden, never a fake switch");
            settings.Music.Set(false);
            settings.Sound.Set(false);
            settings.HapticsToggle.Set(false);
            yield return null;
            Assert.IsTrue(audio.MusicSource.mute);
            Assert.IsTrue(audio.SfxSource.mute);
            Assert.IsFalse(GameSettings.MusicEnabled);
            Assert.IsFalse(GameSettings.SoundEnabled);
            Assert.IsFalse(GameSettings.HapticsEnabled);
            int before = Haptics.RequestCount;
            Haptics.Play(Haptics.Strength.Medium);
            Assert.AreEqual(before, Haptics.RequestCount, "no vibration while Haptics is off");
            Assert.AreEqual(settings.Music.Badge.sprite.name, "Settings_Badge_Off");
            settings.Music.Set(true);
            settings.Sound.Set(true);
            settings.HapticsToggle.Set(true);
            yield return null;
            Assert.IsFalse(audio.MusicSource.mute);
            Assert.IsTrue(audio.MusicSource.isPlaying, "BGM is playing");
            audio.Play(Sfx.Match);
            Assert.AreEqual(Sfx.Match, audio.LastPlayed);
            Assert.Greater(Haptics.RequestCount, before, "turning Haptics on gives a light confirmation buzz");
            settings.Popup.Hide();
        }

        [UnityTest]
        public IEnumerator Language_SwitchesUiImmediately_AndPersists_WithoutTouchingProgress()
        {
            yield return StartLevel();
            yield return Play(Win().Take(3).ToArray());
            int matches = _flow.Session.MatchesCompleted;
            var settings = Find<SettingsController>();
            GameObject.Find("Screen_Gameplay/SettingsButton").GetComponent<Button>().onClick.Invoke();
            yield return WaitFor(() => settings.Popup.IsOpen);
            Assert.AreEqual("resume", settings.PrimaryKey);
            settings.OpenLanguage();
            yield return WaitFor(() => settings.LanguagePopup.IsOpen);
            settings.ChooseLanguage(Loc.Vietnamese);
            yield return null;
            Assert.AreEqual(Loc.Vietnamese, GameSettings.Language, "choice saved");
            var level = GameObject.Find("Screen_Gameplay/LevelPlate").GetComponentInChildren<TMPro.TextMeshProUGUI>();
            StringAssert.StartsWith("MÀN", level.text, "HUD re-rendered at once");
            var title = settings.transform.Find("Panel/Header/ST_Title").GetComponent<TMPro.TextMeshProUGUI>();
            Assert.AreEqual("CÀI ĐẶT", title.text);
            Assert.AreEqual(matches, _flow.Session.MatchesCompleted, "switching language never resets the level");
            settings.ChooseLanguage(Loc.English);
            yield return null;
            StringAssert.StartsWith("LEVEL", level.text);
            settings.Popup.Hide();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
        }

        [UnityTest]
        public IEnumerator Home_FromSettings_AsksToConfirm_ThenReturnsToCleanHome()
        {
            yield return StartLevel();
            yield return Play(Win().Take(4).ToArray());
            var settings = Find<SettingsController>();
            GameObject.Find("Screen_Gameplay/SettingsButton").GetComponent<Button>().onClick.Invoke();
            yield return WaitFor(() => settings.Popup.IsOpen);
            settings.HomeButton.onClick.Invoke();
            yield return WaitFor(() => settings.ConfirmPopup.IsOpen);
            Assert.AreEqual(FlowState.Paused, _flow.State, "Home only asks first");
            settings.ConfirmPopup.GetComponentsInChildren<Button>(true).First(b => b.name == "CancelButton").onClick.Invoke();
            yield return WaitFor(() => !settings.ConfirmPopup.IsOpen);
            Assert.AreEqual(FlowState.Paused, _flow.State, "Cancel keeps the level");
            settings.HomeButton.onClick.Invoke();
            yield return WaitFor(() => settings.ConfirmPopup.IsOpen);
            settings.ConfirmLeave();
            yield return WaitFor(() => _flow.State == FlowState.Home);
            Assert.AreEqual(0, _flow.Board.Views.Count);
            yield return StartLevel();
            Assert.AreEqual(24, _flow.Board.Views.Count);
            Assert.AreEqual(0, _flow.Session.MatchesCompleted);
            LogAssert.NoUnexpectedReceived();
        }
    }
}

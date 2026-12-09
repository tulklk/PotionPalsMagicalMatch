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
    /// <summary>Phase 3: material lifecycle, VFX pooling, flight accuracy, cauldron / mascot / warning reactions, audio routing.</summary>
    public class Phase3PolishTests
    {
        private GameFlowController _flow;
        private GameFeedbackController _fb;
        private bool _music, _sound;
        private string _language;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _music = GameSettings.MusicEnabled; _sound = GameSettings.SoundEnabled; _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English); // assertions read English copy
            GameSettings.MusicEnabled = true; GameSettings.SoundEnabled = true;
            Time.timeScale = 3f;
            TestProgress.Push(TestProgress.ReturningPlayer());
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            _flow = Object.FindFirstObjectByType<GameFlowController>();
            _fb = Object.FindFirstObjectByType<GameFeedbackController>();
            _flow.PlayLevelProvider = null;
        }

        [TearDown]
        public void TearDown()
        {
            TestProgress.Pop();
            Time.timeScale = 1f;
            GameSettings.MusicEnabled = _music; GameSettings.SoundEnabled = _sound;
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private IEnumerator WaitFor(System.Func<bool> c, float timeout = 10f)
        {
            float t = 0; while (!c() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(c(), "timed out");
        }

        private IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(0.2f);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
        }

        private IEnumerator Play(System.Collections.Generic.IEnumerable<int> ids)
        {
            foreach (var id in ids)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
                _flow.Board.Views[id].OnPointerClick(null);
                yield return WaitFor(() => _flow.State != FlowState.ResolvingMove && _flow.PendingMoves == 0);
            }
        }

        private int[] Win() => LevelSolver.Analyze(_flow.Session.Layout, randomPlayouts: 0).WinningSequence;
        private int[] Lose() => LevelSolver.Analyze(_flow.Session.Layout, randomPlayouts: 0).LosingSequence;

        [UnityTest]
        public IEnumerator Feedback_IsWired()
        {
            Assert.NotNull(_fb, "GameFeedbackController in SCN_Main");
            Assert.NotNull(_fb.Cauldron); Assert.NotNull(_fb.Mascot); Assert.NotNull(_fb.Pool);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Tiles_ShareOneDissolveMaterial_NoInstances()
        {
            yield return Start();
            var mats = _flow.Board.Views.Values.SelectMany(v => v.GetComponentsInChildren<Image>(true))
                           .Where(i => i.name == "Base" || i.name == "IngredientIcon").Select(i => i.material).Distinct().ToArray();
            Assert.AreEqual(1, mats.Length, "all tile Base/Icon images share one material");
            Assert.That(mats[0].shader.name, Is.EqualTo("PotionPals/UI/TileDissolve"));
            Assert.IsFalse(mats[0].name.Contains("Instance"));
        }

        [UnityTest]
        public IEnumerator NoMaterialOrVfxLeak_AcrossReplays()
        {
            yield return Start();
            yield return Play(Win().Take(9));                // includes matches → dissolve, bursts, energy
            _flow.Replay();
            yield return new WaitForSecondsRealtime(1.2f);
            int mats = Resources.FindObjectsOfTypeAll<Material>().Length;
            int instances = _fb.Pool.InstanceCount;
            yield return Play(Win().Take(9));
            _flow.Replay();
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.AreEqual(mats, Resources.FindObjectsOfTypeAll<Material>().Length, "material count stable across sessions");
            // reuse, not per-spawn instantiation: peak overlap may differ by an effect or two between sessions (frame timing), a leak would add dozens
            Assert.LessOrEqual(_fb.Pool.InstanceCount, instances + 2, "VFX pool reuses instances instead of instantiating");
            Assert.AreEqual(0, _fb.Pool.ActiveCount, "Replay recycles every active effect");
        }

        [UnityTest]
        public IEnumerator Flight_LandsExactlyOnItsSlot()
        {
            yield return Start();
            yield return Play(Win().Take(2));
            yield return new WaitForSecondsRealtime(0.5f);
            int i = 0;
            foreach (var id in _flow.Session.Tray)
            {
                var rt = (RectTransform)_flow.Tray.Tiles[id].transform;
                Assert.Less(Vector2.Distance(rt.anchoredPosition, _flow.Tray.SlotPosition(i)), 0.5f, "slot " + i);
                Assert.Less(Quaternion.Angle(rt.localRotation, Quaternion.identity), 0.1f);
                i++;
            }
        }

        [UnityTest]
        public IEnumerator Cauldron_GrowsWithProgress_AndResetsOnReplay()
        {
            yield return Start();
            float baseRate = _fb.Cauldron.BubbleRate;
            var win = Win();
            int k = 0;
            while (_flow.Session.MatchesCompleted < 2) { yield return Play(new[] { win[k] }); k++; }
            yield return new WaitForSecondsRealtime(0.8f);  // energy flight
            Assert.AreEqual(2f / 8f, _fb.Cauldron.Progress, 1e-4f);
            Assert.Greater(_fb.Cauldron.BubbleRate, baseRate);
            _flow.Replay();
            yield return null;
            Assert.AreEqual(0f, _fb.Cauldron.Progress);
            Assert.AreEqual(baseRate, _fb.Cauldron.BubbleRate, 1e-3f);
            Assert.AreEqual(MascotView.Mood.Idle, _fb.Mascot.Current);
        }

        [UnityTest]
        public IEnumerator TrayWarning_At5And6_MascotWorried_ThenSadOnDefeat()
        {
            yield return Start();
            var lose = Lose();
            foreach (var id in lose)
            {
                yield return Play(new[] { id });
                int n = _flow.Session.Tray.Count;
                if (_flow.State == FlowState.Defeat) break;
                if (n == 5) Assert.AreEqual(1, _fb.WarningLevel, "5 tiles → soft warning");
                if (n == 6) { Assert.AreEqual(2, _fb.WarningLevel, "6 tiles → strong warning"); Assert.AreEqual(MascotView.Mood.Worried, _fb.Mascot.Current); }
            }
            yield return WaitFor(() => _flow.State == FlowState.Defeat);
            Assert.AreEqual(MascotView.Mood.Sad, _fb.Mascot.Current);
            _flow.Replay();
            yield return null;
            Assert.AreEqual(0, _fb.WarningLevel);
        }

        [UnityTest]
        public IEnumerator Music_SwitchesToGameplay_AndDoesNotRestartWhenPopupOpens()
        {
            var audio = Object.FindFirstObjectByType<AudioManager>();
            var homeClip = audio.CurrentMusic;
            Assert.NotNull(homeClip);
            yield return Start();
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreNotEqual(homeClip, audio.CurrentMusic, "gameplay loop after Play");
            var clip = audio.CurrentMusic; float t0 = audio.MusicSource.time;
            GameObject.Find("Screen_Gameplay/SettingsButton").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreSame(clip, audio.CurrentMusic);
            Assert.Greater(audio.MusicSource.time, t0, "music kept playing (no restart)");
        }

        [UnityTest]
        public IEnumerator SettingsToggles_MuteWholeMixerGroups()
        {
            var audio = Object.FindFirstObjectByType<AudioManager>();
            Assert.NotNull(audio.Mixer, "AM_PotionPals mixer assigned");
            audio.SetMusicEnabled(false); audio.SetSoundEnabled(false);
            yield return null;
            Assert.IsTrue(audio.Mixer.GetFloat("MusicVolume", out var m) && m <= -79f);
            Assert.IsTrue(audio.Mixer.GetFloat("SFXVolume", out var s) && s <= -79f);
            audio.SetMusicEnabled(true); audio.SetSoundEnabled(true);
            yield return null;
            Assert.IsTrue(audio.Mixer.GetFloat("MusicVolume", out m) && Mathf.Abs(m) < 0.01f);
            Assert.IsTrue(audio.Mixer.GetFloat("SFXVolume", out s) && Mathf.Abs(s) < 0.01f);
        }

        [UnityTest]
        public IEnumerator ScreenTransition_CoversThenClears()
        {
            var tr = Object.FindFirstObjectByType<ScreenTransition>(FindObjectsInactive.Include);
            Assert.NotNull(tr);
            yield return new WaitForSecondsRealtime(0.2f);
            _flow.StartLevel();
            yield return WaitFor(() => tr.IsVisible, 2f);
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0);
            yield return WaitFor(() => !tr.IsVisible, 3f);
            LogAssert.NoUnexpectedReceived();
        }
    }
}

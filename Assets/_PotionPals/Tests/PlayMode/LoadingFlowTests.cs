using System.Collections;
using System.Reflection;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.Loading;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PotionPals.Tests
{
    public class LoadingFlowTests
    {
        private PlayerProgressData _saved;

        [SetUp] public void SetUp() => _saved = PlayerProgressService.Load();
        [TearDown] public void TearDown() => PlayerProgressService.Save(_saved);

        /// <summary>LoadScene is deferred to end of frame: wait until SCN_Loading is really the active scene
        /// (a previous test may have left SCN_Main active).</summary>
        private static IEnumerator BootLoadingScene()
        {
            SceneManager.LoadScene("SCN_Loading");
            float t = 0f;
            while (SceneManager.GetActiveScene().name != "SCN_Loading" && t < 5f) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual("SCN_Loading", SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator BootFromLoading_ReachesHome_WithMonotonicProgress_AndNoDuplicates()
        {
            PlayerProgressService.Save(new PlayerProgressData(4, true, true)); // returning player
            yield return BootLoadingScene();
            var controller = Object.FindFirstObjectByType<LoadingController>();
            Assert.NotNull(controller);
            float last = 0f; bool monotonic = true; bool reached100 = false;
            controller.ProgressChanged += p => { if (p < last) monotonic = false; last = p; if (p >= 0.999f) reached100 = true; };

            float t = 0f;
            while (SceneManager.GetActiveScene().name != "SCN_Main" && t < 15f) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual("SCN_Main", SceneManager.GetActiveScene().name, "SCN_Main activated (no hang at 90 %)");
            Assert.IsTrue(monotonic, "displayed progress never decreases");
            Assert.IsTrue(reached100);
            yield return null;

            var flow = Object.FindFirstObjectByType<GameFlowController>();
            Assert.NotNull(flow);
            Assert.AreEqual(FlowState.Home, flow.State);
            Assert.AreEqual(StartupRouteKind.Home, flow.LastStartupRoute.Kind);
            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length);
            Assert.AreEqual(1, Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None).Length);
            Assert.IsNull(Object.FindFirstObjectByType<LoadingController>(), "loading scene fully unloaded");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator FreshInstall_RoutesStraightIntoTutorialLevel1_WithoutShowingHome()
        {
            PlayerProgressService.ResetProgress();
            yield return BootLoadingScene();
            float t = 0f;
            while (SceneManager.GetActiveScene().name != "SCN_Main" && t < 15f) { t += Time.unscaledDeltaTime; yield return null; }
            yield return null;
            var flow = Object.FindFirstObjectByType<GameFlowController>();
            Assert.AreEqual(StartupRouteKind.Tutorial, flow.LastStartupRoute.Kind);
            Assert.AreEqual(1, flow.LastStartupRoute.TutorialLevel);
            Assert.AreEqual(1, flow.Level.levelNumber);
            Assert.That(flow.State, Is.EqualTo(FlowState.Playing).Or.EqualTo(FlowState.Transitioning));
            Assert.IsNull(Object.FindFirstObjectByType<HomeScreenController>(), "Home screen never activated (no flicker)");
            Assert.IsFalse(PlayerProgressService.Load().FtueCompleted, "starting the tutorial never marks the FTUE complete");
        }

        [UnityTest]
        public IEnumerator MissingScene_ShowsFailure_AndRetryIsSafe()
        {
            var go = new GameObject("LoaderUnderTest");
            go.SetActive(false);
            var c = go.AddComponent<LoadingController>();
            typeof(LoadingController).GetField("autoStart", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(c, false);
            // the failure is provoked on purpose: keep the Console clean (LastError and Phase still report it)
            typeof(LoadingController).GetField("logFailures", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(c, false);
            go.SetActive(true);
            yield return null;
            c.Begin("SCN_DoesNotExist");
            float t = 0f;
            while (c.CurrentPhase != LoadingController.Phase.Failed && t < 3f) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual(LoadingController.Phase.Failed, c.CurrentPhase);
            StringAssert.Contains("SCN_DoesNotExist", c.LastError);
            c.Retry();
            c.Retry(); // double tap: second call ignored while running
            t = 0f;
            while (c.CurrentPhase != LoadingController.Phase.Failed && t < 3f) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.AreEqual(LoadingController.Phase.Failed, c.CurrentPhase, "retry ran again and failed cleanly (no hang)");
            LogAssert.NoUnexpectedReceived();
            Object.Destroy(go);
        }
    }
}

using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.Loading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    public class LoadingTests
    {
        // ---------------------------------------------------------------- FTUE routing contract
        [Test] public void FreshInstall_RoutesToTutorial1() => Assert.AreEqual("Tutorial L1", StartupRouter.Resolve(PlayerProgressData.FreshInstall).ToString());
        [Test] public void TutorialInProgress_RoutesToNextLevel() => Assert.AreEqual("Tutorial L3", StartupRouter.Resolve(new PlayerProgressData(2, false, false)).ToString());
        [Test] public void Tutorial4DoneRewardPending_RoutesToApprenticeReward() =>
            Assert.AreEqual(StartupRouteKind.ApprenticeReward, StartupRouter.Resolve(new PlayerProgressData(4, false, false)).Kind);
        [Test] public void FtueCompleted_RoutesHome() => Assert.AreEqual(StartupRouteKind.Home, StartupRouter.Resolve(new PlayerProgressData(4, true, true)).Kind);

        [Test]
        public void StartupContext_IsConsumedOnce()
        {
            StartupContext.Set(StartupRoute.Tutorial(2));
            Assert.IsTrue(StartupContext.TryConsume(out var r));
            Assert.AreEqual(2, r.TutorialLevel);
            Assert.IsFalse(StartupContext.TryConsume(out _));
        }

        [Test]
        public void PlayerProgress_PersistsAndResetsOnlyItsOwnKeys()
        {
            var before = PlayerProgressService.Load();
            bool music = GameSettings.MusicEnabled;
            try
            {
                PlayerProgressService.Save(new PlayerProgressData(3, false, false));
                Assert.AreEqual(3, PlayerProgressService.Load().TutorialLevelsCompleted);
                PlayerProgressService.ResetProgress();
                Assert.AreEqual(0, PlayerProgressService.Load().TutorialLevelsCompleted);
                Assert.AreEqual(music, GameSettings.MusicEnabled, "settings untouched (no DeleteAll)");
            }
            finally { PlayerProgressService.Save(before); }
        }

        // ---------------------------------------------------------------- scene structure / bindings
        [Test]
        public void LoadingScene_IsFirstInBuildList()
        {
            var s = EditorBuildSettings.scenes;
            Assert.AreEqual(PotionPalsPaths.LoadingScene, s[0].path); Assert.IsTrue(s[0].enabled);
            Assert.AreEqual(PotionPalsPaths.MainScene, s[1].path); Assert.IsTrue(s[1].enabled);
        }

        [Test]
        public void LoadingScene_BindsTheFiveLoadingAssets_AndHasNoDuplicates()
        {
            var scene = EditorSceneManager.OpenScene(PotionPalsPaths.LoadingScene, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                T[] All<T>() where T : Component => roots.SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
                var sprites = All<Image>().Where(i => i.sprite != null).Select(i => AssetDatabase.GetAssetPath(i.sprite)).ToList();
                foreach (var p in new[] { PotionPalsLoadingBuilder.BG, PotionPalsLoadingBuilder.Cat, PotionPalsLoadingBuilder.Moon,
                                          PotionPalsLoadingBuilder.Cloud1, PotionPalsLoadingBuilder.Cloud2, PA.Logo })
                    Assert.Contains(p, sprites, p);
                Assert.AreEqual(1, All<AudioListener>().Length);
                Assert.AreEqual(1, All<UnityEngine.EventSystems.EventSystem>().Length);
                Assert.AreEqual(1, All<LoadingController>().Length);
                Assert.AreEqual(1, All<GameBootstrap>().Length);
                var bg = All<Image>().First(i => AssetDatabase.GetAssetPath(i.sprite) == PotionPalsLoadingBuilder.BG);
                Assert.AreEqual(AspectRatioFitter.AspectMode.EnvelopeParent, bg.GetComponent<AspectRatioFitter>().aspectMode, "background cover-fit, never stretched");
                var decorRoots = new[] { "BackgroundRoot", "CelestialRoot", "CloudBackRoot", "CharacterRoot", "CloudFrontRoot", "LoadingTip", "GameLogo", "ProgressBarRoot", "StatusRow" };
                foreach (var img in All<Image>())
                    for (var p = img.transform; p != null; p = p.parent)
                        if (System.Array.IndexOf(decorRoots, p.name) >= 0) { Assert.IsFalse(img.raycastTarget, "decor raycast off: " + img.name); break; }
                var view = All<LoadingScreenView>().Single();
                var so = new SerializedObject(view);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.name != "m_Script")
                        Assert.NotNull(it.objectReferenceValue, "LoadingScreenView." + it.propertyPath);
                foreach (var t in roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
                    Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), t.name);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

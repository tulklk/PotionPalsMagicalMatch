using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>Settings redesign: 23 new sprites (incl. the squarer secondary button), localization tables, preference persistence, popup wiring (new art only).</summary>
    public class SettingsTests
    {
        [Test]
        public void SettingsArt_23NewSprites_WithMobileImportSettings()
        {
            Assert.AreEqual(23, PotionPalsSettingsArt.All.Length);
            foreach (var path in PotionPalsSettingsArt.All)
            {
                StringAssert.StartsWith(PotionPalsSettingsArt.Root + "/", path);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.NotNull(imp, path + " imported");
                Assert.AreEqual(TextureImporterType.Sprite, imp.textureType, path);
                Assert.IsTrue(imp.alphaIsTransparency, path);
                Assert.IsFalse(imp.mipmapEnabled, path);
                Assert.IsFalse(imp.isReadable, path);
                Assert.AreEqual(TextureWrapMode.Clamp, imp.wrapMode, path);
                Assert.LessOrEqual(imp.maxTextureSize, 1024, path + ": no oversized textures");
                Assert.NotNull(AssetDatabase.LoadAssetAtPath<Sprite>(path), path);
            }
            foreach (var nine in new[] { PotionPalsSettingsArt.PanelBG, PotionPalsSettingsArt.SectionBG, PotionPalsSettingsArt.BtnPrimary, PotionPalsSettingsArt.BtnSecondary, PotionPalsSettingsArt.BtnSecondarySquare })
                Assert.AreNotEqual(Vector4.zero, ((TextureImporter)AssetImporter.GetAtPath(nine)).spriteBorder, nine + " is 9-sliced");
        }

        [Test]
        public void Localization_EveryKeyHasVietnamese_AndLinesTranslate()
        {
            foreach (var k in Loc.Keys) Assert.IsTrue(Loc.HasVietnamese(k), "missing Vietnamese for " + k);
            string saved = GameSettings.Language;
            try
            {
                int changed = 0;
                System.Action count = () => changed++;
                Loc.Changed += count;
                Loc.SetLanguage(Loc.English);
                Loc.SetLanguage(Loc.Vietnamese);
                Assert.AreEqual(Loc.Vietnamese, GameSettings.Language, "persisted");
                Assert.GreaterOrEqual(changed, 1, "listeners re-render on change");
                Assert.AreEqual("MÀN 3", Loc.T("level_n", 3));
                Assert.AreEqual("MÀN 4", Loc.Line("LEVEL 4"), "dynamic English labels map through patterns");
                Assert.AreEqual("Chạm vào ba nguyên liệu giống nhau!", Loc.Line("Tap three matching ingredients!"));
                Assert.AreEqual("Some unknown line", Loc.Line("Some unknown line"), "unknown copy passes through");
                Loc.SetLanguage(Loc.English);
                Assert.AreEqual("LEVEL 3", Loc.T("level_n", 3));
                Assert.AreEqual("Tap three matching ingredients!", Loc.Line("Tap three matching ingredients!"));
                Loc.Changed -= count;
            }
            finally { Loc.SetLanguage(string.IsNullOrEmpty(saved) ? Loc.English : saved); }
        }

        [Test]
        public void Preferences_PersistSeparately_FromProgression()
        {
            bool h = GameSettings.HapticsEnabled, n = GameSettings.NotificationsEnabled;
            var progress = PlayerPrefs.GetString(PlayerProgressService.SaveKey, "");
            try
            {
                GameSettings.HapticsEnabled = false; Assert.IsFalse(GameSettings.HapticsEnabled);
                GameSettings.HapticsEnabled = true; Assert.IsTrue(GameSettings.HapticsEnabled);
                GameSettings.NotificationsEnabled = true; Assert.IsTrue(GameSettings.NotificationsEnabled);
                Assert.AreEqual(progress, PlayerPrefs.GetString(PlayerProgressService.SaveKey, ""), "preferences never touch the progression save");
            }
            finally { GameSettings.HapticsEnabled = h; GameSettings.NotificationsEnabled = n; }
        }

        [Test]
        public void MainScene_SettingsPopup_UsesOnlyNewArt_AndIsFullyWired()
        {
            var scene = EditorSceneManager.GetActiveScene();
            bool opened = false;
            if (scene.path != PotionPalsPaths.MainScene) { scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Additive); opened = true; }
            try
            {
                var ctrl = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SettingsController>(true)).Single();
                Assert.AreEqual("Popup_Settings", ctrl.name);
                var so = new SerializedObject(ctrl);
                foreach (var f in new[] { "popup", "header", "musicToggle", "soundToggle", "hapticsToggle", "alertsToggle", "languageButton", "languageValue",
                                          "secondaryRow", "feedbackButton", "homeButton", "primaryButton", "primaryLabel", "versionText", "languagePopup",
                                          "englishButton", "vietnameseButton", "confirmPopup", "confirmLeaveButton", "confirmCancelButton", "audioManager" })
                    Assert.NotNull(so.FindProperty(f).objectReferenceValue, "SettingsController." + f);
                Assert.IsEmpty(so.FindProperty("feedbackUrl").stringValue, "no invented support address");
                var popups = new[] { ctrl.transform, ((UIPopup)so.FindProperty("languagePopup").objectReferenceValue).transform,
                                     ((UIPopup)so.FindProperty("confirmPopup").objectReferenceValue).transform };
                foreach (var p in popups)
                    foreach (var img in p.GetComponentsInChildren<Image>(true).Where(i => i.sprite != null))
                    {
                        var path = AssetDatabase.GetAssetPath(img.sprite);
                        Assert.IsTrue(path.StartsWith(PotionPalsSettingsArt.Root) || path == PA.Glow, p.name + "/" + img.name + " uses old art: " + path);
                    }
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

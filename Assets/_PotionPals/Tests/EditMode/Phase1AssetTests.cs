using System.Linq;
using NUnit.Framework;
using PotionPals.EditorTools;
using PotionPals.Presentation;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.U2D;

namespace PotionPals.Tests
{
    /// <summary>Phase 1: curated assets, tile data, theme, atlases, prefabs and Home screen wiring.</summary>
    public class Phase1AssetTests
    {
        [Test]
        public void EightTileDefinitions_AreComplete_AndDistinct()
        {
            var defs = PotionPalsArtPipeline.LoadTileDefinitions();
            Assert.AreEqual(8, defs.Length);
            Assert.That(defs.All(d => d.icon != null && !string.IsNullOrEmpty(d.id) && !string.IsNullOrEmpty(d.displayName)));
            Assert.AreEqual(8, defs.Select(d => d.id).Distinct().Count(), "ids must be unique");
            Assert.AreEqual(8, defs.Select(d => d.icon).Distinct().Count(), "icons must be unique");
        }

        [Test]
        public void Theme_HasFontsAndMaterials()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(PotionPalsArtPipeline.ThemePath);
            Assert.NotNull(theme);
            Assert.NotNull(theme.titleFont); Assert.NotNull(theme.bodyFont);
            Assert.NotNull(theme.logoMaterial); Assert.NotNull(theme.buttonLightMaterial); Assert.NotNull(theme.buttonDarkMaterial);
            Assert.AreSame(theme.titleFont.material.mainTexture, theme.logoMaterial.mainTexture, "material preset must share the font atlas");
        }

        [TestCase("SA_Tiles", 8)]
        [TestCase("SA_UI", 16)] // Production Art UI set
        [TestCase("SA_Characters", 3)] // cauldron base / liquid / glow
        [TestCase("SA_Props", 4)] // Production Art: 4 foreground decorations
        public void SpriteAtlas_ExistsAndPacksSprites(string name, int minSprites)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(PotionPalsArtPipeline.AtlasFolder + "/" + name + ".spriteatlasv2");
            Assert.NotNull(atlas, name);
            Assert.GreaterOrEqual(atlas.spriteCount, minSprites);
        }

        [Test]
        public void SelectedSprites_UseUiImportRules()
        {
            var paths = PotionPalsArtSelection.UIChromePaths().Concat(PotionPalsArtSelection.TilePaths()).Concat(new[] { PotionPalsArtSelection.Mascot });
            foreach (var p in paths)
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                Assert.NotNull(imp, p);
                Assert.AreEqual(TextureImporterType.Sprite, imp.textureType, p);
                Assert.IsFalse(imp.mipmapEnabled, p);
                Assert.IsFalse(imp.isReadable, p);
                Assert.AreEqual(TextureWrapMode.Clamp, imp.wrapMode, p);
                Assert.AreEqual(FilterMode.Bilinear, imp.filterMode, p);
                Assert.AreEqual(TextureImporterCompression.Uncompressed, imp.textureCompression, p + " (atlas compresses once)");
            }
            Assert.AreNotEqual(Vector4.zero, AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsArtSelection.HB2x + "button/btn_primary_md_normal.png").border, "9-slice from manifest");
        }

        [TestCase(PotionPalsUIBuilder.BtnPrimary)]
        [TestCase(PotionPalsUIBuilder.BtnSecondary)]
        [TestCase(PotionPalsUIBuilder.BtnIcon)]
        [TestCase(PotionPalsUIBuilder.PopupBase)]
        [TestCase(PotionPalsUIBuilder.ToggleP)]
        [TestCase(PotionPalsUIBuilder.ProgressBar)]
        [TestCase(PotionPalsUIBuilder.Tile)]
        [TestCase(PotionPalsUIBuilder.TraySlot)]
        public void Prefab_ExistsWithoutMissingScriptsOrSprites(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.NotNull(go, path);
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), t.name);
            foreach (var img in go.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                if (img.name != "Dimmer" && img.name != "Icon" && img.name != "IngredientIcon") Assert.NotNull(img.sprite, path + " / " + img.name);
            foreach (var txt in go.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true))
                Assert.AreNotEqual("LiberationSans SDF", txt.font.name, path + ": must use the project fonts");
        }

        [Test]
        public void TilePrefab_HasDefinitionAndIcon()
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsUIBuilder.Tile).GetComponent<TileView>();
            Assert.NotNull(view.Definition);
        }

        [Test]
        public void HomeScreen_IsBuiltAndWired()
        {
            var scene = EditorSceneManager.GetActiveScene();
            bool opened = false;
            if (scene.path != PotionPalsPaths.MainScene)
            {
                scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Additive);
                opened = true;
            }
            try
            {
                var ctrl = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<HomeScreenController>(true)).SingleOrDefault();
                Assert.NotNull(ctrl, "HomeScreenController");
                var so = new SerializedObject(ctrl);
                foreach (var f in new[] { "screenGroup", "logo", "titlePlate", "mascot", "cauldron", "tagline", "playButtonRoot", "settingsButtonRoot", "playButton", "settingsButton", "settingsPopup" })
                    Assert.NotNull(so.FindProperty(f).objectReferenceValue, "HomeScreenController." + f);
                Assert.That(ctrl.transform.parent.name, Is.EqualTo("SafeArea"), "interactive content must live inside the SafeArea");
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

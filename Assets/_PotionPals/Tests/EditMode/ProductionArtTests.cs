using System.IO;
using System.Linq;
using NUnit.Framework;
using PotionPals.EditorTools;
using PotionPals.Presentation;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>Production Art Replacement: renames, import rules, tile data, atlases, prefabs and scene references.</summary>
    public class ProductionArtTests
    {
        [Test]
        public void CharacterProps_RenamedWithGuidKept()
        {
            foreach (var (from, to) in PA.CharacterRenames)
            {
                Assert.IsTrue(File.Exists(PA.Char + to + ".png"), to);
                Assert.IsFalse(File.Exists(PA.Char + from + ".png"), from + ".png should be renamed");
                Assert.IsTrue(File.Exists(PA.Char + to + ".png.meta"), "meta travels with the asset");
            }
        }

        [Test]
        public void TileDefinitions_UseTheEightProductionIcons()
        {
            var defs = PotionPalsArtPipeline.LoadTileDefinitions();
            Assert.AreEqual(8, defs.Length);
            var expected = new[] { "Health Potion", "Mana Potion", "Magic Leaf", "Sun Star", "Magic Mushroom", "Frost Crystal", "Fire Essence", "Amethyst" };
            CollectionAssert.AreEqual(expected, defs.Select(d => d.displayName).ToArray());
            foreach (var d in defs) StringAssert.StartsWith(PA.Tile, AssetDatabase.GetAssetPath(d.icon), d.name);
        }

        [Test]
        public void Atlases_ContainOnlyProductionArt()
        {
            foreach (var name in new[] { "SA_Tiles", "SA_UI", "SA_Characters", "SA_Props" })
            {
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(PotionPalsArtPipeline.AtlasFolder + "/" + name + ".spriteatlasv2");
                foreach (var o in atlas.GetPackables())
                {
                    var p = AssetDatabase.GetAssetPath(o);
                    if (p == PotionPalsGameFeelBuilder.TileBaseThickPath) continue; // derived from Tile_Base (Tools/TileArt), packed with the icons
                    StringAssert.StartsWith(PA.Root, p, name + " packs " + o.name);
                }
            }
        }

        [Test]
        public void ImportRules_PerCategory()
        {
            var bg = (TextureImporter)AssetImporter.GetAtPath(PA.HomeBG);
            Assert.GreaterOrEqual(bg.maxTextureSize, 2048, "backgrounds are never downscaled");
            Assert.IsFalse(bg.mipmapEnabled);
            var btn = (TextureImporter)AssetImporter.GetAtPath(PA.BtnPrimary);
            Assert.AreNotEqual(Vector4.zero, btn.spriteBorder, "9-slice set on buttons");
            Assert.AreNotEqual(Vector4.zero, ((TextureImporter)AssetImporter.GetAtPath(PA.TrayFrame)).spriteBorder, "9-slice on tray frame");
            var vfx = (TextureImporter)AssetImporter.GetAtPath(PA.Glow);
            Assert.IsTrue(vfx.mipmapEnabled, "particles shrink → mips");
            foreach (var p in PA.Cats)
            {
                var c = (TextureImporter)AssetImporter.GetAtPath(p);
                Assert.AreEqual(TextureImporterType.Sprite, c.textureType); Assert.IsFalse(c.isReadable); Assert.IsFalse(c.mipmapEnabled);
            }
        }

        [Test]
        public void TilePrefab_HasProductionStructure()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsUIBuilder.Tile);
            Assert.IsNull(go.transform.Find("Shadow"), "no Tile_Shadow plate under the tiles");
            foreach (var path in new[] { "VisualRoot/Base", "VisualRoot/BlockedOverlay", "VisualRoot/IngredientIcon", "VisualRoot/Highlight", "FXAnchor" })
                Assert.NotNull(go.transform.Find(path), path);
            // the chunky base derived from Tile_Base (same canvas and opaque bounds, thicker side)
            Assert.AreEqual(PotionPalsGameFeelBuilder.TileBaseThickPath, AssetDatabase.GetAssetPath(go.transform.Find("VisualRoot/Base").GetComponent<Image>().sprite));
            Assert.AreEqual(PotionPalsGameFeelBuilder.TileBaseThickPath, AssetDatabase.GetAssetPath(go.transform.Find("VisualRoot/Depth").GetComponent<Image>().sprite));
            Assert.IsFalse(go.transform.Find("VisualRoot/Depth").GetComponent<Image>().enabled, "no dark smear under the thick tile");
            Assert.AreEqual(PA.TileBlocked, AssetDatabase.GetAssetPath(go.transform.Find("VisualRoot/BlockedOverlay").GetComponent<Image>().sprite));
        }

        [Test]
        public void Scene_UsesProductionArt()
        {
            var scene = EditorSceneManager.GetActiveScene();
            bool opened = false;
            if (scene.path != PotionPalsPaths.MainScene) { scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Additive); opened = true; }
            try
            {
                var ui = scene.GetRootGameObjects().First(g => g.name == "UIRoot").transform;
                string Spr(string p) => AssetDatabase.GetAssetPath(ui.Find(p).GetComponent<Image>().sprite);
                Assert.AreEqual(PA.HomeBG, Spr("Home_Background/BG_Home"));
                Assert.AreEqual(PA.PlayBG, Spr("Home_Background/BG_Play"));
                Assert.AreEqual(PA.Logo, Spr("SafeArea/Screen_Home/Logo/Image"));
                Assert.AreEqual(PA.CatIdle, Spr("SafeArea/Screen_Home/Stage/Mascot/Visual"));
                Assert.AreEqual(PA.CauldronBase, Spr("SafeArea/Screen_Home/Stage/Cauldron/Visual/Base"));
                Assert.AreEqual(PotionPalsGameFeelBuilder.TrayFramePath, Spr("SafeArea/Screen_Gameplay/Tray/Panel"), "tray redrawn (procedural 9-slice frame)");
                Assert.AreEqual(PotionPalsGameFeelBuilder.TraySlotPath, Spr("SafeArea/Screen_Gameplay/Tray/Slot0/Frame"), "procedural slot");
                Assert.AreEqual(7, ui.Find("SafeArea/Screen_Gameplay/Tray").GetComponentsInChildren<TraySlotView>(true).Length);
                Assert.IsNull(ui.Find("SafeArea/Screen_Home/Logo/LogoText"), "no duplicated text logo");
                var mascot = ui.GetComponentsInChildren<MascotView>(true).Single();
                var so = new SerializedObject(mascot);
                foreach (var f in new[] { "idle", "happy", "excited", "worried", "sad" }) Assert.NotNull(so.FindProperty(f).objectReferenceValue, f);
                var result = ui.GetComponentsInChildren<ResultController>(true).Single();
                var rso = new SerializedObject(result);
                Assert.AreEqual(PA.WinBG, AssetDatabase.GetAssetPath(rso.FindProperty("victoryBackground").objectReferenceValue));
                Assert.AreEqual(PA.DefeatBG, AssetDatabase.GetAssetPath(rso.FindProperty("defeatBackground").objectReferenceValue));
                // nothing in the scene still points at the superseded Hearthbrew / alchemy-icon sprites
                var legacy = ui.GetComponentsInChildren<Image>(true).Where(i => i.sprite != null)
                    .Select(i => AssetDatabase.GetAssetPath(i.sprite))
                    .Where(p => p.Contains("cozy-apothecary") || p.Contains("32_free_fantasy_alchemy") || p.Contains("ce_freebie_potion")).ToArray();
                Assert.IsEmpty(legacy, string.Join(", ", legacy));
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

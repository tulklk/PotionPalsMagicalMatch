using System.Linq;
using NUnit.Framework;
using PotionPals.EditorTools;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.Tutorial;
using PotionPals.VFX;
using UnityEditor;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>Game-feel phase: teaching boards, compact campaign layouts, fracture templates, combo profile, tile prefab.</summary>
    public class GameFeelTests
    {
        private static LevelDefinition L(string path) => AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);

        [Test]
        public void Tutorial1_IsExactlyThreeIdenticalTiles_OneMatchWins()
        {
            var l = L(PotionPalsGameFeelBuilder.Tutorial01);
            Assert.AreEqual(3, l.placements.Length);
            Assert.AreEqual(1, l.placements.Select(p => p.type).Distinct().Count());
            Assert.IsTrue(l.placements.All(p => p.layer == 0), "no hidden tiles");
            var s = new GameSession(l.ToLayout());
            MoveResult r = null;
            foreach (var id in new[] { 2, 0, 1 }) r = s.Select(id); // any order
            Assert.AreEqual(MoveOutcome.Victory, r.Outcome, "a single Match 3 completes Level 1");
            Assert.GreaterOrEqual(l.maxTileSize, 200f);
            // mandatory test board untouched
            var campaign = L(PotionPalsLevelTool.LevelPath).ToLayout();
            Assert.AreEqual(24, campaign.TileCount);
        }

        [Test]
        public void Tutorial2_IsNineTiles_ThreeStackedClusters_TopLayerIsOneTriple()
        {
            var l = L(PotionPalsGameFeelBuilder.Tutorial02);
            var layout = l.ToLayout();
            Assert.AreEqual(9, layout.TileCount);
            Assert.AreEqual(6, layout.Layers.Count(x => x == 0)); Assert.AreEqual(3, layout.Layers.Count(x => x == 1));
            for (int t = 0; t < layout.TypeCount; t++) Assert.AreEqual(0, layout.Types.Count(x => x == t) % 3);
            Assert.AreEqual(3, layout.Types.Distinct().Count());
            var s = new GameSession(layout);
            var free = s.SelectableTiles().ToArray();
            CollectionAssert.AreEquivalent(new[] { 6, 7, 8 }, free, "only the top layer is free at start");
            for (int i = 0; i < 6; i++) Assert.AreEqual(1, layout.CoveredBy[i].Length, "each lower tile is covered by its cluster's top tile");
            Assert.IsTrue(BoardSolver.Solve(layout).IsSolved);
        }

        [TestCase(3, 5, 210f)]
        [TestCase(4, 6, 180f)]
        public void CampaignBoards_AreCompact_WithTheTargetColumnCount(int n, int columns, float maxTile)
        {
            var l = L(PotionPalsCampaignLevels.LevelPath(n));
            var layout = l.ToLayout();
            float span = layout.X.Max() - layout.X.Min();
            Assert.AreEqual(columns, Mathf.RoundToInt(span) + 1, "columns");
            Assert.AreEqual(maxTile, l.maxTileSize);
            // compact: every tile touches (or overlaps) at least one neighbour on its own or the layer below
            for (int i = 0; i < layout.TileCount; i++)
            {
                bool hasNeighbour = Enumerable.Range(0, layout.TileCount).Any(j => j != i &&
                    Mathf.Abs(layout.X[i] - layout.X[j]) <= 1.01f && Mathf.Abs(layout.Y[i] - layout.Y[j]) <= 1.01f);
                Assert.IsTrue(hasNeighbour, "tile " + i + " is isolated");
            }
        }

        [Test]
        public void Level3_Butterfly_IsMirrorSymmetric_AndStillSolvable()
        {
            var l = L(PotionPalsCampaignLevels.LevelPath(3));
            Assert.IsTrue(PotionPalsCampaignLevels.IsMirrored(l), "left / right wing tiles share ingredients");
            var layout = l.ToLayout();
            Assert.AreEqual(48, layout.TileCount);
            for (int t = 0; t < layout.TypeCount; t++) Assert.AreEqual(0, layout.Types.Count(x => x == t) % 3);
            Assert.IsTrue(BoardSolver.Solve(layout).IsSolved);
        }

        [Test]
        public void BoardSpacing_IsAHairline_FromVisualFaceBounds()
        {
            // visual gap between neighbours on one layer = pitch − opaque face, as a fraction of the tile rect
            float gapX = BoardController.PitchX - BoardController.FaceW, gapY = BoardController.PitchY - BoardController.FaceH;
            foreach (var t in new[] { 175f, 195f, 205f, 220f })
            {
                Assert.That(gapX * t, Is.InRange(0f, 6f), "horizontal gap px at tile " + t);
                Assert.That(gapY * t, Is.InRange(0f, 6f), "vertical gap px at tile " + t);
            }
        }

        [Test]
        public void ShatterProfile_FragmentsTileTheWholeFace_PerQuality()
        {
            var p = AssetDatabase.LoadAssetAtPath<ShatterProfile>(PotionPalsGameFeelBuilder.ShatterPath);
            Assert.NotNull(p);
            foreach (var (set, min, max) in new[] { (p.low, 3, 4), (p.medium, 5, 6), (p.high, 7, 8) })
            {
                Assert.That(set.fragments.Length, Is.InRange(min, max));
                float area = 0f;
                foreach (var f in set.fragments)
                {
                    Assert.GreaterOrEqual(f.poly.Length, 3);
                    float a = Area(f.poly);
                    Assert.Greater(a, 0.004f, "no sliver shards");
                    area += a;
                    Assert.IsTrue(f.poly.All(v => v.x >= -1e-4f && v.x <= 1.0001f && v.y >= -1e-4f && v.y <= 1.0001f));
                }
                Assert.AreEqual(1f, area, 0.01f, "the shards rebuild the full tile (irregular Voronoi cells, no gaps / overlaps)");
                Assert.IsTrue(set.fragments.Count(f => f.iconPoly.Length >= 3) >= set.fragments.Length / 2, "many shards carry icon pixels");
            }
            // short debris: a pop and a short fall, gone within ~0.8 s so it never lingers over the remaining tiles
            Assert.GreaterOrEqual(p.lifetime.x, 0.4f); Assert.LessOrEqual(p.lifetime.y, 0.85f);
            Assert.Greater(p.gravity, p.upwardBias * 10f, "shards rain down (no high upward fountain)");
            Assert.That(p.shardScale, Is.InRange(0.75f, 0.85f), "shards 15–25 % smaller than their fracture cell");
            Assert.That(1f - p.fadeStart, Is.InRange(0.3f, 0.55f), "fades over the second half of its life");
            Assert.IsFalse(p.iconOnShards, "plain ceramic debris: the ingredient bursts into its own particles");
            Assert.That(p.chipScale.y, Is.LessThan(p.shardScale), "chips are smaller than the main shards");
            Assert.AreEqual(p.medium.fragments.Length, p.PiecesFor(VfxQuality.Medium, 6), "a plain match = the medium fracture cells");
            Assert.Less(p.PiecesFor(VfxQuality.Low, 15), p.PiecesFor(VfxQuality.Medium, 15)); Assert.Greater(p.PiecesFor(VfxQuality.High, 15), p.PiecesFor(VfxQuality.Medium, 15));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsGameFeelBuilder.ShatterPrefab).GetComponent<TileShatterEffect>();
            Assert.AreEqual(PotionPalsGameFeelBuilder.MaxShards, prefab.Capacity);
            Assert.GreaterOrEqual(prefab.Capacity, p.PiecesFor(VfxQuality.High, 15), "the biggest burst on High still fits the pool");
            Assert.IsNull(prefab.GetComponentInChildren<Rigidbody2D>(true)); Assert.IsNull(prefab.GetComponentInChildren<Collider2D>(true));
            Assert.IsTrue(prefab.GetComponentsInChildren<UnityEngine.UI.Graphic>(true).All(g => !g.raycastTarget), "shards never block UI");
        }

        private static float Area(Vector2[] poly)
        {
            float a = 0f;
            for (int i = 0; i < poly.Length; i++) { var p = poly[i]; var q = poly[(i + 1) % poly.Length]; a += p.x * q.y - q.x * p.y; }
            return Mathf.Abs(a) * 0.5f;
        }

        [Test]
        public void ComboProfile_FiveTiers_SharedBalooMaterials_SpecColours()
        {
            var cp = AssetDatabase.LoadAssetAtPath<ComboProfile>(PotionPalsGameFeelBuilder.ComboPath);
            Assert.AreEqual(5, cp.tiers.Length);
            CollectionAssert.AreEqual(new[] { "", "NICE!", "GREAT!", "AMAZING!", "MAGICAL!" }, cp.tiers.Select(t => t.label).ToArray());
            for (int i = 2; i < cp.tiers.Length; i++)
                Assert.Greater(cp.tiers[i].pitch, cp.tiers[i - 1].pitch, "combo audio climbs in pitch tier after tier");
            Assert.IsFalse(cp.tiers[0].shockwave, "a plain match stays light: no shockwave");
            Assert.IsTrue(cp.tiers[2].shockwave && cp.tiers[3].burstScale > 1.2f && cp.tiers[4].extraTrails, "GREAT! shockwave, AMAZING! burst, MAGICAL! trail");
            Assert.AreEqual("#91EF9D", "#" + ColorUtility.ToHtmlStringRGB(cp.tiers[1].face));
            Assert.AreEqual("#8FE7FF", "#" + ColorUtility.ToHtmlStringRGB(cp.tiers[2].face));
            Assert.AreEqual("#DEA8FF", "#" + ColorUtility.ToHtmlStringRGB(cp.tiers[3].face));
            Assert.AreEqual("#FFE078", "#" + ColorUtility.ToHtmlStringRGB(cp.tiers[4].face));
            var baloo = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(PotionPalsTypography.BalooXB.Path);
            for (int i = 1; i < 5; i++)
                Assert.AreSame(baloo.atlasTexture, cp.tiers[i].textMaterial.GetTexture(TMPro.ShaderUtilities.ID_MainTex), "tier " + i + " material on the Baloo 2 ExtraBold atlas");
            for (int i = 1; i < 5; i++) Assert.GreaterOrEqual(cp.tiers[i].shatterPower, cp.tiers[i - 1].shatterPower, "intensity grows with the tier");
            Assert.AreEqual(0f, cp.tiers[0].spellScale, "a plain match keeps no spell circle");
            Assert.AreEqual(ComboLayers.None, cp.tiers[0].layers & (ComboLayers.InnerRune | ComboLayers.OuterRune), "no rune circle on a plain match");
            CollectionAssert.AreEqual(new[] { 6, 8, 10, 12, 15 }, cp.tiers.Select(t => t.shatterPieces).ToArray(), "shatter pieces per tier");
            CollectionAssert.AreEqual(new[] { 5, 8, 12, 18, 25 }, cp.tiers.Select(t => t.sparkles).ToArray(), "spark particles per tier");
            CollectionAssert.AreEqual(new[] { 0.25f, 0.4f, 0.5f, 0.65f, 0.85f }, cp.tiers.Select(t => t.duration).ToArray(), "spell duration per tier");
            for (int i = 1; i < 5; i++)
            {
                Assert.AreEqual(cp.tiers[i - 1].layers, cp.tiers[i].layers & cp.tiers[i - 1].layers, "tier " + i + " keeps the layers below it");
                Assert.AreNotEqual(cp.tiers[i - 1].layers, cp.tiers[i].layers, "tier " + i + " adds its own layers (not just a bigger copy)");
                Assert.That(cp.tiers[i].glowAlpha, Is.InRange(0.1f, 0.35f), "soft glow, never a white core");
            }
            Assert.IsTrue((cp.tiers[3].layers & ComboLayers.Shockwave2) != 0 && (cp.tiers[2].layers & ComboLayers.Shockwave2) == 0, "double shockwave from AMAZING!");
            Assert.IsTrue((cp.tiers[2].layers & ComboLayers.OuterRune) != 0 && (cp.tiers[1].layers & ComboLayers.OuterRune) == 0, "the dual rune circle starts at GREAT!");
            for (int i = 2; i < 5; i++) Assert.Greater(cp.tiers[i].spellScale, cp.tiers[i - 1].spellScale, "the spell circle grows tier after tier");
            Assert.IsTrue(cp.tiers[4].lightPillar && !cp.tiers[3].lightPillar, "the light pillar is the MAGICAL! signature");
            Assert.AreSame(cp.For(9), cp.For(5), "x5+ capped at the top tier");
        }

        [Test]
        public void ComboProfile_PhaseThemes_OneSharedSpell()
        {
            var cp = AssetDatabase.LoadAssetAtPath<ComboProfile>(PotionPalsGameFeelBuilder.ComboPath);
            Assert.AreEqual(5, cp.themes.Length, "a theme for each of the five phases");
            Assert.AreEqual(1, cp.themes[0].fromLevel);
            Assert.AreSame(cp.themes[0], cp.ThemeForLevel(1)); Assert.AreSame(cp.themes[0], cp.ThemeForLevel(40), "unreleased phases are never picked");
            var probe = ScriptableObject.CreateInstance<ComboProfile>();
            probe.themes = new[] { new ComboProfile.PhaseTheme { fromLevel = 1 }, new ComboProfile.PhaseTheme { fromLevel = 5 }, new ComboProfile.PhaseTheme { fromLevel = 25 } };
            Assert.AreSame(probe.themes[0], probe.ThemeForLevel(4)); Assert.AreSame(probe.themes[1], probe.ThemeForLevel(5)); Assert.AreSame(probe.themes[2], probe.ThemeForLevel(30));
            Object.DestroyImmediate(probe);
            // one spell prefab with every layer wired, one pillar, one ingredient burst
            var spell = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsVfxBuilder.PrefabPath("VFX_ComboSpell")).GetComponent<ComboSpellVfx>();
            Assert.NotNull(spell); Assert.GreaterOrEqual(spell.LayerCount, 14);
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsVfxBuilder.PrefabPath("VFX_ComboPillar")).GetComponent<ComboSpellVfx>());
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsVfxBuilder.PrefabPath("VFX_IngredientBurst")).GetComponent<IngredientBurstVfx>());
            foreach (var ps in spell.GetComponentsInChildren<ParticleSystem>(true).Where(p => p.transform != spell.transform)) // the root only drives its layers
                Assert.LessOrEqual(ps.main.maxParticles, 40, ps.name + ": particle count capped");
        }

        [Test]
        public void TileDefinitions_HaveIngredientBurstStyles()
        {
            var defs = AssetDatabase.FindAssets("t:TileDefinition", new[] { PotionPalsPaths.Root + "/Data/Tiles" })
                .Select(g => AssetDatabase.LoadAssetAtPath<TileDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
            Assert.AreEqual(8, defs.Length);
            IngredientFx Style(string id) => defs.First(d => d.name.Contains(id)).burstStyle;
            Assert.AreEqual(IngredientFx.Embers, Style("FireEssence"));
            Assert.AreEqual(IngredientFx.Crystals, Style("FrostCrystal"));
            Assert.AreEqual(IngredientFx.Crystals, Style("Amethyst"));
            Assert.AreEqual(IngredientFx.Leaves, Style("MagicLeaf"));
            Assert.AreEqual(IngredientFx.Stars, Style("SunStar"));
            Assert.AreEqual(IngredientFx.Droplets, Style("HealthPotion"));
            Assert.AreEqual(IngredientFx.Droplets, Style("ManaPotion"));
            Assert.AreEqual(IngredientFx.Dust, Style("MagicMushroom"));
        }

        [Test]
        public void TilePrefab_HasCrackLayer_AndTutorialDefinitionsUseTeachingBoards()
        {
            var tile = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsUIBuilder.Tile);
            var crack = tile.transform.Find("VisualRoot/Crack");
            Assert.NotNull(crack);
            Assert.AreEqual(PotionPalsGameFeelBuilder.CrackPath, AssetDatabase.GetAssetPath(crack.GetComponent<UnityEngine.UI.Image>().sprite));
            var t1 = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(PotionPalsFtueBuilder.TutorialPath(1));
            var t2 = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(PotionPalsFtueBuilder.TutorialPath(2));
            Assert.AreEqual(PotionPalsGameFeelBuilder.Tutorial01, AssetDatabase.GetAssetPath(t1.level));
            Assert.AreEqual(PotionPalsGameFeelBuilder.Tutorial02, AssetDatabase.GetAssetPath(t2.level));
            Assert.AreEqual(TutorialDefinition.CurrentVersion, t1.version);
            Assert.AreEqual("Tap three matching ingredients!", t1.steps[0].dialogue);
            var w = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(PotionPalsFtueBuilder.TutorialPath(3)).steps.Single(s => s.stepId == "tray_warning");
            Assert.AreEqual(5, w.triggerValue); Assert.AreEqual(TutorialTargetKind.Tray, w.targetKind); Assert.IsFalse(w.restrictInput, "warning never blocks gameplay");
        }
    }
}

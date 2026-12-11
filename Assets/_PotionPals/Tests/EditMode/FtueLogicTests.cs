using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.Gameplay;
using PotionPals.Tutorial;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>Expansion Phase 2 rules: save / migration, progression, boosters, combo, level data, tutorial data, scene wiring.</summary>
    public class FtueLogicTests
    {
        private PlayerProgressData _saved;
        [SetUp] public void SetUp() => _saved = PlayerProgressService.Load();
        [TearDown] public void TearDown() => PlayerProgressService.Save(_saved);

        private static LevelDefinition Level(int n) =>
            AssetDatabase.LoadAssetAtPath<LevelDefinition>(n == 1 ? PotionPalsLevelTool.LevelPath : PotionPalsCampaignLevels.LevelPath(n));

        /// <summary>One layer, no blocking: `perType` tiles for each type, ids grouped by type.</summary>
        private static LevelLayout Flat(int types, int perType = 3)
        {
            int n = types * perType;
            return new LevelLayout(Enumerable.Range(0, n).Select(i => i / perType).ToArray(), Enumerable.Range(0, n).Select(i => i * 2f).ToArray(), new float[n], new int[n], types);
        }

        // ================================================================== save
        [Test]
        public void Save_MigratesV1Keys_OnceAndAtomically()
        {
            PlayerProgressService.ResetProgress();
            PlayerPrefs.SetInt(PlayerProgressService.TutorialKey, 2);
            PlayerPrefs.SetInt(PlayerProgressService.RewardKey, 0);
            PlayerPrefs.SetInt(PlayerProgressService.FtueKey, 0);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(2, p.tutorialLevelsCompleted);
            Assert.AreEqual(3, p.highestUnlockedLevel);
            Assert.AreEqual(PlayerProgressData.CurrentVersion, p.saveVersion);
            Assert.IsTrue(PlayerPrefs.HasKey(PlayerProgressService.SaveKey), "v2 record written");
            Assert.IsFalse(PlayerPrefs.HasKey(PlayerProgressService.TutorialKey), "v1 keys removed after migration");
            Assert.AreEqual(StartupRouteKind.Tutorial, StartupRouter.Resolve(p).Kind);
            Assert.AreEqual(3, StartupRouter.Resolve(p).TutorialLevel, "resume the unfinished tutorial");
        }

        [Test]
        public void Save_RoundTripsEveryField_AndResetKeepsSettings()
        {
            bool music = GameSettings.MusicEnabled;
            var p = TestPreset(3);
            p.SetCharges(BoosterType.Shuffle, 5);
            PlayerProgressService.Save(p);
            var q = PlayerProgressService.Load();
            Assert.AreEqual(JsonUtility.ToJson(p), JsonUtility.ToJson(q));
            PlayerProgressService.ResetProgress();
            Assert.AreEqual(0, PlayerProgressService.Load().tutorialLevelsCompleted);
            Assert.AreEqual(music, GameSettings.MusicEnabled);
        }

        private static PlayerProgressData TestPreset(int nextLevel)
        {
            var p = new PlayerProgressData(nextLevel - 1, false, false);
            for (int l = 2; l < nextLevel; l++) ProgressRules.UnlockBoostersForLevel(p, l);
            return p;
        }

        // ================================================================== progression
        [Test]
        public void Progress_OnlyTheNextTutorialLevelAdvances_ReplaysDoNot()
        {
            var p = PlayerProgressData.FreshInstall;
            Assert.IsTrue(ProgressRules.IsGuidedTutorial(p, 1));
            Assert.IsTrue(ProgressRules.RecordLevelWin(p, 1));
            Assert.IsFalse(ProgressRules.RecordLevelWin(p, 1), "replay");
            Assert.IsFalse(ProgressRules.RecordLevelWin(p, 3), "skipping ahead does not count");
            Assert.AreEqual(1, p.tutorialLevelsCompleted);
            Assert.AreEqual(2, ProgressRules.LevelToPlay(p));
            Assert.IsFalse(p.ftueCompleted, "winning levels never completes the FTUE by itself");
            for (int l = 2; l <= 4; l++) ProgressRules.RecordLevelWin(p, l);
            Assert.AreEqual(StartupRouteKind.ApprenticeReward, StartupRouter.Resolve(p).Kind);
            Assert.IsFalse(p.ftueCompleted);
        }

        [Test]
        public void Boosters_UnlockAtLevels2To4_TrialGrantedOnce()
        {
            var p = PlayerProgressData.FreshInstall;
            Assert.IsEmpty(ProgressRules.UnlockBoostersForLevel(p, 1));
            CollectionAssert.AreEqual(new[] { BoosterType.Undo }, ProgressRules.UnlockBoostersForLevel(p, 2));
            Assert.AreEqual(2, p.undoCharges);
            Assert.IsEmpty(ProgressRules.UnlockBoostersForLevel(p, 2), "resume / restart never re-grants");
            Assert.AreEqual(2, p.undoCharges);
            CollectionAssert.AreEqual(new[] { BoosterType.Shuffle }, ProgressRules.UnlockBoostersForLevel(p, 3));
            CollectionAssert.AreEqual(new[] { BoosterType.MagicMatch }, ProgressRules.UnlockBoostersForLevel(p, 4));
            Assert.IsTrue(ProgressRules.TryConsume(p, BoosterType.Undo));
            Assert.IsTrue(ProgressRules.TryConsume(p, BoosterType.Undo));
            Assert.IsFalse(ProgressRules.TryConsume(p, BoosterType.Undo), "out of charges");
            Assert.AreEqual(0, p.undoCharges);
        }

        [Test]
        public void ApprenticeChest_ClaimsExactlyOnce_AndCompletesFtue()
        {
            var p = TestPreset(5); // 4 levels done
            Assert.IsFalse(ProgressRules.ClaimApprenticeReward(TestPreset(4)), "not before Level 4 is won");
            int undo = p.undoCharges;
            Assert.IsTrue(ProgressRules.ClaimApprenticeReward(p));
            Assert.AreEqual(undo + 2, p.undoCharges);
            Assert.IsTrue(p.ftueCompleted && p.apprenticeRewardClaimed && p.apprenticeBadgeUnlocked);
            Assert.AreEqual(5, p.highestUnlockedLevel);
            for (int l = 1; l <= 4; l++) Assert.IsTrue(p.IsLevelCompleted(l));
            foreach (var t in BoosterLogic.All) Assert.IsTrue(p.IsBoosterUnlocked(t));
            var json = JsonUtility.ToJson(p);
            Assert.IsFalse(ProgressRules.ClaimApprenticeReward(p), "double claim");
            Assert.AreEqual(json, JsonUtility.ToJson(p), "second claim changes nothing");
            Assert.AreEqual(StartupRouteKind.Home, StartupRouter.Resolve(p).Kind);
            Assert.AreEqual(5, ProgressRules.LevelToPlay(p));
        }

        // ================================================================== boosters (rules)
        [Test]
        public void Undo_ReturnsLastUnmatchedPick_RestoresBlocking_NeverUndoesAMatch()
        {
            var layout = Level(1).ToLayout();
            var s = new GameSession(layout);
            int top = PotionPalsLevelTool.GuidedFirstMatch[0];
            var covered = Enumerable.Range(0, layout.TileCount).Where(i => layout.CoveredBy[i].Contains(top)).ToArray();
            s.Select(top);
            var u = s.Undo();
            Assert.AreEqual(top, u.TileId);
            Assert.IsTrue(s.IsOnBoard(top) && s.IsSelectable(top));
            Assert.AreEqual(0, s.Tray.Count);
            foreach (var c in covered) Assert.IsTrue(s.IsBlocked(c), "tile " + c + " is covered again");
            Assert.IsFalse(s.CanUndo, "nothing left to undo");
            Assert.IsNull(s.Undo());

            foreach (var id in PotionPalsLevelTool.GuidedFirstMatch) s.Select(id); // a completed triple
            Assert.AreEqual(1, s.MatchesCompleted);
            Assert.IsFalse(s.CanUndo, "matched tiles are never revived");
        }

        [Test]
        public void Shuffle_IsAPermutation_KeepsTray_AndIsVerifiedSolvable()
        {
            var layout = Level(3).ToLayout();
            var s = new GameSession(layout);
            var free = s.SelectableTiles().Take(2).ToArray();
            foreach (var id in free) s.Select(id);
            var before = Enumerable.Range(0, layout.TypeCount).Select(t => layout.Types.Count(x => x == t)).ToArray();
            var plan = BoosterLogic.PlanShuffle(layout.WithTypes(layout.Types), s.OnBoardSnapshot(), 1234);
            Assert.NotNull(plan, "a verified shuffle exists");
            foreach (var id in s.Tray) Assert.AreEqual(layout.Types[id], plan[id], "tray tiles keep their ingredient");
            Assert.IsTrue(s.ApplyBoardTypes(plan));
            CollectionAssert.AreEqual(before, Enumerable.Range(0, layout.TypeCount).Select(t => layout.Types.Count(x => x == t)).ToArray());
            Assert.IsTrue(BoardSolver.Solve(layout.WithTypes(layout.Types), s.OnBoardSnapshot()).IsSolved);
            var bad = (int[])layout.Types.Clone(); bad[s.SelectableTiles().First()] = (bad[s.SelectableTiles().First()] + 1) % layout.TypeCount;
            Assert.IsFalse(s.ApplyBoardTypes(bad), "non-permutations are rejected");
            s.Reset();
            CollectionAssert.AreEqual(Level(3).placements.Select(p => p.type).ToArray(), layout.Types, "Reset restores the authored board");
        }

        [Test]
        public void MagicMatch_UsesTrayFirst_NeverCoveredTiles_RespectsCapacity()
        {
            // flat 4 types: tray [A, B, C, D0, D1] → completing D needs 1 board tile
            var flat = Flat(4);
            var s = new GameSession(flat);
            foreach (var id in new[] { 0, 3, 6, 9, 10 }) s.Select(id);
            CollectionAssert.AreEqual(new[] { 11 }, BoosterLogic.PlanMagicMatch(s), "finish the pair already in the tray");

            // a type whose third tile is covered is never auto-picked
            var l1 = Level(1).ToLayout();
            var s1 = new GameSession(l1);
            var plan = BoosterLogic.PlanMagicMatch(s1);
            Assert.NotNull(plan);
            foreach (var id in plan) Assert.IsTrue(s1.IsSelectable(id), "only uncovered tiles");

            // capacity: 6 different singles in the tray → any plan would need 2 more → tray would fill first
            var big = Flat(7);
            var s2 = new GameSession(big);
            foreach (var t in Enumerable.Range(0, 6)) s2.Select(t * 3);
            Assert.AreEqual(6, s2.Tray.Count);
            Assert.IsNull(BoosterLogic.PlanMagicMatch(s2), "no legal magic match → no charge");
        }

        [Test]
        public void Combo_EveryMatchInsideTheWindow_RaisesTheStreak()
        {
            var c = new ComboTracker();
            Assert.AreEqual(6, c.MaxPicksBetween, "a clean triple (3) + three spare picks");
            int Clean(int type) { c.OnPick(type, false); c.OnPick(type, false); return c.OnPick(type, true); }
            Assert.AreEqual(1, Clean(0), "first match = x1");
            Assert.AreEqual(2, Clean(1), "x2"); Assert.AreEqual("NICE!", ComboTracker.Label(ComboTracker.Tier(2)));
            Assert.AreEqual(3, Clean(2), "x3"); Assert.AreEqual("GREAT!", ComboTracker.Label(ComboTracker.Tier(3)));
            Assert.AreEqual(4, Clean(3)); Assert.AreEqual("AMAZING!", ComboTracker.Label(ComboTracker.Tier(4)));
            Assert.AreEqual(5, Clean(4)); Assert.AreEqual("MAGICAL!", ComboTracker.Label(ComboTracker.Tier(5)));
            Assert.AreEqual(6, Clean(5), "keeps counting after x5; VFX tier stays capped");
            Assert.AreEqual(4, ComboTracker.Tier(6));

            // mixing ingredients no longer breaks it: a match finished with tray leftovers inside the window still counts
            c.OnPick(6, false); c.OnPick(7, false); c.OnPick(6, false);
            Assert.AreEqual(6, c.Combo, "a few other picks in between keep the streak");
            Assert.AreEqual(7, c.OnPick(6, true), "a match from leftovers raises it");

            // more than MaxPicksBetween picks without a match ends the streak; the late match starts again at x1
            for (int i = 0; i < c.MaxPicksBetween; i++) c.OnPick(i % 2, false);
            Assert.AreEqual(7, c.Combo, "exactly at the window: still alive");
            Assert.AreEqual(1, c.OnPick(0, true), "the 7th pick is past the window: back to x1");

            // thinking time never matters (no timer exists); Undo / Magic Match break the chain
            c.Break();
            Assert.AreEqual(0, c.Combo);
            Assert.AreEqual(1, Clean(1));
        }

        // ================================================================== level data
        [TestCase(1, 24, 2)]
        [TestCase(2, 36, 3)]
        [TestCase(3, 48, 3)]
        [TestCase(4, 60, 4)]
        [TestCase(5, 72, 3)]
        public void CampaignLevel_IsValidAndProvablyWinnable(int n, int tiles, int layers)
        {
            var level = Level(n);
            Assert.NotNull(level);
            Assert.AreEqual(n, level.levelNumber);
            var l = level.ToLayout();
            Assert.AreEqual(tiles, l.TileCount);
            Assert.AreEqual(8, l.TypeCount);
            Assert.AreEqual(layers, l.Layers.Distinct().Count());
            Assert.AreEqual(7, l.TrayCapacity);
            for (int t = 0; t < 8; t++) Assert.AreEqual(0, l.Types.Count(x => x == t) % 3, "type " + t + " in triples");
            for (int i = 0; i < l.TileCount; i++)
                for (int j = i + 1; j < l.TileCount; j++)
                    Assert.IsFalse(l.Layers[i] == l.Layers[j] && l.Overlaps(i, j), $"tiles {i}/{j} overlap on one layer");
            var res = BoardSolver.Solve(l);
            Assert.IsTrue(res.IsSolved, res.ToString());
            Assert.AreEqual("Victory", BoardSolver.Replay(l, res.Sequence));
        }

        [Test]
        public void Level1_KeepsTheTestRules_AndOffersTheGuidedFirstMatch()
        {
            var level = Level(1);
            Assert.IsTrue(PotionPalsLevelTool.IsTutorialFriendly(level));
            var s = new GameSession(level.ToLayout());
            foreach (var id in PotionPalsLevelTool.GuidedFirstMatch) Assert.IsTrue(s.IsSelectable(id));
            Assert.IsEmpty(LevelSolver.Analyze(level.ToLayout(), randomPlayouts: 200).Errors);
        }

        [Test]
        public void TutorialDefinitions_AreValid()
        {
            var errors = PotionPalsFtueBuilder.ValidateTutorials();
            Assert.IsEmpty(errors, string.Join("\n", errors));
            for (int n = 1; n <= 4; n++)
            {
                var def = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(PotionPalsFtueBuilder.TutorialPath(n));
                Assert.AreEqual(n == 1 ? BoosterType.None : (BoosterType)(n - 2), def.unlockBooster);
            }
        }

        // ================================================================== scene wiring
        [Test]
        public void MainScene_FtueWiring_AndBoosterArt()
        {
            var scene = EditorSceneManager.GetActiveScene();
            bool opened = false;
            if (scene.path != PotionPalsPaths.MainScene) { scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Additive); opened = true; }
            try
            {
                var roots = scene.GetRootGameObjects();
                T[] All<T>() where T : Component => roots.SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
                var ftue = All<FTUEController>().Single();
                Assert.AreEqual(1, All<TutorialController>().Length);
                Assert.AreEqual(1, All<UnityEngine.EventSystems.EventSystem>().Length);
                Assert.AreEqual(1, All<AudioListener>().Length);
                Assert.AreEqual(1, All<PotionPals.Presentation.MascotView>().Length, "narrator is not a second gameplay mascot");
                // nested canvases must keep their sorting override in the saved scene (the runtime setter is ignored on inactive screens)
                foreach (var (name, layer, order) in new[] { ("ComboText", "UIEffects", 45), ("TrayTiles", "UIEffects", 10), ("TutorialOverlay", "UIEffects", 30) })
                {
                    var so = new SerializedObject(All<Canvas>().Single(c => c.name == name));
                    Assert.IsTrue(so.FindProperty("m_OverrideSorting").boolValue, name + " overrides sorting");
                    Assert.AreEqual(SortingLayer.NameToID(layer), so.FindProperty("m_SortingLayerID").intValue, name + " layer");
                    Assert.AreEqual(order, so.FindProperty("m_SortingOrder").intValue, name + " order");
                }
                var flow = All<GameFlowController>().Single();
                Assert.AreSame(ftue, new SerializedObject(flow).FindProperty("startupRouteHandler").objectReferenceValue);

                foreach (var c in new Component[] { ftue, All<TutorialController>()[0], All<BoosterBarController>().Single(), All<VictoryScreenController>().Single(),
                                                    All<ApprenticeChestController>().Single(), All<TutorialOverlayView>().Single(), All<TutorialDialogueView>().Single(),
                                                    All<TutorialHandAnimator>().Single(), All<RewardProgressView>().Single(), All<ComboTextView>().Single() })
                {
                    var it = new SerializedObject(c).GetIterator();
                    while (it.NextVisible(true))
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.name != "m_Script" && it.name != "anchor" && it.name != "dimArea") // optional: narrator anchor (placed per level), dim band (null = full-screen dim)
                            Assert.NotNull(it.objectReferenceValue, c.GetType().Name + "." + it.propertyPath);
                }

                var buttons = All<BoosterButtonView>();
                Assert.AreEqual(3, buttons.Length);
                string Icon(BoosterButtonView b) => AssetDatabase.GetAssetPath(b.transform.Find("Visual/BoosterIcon").GetComponent<Image>().sprite);
                Assert.AreEqual(PotionPalsFtueBuilder.IconUndo, Icon(buttons.Single(b => b.Type == BoosterType.Undo)));
                Assert.AreEqual(PotionPalsFtueBuilder.IconShuffle, Icon(buttons.Single(b => b.Type == BoosterType.Shuffle)));
                Assert.AreEqual(PotionPalsFtueBuilder.IconMagic, Icon(buttons.Single(b => b.Type == BoosterType.MagicMatch)));
                var sprites = roots.SelectMany(g => g.GetComponentsInChildren<Image>(true)).Where(i => i.sprite != null).Select(i => AssetDatabase.GetAssetPath(i.sprite)).ToList();
                Assert.IsFalse(sprites.Contains(PotionPalsFtueBuilder.BoosterBase), "no duplicated round frame behind the booster icons");
                foreach (var p in PotionPalsFtueBuilder.Used.Where(p => p != PotionPalsFtueBuilder.ChestOpen)) Assert.Contains(p, sprites, "bound: " + p);
                Assert.AreEqual(PotionPalsFtueBuilder.ChestOpen, AssetDatabase.GetAssetPath(new SerializedObject(All<ApprenticeChestController>().Single()).FindProperty("openSprite").objectReferenceValue));
                foreach (var t in roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
                    Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject), t.name);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

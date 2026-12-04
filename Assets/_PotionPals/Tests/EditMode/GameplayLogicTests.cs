using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.Gameplay;
using UnityEditor;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>Pure rule tests (GameSession / LevelSolver) + the authored Level 1 asset.</summary>
    public class GameplayLogicTests
    {
        private static LevelLayout Level1() =>
            AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsLevelTool.LevelPath).ToLayout();

        /// <summary>Flat layout (one layer, nothing blocked): `perType` tiles for each of `types` types, ids grouped by type.</summary>
        private static LevelLayout Flat(int types, int perType = 3)
        {
            int n = types * perType;
            return new LevelLayout(Enumerable.Range(0, n).Select(i => i / perType).ToArray(),
                                   Enumerable.Range(0, n).Select(i => (float)i * 2).ToArray(), new float[n], new int[n], types);
        }

        private static int Id(int type, int k) => type * 3 + k; // id helper for Flat()

        // ------------------------------------------------------------ level data
        [Test]
        public void Level1_Has24Tiles_8Types_3Each_TwoLayers16And8()
        {
            var l = Level1();
            Assert.AreEqual(24, l.TileCount);
            Assert.AreEqual(8, l.TypeCount);
            for (int t = 0; t < 8; t++) Assert.AreEqual(3, l.Types.Count(x => x == t), "type " + t);
            Assert.AreEqual(16, l.Layers.Count(x => x == 0));
            Assert.AreEqual(8, l.Layers.Count(x => x == 1));
            Assert.AreEqual(7, l.TrayCapacity);
            Assert.AreEqual(3, l.MatchSize);
        }

        [Test]
        public void Level1_SolverFindsWinningAndLosingSequences()
        {
            var rep = LevelSolver.Analyze(Level1(), randomPlayouts: 200);
            Assert.IsEmpty(rep.Errors, string.Join("; ", rep.Errors));
            Assert.AreEqual(24, rep.WinningSequence.Length);
            Assert.AreEqual("Victory", PotionPalsLevelTool.Replay(Level1(), rep.WinningSequence));
            Assert.AreEqual("Defeat", PotionPalsLevelTool.Replay(Level1(), rep.LosingSequence));
        }

        [Test]
        public void Solver_RejectsWrongDistribution()
        {
            var bad = new LevelLayout(new[] { 0, 0, 1, 1, 1, 1 }, new float[] { 0, 2, 4, 6, 8, 10 }, new float[6], new int[6], 2);
            var rep = LevelSolver.Analyze(bad, expectedTiles: 6, expectedTypes: 2, expectedLayers: 1, randomPlayouts: 0);
            Assert.That(rep.Errors.Any(e => e.Contains("needs exactly 3")));
        }

        // ------------------------------------------------------------ blocking
        [Test]
        public void Blocking_UsesLogicalBounds_AndUpdatesWhenUpperTileLeaves()
        {
            // 0: bottom (0,0)  1: top (0.5,0.5) covers it  2: bottom (1,0) touches tile 0 only edge-to-edge
            var l = new LevelLayout(new[] { 0, 0, 0 }, new[] { 0f, 0.5f, 1f }, new[] { 0f, 0.5f, 0f }, new[] { 0, 1, 0 }, 1);
            var s = new GameSession(l);
            Assert.IsTrue(s.IsBlocked(0));
            Assert.IsTrue(s.IsBlocked(2), "tile 2 is also overlapped by the half-offset tile");
            Assert.IsFalse(l.Overlaps(0, 2), "touching edges do not overlap");
            Assert.AreEqual(RejectReason.Blocked, s.Select(0).Reject);
            var r = s.Select(1);
            Assert.IsTrue(r.Accepted);
            CollectionAssert.AreEquivalent(new[] { 0, 2 }, r.Unblocked);
            Assert.IsTrue(s.IsSelectable(0));
        }

        [Test]
        public void Level1_AllBottomTilesStartBlocked_AllTopTilesSelectable()
        {
            var s = new GameSession(Level1());
            for (int i = 0; i < 24; i++)
                Assert.AreEqual(s.Layout.Layers[i] == 0, s.IsBlocked(i), "tile " + i);
        }

        // ------------------------------------------------------------ tray, grouping, match
        [Test]
        public void Grouping_InsertsNextToSameType()
        {
            var s = new GameSession(Flat(3));
            s.Select(Id(0, 0)); s.Select(Id(1, 0));
            var r = s.Select(Id(0, 1));
            Assert.AreEqual(1, r.InsertIndex);
            CollectionAssert.AreEqual(new[] { Id(0, 0), Id(0, 1), Id(1, 0) }, r.TrayAfterInsert);
        }

        [Test]
        public void ThreeOfAKind_MatchesAndClearsFromTray()
        {
            var s = new GameSession(Flat(3));
            s.Select(Id(0, 0)); s.Select(Id(1, 0)); s.Select(Id(0, 1));
            var r = s.Select(Id(0, 2));
            Assert.IsTrue(r.IsMatch);
            CollectionAssert.AreEquivalent(new[] { Id(0, 0), Id(0, 1), Id(0, 2) }, r.MatchedIds);
            CollectionAssert.AreEqual(new[] { Id(1, 0) }, r.TrayAfterResolve);
            Assert.AreEqual(1, s.MatchesCompleted);
        }

        [Test]
        public void SeventhTile_ThatCompletesAMatch_ResolvesInsteadOfLosing()
        {
            var s = new GameSession(Flat(6));
            foreach (var id in new[] { Id(0, 0), Id(0, 1), Id(1, 0), Id(2, 0), Id(3, 0), Id(4, 0) }) Assert.AreEqual(MoveOutcome.Continue, s.Select(id).Outcome);
            Assert.AreEqual(6, s.Tray.Count);
            var r = s.Select(Id(0, 2)); // 7th tile
            Assert.AreEqual(7, r.TrayAfterInsert.Length);
            Assert.IsTrue(r.IsMatch);
            Assert.AreEqual(MoveOutcome.Continue, r.Outcome);
            Assert.AreEqual(4, s.Tray.Count);
            Assert.AreEqual(SessionStatus.Playing, s.State);
        }

        [Test]
        public void SeventhTile_WithoutMatch_IsDefeat_AndTrayNeverExceedsCapacity()
        {
            var s = new GameSession(Flat(7));
            foreach (var id in new[] { Id(0, 0), Id(0, 1), Id(1, 0), Id(2, 0), Id(3, 0), Id(4, 0) }) s.Select(id);
            var r = s.Select(Id(5, 0));
            Assert.AreEqual(MoveOutcome.Defeat, r.Outcome);
            Assert.AreEqual(7, s.Tray.Count);
            Assert.AreEqual(RejectReason.GameOver, s.Select(Id(6, 0)).Reject, "no move after defeat");
            Assert.AreEqual(7, s.Tray.Count);
        }

        [Test]
        public void LosingSequence_TrayStaysWithinCapacity_EveryStep()
        {
            var l = Level1();
            var rep = LevelSolver.Analyze(l, randomPlayouts: 0);
            var s = new GameSession(l);
            foreach (var id in rep.LosingSequence)
            {
                var r = s.Select(id);
                Assert.IsTrue(r.Accepted);
                Assert.LessOrEqual(r.TrayAfterInsert.Length, 7);
            }
            Assert.AreEqual(SessionStatus.Lost, s.State);
        }

        [Test]
        public void DoubleSelect_SameTile_IsRejected()
        {
            var s = new GameSession(Flat(2));
            Assert.IsTrue(s.Select(0).Accepted);
            Assert.AreEqual(RejectReason.NotOnBoard, s.Select(0).Reject);
            Assert.AreEqual(1, s.Tray.Count);
        }

        [Test]
        public void Victory_IsTerminal_AndOnlyReportedOnce()
        {
            var l = Level1();
            var s = new GameSession(l);
            int victories = 0;
            foreach (var id in LevelSolver.Analyze(l, randomPlayouts: 0).WinningSequence)
                if (s.Select(id).Outcome == MoveOutcome.Victory) victories++;
            Assert.AreEqual(1, victories);
            Assert.AreEqual(8, s.MatchesCompleted);
            Assert.AreEqual(SessionStatus.Won, s.State);
            Assert.AreEqual(RejectReason.GameOver, s.Select(0).Reject);
        }

        [Test]
        public void Reset_RestoresInitialState()
        {
            var l = Level1();
            var s = new GameSession(l);
            foreach (var id in LevelSolver.Analyze(l, randomPlayouts: 0).LosingSequence) s.Select(id);
            s.Reset();
            Assert.AreEqual(SessionStatus.Playing, s.State);
            Assert.AreEqual(24, s.RemainingOnBoard);
            Assert.AreEqual(0, s.Tray.Count);
            Assert.AreEqual(0, s.MatchesCompleted);
        }

        // ------------------------------------------------------------ settings
        [Test]
        public void Settings_PersistInPlayerPrefs()
        {
            bool music = GameSettings.MusicEnabled, sound = GameSettings.SoundEnabled;
            try
            {
                GameSettings.MusicEnabled = false; GameSettings.SoundEnabled = false;
                Assert.AreEqual(0, PlayerPrefs.GetInt(GameSettings.MusicKey));
                Assert.AreEqual(0, PlayerPrefs.GetInt(GameSettings.SoundKey));
                GameSettings.MusicEnabled = true;
                Assert.IsTrue(GameSettings.MusicEnabled);
                Assert.IsFalse(GameSettings.SoundEnabled);
            }
            finally { GameSettings.MusicEnabled = music; GameSettings.SoundEnabled = sound; }
        }
    }
}

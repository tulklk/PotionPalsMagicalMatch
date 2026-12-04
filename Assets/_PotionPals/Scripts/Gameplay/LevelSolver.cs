using System;
using System.Collections.Generic;

namespace PotionPals.Gameplay
{
    public sealed class SolverReport
    {
        public readonly List<string> Errors = new List<string>();
        public bool IsValid => Errors.Count == 0 && WinningSequence != null && LosingSequence != null;
        public int[] WinningSequence;
        public int[] LosingSequence;
        public int InitialSelectable;
        public int ExploredStates;
        public float RandomWinRate;
        /// <summary>Win rate of a simple heuristic player — the difficulty metric used to accept a level.</summary>
        public float CasualWinRate;
        public int RandomPlayouts;
        public int MaxTrayOnWinningPath;
    }

    /// <summary>
    /// Exhaustive solver. Because grouping makes the tray of each type equal to (removed count % matchSize),
    /// the whole game state is the set of removed tiles → a bitmask (≤ 32 tiles).
    /// </summary>
    public static class LevelSolver
    {
        public static SolverReport Analyze(LevelLayout layout, int expectedTiles = 24, int expectedTypes = 8, int expectedLayers = 2,
                                           int randomPlayouts = 4000, int seed = 12345)
        {
            var report = new SolverReport();
            int n = layout.TileCount;

            // ---- structural validation
            if (n != expectedTiles) report.Errors.Add($"Tile count {n} != {expectedTiles}");
            if (n > 32) { report.Errors.Add("Solver supports at most 32 tiles"); return report; }
            if (layout.TypeCount != expectedTypes) report.Errors.Add($"Type count {layout.TypeCount} != {expectedTypes}");
            var perType = new int[layout.TypeCount];
            foreach (var t in layout.Types)
            {
                if (t < 0 || t >= layout.TypeCount) { report.Errors.Add("Type index out of range: " + t); continue; }
                perType[t]++;
            }
            for (int t = 0; t < perType.Length; t++)
                if (perType[t] != layout.MatchSize) report.Errors.Add($"Type {t} has {perType[t]} tiles (needs exactly {layout.MatchSize})");
            var layers = new HashSet<int>(layout.Layers);
            if (layers.Count != expectedLayers) report.Errors.Add($"Layer count {layers.Count} != {expectedLayers}");
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (layout.Layers[i] == layout.Layers[j] && layout.Overlaps(i, j)) report.Errors.Add($"Tiles {i} and {j} overlap on the same layer");

            var cover = new uint[n];
            for (int i = 0; i < n; i++) foreach (var c in layout.CoveredBy[i]) cover[i] |= 1u << c;
            uint full = n == 32 ? uint.MaxValue : (1u << n) - 1;

            int TraySize(uint removed)
            {
                var counts = new int[layout.TypeCount];
                for (int i = 0; i < n; i++) if ((removed >> i & 1) != 0) counts[layout.Types[i]]++;
                int s = 0; foreach (var c in counts) s += c % layout.MatchSize;
                return s;
            }
            bool Selectable(uint removed, int i) => (removed >> i & 1) == 0 && (cover[i] & ~removed) == 0;

            for (int i = 0; i < n; i++) if (Selectable(0, i)) report.InitialSelectable++;

            // ---- winning sequence (DFS + dead-state memo)
            var dead = new HashSet<uint>();
            var path = new List<int>();
            bool Win(uint removed)
            {
                if (removed == full) return true;
                if (dead.Contains(removed)) return false;
                report.ExploredStates++;
                for (int i = 0; i < n; i++)
                {
                    if (!Selectable(removed, i)) continue;
                    uint next = removed | 1u << i;
                    if (TraySize(next) >= layout.TrayCapacity) continue; // this move loses
                    path.Add(i);
                    if (Win(next)) return true;
                    path.RemoveAt(path.Count - 1);
                }
                dead.Add(removed);
                return false;
            }
            if (Win(0)) report.WinningSequence = path.ToArray();
            else report.Errors.Add("No winning sequence exists");

            if (report.WinningSequence != null)
            {
                uint m = 0;
                foreach (var id in report.WinningSequence) { m |= 1u << id; report.MaxTrayOnWinningPath = Math.Max(report.MaxTrayOnWinningPath, TraySize(m)); }
            }

            // ---- losing sequence: greedy "pick a type not yet in the tray" (how a careless player loses)
            {
                uint removed = 0;
                var lose = new List<int>();
                while (true)
                {
                    int pick = -1;
                    var trayTypes = new int[layout.TypeCount];
                    for (int i = 0; i < n; i++) if ((removed >> i & 1) != 0) trayTypes[layout.Types[i]]++;
                    for (int i = 0; i < n && pick < 0; i++)
                        if (Selectable(removed, i) && trayTypes[layout.Types[i]] % layout.MatchSize == 0) pick = i;
                    for (int i = 0; i < n && pick < 0; i++)
                        if (Selectable(removed, i) && trayTypes[layout.Types[i]] % layout.MatchSize < layout.MatchSize - 1) pick = i;
                    if (pick < 0) for (int i = 0; i < n && pick < 0; i++) if (Selectable(removed, i)) pick = i;
                    if (pick < 0) break;
                    removed |= 1u << pick;
                    lose.Add(pick);
                    if (TraySize(removed) >= layout.TrayCapacity) { report.LosingSequence = lose.ToArray(); break; }
                    if (removed == full) break;
                }
                if (report.LosingSequence == null) report.Errors.Add("No losing sequence found (level is not challenging)");
            }

            // ---- difficulty: uniformly random play
            var rng = new Random(seed);
            int wins = 0;
            var options = new List<int>(n);
            for (int p = 0; p < randomPlayouts; p++)
            {
                uint removed = 0;
                while (true)
                {
                    options.Clear();
                    for (int i = 0; i < n; i++) if (Selectable(removed, i)) options.Add(i);
                    if (options.Count == 0) break;
                    removed |= 1u << options[rng.Next(options.Count)];
                    if (removed == full) { wins++; break; }
                    if (TraySize(removed) >= layout.TrayCapacity) break;
                }
            }
            report.RandomPlayouts = randomPlayouts;
            report.RandomWinRate = randomPlayouts > 0 ? wins / (float)randomPlayouts : 0f;

            // ---- difficulty: "casual player" (completes pairs, prefers types already in the tray, otherwise random)
            int casualWins = 0;
            var counts = new int[layout.TypeCount];
            var preferred = new List<int>(n);
            for (int p = 0; p < randomPlayouts; p++)
            {
                uint removed = 0;
                Array.Clear(counts, 0, counts.Length);
                while (true)
                {
                    options.Clear(); preferred.Clear();
                    int complete = -1;
                    for (int i = 0; i < n; i++)
                    {
                        if (!Selectable(removed, i)) continue;
                        options.Add(i);
                        int inTray = counts[layout.Types[i]] % layout.MatchSize;
                        if (inTray == layout.MatchSize - 1) complete = i;
                        else if (inTray > 0) preferred.Add(i);
                    }
                    if (options.Count == 0) break;
                    int pick = complete >= 0 ? complete
                             : preferred.Count > 0 && rng.NextDouble() < 0.85 ? preferred[rng.Next(preferred.Count)]
                             : options[rng.Next(options.Count)];
                    removed |= 1u << pick;
                    counts[layout.Types[pick]]++;
                    if (removed == full) { casualWins++; break; }
                    if (TraySize(removed) >= layout.TrayCapacity) break;
                }
            }
            report.CasualWinRate = randomPlayouts > 0 ? casualWins / (float)randomPlayouts : 0f;
            return report;
        }
    }
}

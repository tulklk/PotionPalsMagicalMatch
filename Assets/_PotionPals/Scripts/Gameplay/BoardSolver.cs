using System;
using System.Collections.Generic;
using System.Threading;

namespace PotionPals.Gameplay
{
    public enum SolveStatus { Solved, Unsolvable, BudgetExceeded, Cancelled }

    public sealed class SolveResult
    {
        public SolveStatus Status;
        /// <summary>Tile picks from the given state to Victory (only when Solved).</summary>
        public int[] Sequence;
        public int Nodes;
        public bool IsSolved => Status == SolveStatus.Solved;
        public override string ToString() => Status + " (" + Nodes + " nodes)";
    }

    /// <summary>
    /// Budgeted solver for boards of up to 128 tiles, starting from ANY state (tiles already removed, tray partly filled).
    /// Grouping makes the tray content of a type equal to (removed tiles of that type) mod matchSize, so the state is
    /// just the set of removed tiles (two 64-bit words). Depth-first with move ordering (complete a triple → build on a
    /// type already in the tray → open the board) and a dead-state memo.
    /// <para>A budget/cancel result is NOT a proof that the board is unsolvable — callers must treat it as "unknown".</para>
    /// Pure C#: safe to run on a worker thread.
    /// </summary>
    public static class BoardSolver
    {
        public const int MaxTiles = 128;

        private struct Mask : IEquatable<Mask>
        {
            public ulong A, B;
            public bool Has(int i) => i < 64 ? (A >> i & 1UL) != 0 : (B >> (i - 64) & 1UL) != 0;
            public Mask With(int i) { var m = this; if (i < 64) m.A |= 1UL << i; else m.B |= 1UL << (i - 64); return m; }
            public bool CoversAll(Mask need) => (need.A & ~A) == 0 && (need.B & ~B) == 0;
            public bool Equals(Mask o) => A == o.A && B == o.B;
            public override bool Equals(object o) => o is Mask m && Equals(m);
            public override int GetHashCode() => (A * 0x9E3779B97F4A7C15UL ^ B).GetHashCode();
        }

        /// <param name="onBoard">null = full board (level start).</param>
        public static SolveResult Solve(LevelLayout layout, bool[] onBoard = null, int nodeBudget = 250000, CancellationToken ct = default)
        {
            int n = layout.TileCount;
            if (n > MaxTiles) throw new ArgumentException("BoardSolver supports at most " + MaxTiles + " tiles");
            var result = new SolveResult();
            var cover = new Mask[n];
            var opens = new int[n];
            for (int i = 0; i < n; i++)
                foreach (var c in layout.CoveredBy[i]) { cover[i] = cover[i].With(c); opens[c]++; }

            var start = new Mask();
            var counts = new int[layout.TypeCount];
            int remaining = 0;
            for (int i = 0; i < n; i++)
            {
                if (onBoard == null || onBoard[i]) { remaining++; continue; }
                start = start.With(i);
                counts[layout.Types[i]]++;
            }
            int tray = 0;
            foreach (var c in counts) tray += c % layout.MatchSize;
            if (tray >= layout.TrayCapacity) { result.Status = SolveStatus.Unsolvable; return result; }

            var dead = new HashSet<Mask>();
            var path = new List<int>(remaining);
            var status = SolveStatus.Unsolvable;
            int nodes = 0;
            var candidates = new int[n][]; // per-depth scratch
            for (int d = 0; d < n; d++) candidates[d] = new int[n];

            bool Dfs(Mask removed, int left, int traySize, int depth)
            {
                if (left == 0) return true;
                if (dead.Contains(removed)) return false;
                if (++nodes > nodeBudget) { status = SolveStatus.BudgetExceeded; return false; }
                if ((nodes & 1023) == 0 && ct.IsCancellationRequested) { status = SolveStatus.Cancelled; return false; }

                // order: 0 = completes a triple, 1 = joins a type in the tray, 2 = new type; then tiles that open more
                var cand = candidates[depth];
                int k = 0;
                for (int i = 0; i < n; i++)
                    if (!removed.Has(i) && removed.CoversAll(cover[i])) cand[k++] = i;
                int Key(int i)
                {
                    int inTray = counts[layout.Types[i]] % layout.MatchSize;
                    int cls = inTray == layout.MatchSize - 1 ? 0 : inTray > 0 ? 1 : 2;
                    return cls * 1000 - opens[i];
                }
                Array.Sort(cand, 0, k, Comparer<int>.Create((a, b) => Key(a).CompareTo(Key(b))));

                for (int c = 0; c < k; c++)
                {
                    int i = cand[c];
                    int t = layout.Types[i];
                    int before = counts[t] % layout.MatchSize;
                    int nextTray = before == layout.MatchSize - 1 ? traySize - before : traySize + 1;
                    if (nextTray >= layout.TrayCapacity) continue; // this pick loses
                    counts[t]++;
                    path.Add(i);
                    bool won = Dfs(removed.With(i), left - 1, nextTray, depth + 1);
                    if (won) return true;
                    path.RemoveAt(path.Count - 1);
                    counts[t]--;
                    if (status == SolveStatus.BudgetExceeded || status == SolveStatus.Cancelled) return false;
                }
                dead.Add(removed);
                return false;
            }

            bool ok = Dfs(start, remaining, tray, 0);
            result.Nodes = nodes;
            if (ok) { result.Status = SolveStatus.Solved; result.Sequence = path.ToArray(); }
            else result.Status = status;
            return result;
        }

        /// <summary>Difficulty metric: win rate of a "casual" player (completes triples, prefers types already in the tray).</summary>
        public static float CasualWinRate(LevelLayout layout, int playouts, int seed)
        {
            int n = layout.TileCount;
            var cover = new Mask[n];
            for (int i = 0; i < n; i++) foreach (var c in layout.CoveredBy[i]) cover[i] = cover[i].With(c);
            var rng = new Random(seed);
            var counts = new int[layout.TypeCount];
            var options = new List<int>(n); var preferred = new List<int>(n);
            int wins = 0;
            for (int p = 0; p < playouts; p++)
            {
                var removed = new Mask(); int left = n, tray = 0;
                Array.Clear(counts, 0, counts.Length);
                while (true)
                {
                    options.Clear(); preferred.Clear(); int complete = -1;
                    for (int i = 0; i < n; i++)
                    {
                        if (removed.Has(i) || !removed.CoversAll(cover[i])) continue;
                        options.Add(i);
                        int inTray = counts[layout.Types[i]] % layout.MatchSize;
                        if (inTray == layout.MatchSize - 1) complete = i; else if (inTray > 0) preferred.Add(i);
                    }
                    if (options.Count == 0) break;
                    int pick = complete >= 0 ? complete
                             : preferred.Count > 0 && rng.NextDouble() < 0.85 ? preferred[rng.Next(preferred.Count)]
                             : options[rng.Next(options.Count)];
                    int t = layout.Types[pick];
                    int before = counts[t] % layout.MatchSize;
                    tray = before == layout.MatchSize - 1 ? tray - before : tray + 1;
                    counts[t]++; removed = removed.With(pick); left--;
                    if (left == 0) { wins++; break; }
                    if (tray >= layout.TrayCapacity) break;
                }
            }
            return playouts > 0 ? wins / (float)playouts : 0f;
        }

        /// <summary>Plays <paramref name="sequence"/> through the real rules; returns the final outcome (or "rejected").</summary>
        public static string Replay(LevelLayout layout, int[] sequence)
        {
            if (sequence == null) return "missing";
            var s = new GameSession(layout.WithTypes(layout.Types));
            MoveResult last = null;
            foreach (var id in sequence)
            {
                last = s.Select(id);
                if (!last.Accepted) return "rejected at " + id + " (" + last.Reject + ")";
            }
            return last == null ? "empty" : last.Outcome.ToString();
        }
    }
}

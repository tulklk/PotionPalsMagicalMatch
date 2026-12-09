using System;
using System.Collections.Generic;
using System.Threading;

namespace PotionPals.Gameplay
{
    public enum BoosterType { None = -1, Undo = 0, Shuffle = 1, MagicMatch = 2 }

    /// <summary>
    /// Pure booster rules (no Unity, no presentation). Every planner is side-effect free: it either returns a plan that
    /// the GameSession can execute with its normal rules, or null — a null plan never costs a charge.
    /// </summary>
    public static class BoosterLogic
    {
        public static readonly BoosterType[] All = { BoosterType.Undo, BoosterType.Shuffle, BoosterType.MagicMatch };

        /// <summary>Campaign level that introduces the booster (FTUE: Undo L2, Shuffle L3, Magic Match L4).</summary>
        public static int UnlockLevel(BoosterType t) => t switch
        {
            BoosterType.Undo => 2, BoosterType.Shuffle => 3, BoosterType.MagicMatch => 4, _ => int.MaxValue,
        };

        // ------------------------------------------------------------------ Magic Match
        /// <summary>
        /// Picks board tiles that complete one triple, using tiles already in the tray first.
        /// Only selectable (uncovered) tiles are used, and the tray must never reach its capacity before the match resolves.
        /// Returns the tile ids to pick in order, or null when no legal Magic Match exists.
        /// </summary>
        public static int[] PlanMagicMatch(GameSession s)
        {
            if (s == null || s.State != SessionStatus.Playing) return null;
            var l = s.Layout;
            var selectable = new List<int>[l.TypeCount];
            for (int t = 0; t < l.TypeCount; t++) selectable[t] = new List<int>();
            foreach (var id in s.SelectableTiles()) selectable[l.Types[id]].Add(id);
            // prefer tiles on higher layers (opens the board), then lower id (deterministic)
            foreach (var list in selectable) list.Sort((a, b) => l.Layers[a] != l.Layers[b] ? l.Layers[b].CompareTo(l.Layers[a]) : a.CompareTo(b));

            for (int need = 1; need <= l.MatchSize; need++)
            {
                if (s.Tray.Count + need - 1 >= l.TrayCapacity) break; // intermediate picks would fill the tray
                for (int t = 0; t < l.TypeCount; t++)
                {
                    if (s.TrayCountOf(t) != l.MatchSize - need || selectable[t].Count < need) continue;
                    return selectable[t].GetRange(0, need).ToArray();
                }
            }
            return null;
        }

        // ------------------------------------------------------------------ Shuffle
        /// <summary>
        /// Re-deals the types of the tiles still on the board (a permutation, so every ingredient count is kept) and only
        /// accepts an arrangement the solver proves winnable from the current tray. A budget / cancel outcome is not taken
        /// as "unsolvable"; it just means that candidate is skipped. Returns the full type array, or null.
        /// </summary>
        public static int[] PlanShuffle(LevelLayout layout, bool[] onBoard, int seed, int attempts = 24, int nodeBudgetPerAttempt = 40000,
                                        CancellationToken ct = default)
        {
            var ids = new List<int>();
            for (int i = 0; i < onBoard.Length; i++) if (onBoard[i]) ids.Add(i);
            if (ids.Count < 2) return null;
            var pool = new int[ids.Count];
            for (int k = 0; k < ids.Count; k++) pool[k] = layout.Types[ids[k]];
            bool allSame = true;
            for (int k = 1; k < pool.Length && allSame; k++) allSame = pool[k] == pool[0];
            if (allSame) return null;

            var rng = new Random(seed);
            for (int a = 0; a < attempts; a++)
            {
                if (ct.IsCancellationRequested) return null;
                for (int k = pool.Length - 1; k > 0; k--) { int j = rng.Next(k + 1); (pool[k], pool[j]) = (pool[j], pool[k]); }
                var types = (int[])layout.Types.Clone();
                int changed = 0;
                for (int k = 0; k < ids.Count; k++) { if (types[ids[k]] != pool[k]) changed++; types[ids[k]] = pool[k]; }
                if (changed == 0) continue; // must visibly change something
                var res = BoardSolver.Solve(layout.WithTypes(types), onBoard, nodeBudgetPerAttempt, ct);
                if (res.IsSolved) return types;
                if (res.Status == SolveStatus.Cancelled) return null;
            }
            return null;
        }
    }

    /// <summary>
    /// Magic Combo – clean-match streak. A <b>clean match</b> is a triple completed by <c>matchSize</c> consecutive picks of the
    /// same ingredient. Each clean match raises the streak (x1, x2, x3 …). Switching to another ingredient before the current
    /// run completes resets the streak to 0. Non-clean matches still count for the level but never raise the streak.
    /// No timer: thinking time never breaks a combo. Undo / Shuffle / Magic Match call <see cref="Break"/>.
    /// Counted once per confirmed pick transaction (the rules call it), never per tap, flight, fragment or animation callback.
    /// </summary>
    public sealed class ComboTracker
    {
        private readonly int _matchSize;
        private int _runType = -1;
        private int _runLength;

        /// <summary>Current clean-match streak (0 = none).</summary>
        public int Combo { get; private set; }
        public int Best { get; private set; }

        public ComboTracker(int matchSize = 3) { _matchSize = matchSize; }

        public void Reset() { Combo = 0; Best = 0; _runType = -1; _runLength = 0; }
        public void Break() { Combo = 0; _runType = -1; _runLength = 0; }

        /// <summary>Call once per accepted pick. Returns the streak when this pick completed a CLEAN match, else 0.</summary>
        public int OnPick(int type, bool matched)
        {
            if (type == _runType) _runLength++;
            else
            {
                if (_runType >= 0) Combo = 0; // switched ingredient before the run finished
                _runType = type;
                _runLength = 1;
            }
            if (!matched) return 0;
            bool clean = _runLength >= _matchSize;
            _runType = -1; _runLength = 0;   // the next pick starts a fresh run without breaking the streak
            if (!clean) return 0;             // valid match, counts for progress, no streak bonus
            Combo++;
            if (Combo > Best) Best = Combo;
            return Combo;
        }

        /// <summary>0 = basic (x1, no text), 1 NICE! (x2), 2 GREAT! (x3), 3 AMAZING! (x4), 4 MAGICAL! (x5+, VFX capped here).</summary>
        public static int Tier(int combo) => combo < 2 ? 0 : Math.Min(4, combo - 1);
        public static string Label(int tier) => tier switch { 1 => "NICE!", 2 => "GREAT!", 3 => "AMAZING!", 4 => "MAGICAL!", _ => "" };
    }
}

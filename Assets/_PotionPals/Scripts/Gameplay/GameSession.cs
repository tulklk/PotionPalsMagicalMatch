using System;
using System.Collections.Generic;

namespace PotionPals.Gameplay
{
    public enum SessionStatus { Playing, Won, Lost }
    public enum RejectReason { None, GameOver, NotOnBoard, Blocked }
    public enum MoveOutcome { Continue, Victory, Defeat }

    /// <summary>Everything the presentation needs to animate one accepted move.</summary>
    public sealed class MoveResult
    {
        public bool Accepted;
        public RejectReason Reject;
        public int TileId = -1;
        public int Type = -1;
        public int InsertIndex = -1;
        /// <summary>Tray order (tile ids) right after insertion, before any match is removed.</summary>
        public int[] TrayAfterInsert = Array.Empty<int>();
        /// <summary>Tiles removed by a match (empty when no match).</summary>
        public int[] MatchedIds = Array.Empty<int>();
        /// <summary>Tray order after the match was resolved (== TrayAfterInsert when no match).</summary>
        public int[] TrayAfterResolve = Array.Empty<int>();
        /// <summary>Board tiles that became selectable because this tile left the board.</summary>
        public int[] Unblocked = Array.Empty<int>();
        public int MatchesCompleted;
        public MoveOutcome Outcome;
        public bool IsMatch => MatchedIds.Length > 0;

        public static MoveResult Rejected(RejectReason r, int id) => new MoveResult { Accepted = false, Reject = r, TileId = id };
    }

    /// <summary>Result of an Undo: the tile went back to the board, the tray closed the gap, covered tiles are blocked again.</summary>
    public sealed class UndoResult
    {
        public int TileId = -1;
        public int[] TrayAfter = Array.Empty<int>();
        /// <summary>Board tiles the returned tile covers again (they become blocked).</summary>
        public int[] Reblocked = Array.Empty<int>();
    }

    /// <summary>
    /// Last Chance revive: the most recent unmatched tray tiles went back to their authored board slots (most recent first,
    /// i.e. a multi-step Undo), the level is playable again. Matched tiles, progress and the remaining tiles are untouched.
    /// </summary>
    public sealed class ReviveResult
    {
        /// <summary>One entry per returned tile, in return order (most recent pick first).</summary>
        public UndoResult[] Returned = Array.Empty<UndoResult>();
        public int[] TrayAfter = Array.Empty<int>();
    }

    /// <summary>
    /// Pure game rules (no Unity). Board + tray + match + win/lose.
    /// A move is resolved atomically: insert → group → match → lose check, so a 7th tile that completes a match never loses.
    /// Boosters: <see cref="Undo"/> returns the most recent unmatched pick; <see cref="ApplyBoardTypes"/> re-deals the
    /// ingredient types of the tiles still on the board (Shuffle). <see cref="Reset"/> restores the authored types.
    /// </summary>
    public sealed class GameSession
    {
        public LevelLayout Layout { get; }
        public SessionStatus State { get; private set; }
        public int MatchesCompleted { get; private set; }
        public int TotalMatches { get; }
        public int RemainingOnBoard { get; private set; }
        public IReadOnlyList<int> Tray => _tray;
        /// <summary>Accepted picks since the level started (Undo does not decrease it).</summary>
        public int Picks { get; private set; }
        public bool CanUndo => State == SessionStatus.Playing && _history.Count > 0;

        private readonly bool[] _onBoard;
        private readonly List<int> _tray = new List<int>();
        private readonly List<int> _history = new List<int>(); // tray tiles in pick order (matched tiles are removed)
        private readonly int[] _authoredTypes;

        public GameSession(LevelLayout layout)
        {
            Layout = layout;
            _onBoard = new bool[layout.TileCount];
            _authoredTypes = (int[])layout.Types.Clone();
            TotalMatches = layout.TileCount / layout.MatchSize;
            Reset();
        }

        public void Reset()
        {
            Array.Copy(_authoredTypes, Layout.Types, _authoredTypes.Length); // a Shuffle never leaks into the next attempt
            for (int i = 0; i < _onBoard.Length; i++) _onBoard[i] = true;
            _tray.Clear();
            _history.Clear();
            RemainingOnBoard = _onBoard.Length;
            MatchesCompleted = 0;
            Picks = 0;
            State = SessionStatus.Playing;
        }

        public bool[] OnBoardSnapshot() => (bool[])_onBoard.Clone();

        public int TrayCountOf(int type)
        {
            int c = 0;
            foreach (var t in _tray) if (Layout.Types[t] == type) c++;
            return c;
        }

        /// <summary>Undo the most recent pick that has not been matched. Rejected (null) when nothing can be undone.</summary>
        public UndoResult Undo()
        {
            if (!CanUndo) return null;
            return PopHistory();
        }

        /// <summary>
        /// Which tray tiles a revive would send back to the board (most recent unmatched pick first), or null when the level
        /// is not lost or nothing can return. Pure query: validates a revive BEFORE anything is charged.
        /// </summary>
        public int[] PlanRevive(int maxTiles)
        {
            if (State != SessionStatus.Lost || maxTiles <= 0 || _history.Count == 0) return null;
            int n = Math.Min(maxTiles, _history.Count);
            var ids = new int[n];
            for (int i = 0; i < n; i++) ids[i] = _history[_history.Count - 1 - i];
            return ids;
        }

        /// <summary>
        /// Commits a revive planned by <see cref="PlanRevive"/>: the planned tiles return to their own board slots (never
        /// destroyed or duplicated, ingredient counts stay exact), the tray keeps the rest and the session is playable again.
        /// Returns null (nothing changed) when the plan no longer matches the session.
        /// </summary>
        public ReviveResult Revive(int[] plan)
        {
            var expected = plan != null ? PlanRevive(plan.Length) : null;
            if (expected == null) return null;
            for (int i = 0; i < plan.Length; i++) if (plan[i] != expected[i]) return null;
            State = SessionStatus.Playing;
            var returned = new UndoResult[plan.Length];
            for (int i = 0; i < plan.Length; i++) returned[i] = PopHistory();
            return new ReviveResult { Returned = returned, TrayAfter = _tray.ToArray() };
        }

        private UndoResult PopHistory()
        {
            int id = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            _tray.Remove(id);
            _onBoard[id] = true;
            RemainingOnBoard++;
            var reblocked = new List<int>();
            for (int i = 0; i < _onBoard.Length; i++)
                if (i != id && _onBoard[i] && Array.IndexOf(Layout.CoveredBy[i], id) >= 0) reblocked.Add(i);
            return new UndoResult { TileId = id, TrayAfter = _tray.ToArray(), Reblocked = reblocked.ToArray() };
        }

        /// <summary>
        /// Shuffle: assigns new types to tiles that are still on the board. Only a permutation of the current on-board
        /// types is accepted (tile counts per ingredient, geometry, layers and blocking are untouched).
        /// </summary>
        public bool ApplyBoardTypes(int[] newTypes)
        {
            if (State != SessionStatus.Playing || newTypes == null || newTypes.Length != Layout.TileCount) return false;
            var delta = new int[Layout.TypeCount];
            for (int i = 0; i < newTypes.Length; i++)
            {
                if (!_onBoard[i]) { if (newTypes[i] != Layout.Types[i]) return false; continue; }
                if (newTypes[i] < 0 || newTypes[i] >= Layout.TypeCount) return false;
                delta[Layout.Types[i]]--; delta[newTypes[i]]++;
            }
            foreach (var d in delta) if (d != 0) return false;
            Array.Copy(newTypes, Layout.Types, newTypes.Length);
            return true;
        }

        public bool IsOnBoard(int id) => id >= 0 && id < _onBoard.Length && _onBoard[id];

        public bool IsBlocked(int id)
        {
            foreach (var above in Layout.CoveredBy[id])
                if (_onBoard[above]) return true;
            return false;
        }

        public bool IsSelectable(int id) => State == SessionStatus.Playing && IsOnBoard(id) && !IsBlocked(id);

        public IEnumerable<int> SelectableTiles()
        {
            for (int i = 0; i < _onBoard.Length; i++) if (IsSelectable(i)) yield return i;
        }

        public MoveResult Select(int id)
        {
            if (State != SessionStatus.Playing) return MoveResult.Rejected(RejectReason.GameOver, id);
            if (!IsOnBoard(id)) return MoveResult.Rejected(RejectReason.NotOnBoard, id);
            if (IsBlocked(id)) return MoveResult.Rejected(RejectReason.Blocked, id);

            var r = new MoveResult { Accepted = true, TileId = id, Type = Layout.Types[id] };

            // 1. take the tile off the board and report which tiles it was covering that are now free
            _onBoard[id] = false;
            RemainingOnBoard--;
            var freed = new List<int>();
            for (int i = 0; i < _onBoard.Length; i++)
                if (_onBoard[i] && Array.IndexOf(Layout.CoveredBy[i], id) >= 0 && !IsBlocked(i)) freed.Add(i);
            r.Unblocked = freed.ToArray();

            // 2. group: insert right after the last tile of the same type, else at the end
            int insert = _tray.Count;
            for (int i = _tray.Count - 1; i >= 0; i--)
                if (Layout.Types[_tray[i]] == r.Type) { insert = i + 1; break; }
            _tray.Insert(insert, id);
            _history.Add(id);
            Picks++;
            r.InsertIndex = insert;
            r.TrayAfterInsert = _tray.ToArray();

            // 3. match: grouping guarantees same-type tiles are contiguous
            int first = _tray.FindIndex(t => Layout.Types[t] == r.Type);
            int count = 0;
            for (int i = first; i < _tray.Count && Layout.Types[_tray[i]] == r.Type; i++) count++;
            if (count >= Layout.MatchSize)
            {
                r.MatchedIds = _tray.GetRange(first, Layout.MatchSize).ToArray();
                _tray.RemoveRange(first, Layout.MatchSize);
                foreach (var m in r.MatchedIds) _history.Remove(m); // a completed match can never be undone
                MatchesCompleted++;
            }
            r.TrayAfterResolve = _tray.ToArray();
            r.MatchesCompleted = MatchesCompleted;

            // 4. win / lose — evaluated only after the match is resolved
            if (RemainingOnBoard == 0 && _tray.Count == 0) { State = SessionStatus.Won; r.Outcome = MoveOutcome.Victory; }
            else if (_tray.Count >= Layout.TrayCapacity) { State = SessionStatus.Lost; r.Outcome = MoveOutcome.Defeat; }
            else if (RemainingOnBoard == 0) { State = SessionStatus.Lost; r.Outcome = MoveOutcome.Defeat; } // unreachable with full triples; safety
            else r.Outcome = MoveOutcome.Continue;
            return r;
        }
    }
}

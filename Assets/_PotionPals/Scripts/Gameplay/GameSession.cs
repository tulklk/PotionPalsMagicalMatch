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

    /// <summary>
    /// Pure game rules (no Unity). Board + tray + match + win/lose.
    /// A move is resolved atomically: insert → group → match → lose check, so a 7th tile that completes a match never loses.
    /// </summary>
    public sealed class GameSession
    {
        public LevelLayout Layout { get; }
        public SessionStatus State { get; private set; }
        public int MatchesCompleted { get; private set; }
        public int TotalMatches { get; }
        public int RemainingOnBoard { get; private set; }
        public IReadOnlyList<int> Tray => _tray;

        private readonly bool[] _onBoard;
        private readonly List<int> _tray = new List<int>();

        public GameSession(LevelLayout layout)
        {
            Layout = layout;
            _onBoard = new bool[layout.TileCount];
            TotalMatches = layout.TileCount / layout.MatchSize;
            Reset();
        }

        public void Reset()
        {
            for (int i = 0; i < _onBoard.Length; i++) _onBoard[i] = true;
            _tray.Clear();
            RemainingOnBoard = _onBoard.Length;
            MatchesCompleted = 0;
            State = SessionStatus.Playing;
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

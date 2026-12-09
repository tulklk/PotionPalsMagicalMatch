using System.Collections.Generic;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.UI;
using UnityEngine;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// Logic-level gate consulted by the GameFlowController before any tile pick or booster runs
    /// (the overlay's raycast shield is only the visual half). Cleared as soon as the step completes.
    /// </summary>
    public sealed class TutorialInputGate : IGameplayInputGate
    {
        private readonly HashSet<int> _tiles = new HashSet<int>();
        public TutorialAction Allowed { get; private set; } = TutorialAction.Everything;
        public bool Restricting { get; private set; }

        public void Restrict(TutorialAction allowed, IEnumerable<int> tiles)
        {
            Restricting = true;
            Allowed = allowed;
            _tiles.Clear();
            if (tiles != null) foreach (var t in tiles) _tiles.Add(t);
        }

        public void Release(int tileId) => _tiles.Remove(tileId);

        public void Clear()
        {
            Restricting = false;
            Allowed = TutorialAction.Everything;
            _tiles.Clear();
        }

        public bool AllowTile(int tileId)
        {
            if (!Restricting || (Allowed & TutorialAction.AnyTile) != 0) return true;
            return (Allowed & TutorialAction.TargetTiles) != 0 && _tiles.Contains(tileId);
        }

        public bool AllowBooster(BoosterType type)
        {
            if (!Restricting) return true;
            var needed = type switch
            {
                BoosterType.Undo => TutorialAction.Undo,
                BoosterType.Shuffle => TutorialAction.Shuffle,
                BoosterType.MagicMatch => TutorialAction.MagicMatch,
                _ => TutorialAction.None,
            };
            return needed != TutorialAction.None && (Allowed & needed) != 0;
        }
    }

    /// <summary>Turns a step's target description into live RectTransforms / tile ids (resolved when the step starts).</summary>
    public static class TutorialTargetResolver
    {
        public static List<int> ResolveTiles(TutorialStepDefinition step, GameSession session)
        {
            var ids = new List<int>();
            switch (step.targetKind)
            {
                case TutorialTargetKind.Tiles:
                    foreach (var id in step.targetTileIds) if (session.IsOnBoard(id)) ids.Add(id);
                    break;
                case TutorialTargetKind.FirstSelectableTile:
                    int best = -1;
                    foreach (var id in session.SelectableTiles())
                        if (best < 0 || session.Layout.Layers[id] > session.Layout.Layers[best]) best = id;
                    if (best >= 0) ids.Add(best);
                    break;
            }
            return ids;
        }

        public static List<RectTransform> ResolveRects(TutorialStepDefinition step, List<int> tiles, GameFlowController flow, BoosterBarController boosters)
        {
            var rects = new List<RectTransform>();
            switch (step.targetKind)
            {
                case TutorialTargetKind.Tiles:
                case TutorialTargetKind.FirstSelectableTile:
                    foreach (var id in tiles) if (flow.Board.Views.TryGetValue(id, out var v)) rects.Add((RectTransform)v.transform);
                    break;
                case TutorialTargetKind.Tray: rects.Add((RectTransform)flow.Tray.transform); break;
                case TutorialTargetKind.Board: rects.Add(flow.Board.Root); break;
                case TutorialTargetKind.Booster:
                    var b = boosters != null ? boosters.Button(step.targetBooster) : null;
                    if (b != null) rects.Add((RectTransform)b.transform);
                    break;
            }
            return rects;
        }

        /// <summary>Idle hint: the most helpful legal pick (finishes / builds a triple), else the topmost free tile.</summary>
        public static int SuggestTile(GameSession s)
        {
            var plan = BoosterLogic.PlanMagicMatch(s);
            if (plan != null && plan.Length > 0) return plan[0];
            int best = -1;
            foreach (var id in s.SelectableTiles())
                if (best < 0 || s.Layout.Layers[id] > s.Layout.Layers[best]) best = id;
            return best;
        }
    }
}

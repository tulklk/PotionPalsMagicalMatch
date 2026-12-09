using System;

namespace PotionPals.Gameplay
{
    /// <summary>Immutable, engine-free level data used by the game logic, solver and tests.</summary>
    public sealed class LevelLayout
    {
        public const float TileSize = 1f;
        private const float Epsilon = 0.001f;

        public readonly int[] Types;
        public readonly float[] X;
        public readonly float[] Y;
        public readonly int[] Layers;
        public readonly int TypeCount;
        public readonly int TrayCapacity;
        public readonly int MatchSize;

        /// <summary>For each tile, the tiles on a higher layer that overlap it (they block it while on the board).</summary>
        public readonly int[][] CoveredBy;

        public int TileCount => Types.Length;

        public LevelLayout(int[] types, float[] x, float[] y, int[] layers, int typeCount, int trayCapacity = 7, int matchSize = 3)
        {
            if (types.Length != x.Length || x.Length != y.Length || y.Length != layers.Length)
                throw new ArgumentException("Placement arrays must have the same length.");
            Types = types; X = x; Y = y; Layers = layers;
            TypeCount = typeCount; TrayCapacity = trayCapacity; MatchSize = matchSize;

            CoveredBy = new int[types.Length][];
            var tmp = new System.Collections.Generic.List<int>();
            for (int i = 0; i < types.Length; i++)
            {
                tmp.Clear();
                for (int j = 0; j < types.Length; j++)
                    if (Layers[j] > Layers[i] && Overlaps(i, j)) tmp.Add(j);
                CoveredBy[i] = tmp.ToArray();
            }
        }

        /// <summary>Copy that shares geometry (positions, layers, cover graph) but owns its own type array (solver / shuffle what-ifs).</summary>
        public LevelLayout WithTypes(int[] types)
        {
            if (types == null || types.Length != Types.Length) throw new ArgumentException("Type array must match the tile count.");
            return new LevelLayout(this, (int[])types.Clone());
        }

        private LevelLayout(LevelLayout src, int[] types)
        {
            Types = types; X = src.X; Y = src.Y; Layers = src.Layers;
            TypeCount = src.TypeCount; TrayCapacity = src.TrayCapacity; MatchSize = src.MatchSize;
            CoveredBy = src.CoveredBy;
        }

        /// <summary>Axis-aligned overlap of two tiles' logical bounds (touching edges do not overlap).</summary>
        public bool Overlaps(int a, int b) =>
            Math.Abs(X[a] - X[b]) < TileSize - Epsilon && Math.Abs(Y[a] - Y[b]) < TileSize - Epsilon;
    }
}

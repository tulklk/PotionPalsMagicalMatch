using System;
using UnityEngine;

namespace PotionPals.Gameplay
{
    /// <summary>
    /// Authored level: tile placements in logical board units (1 unit = 1 tile), layer index and type.
    /// Overlap/blocking is computed from these logical bounds only, never from screen pixels.
    /// </summary>
    [CreateAssetMenu(menuName = "Potion Pals/Level Definition", fileName = "LD_Level")]
    public sealed class LevelDefinition : ScriptableObject
    {
        [Serializable]
        public struct Placement
        {
            public int type;      // index into tileTypes
            public Vector2 position;
            public int layer;     // 0 = bottom
        }

        public int levelNumber = 1;
        [Tooltip("Seed used by the level tool to assign types (kept for reproducibility).")]
        public int seed;
        public TileDefinition[] tileTypes = new TileDefinition[0];
        public Placement[] placements = new Placement[0];
        public int trayCapacity = 7;
        public int matchSize = 3;
        [Tooltip("Largest tile size (px at 1080×1920). The board fits the gameplay area up to this size.")]
        public float maxTileSize = 200f;

        public LevelLayout ToLayout()
        {
            var types = new int[placements.Length];
            var x = new float[placements.Length];
            var y = new float[placements.Length];
            var layers = new int[placements.Length];
            for (int i = 0; i < placements.Length; i++)
            {
                types[i] = placements[i].type;
                x[i] = placements[i].position.x;
                y[i] = placements[i].position.y;
                layers[i] = placements[i].layer;
            }
            return new LevelLayout(types, x, y, layers, tileTypes.Length, trayCapacity, matchSize);
        }
    }
}

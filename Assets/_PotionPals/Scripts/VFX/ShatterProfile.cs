using System;
using UnityEngine;

namespace PotionPals.VFX
{
    public enum VfxQuality { Low, Medium, High }

    /// <summary>
    /// Pre-generated tile fracture templates (convex Voronoi cells of the unit tile, authored by PotionPalsGameFeelBuilder).
    /// Each fragment keeps its polygon in tile space plus the part that overlaps the ingredient icon, so a fragment can show
    /// the real Tile_Base and icon pixels (UV-mapped from the same atlas) — no texture reads, no runtime mesh generation.
    /// </summary>
    [CreateAssetMenu(menuName = "Potion Pals/Shatter Profile", fileName = "SP_TileShatter")]
    public sealed class ShatterProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Fragment
        {
            public Vector2[] poly = new Vector2[0];      // tile space 0..1, convex, CCW
            public Vector2[] iconPoly = new Vector2[0];  // poly ∩ icon rect (empty when outside the icon)
            public Vector2 centroid;
        }

        [Serializable]
        public sealed class FragmentSet
        {
            public Vector2[] seeds = new Vector2[0];
            public Fragment[] fragments = new Fragment[0];
        }

        public FragmentSet low = new FragmentSet(), medium = new FragmentSet(), high = new FragmentSet();
        [Tooltip("Icon rect inside the tile (PF_Tile: 0.84 of the tile, centred).")]
        public Rect iconRect = new Rect(0.08f, 0.08f, 0.84f, 0.84f);

        [Header("Motion (tile-local pixels)")]
        public Vector2 speed = new Vector2(220f, 480f);
        public float upwardBias = 170f;
        public float gravity = 1300f;
        public float spin = 560f;
        public Vector2 lifetime = new Vector2(0.38f, 0.62f);
        public Vector2 endScale = new Vector2(0.45f, 0.7f);
        [Tooltip("Shard size relative to its fracture cell (< 1 = smaller, airier debris).")]
        public float shardScale = 1f;
        [Tooltip("Normalised lifetime where the fade / shrink-out starts (0.68 = the last third).")]
        [Range(0.3f, 0.95f)] public float fadeStart = 0.55f;

        [Header("Pieces (the combo tier asks for a count: fracture cells first, then small chips)")]
        [Tooltip("Piece count multiplier on Low / High quality (Medium = the tier's count).")]
        public float lowPieces = 0.7f, highPieces = 1.25f;
        [Tooltip("Chip size relative to its fracture cell.")]
        public Vector2 chipScale = new Vector2(0.35f, 0.55f);
        [Tooltip("Chips fly a little faster than the big shards (light pieces).")]
        public float chipSpeedBoost = 1.2f;
        [Tooltip("Draw the ingredient picture on the shards. Off: the shards are plain ceramic and the ingredient bursts into its own particles.")]
        public bool iconOnShards = false;

        [Header("Ceramic look")]
        public Color rimColor = new Color(0.55f, 0.36f, 0.2f, 1f);
        public float rimScale = 1.07f;
        public Color lightEdge = Color.white;
        public Color darkEdge = new Color(0.8f, 0.72f, 0.66f, 1f);

        public static VfxQuality Quality = VfxQuality.Medium;

        public FragmentSet For(VfxQuality q) => q == VfxQuality.Low ? low : q == VfxQuality.High ? high : medium;

        /// <summary>Pieces per tile for a combo tier's count on this quality (never fewer than 3).</summary>
        public int PiecesFor(VfxQuality q, int tierPieces)
        {
            float k = q == VfxQuality.Low ? lowPieces : q == VfxQuality.High ? highPieces : 1f;
            return Mathf.Max(3, Mathf.RoundToInt(tierPieces * k));
        }
    }
}

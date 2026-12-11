using UnityEngine;
using UnityEngine.Serialization;

namespace PotionPals.Gameplay
{
    /// <summary>What a matched ingredient bursts into (its own particles, separate from the ceramic tile debris).</summary>
    [System.Flags]
    public enum IngredientFx
    {
        None = 0,
        Sparks = 1 << 0,    // generic magic sparks
        Embers = 1 << 1,    // fire: orange sparks + rising embers
        Crystals = 1 << 2,  // ice / amethyst: crystal fragments
        Leaves = 1 << 3,    // leaf: green sparks + little leaves
        Droplets = 1 << 4,  // potions: coloured droplets
        Stars = 1 << 5,     // star: golden stars
        Dust = 1 << 6,      // mushroom: soft magic dust
    }

    /// <summary>Data for one tile type (8 in the level).</summary>
    [CreateAssetMenu(menuName = "Potion Pals/Tile Definition", fileName = "TD_NewTile")]
    public sealed class TileDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public Sprite icon;
        [Tooltip("UI accent of this ingredient (highlights, progress).")]
        [FormerlySerializedAs("accentColor")]
        public Color themeColor = Color.white;
        [Tooltip("Colour used by match VFX in Phase 3 (HDR allowed for bloom).")]
        [ColorUsage(true, true)]
        public Color vfxColor = Color.white;
        [Tooltip("What this ingredient bursts into when matched.")]
        public IngredientFx burstStyle = IngredientFx.Sparks;
        [Tooltip("Second colour of the burst (e.g. the ember core, the potion highlight).")]
        public Color burstColorB = Color.white;
    }
}

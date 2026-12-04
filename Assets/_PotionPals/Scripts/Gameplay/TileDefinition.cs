using UnityEngine;
using UnityEngine.Serialization;

namespace PotionPals.Gameplay
{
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
    }
}

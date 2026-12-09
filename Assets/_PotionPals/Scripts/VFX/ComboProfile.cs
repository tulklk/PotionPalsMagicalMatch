using System;
using PotionPals.Audio;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// Data-driven Magic Combo tiers (index 0 = x1 basic … 4 = x5+ MAGICAL!). Text colours / outlines, VFX intensity and audio
    /// layers grow per tier; everything above x5 reuses the top tier so effects never overload.
    /// </summary>
    [CreateAssetMenu(menuName = "Potion Pals/Combo Profile", fileName = "CP_MagicCombo")]
    public sealed class ComboProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Tier
        {
            public string label = "";
            public Color face = Color.white;
            public Color outline = Color.black;
            [Tooltip("Shared Baloo 2 ExtraBold preset with this tier's outline (no material instances at runtime).")]
            public Material textMaterial;
            [ColorUsage(false, true)] public Color vfxColor = Color.white;
            [Tooltip("Shard speed multiplier for the matched tiles.")]
            public float shatterPower = 1f;
            public float burstScale = 1f;
            public int sparkles = 8;
            public bool shockwave;
            public bool extraTrails;
            public bool confetti;
            public bool mascotExcited;
            public bool playSfx = true;
            public Sfx sfx = Sfx.MatchSparkle;
            public float pitch;
            public float textPunch = 1.15f;
        }

        public Tier[] tiers = new Tier[5];
        [Tooltip("Golden final-match override (bigger shatter + burst).")]
        public float finalMatchPower = 1.45f;

        public Tier For(int combo)
        {
            if (tiers == null || tiers.Length == 0) return null;
            return tiers[Mathf.Clamp(combo, 1, tiers.Length) - 1];
        }
    }
}

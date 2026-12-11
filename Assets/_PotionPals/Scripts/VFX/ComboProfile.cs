using System;
using PotionPals.Audio;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>Layers of the shared combo spell (VFX_ComboSpell). Each tier switches on its own set — tiers differ in kind, not only in size.</summary>
    [Flags]
    public enum ComboLayers
    {
        None = 0,
        Glow = 1 << 0,          // soft radial glow (low alpha: never a white core)
        Sparkles = 1 << 1,      // small star burst
        RisingSparks = 1 << 2,  // floating magic sparks drifting up
        InnerRune = 1 << 3,     // thin inner magic circle (hexagram), turns one way
        OuterRune = 1 << 4,     // thin outer rune ring with glyphs, turns the other way
        Symbols = 1 << 5,       // a few floating rune symbols
        OrbitStars = 1 << 6,    // stars orbiting the circle
        Shockwave = 1 << 7,     // expanding soft ring
        Shockwave2 = 1 << 8,    // second, delayed ring (double shockwave)
        Orb = 1 << 9,           // energy orb in the centre
        StarBurst = 1 << 10,    // radial star burst
        Rays = 1 << 11,         // soft magical rays
        Swirl = 1 << 12,        // purple magic swirl
        Dust = 1 << 13,         // magical dust
    }

    /// <summary>
    /// Data-driven Magic Combo tiers (index 0 = x1 basic … 4 = x5+ MAGICAL!). Text colours / outlines, the spell layers, their size
    /// and duration, spark and shatter counts and the audio layers grow per tier; everything above x5 reuses the top tier.
    /// Phase themes recolour the one shared spell per chapter (no per-phase prefabs or code).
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
            [Tooltip("Accent of this tier (sparks, shockwave). The phase theme supplies the rune / glow colours.")]
            [ColorUsage(false, true)] public Color vfxColor = Color.white;
            [Tooltip("Shard speed multiplier for the matched tiles.")]
            public float shatterPower = 1f;
            [Tooltip("Pieces per matched tile on Medium quality (fracture cells first, then small chips).")]
            public int shatterPieces = 6;
            public float burstScale = 1f;
            [Tooltip("Spark particles of the spell (star burst / rising sparks), Medium quality.")]
            public int sparkles = 8;
            public bool shockwave;
            public bool extraTrails;
            public bool confetti;
            [Tooltip("Size of the combo spell (1 = authored size). 0 = no spell circle.")]
            public float spellScale;
            [Tooltip("Spell layers for this tier.")]
            public ComboLayers layers = ComboLayers.Sparkles;
            [Tooltip("Seconds the spell plays (its particles are time-scaled to fit).")]
            public float duration = 0.5f;
            [Tooltip("Peak alpha of the soft centre glow (kept low: no white core).")]
            [Range(0f, 1f)] public float glowAlpha = 0.3f;
            [Tooltip("A soft golden column of light, kept inside the gameplay VFX area (top tier).")]
            public bool lightPillar;
            public bool mascotExcited;
            public bool playSfx = true;
            public Sfx sfx = Sfx.MatchSparkle;
            public float pitch;
            public float textPunch = 1.15f;
        }

        /// <summary>Colours (and optional particle look) of the combo spell for one chapter of the map.</summary>
        [Serializable]
        public sealed class PhaseTheme
        {
            public string name = "";
            [Tooltip("First level of this phase. 0 = phase not released yet (never picked).")]
            public int fromLevel;
            [Tooltip("Glow, swirl, inner circle.")]
            public Color primary = new Color(0.72f, 0.48f, 1f);
            [Tooltip("Outer rune ring, symbols, stars, light pillar.")]
            public Color secondary = new Color(1f, 0.84f, 0.45f);
            [Tooltip("Soft cream highlight (orbiting stars, orb core).")]
            public Color highlight = new Color(1f, 0.96f, 0.86f);
            [Tooltip("Optional particle material for the stars of this phase (e.g. snowflakes, embers). Empty = the default star.")]
            public Material starMaterial;
        }

        public Tier[] tiers = new Tier[5];
        [Tooltip("Golden final-match override (bigger shatter + burst).")]
        public float finalMatchPower = 1.45f;
        [Tooltip("Phase colour themes, in map order. Phase 1 is the fallback.")]
        public PhaseTheme[] themes = new PhaseTheme[0];

        public Tier For(int combo)
        {
            if (tiers == null || tiers.Length == 0) return null;
            return tiers[Mathf.Clamp(combo, 1, tiers.Length) - 1];
        }

        /// <summary>The theme of the latest released phase that starts at or before <paramref name="levelNumber"/> (phase 1 otherwise).</summary>
        public PhaseTheme ThemeForLevel(int levelNumber)
        {
            if (themes == null || themes.Length == 0) return null;
            var best = themes[0];
            for (int i = 1; i < themes.Length; i++)
            {
                var t = themes[i];
                if (t != null && t.fromLevel > 0 && levelNumber >= t.fromLevel && t.fromLevel >= best.fromLevel) best = t;
            }
            return best;
        }
    }
}

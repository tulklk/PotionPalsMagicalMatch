using System;
using System.Collections.Generic;
using UnityEngine;

namespace PotionPals.Core
{
    public enum CosmeticType { Avatar, Frame }
    public enum CosmeticRarity { Common, Uncommon, Rare, Epic, Legendary, Mythic }

    /// <summary>Particle look of an animated cosmetic (sprites come from <see cref="CosmeticFxSprites"/>).</summary>
    public enum CosmeticFx { None, Sparkle, Star, Leaf, Petal, Snow, Bubble, Ember, Dust, Crystal, Spirit }
    public enum CosmeticFxMotion { Twinkle, Rise, Fall, Drift, Orbit }
    public enum CosmeticReveal { None, Sparkle, Burst, Ring, Mythic }
    /// <summary>How the character moves inside an animated avatar (Auto = picked from its particle theme).</summary>
    public enum CosmeticMotion { Auto, None, Bob, Sway, Bounce, Float, Waddle, Hop }

    /// <summary>
    /// Data-driven look of one cosmetic: every layer is optional and tuned in the Inspector (catalog asset). The runtime
    /// <c>CosmeticAnimationController</c> composes pooled UI layers from it; nothing here is per-frame or allocating.
    /// </summary>
    [Serializable]
    public sealed class CosmeticAnimationProfile
    {
        public bool animated;
        [Tooltip("Global multiplier (alpha / particle amount) — tone a cosmetic down without editing every layer.")]
        [Range(0f, 1.5f)] public float strength = 1f;
        public Color primary = Color.white;
        public Color secondary = Color.white;

        [Header("Back glow (behind the portrait)")]
        public bool glow;
        [Range(0f, 1f)] public float glowAlpha = 0.35f;
        public float glowPeriod = 3.2f;
        public float glowScale = 1.3f;

        [Header("Aura / energy ring (behind)")]
        public bool aura;
        public float auraSpeed = 18f;
        public bool ring;
        public float ringSpeed = 40f;

        [Header("Shimmer / light sweep (on the sprite itself)")]
        public bool shimmer;
        public float shimmerPeriod = 3.6f;
        [Range(0f, 1f)] public float shimmerAlpha = 0.3f;
        public bool sweep;
        public float sweepPeriod = 4.5f;

        [Header("Traveling highlights (along the frame border)")]
        [Range(0, 4)] public int travelers;
        public float travelSpeed = 0.22f;

        [Header("Particles")]
        public CosmeticFx particle = CosmeticFx.None;
        public CosmeticFxMotion motion = CosmeticFxMotion.Twinkle;
        [Range(0, 16)] public int particleCount;
        public Vector2 particleSize = new Vector2(14f, 26f);
        public float particleSpeed = 1f;
        [Range(0, 8)] public int orbiters;
        public float orbitSpeed = 30f;

        [Header("Accent glows (normalized points on the sprite, e.g. gems)")]
        public Vector2[] accents = new Vector2[0];
        public Color accentColor = Color.white;

        [Header("Motion / equip")]
        [Range(0f, 0.04f)] public float breathe;
        [Tooltip("Avatars: the character moves inside its own shape (the art is clipped to the avatar silhouette).")]
        public CosmeticMotion characterMotion = CosmeticMotion.Auto;
        [Range(0f, 2f)] public float motionAmount = 1f;

        /// <summary>Resolved character motion: Auto follows the theme (leaves sway, bubbles hop, embers bounce, spirits float…).</summary>
        public CosmeticMotion ResolvedMotion => characterMotion != CosmeticMotion.Auto ? characterMotion : !animated ? CosmeticMotion.None : particle switch
        {
            CosmeticFx.Leaf or CosmeticFx.Petal => CosmeticMotion.Sway,
            CosmeticFx.Snow => CosmeticMotion.Waddle,
            CosmeticFx.Bubble => CosmeticMotion.Hop,
            CosmeticFx.Ember => CosmeticMotion.Bounce,
            CosmeticFx.Spirit or CosmeticFx.Star or CosmeticFx.Crystal => CosmeticMotion.Float,
            _ => CosmeticMotion.Bob,
        };
        public CosmeticReveal reveal = CosmeticReveal.None;

        /// <summary>Rough cost (layers + particles) used to balance avatar + frame when both animate.</summary>
        public int Weight => !animated ? 0 : particleCount + orbiters * 2 + travelers * 3 + (glow ? 2 : 0) + (aura ? 2 : 0) + (ring ? 2 : 0) + (shimmer ? 1 : 0) + (sweep ? 1 : 0);
    }

    /// <summary>One avatar or frame. <see cref="id"/> is the stable save key (never the sprite name or a list index).</summary>
    [Serializable]
    public sealed class CosmeticDefinition
    {
        public string id = "";
        public CosmeticType type;
        public string nameKey = "";
        public string descriptionKey = "";
        public Sprite sprite;
        public CosmeticRarity rarity;
        [Min(0)] public int coinPrice;
        public bool defaultOwned;
        public int sortOrder;
        [Tooltip("Frames: the transparent window (normalized, y up) the portrait shows through. Avatars: the opaque art rect. Measured by the builder.")]
        public Rect contentRect = new Rect(0f, 0f, 1f, 1f);
        public CosmeticAnimationProfile animation = new CosmeticAnimationProfile();
        [Tooltip("Optional future gate (e.g. a level). 0 = none. Purchase is never blocked by it yet.")]
        public int unlockLevel;

        [Header("Animated avatars: layers on the sprite's canvas (Tools/AvatarLayerSplitter)")]
        [Tooltip("The tile without the character (static).")]
        public Sprite layerPlate;
        [Tooltip("The character cut out: the only part that moves.")]
        public Sprite layerCharacter;
        [Tooltip("The tile rim, drawn over the character (static).")]
        public Sprite layerRim;

        /// <summary>Only the character moves (the tile and its rim stay still) when the three layers exist.</summary>
        public bool HasLayers => layerPlate != null && layerCharacter != null && layerRim != null;

        public bool IsFree => defaultOwned || coinPrice <= 0;
    }

    /// <summary>Shared particle / layer sprites of the cosmetic animations (generated editor-side, never at runtime).</summary>
    [Serializable]
    public sealed class CosmeticFxSprites
    {
        public Sprite glow, star, sparkle, leaf, petal, snow, bubble, crystal, ring, aura, sweep;
        public Material additive;

        public Sprite For(CosmeticFx fx) => fx switch
        {
            CosmeticFx.Sparkle => sparkle, CosmeticFx.Star => star, CosmeticFx.Leaf => leaf, CosmeticFx.Petal => petal,
            CosmeticFx.Snow => snow, CosmeticFx.Bubble => bubble, CosmeticFx.Crystal => crystal,
            CosmeticFx.Ember or CosmeticFx.Dust or CosmeticFx.Spirit => glow,
            _ => sparkle,
        };

        /// <summary>Glowing particles blend additively; shaped ones (leaf, petal, bubble…) keep their own colours.</summary>
        public static bool IsAdditive(CosmeticFx fx) => fx is CosmeticFx.Ember or CosmeticFx.Dust or CosmeticFx.Spirit or CosmeticFx.Sparkle or CosmeticFx.Star;
    }

    /// <summary>All avatars and frames (prices, rarity, animation) — edited in the Inspector, built by PotionPalsProfileBuilder.</summary>
    [CreateAssetMenu(menuName = "Potion Pals/Cosmetic Catalog", fileName = "CC_Cosmetics")]
    public sealed class CosmeticCatalog : ScriptableObject
    {
        [Tooltip("Bumped by the builder when default prices / rarity / animation change (older assets get the new defaults).")]
        public int defaultsVersion;
        public List<CosmeticDefinition> items = new List<CosmeticDefinition>();
        public CosmeticFxSprites fx = new CosmeticFxSprites();
        [Header("Collection complete (one-time coins when every item of a type is owned)")]
        [Min(0)] public int avatarCollectionReward = 2000;
        [Min(0)] public int frameCollectionReward = 3000;

        public CosmeticDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id) || items == null) return null;
            foreach (var d in items) if (d != null && d.id == id) return d;
            return null;
        }

        /// <summary>Items of one type sorted by <see cref="CosmeticDefinition.sortOrder"/> (new list; UI rebuild only).</summary>
        public List<CosmeticDefinition> OfType(CosmeticType t)
        {
            var list = new List<CosmeticDefinition>();
            if (items != null) foreach (var d in items) if (d != null && d.type == t) list.Add(d);
            list.Sort((a, b) => a.sortOrder.CompareTo(b.sortOrder));
            return list;
        }

        public int Count(CosmeticType t)
        {
            int n = 0;
            if (items != null) foreach (var d in items) if (d != null && d.type == t) n++;
            return n;
        }

        /// <summary>The fallback of a type: the first default-owned item by sort order (Avatar_01 / Frame_01).</summary>
        public CosmeticDefinition DefaultOf(CosmeticType t)
        {
            CosmeticDefinition best = null;
            if (items != null)
                foreach (var d in items)
                    if (d != null && d.type == t && d.defaultOwned && (best == null || d.sortOrder < best.sortOrder)) best = d;
            return best;
        }

        /// <summary>Editor / test validation: unique non-empty ids, a sprite each, a free default per type, sane prices.</summary>
        public bool Validate(out string error)
        {
            error = null;
            var seen = new HashSet<string>();
            foreach (var d in items)
            {
                if (d == null) { error = "null entry"; return false; }
                if (string.IsNullOrEmpty(d.id)) { error = "empty id"; return false; }
                if (!seen.Add(d.id)) { error = "duplicate id " + d.id; return false; }
                if (d.sprite == null) { error = "missing sprite " + d.id; return false; }
                if (!d.defaultOwned && d.coinPrice <= 0) { error = "paid item without price " + d.id; return false; }
            }
            if (DefaultOf(CosmeticType.Avatar) == null || DefaultOf(CosmeticType.Frame) == null) { error = "no free default avatar / frame"; return false; }
            return true;
        }
    }
}

using System;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// The one shared combo spell (VFX_ComboSpell / VFX_ComboPillar). Each child particle layer belongs to a <see cref="ComboLayers"/>
    /// flag and takes a colour role; <see cref="Configure"/> switches the tier's layers on, recolours them with the phase theme,
    /// time-scales them to the tier's duration, sets the spark counts and clips them to the gameplay VFX area.
    /// Called once per combo (no per-frame work, no allocation: the property block and default materials are cached).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VfxEffect))]
    public sealed class ComboSpellVfx : MonoBehaviour
    {
        public enum ColorRole { Primary, Secondary, Highlight, Accent, Fixed }

        [Serializable]
        public sealed class Layer
        {
            public ComboLayers flag;
            public ParticleSystem system;
            public ColorRole role;
            [Range(0f, 1f)] public float alpha = 1f;
            [Tooltip("Share of the tier's spark count emitted by this layer (0 = keep the authored burst).")]
            public float sparkShare;
            [Tooltip("Swapped for the phase theme's star material when it has one.")]
            public bool themeStar;
        }

        [SerializeField] private Layer[] layers = new Layer[0];
        [Tooltip("Seconds the authored particles take at simulation speed 1 (the tier's duration scales from it).")]
        [SerializeField] private float authoredDuration = 0.85f;

        private static MaterialPropertyBlock s_Block;
        private static readonly int ClipOn = Shader.PropertyToID("_VfxClipOn");
        private Material[] _defaultMats;
        private ParticleSystem _root;

        public int LayerCount => layers.Length;
        /// <summary>Active layers after the last Configure (tests / previews).</summary>
        public ComboLayers ActiveLayers { get; private set; }

        private void Awake() => Cache();

        private void Cache()
        {
            if (_defaultMats != null) return;
            _root = GetComponent<ParticleSystem>();
            _defaultMats = new Material[layers.Length];
            for (int i = 0; i < layers.Length; i++)
                if (layers[i].system != null) _defaultMats[i] = layers[i].system.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        }

        /// <param name="mask">Layers to play (the tier's layers; the pillar prefab plays all of its own).</param>
        /// <param name="sparks">Spark particles for the whole spell (already quality-scaled).</param>
        /// <param name="clip">Fade out at the edges of the gameplay VFX area (never over the tray / HUD / boosters).</param>
        public void Configure(ComboLayers mask, float duration, int sparks, float glowAlpha, Color accent, ComboProfile.PhaseTheme theme, bool clip)
        {
            Cache();
            if (s_Block == null) s_Block = new MaterialPropertyBlock();
            float speed = authoredDuration / Mathf.Max(0.1f, duration);
            var primary = theme != null ? theme.primary : new Color(0.72f, 0.48f, 1f);
            var secondary = theme != null ? theme.secondary : new Color(1f, 0.84f, 0.45f);
            var highlight = theme != null ? theme.highlight : new Color(1f, 0.96f, 0.86f);
            ActiveLayers = ComboLayers.None;
            for (int i = 0; i < layers.Length; i++)
            {
                var l = layers[i];
                if (l.system == null) continue;
                bool on = (mask & l.flag) != 0;
                if (l.system.gameObject.activeSelf != on) l.system.gameObject.SetActive(on);
                if (!on) continue;
                ActiveLayers |= l.flag;
                var main = l.system.main;
                main.simulationSpeed = speed;
                if (l.role != ColorRole.Fixed)
                {
                    var c = l.role == ColorRole.Primary ? primary : l.role == ColorRole.Secondary ? secondary : l.role == ColorRole.Highlight ? highlight : accent;
                    float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); if (m > 1f) { c.r /= m; c.g /= m; c.b /= m; } // vertex colours clamp at 1
                    c.a = l.flag == ComboLayers.Glow ? glowAlpha : l.alpha;
                    main.startColor = c;
                }
                if (l.sparkShare > 0f && l.system.emission.burstCount > 0)
                {
                    var em = l.system.emission;
                    var b = em.GetBurst(0);
                    b.count = Mathf.Max(1, Mathf.RoundToInt(sparks * l.sparkShare));
                    em.SetBurst(0, b);
                }
                var r = l.system.GetComponent<ParticleSystemRenderer>();
                if (l.themeStar) r.sharedMaterial = theme != null && theme.starMaterial != null ? theme.starMaterial : _defaultMats[i];
                r.GetPropertyBlock(s_Block);
                s_Block.SetFloat(ClipOn, clip ? 1f : 0f);
                r.SetPropertyBlock(s_Block);
            }
            if (_root != null) { _root.Clear(true); _root.Play(true); }
        }
    }
}

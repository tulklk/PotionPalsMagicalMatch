using System;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// VFX_IngredientBurst: what a matched ingredient bursts into (embers, crystal fragments, leaves, droplets, stars, dust),
    /// kept apart from the ceramic tile debris. One pooled prefab for every ingredient: <see cref="Configure"/> keeps only the
    /// layers of the tile's <see cref="IngredientFx"/> style and colours them from its definition. Called once per tile.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VfxEffect))]
    public sealed class IngredientBurstVfx : MonoBehaviour
    {
        [Serializable]
        public sealed class Layer
        {
            public IngredientFx styles;
            public ParticleSystem system;
            [Tooltip("true = the definition's second burst colour, false = its theme colour.")]
            public bool useColorB;
            [Range(0f, 1f)] public float alpha = 1f;
            [Tooltip("Particles at count scale 1.")]
            public int count = 6;
        }

        [SerializeField] private Layer[] layers = new Layer[0];
        private ParticleSystem _root;

        public IngredientFx LastStyle { get; private set; }

        /// <param name="countScale">Quality / combo scale of the particle counts (1 = Medium plain match).</param>
        public void Configure(IngredientFx style, Color a, Color b, float countScale)
        {
            if (_root == null) _root = GetComponent<ParticleSystem>();
            if (style == IngredientFx.None) style = IngredientFx.Sparks;
            LastStyle = style;
            foreach (var l in layers)
            {
                if (l.system == null) continue;
                bool on = (l.styles & style) != 0;
                if (l.system.gameObject.activeSelf != on) l.system.gameObject.SetActive(on);
                if (!on) continue;
                var c = l.useColorB ? b : a;
                float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); if (m > 1f) { c.r /= m; c.g /= m; c.b /= m; }
                c.a = l.alpha;
                var main = l.system.main; main.startColor = c;
                var em = l.system.emission;
                if (em.burstCount > 0)
                {
                    var burst = em.GetBurst(0);
                    burst.count = Mathf.Max(1, Mathf.RoundToInt(l.count * countScale));
                    em.SetBurst(0, burst);
                }
            }
            if (_root != null) { _root.Clear(true); _root.Play(true); }
        }
    }
}

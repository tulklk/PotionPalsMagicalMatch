using System;
using TMPro;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>Single source of truth for the UI look: palette, fonts, text materials and motion timings.</summary>
    [CreateAssetMenu(menuName = "Potion Pals/UI Theme", fileName = "UITheme")]
    public sealed class UITheme : ScriptableObject
    {
        [Header("Palette")]
        public Color deepViolet = new Color32(0x30, 0x20, 0x4D, 0xFF);
        public Color magicPurple = new Color32(0x76, 0x55, 0xB7, 0xFF);
        public Color lavender = new Color32(0xE8, 0xD5, 0xFF, 0xFF);
        public Color goldenGlow = new Color32(0xFF, 0xC6, 0x6D, 0xFF);
        public Color mintGreen = new Color32(0x75, 0xD9, 0xB5, 0xFF);
        public Color creamIvory = new Color32(0xFF, 0xF3, 0xD8, 0xFF);
        public Color darkText = new Color32(0x49, 0x30, 0x4F, 0xFF);

        [Header("Typography")]
        [Tooltip("Fraunces (SIL OFL) – titles, logo, buttons.")]
        public TMP_FontAsset titleFont;
        [Tooltip("Andika (SIL OFL) – body text.")]
        public TMP_FontAsset bodyFont;
        public Material logoMaterial;
        public Material buttonLightMaterial;
        public Material buttonDarkMaterial;

        [Header("Motion")]
        public float pressScale = 0.92f;
        public float pressDuration = 0.08f;
        public float releaseDuration = 0.35f;
        public float popupInDuration = 0.35f;
        public float popupOutDuration = 0.2f;

        [Header("Typography styles (Baloo 2 / Nunito / Sansita Swashed)")]
        [Tooltip("Authored by Tools → Potion Pals → Typography. Each style pairs a font asset with a material of the SAME atlas.")]
        public TextStyle[] textStyles = new TextStyle[0];

        public TextStyle Style(string id)
        {
            if (textStyles == null) return null;
            foreach (var s in textStyles) if (s != null && s.id == id) return s;
            return null;
        }
    }

    /// <summary>One reusable text style (font + shared material + size rules + colour). No synthetic bold / italic.</summary>
    [Serializable]
    public sealed class TextStyle
    {
        public string id = "BodyBold";
        public TMP_FontAsset font;
        [Tooltip("Shared preset material – must belong to the font's atlas.")]
        public Material material;
        public float size = 40f;
        [Tooltip("Auto Size shrinks long strings down to Min Size (never above Size).")]
        public bool autoSize = true;
        public float minSize = 26f;
        public Color color = Color.white;
        public bool gradient;
        public Color gradientTop = Color.white;
        public Color gradientBottom = Color.white;
        public float characterSpacing;
        public float lineSpacing;
        [Tooltip("Negative top/bottom margin as a fraction of Size. Baloo 2 has very tall ascenders/descenders (~1.6 em line), so " +
                 "single-line labels may use the empty line-box space above/below the glyphs instead of auto-shrinking. 0 for multi-line text.")]
        [Range(0f, 0.4f)] public float verticalBleed;

        /// <summary>Applies the style; alignment, wrapping and the text itself are left to the layout.</summary>
        public void ApplyTo(TMP_Text t)
        {
            if (t == null || font == null) return;
            t.font = font;
            t.fontSharedMaterial = material != null ? material : font.material;
            t.fontStyle = FontStyles.Normal; // real weights only: no faux bold / italic
            t.enableAutoSizing = autoSize;
            t.fontSize = size;
            if (autoSize) { t.fontSizeMax = size; t.fontSizeMin = Mathf.Min(minSize, size); }
            t.color = color;
            t.enableVertexGradient = gradient;
            if (gradient) t.colorGradient = new VertexGradient(gradientTop, gradientTop, gradientBottom, gradientBottom);
            t.characterSpacing = characterSpacing;
            t.lineSpacing = lineSpacing;
            var m = t.margin; float bleed = verticalBleed * size;
            t.margin = new Vector4(m.x, -bleed, m.z, -bleed);
            t.extraPadding = false;
        }
    }
}

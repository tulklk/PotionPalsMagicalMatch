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
    }
}

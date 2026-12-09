using System.Text;
using TMPro;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// Marks a TMP text with its typography style id (e.g. "ButtonPrimary"). The Typography tool re-applies the style from
    /// the UITheme after every rebuild, and runtime-created text can call <see cref="Apply"/>. No per-frame work.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class UITypography : MonoBehaviour
    {
        [SerializeField] private UITheme theme;
        [SerializeField] private string styleId = "BodyBold";
        [Tooltip("Keep a hand-tuned look: the Typography tool will not overwrite this text.")]
        [SerializeField] private bool manualOverride;

        public string StyleId => styleId;
        public bool ManualOverride => manualOverride;

        public void Set(UITheme t, string id) { theme = t; styleId = id; }

        /// <summary>Switch this label to another theme style at runtime (same theme) and apply it.</summary>
        public bool Restyle(string id) { if (styleId == id) return false; styleId = id; return Apply(); }

        public bool Apply()
        {
            var s = theme != null ? theme.Style(styleId) : null;
            if (s == null) return false;
            s.ApplyTo(GetComponent<TMP_Text>());
            return true;
        }
    }

    /// <summary>Text helpers: Vietnamese strings are composed to NFC so every accented letter is one precomposed glyph.</summary>
    public static class UIText
    {
        public static string Normalize(string s) => string.IsNullOrEmpty(s) || s.IsNormalized(NormalizationForm.FormC) ? s : s.Normalize(NormalizationForm.FormC);
    }
}

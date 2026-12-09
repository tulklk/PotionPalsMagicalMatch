using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Premium typography system (idempotent):
    /// 1. static TMP SDF font assets from the real weights (Baloo 2 ExtraBold/Bold, Nunito Bold/SemiBold, Sansita Swashed
    ///    ExtraBold/Bold) with English + Vietnamese coverage and a fallback chain without cycles;
    /// 2. shared material presets bound to each font's own atlas;
    /// 3. the style table in UITheme (builders now create text in the new families);
    /// 4. applies the styles to SCN_Main, SCN_Loading and the UI prefabs by role (tagged with UITypography).
    /// Source fonts in ThirdParty are never moved or modified.
    /// </summary>
    public static class PotionPalsTypography
    {
        public const string Src = "Assets/ThirdParty/Baloo_2,Nunito,Sansita_Swashed/";
        public const string Folder = PotionPalsPaths.Root + "/Art/Fonts";
        public const string TmpFolder = Folder + "/TMP", MatFolder = Folder + "/Materials";

        public sealed class FontSpec { public string Id, Ttf; public FontSpec(string id, string ttf) { Id = id; Ttf = ttf; } public string Path => TmpFolder + "/TMP_" + Id + ".asset"; }

        public static readonly FontSpec BalooXB = new FontSpec("Baloo2_ExtraBold", Src + "Baloo_2/static/Baloo2-ExtraBold.ttf");
        public static readonly FontSpec BalooB = new FontSpec("Baloo2_Bold", Src + "Baloo_2/static/Baloo2-Bold.ttf");
        public static readonly FontSpec NunitoB = new FontSpec("Nunito_Bold", Src + "Nunito/static/Nunito-Bold.ttf");
        public static readonly FontSpec NunitoSB = new FontSpec("Nunito_SemiBold", Src + "Nunito/static/Nunito-SemiBold.ttf");
        public static readonly FontSpec SansitaXB = new FontSpec("SansitaSwashed_ExtraBold", Src + "Sansita_Swashed/static/SansitaSwashed-ExtraBold.ttf");
        public static readonly FontSpec SansitaB = new FontSpec("SansitaSwashed_Bold", Src + "Sansita_Swashed/static/SansitaSwashed-Bold.ttf");
        public static readonly FontSpec[] Fonts = { BalooXB, BalooB, NunitoB, NunitoSB, SansitaXB, SansitaB };

        /// <summary>Fallbacks (acyclic): display faces fall back to Nunito Bold, which has the widest coverage.</summary>
        private static readonly Dictionary<FontSpec, FontSpec[]> Fallbacks = new Dictionary<FontSpec, FontSpec[]>
        {
            [BalooXB] = new[] { BalooB, NunitoB }, [BalooB] = new[] { NunitoB }, [NunitoSB] = new[] { NunitoB },
            [SansitaXB] = new[] { SansitaB, BalooB, NunitoB }, [SansitaB] = new[] { BalooB, NunitoB }, [NunitoB] = new FontSpec[0],
        };

        // ------------------------------------------------------------------ palette (art direction)
        public static readonly Color Cream = Hex("#FFF1D6"), Gold = Hex("#FFD56E"), BrightGold = Hex("#FFE49B"), DeepPurple = Hex("#503064");
        public static readonly Color DarkOutline = Hex("#321C49"), BrownOutline = Hex("#754127"), Mint = Hex("#83E6B6"), Warning = Hex("#FF737D");
        public static readonly Color Lavender = Hex("#D8C0ED"), Disabled = Hex("#A398B1");
        private static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        // ------------------------------------------------------------------ character coverage
        public const string Ascii = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";
        public const string Extra = "×–—…•’‘“”·°©®™€";

        /// <summary>Every precomposed Vietnamese letter (12 vowels × 6 tones, both cases) + Đ/đ + the 5 combining tone marks.</summary>
        public static string Vietnamese()
        {
            var sb = new StringBuilder("ĐđĂăÂâÊêÔôƠơƯư");
            const string vowels = "aăâeêioôơuưyAĂÂEÊIOÔƠUƯY";
            var marks = new[] { "̀", "́", "̃", "̉", "̣" };
            foreach (var v in vowels)
                foreach (var m in marks)
                {
                    var c = (v + m).Normalize(NormalizationForm.FormC);
                    if (c.Length == 1 && sb.ToString().IndexOf(c[0]) < 0) sb.Append(c);
                }
            foreach (var m in marks) sb.Append(m);
            return sb.ToString();
        }

        public static string RequiredCharacters() => Ascii + Extra + Vietnamese();

        [MenuItem("Tools/Potion Pals/Typography/Build & Apply Typography", priority = 8)]
        public static void BuildMenu() => Debug.Log("[PotionPals] Typography:\n" + string.Join("\n", BuildAll()));

        public static List<string> BuildAll()
        {
            var log = new List<string>();
            PotionPalsArtPipeline.EnsureFolder(TmpFolder);
            PotionPalsArtPipeline.EnsureFolder(MatFolder);
            var assets = new Dictionary<FontSpec, TMP_FontAsset>();
            foreach (var f in Fonts) assets[f] = EnsureFont(f, log);
            foreach (var f in Fonts) SetFallbacks(assets[f], Fallbacks[f].Select(x => assets[x]).ToList());
            var mats = BuildMaterials(assets, log);
            var theme = PotionPalsArtPipeline.CreateTheme();
            BuildStyles(theme, assets, mats);
            // builders create new text in the new families (each material belongs to the matching atlas)
            theme.titleFont = assets[BalooXB];
            theme.bodyFont = assets[NunitoB];
            theme.logoMaterial = mats["Baloo2_ExtraBold_HeadingCream"];
            theme.buttonLightMaterial = mats["Baloo2_ExtraBold_ButtonPrimary"];
            theme.buttonDarkMaterial = mats["Baloo2_ExtraBold_BodyDark"];
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            log.AddRange(ApplyToPrefabs(theme));
            log.AddRange(ApplyToBuiltScenes(theme));
            AssetDatabase.SaveAssets();
            return log;
        }

        // ================================================================== font assets
        private static TMP_FontAsset EnsureFont(FontSpec spec, List<string> log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(spec.Path);
            var wanted = Supported(spec, RequiredCharacters());
            if (existing != null && existing.HasCharacters(wanted)) return existing; // idempotent
            if (existing != null) { log.Add("Font asset outdated, kept (delete it manually to regenerate): " + spec.Path); return existing; }

            var font = AssetDatabase.LoadAssetAtPath<Font>(spec.Ttf);
            if (font == null) { log.Add("Missing source font " + spec.Ttf); return null; }
            // largest sampling size whose glyphs all fit a single 1024² atlas; 2048×1024 only if needed
            foreach (var (size, w, h) in new[] { (72, 1024, 1024), (64, 1024, 1024), (58, 1024, 1024), (72, 2048, 1024) })
            {
                var fa = TMP_FontAsset.CreateFontAsset(font, size, size / 8, GlyphRenderMode.SDFAA, w, h, AtlasPopulationMode.Dynamic, false);
                fa.name = "TMP_" + spec.Id;
                if (!fa.TryAddCharacters(wanted, out var missing) && !string.IsNullOrEmpty(missing))
                {
                    UnityEngine.Object.DestroyImmediate(fa.atlasTextures[0]); UnityEngine.Object.DestroyImmediate(fa.material); UnityEngine.Object.DestroyImmediate(fa);
                    continue;
                }
                AssetDatabase.CreateAsset(fa, spec.Path);
                fa.atlasTextures[0].name = fa.name + " Atlas";
                AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
                fa.material.name = fa.name + " Material";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
                fa.atlasPopulationMode = AtlasPopulationMode.Static; // ship the baked atlas only (no source TTF needed at runtime)
                EditorUtility.SetDirty(fa);
                AssetDatabase.SaveAssets();
                int unsupported = RequiredCharacters().Length - wanted.Length;
                log.Add($"Font asset {spec.Path}: SDFAA, sampling {size}, padding {size / 8}, atlas {w}×{h}, {fa.characterTable.Count} glyphs" +
                        (unsupported > 0 ? $" ({unsupported} chars not in the font → fallback)" : ""));
                return fa;
            }
            log.Add("Could not fit " + spec.Id + " in a 2048×1024 atlas");
            return null;
        }

        /// <summary>The subset of <paramref name="chars"/> that the source font really contains.</summary>
        public static string Supported(FontSpec spec, string chars)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(spec.Ttf);
            if (font == null || FontEngine.LoadFontFace(font, 90) != FontEngineError.Success) return chars;
            var sb = new StringBuilder();
            foreach (var c in chars) if (FontEngine.TryGetGlyphIndex(c, out var idx) && idx != 0) sb.Append(c);
            return sb.ToString();
        }

        private static void SetFallbacks(TMP_FontAsset fa, List<TMP_FontAsset> chain)
        {
            if (fa == null) return;
            var list = chain.Where(x => x != null && x != fa).ToList();
            if (fa.fallbackFontAssetTable != null && fa.fallbackFontAssetTable.SequenceEqual(list)) return;
            fa.fallbackFontAssetTable = list;
            EditorUtility.SetDirty(fa);
        }

        // ================================================================== material presets
        private sealed class MatSpec
        {
            public float Outline, Dilate, Underlay, UnderlayY = -0.8f, UnderlaySoft = 0.25f, Softness;
            public Color OutlineColor = DarkOutline, UnderlayColor = new Color(0.12f, 0.06f, 0.2f, 0.6f);
        }

        private static readonly (FontSpec font, string preset, MatSpec spec)[] Presets =
        {
            (BalooXB, "HeadingCream", new MatSpec { Outline = 0.2f, Dilate = 0.05f, Underlay = 0.6f, OutlineColor = DarkOutline }),
            (BalooXB, "HeadingGold", new MatSpec { Outline = 0.22f, Dilate = 0.06f, Underlay = 0.7f, UnderlayY = -1f, OutlineColor = DeepPurple }),
            (BalooXB, "ButtonPrimary", new MatSpec { Outline = 0.2f, Dilate = 0.05f, Underlay = 0.5f, UnderlayY = -0.9f, UnderlaySoft = 0.1f, OutlineColor = BrownOutline,
                                                     UnderlayColor = new Color(0.46f, 0.25f, 0.15f, 0.6f) }),
            (BalooXB, "ButtonSecondary", new MatSpec { Outline = 0.18f, Dilate = 0.04f, Underlay = 0.45f, OutlineColor = DarkOutline }),
            (BalooXB, "BodyDark", new MatSpec()),
            (BalooXB, "Combo", new MatSpec { Outline = 0.26f, Dilate = 0.08f, Underlay = 0.8f, UnderlayY = -1.1f, UnderlaySoft = 0.2f, OutlineColor = DarkOutline }),
            (BalooXB, "Counter", new MatSpec { Outline = 0.22f, Dilate = 0.05f, Underlay = 0.4f, UnderlayY = -0.6f, OutlineColor = DarkOutline }),
            (BalooB, "Counter", new MatSpec { Outline = 0.18f, Dilate = 0.04f, Underlay = 0.45f, OutlineColor = DarkOutline }),
            (BalooB, "BodyDark", new MatSpec()),
            (NunitoB, "BodyDark", new MatSpec()),
            // cream body text sits on busy / bright art (rays, floor): a firmer outline + soft shadow keeps it readable
            (NunitoB, "BodyCream", new MatSpec { Outline = 0.28f, Dilate = 0.08f, OutlineColor = DarkOutline, Underlay = 0.8f, UnderlayY = -0.9f, UnderlaySoft = 0.3f }),
            (NunitoSB, "BodyCream", new MatSpec { Outline = 0.18f, Dilate = 0.04f, OutlineColor = DarkOutline, Underlay = 0.7f, UnderlayY = -0.8f, UnderlaySoft = 0.3f }),
            (NunitoSB, "BodyDark", new MatSpec()),
            (SansitaB, "FantasyGold", new MatSpec { Outline = 0.16f, Dilate = 0.04f, Underlay = 0.6f, UnderlayY = -0.9f, OutlineColor = DeepPurple }),
            (SansitaXB, "FantasyGold", new MatSpec { Outline = 0.16f, Dilate = 0.04f, Underlay = 0.6f, UnderlayY = -0.9f, OutlineColor = DeepPurple }),
            (SansitaB, "FantasyCream", new MatSpec { Outline = 0.14f, Underlay = 0.5f, OutlineColor = DarkOutline }),
        };

        public static string MaterialPath(string key) => MatFolder + "/MAT_TMP_" + key + ".mat";

        private static Dictionary<string, Material> BuildMaterials(Dictionary<FontSpec, TMP_FontAsset> fonts, List<string> log)
        {
            var result = new Dictionary<string, Material>();
            foreach (var (font, preset, s) in Presets)
            {
                var fa = fonts[font];
                if (fa == null) continue;
                var key = font.Id + "_" + preset;
                var path = MaterialPath(key);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool created = m == null;
                if (created) m = new Material(fa.material) { name = Path.GetFileNameWithoutExtension(path) };
                // full SDF shader: smoother outline + soft underlay than the Mobile variant (UI text only, a few draw calls)
                var sdf = Shader.Find("TextMeshPro/Distance Field");
                m.shader = sdf != null ? sdf : fa.material.shader;
                m.SetTexture(ShaderUtilities.ID_MainTex, fa.atlasTexture); // always this font's own atlas
                m.SetFloat(ShaderUtilities.ID_TextureWidth, fa.atlasWidth);
                m.SetFloat(ShaderUtilities.ID_TextureHeight, fa.atlasHeight);
                m.SetFloat(ShaderUtilities.ID_GradientScale, fa.atlasPadding + 1);
                m.SetColor(ShaderUtilities.ID_FaceColor, Color.white); // tint comes from the text's vertex colour / gradient
                m.SetFloat(ShaderUtilities.ID_FaceDilate, s.Dilate);
                m.SetFloat(ShaderUtilities.ID_OutlineSoftness, s.Softness);
                if (s.Outline > 0f) { m.EnableKeyword("OUTLINE_ON"); m.SetFloat(ShaderUtilities.ID_OutlineWidth, s.Outline); m.SetColor(ShaderUtilities.ID_OutlineColor, s.OutlineColor); }
                else { m.DisableKeyword("OUTLINE_ON"); m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f); }
                if (s.Underlay > 0f)
                {
                    m.EnableKeyword("UNDERLAY_ON");
                    var uc = s.UnderlayColor; uc.a = s.Underlay;
                    m.SetColor("_UnderlayColor", uc);
                    m.SetFloat("_UnderlayOffsetX", 0f); m.SetFloat("_UnderlayOffsetY", s.UnderlayY);
                    m.SetFloat("_UnderlaySoftness", s.UnderlaySoft); m.SetFloat("_UnderlayDilate", 0f);
                }
                else m.DisableKeyword("UNDERLAY_ON");
                ShaderUtilities.UpdateShaderRatios(m); // scale ratios must follow outline / dilate / underlay or the SDF thresholds drift
                if (created) { AssetDatabase.CreateAsset(m, path); log.Add("Material preset " + path); }
                else EditorUtility.SetDirty(m);
                result[key] = m;
            }
            return result;
        }

        // ================================================================== styles
        public static readonly string[] StyleIds =
        {
            "HeadingLarge", "HeadingMedium", "HeadingDark", "ButtonPlay", "ButtonPrimary", "ButtonSecondary", "LevelTitle", "VictoryTitle", "VictorySubtitle",
            "ComboFeedback", "NumericCounter", "LoadingPercent", "BoosterCounter", "UnlockTag", "RewardQuantity", "BodyBold", "BodyCream", "BodyRegular",
            "TutorialDialogue", "LoadingTip", "LoadingStatus", "SmallCaption", "HintCaption", "FantasyTitle", "FantasyArea", "Tagline", "ContinueHint",
            "PopupTitle", "SettingsLabel", "SettingsButton", "SettingsPrimary",
        };

        private static void BuildStyles(UITheme theme, Dictionary<FontSpec, TMP_FontAsset> f, Dictionary<string, Material> m)
        {
            TextStyle S(string id, FontSpec font, string mat, float size, float min, Color color, bool auto = true, float spacing = 0f, float line = 0f)
                => new TextStyle { id = id, font = f[font], material = m[font.Id + "_" + mat], size = size, minSize = min, autoSize = auto, color = color, characterSpacing = spacing, lineSpacing = line };
            var styles = new List<TextStyle>
            {
                S("HeadingLarge", BalooXB, "HeadingCream", 80, 48, Cream, spacing: 1),
                S("HeadingMedium", BalooXB, "HeadingCream", 64, 36, Cream, spacing: 1),
                S("HeadingDark", BalooXB, "BodyDark", 56, 36, DeepPurple),
                S("ButtonPlay", BalooXB, "ButtonPrimary", 80, 48, Cream, spacing: 2),
                S("ButtonPrimary", BalooXB, "ButtonPrimary", 66, 36, Cream, spacing: 1),
                S("ButtonSecondary", BalooXB, "ButtonSecondary", 52, 30, Cream),
                S("LevelTitle", BalooXB, "HeadingCream", 72, 44, Cream, spacing: 2),           // HUD polish: +~10 % (plate +20 %)
                S("VictoryTitle", BalooXB, "HeadingGold", 112, 72, Color.white, spacing: 2),
                S("VictorySubtitle", BalooB, "Counter", 58, 40, Cream),
                S("ComboFeedback", BalooXB, "Combo", 92, 56, Gold),
                S("NumericCounter", BalooB, "Counter", 42, 28, Cream, spacing: 1),
                S("LoadingPercent", BalooB, "Counter", 50, 34, Gold, auto: false),
                S("BoosterCounter", BalooXB, "Counter", 40, 26, Cream),
                S("UnlockTag", BalooB, "BodyDark", 30, 20, DeepPurple),
                S("RewardQuantity", BalooXB, "BodyDark", 52, 34, DeepPurple),
                S("BodyBold", NunitoB, "BodyDark", 44, 28, DeepPurple),
                S("BodyCream", NunitoB, "BodyCream", 42, 30, Cream),
                S("BodyRegular", NunitoSB, "BodyDark", 38, 26, DeepPurple),
                S("TutorialDialogue", BalooB, "BodyDark", 44, 30, DeepPurple, line: -14),   // Baloo 2 Bold reads stronger in the bubble
                S("LoadingTip", NunitoB, "BodyCream", 50, 36, Cream),                 // loading polish: +25 %, Nunito Bold
                S("Tagline", NunitoB, "BodyCream", 48, 36, Cream),                    // Home tagline: +20 %, Nunito Bold, outlined cream
                S("PopupTitle", BalooXB, "HeadingCream", 70, 44, Cream, spacing: 2),   // Settings / Language / Leave headers
                S("SettingsLabel", NunitoB, "BodyCream", 38, 26, Cream),               // labels under the round switches (+12 %)
                S("SettingsButton", BalooB, "Counter", 48, 30, Cream),                 // Language / Feedback / Home / options (+9 %)
                S("SettingsPrimary", BalooXB, "BodyDark", 64, 40, Hex("#6B3814")),     // RESUME / DONE on the gold button
                S("ContinueHint", BalooB, "Counter", 34, 24, Cream),                  // "Tap to continue" on its dark pill (outlined, readable)
                S("LoadingStatus", NunitoB, "BodyCream", 46, 34, Color.white, auto: false), // larger + full white for phone contrast
                S("SmallCaption", NunitoSB, "BodyCream", 28, 24, Lavender, auto: false),
                S("HintCaption", NunitoSB, "BodyCream", 30, 24, Cream, auto: false),
                S("FantasyTitle", SansitaB, "FantasyGold", 52, 36, Color.white),
                S("FantasyArea", SansitaB, "FantasyCream", 56, 40, Cream),
            };
            foreach (var id in new[] { "VictoryTitle", "FantasyTitle" })
            {
                var s = styles.First(x => x.id == id);
                s.gradient = true; s.gradientTop = BrightGold; s.gradientBottom = Gold;
            }
            // vertical bleed: Baloo 2's line box is ~1.6 em, so single-line Baloo labels borrow the empty ascender/descender
            // space instead of auto-shrinking inside rects sized for the old fonts. Multi-line / layout-driven text keeps 0.
            var multiLine = new HashSet<string> { "TutorialDialogue", "BodyBold", "LoadingTip", "Tagline" };
            foreach (var s in styles)
            {
                if (multiLine.Contains(s.id)) continue;
                s.verticalBleed = s.font == f[BalooXB] || s.font == f[BalooB] ? 0.24f : s.font == f[SansitaB] || s.font == f[SansitaXB] ? 0.18f : 0.1f;
            }
            theme.textStyles = styles.ToArray();
        }

        // ================================================================== role mapping (by hierarchy path)
        private static string HierPath(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }

        private static bool IsSecondaryButton(Transform label)
        {
            var body = label.parent;
            var img = body != null ? body.GetComponent<Image>() : null;
            return img != null && img.sprite != null && img.sprite.name.Contains("Secondary");
        }

        /// <summary>Style id for a text, from its role in the hierarchy. Null = not a Potion Pals UI text (left untouched).</summary>
        public static string Classify(TMP_Text t)
        {
            var p = HierPath(t.transform);
            var n = t.name;
            bool Has(string s) => p.Contains(s);
            // phase completion reward screen (PotionPalsPhaseRewardBuilder)
            if (n == "PR_Phase" || n == "PR_NewTitle") return "LoadingPercent";
            if (n == "PR_Heading") return "HeadingLarge";
            if (n == "PR_PhaseName" || n == "PR_TitleDesc" || n == "PR_Collected") return "BodyCream";
            if (n == "PR_TitleName") return "FantasyTitle";
            if (n == "PR_RewardsLabel") return "NumericCounter";
            if (n == "PR_Amount") return "BoosterCounter";
            if (n == "PR_ItemName") return "SettingsLabel";
            // redesigned Settings / Language / Leave popups (names are unique to them)
            if (n == "ST_Title") return "PopupTitle";
            if (n == "ST_Label") return "SettingsLabel";
            if (n == "ST_Button" || n == "ST_Value") return "SettingsButton";
            if (n == "ST_Primary") return "SettingsPrimary";
            if (n == "ST_Body") return "BodyCream";
            if (n == "ST_Version") return "SmallCaption";
            // Daily Magic Rewards (panel, Home button, coin HUD)
            if (n == "DR_Heading" || n == "DR_Amount") return "HeadingMedium";
            if (n == "DR_Sub") return "BodyCream";
            if (n == "DR_Day" || n == "DR_Free") return "BoosterCounter";
            if (n == "DR_Timer" || n == "DR_HomeTimer" || n == "DR_Coins") return "NumericCounter";
            if (n == "DR_Message") return "HintCaption";
            // Daily Magic Streak (popup, day slots, tooltip, Home button)
            if (n == "DS_Speech") return "TutorialDialogue";
            if (n == "DS_Counter") return "VictoryTitle";
            if (n == "DS_Caption" || n == "DS_Next" || n == "DS_TipAmount") return "BodyCream";
            if (n == "DS_Longest" || n == "DS_NextLabel" || n == "DS_Message" || n == "DS_TipDay") return "HintCaption";
            if (n == "DS_Day") return "ContinueHint";          // compact: seven Vietnamese "Ngày n" labels in one row
            if (n == "DS_HomeCount") return "BoosterCounter";
            if (n == "DS_Timer" || n == "DS_HomeTimer") return "NumericCounter";
            if (n == "DS_Button") return "SettingsPrimary";
            if (n == "DS_TipTitle") return "SettingsButton";
            if (n == "DS_Amount") return "HeadingMedium";
            // Magic Shop (screen, cards, buttons, entry points)
            if (n == "SH_Title") return "PopupTitle";
            if (n == "SH_Name") return "SettingsButton";
            if (n == "SH_Tab") return "BoosterCounter"; // icon + label tabs: shrinks a little further for long Vietnamese labels
            if (n == "SH_Resource" && Has("Resource_Coins")) return "ButtonSecondary"; // the coin balance reads ~20 % larger
            if (n == "SH_Resource") return "NumericCounter";
            if (n == "SH_CardTitle" || n == "SH_Coins") return "HeadingDark";
            if (n == "SH_Desc") return "BodyRegular";
            if (n == "SH_OfferDesc") return "BodyCream";
            if (n == "SH_Count") return "RewardQuantity";
            if (n == "SH_Amount" || n == "SH_HomeLabel") return "BoosterCounter";
            if (n == "SH_Price") return "ButtonSecondary";
            if (n == "SH_Badge") return "ContinueHint";
            if (n == "SH_Demo") return "UnlockTag";
            if (n == "SH_Lock") return "HintCaption";
            if (n == "SH_Status") return "SmallCaption";
            if (n == "SH_PriceLine") return "NumericCounter";
            if (n == "SH_Notice") return "HintCaption";
            if (n == "SH_Processing") return "BodyCream";
            // Magic Profile (Sansita title, Baloo 2 headings / buttons, Nunito name / price / body)
            if (n == "PF_Title") return "HeadingLarge";   // Baloo 2 ExtraBold, ~+30 % over the old fantasy title
            if (n == "PF_PopupTitle") return "HeadingMedium"; // narrower popup plaques
            if (n == "PF_Name") return "LoadingTip";      // Nunito Bold, larger player name
            if (n == "PF_Rank" || n == "PF_Progress") return "BodyCream";   // clearer: cream Nunito Bold, larger
            if (n == "PF_Desc" || n == "PF_AnimTag" || n == "PF_Reward" || n == "PF_Required") return "HintCaption";
            if (n == "PF_Filter" || n == "PF_Badge" || n == "PF_New") return "ContinueHint";
            if (n == "PF_Price" || n == "PF_PriceLarge" || n == "PF_Body") return "BodyCream";
            if (n == "PF_Hint") return "HintCaption";
            if (n == "PF_Level" || n == "PF_Coins") return "NumericCounter";
            if (n == "PF_Tab" || n == "PF_Button") return "ButtonSecondary";
            if (n == "PF_Status" || n == "PF_Rarity") return "ContinueHint";
            if (n == "PF_ItemName" || n == "PF_Toast") return "SettingsButton";
            if (Has("PlayButton/Body/Label")) return "ButtonPlay";
            if (p.EndsWith("/Body/Label") || p == "PF_Button_Primary/Body/Label" || p == "PF_Button_Secondary/Body/Label")
                return IsSecondaryButton(t.transform) ? "ButtonSecondary" : "ButtonPrimary";
            if (Has("TitlePlate/Title")) return "HeadingMedium";
            if (Has("Screen_ApprenticeChest/") && n == "TitleTMP") return "HeadingMedium";
            if (Has("LevelPlate/Label")) return "LevelTitle";
            if (n == "ProgressLabel") return "NumericCounter";
            if (Has("ComboText/") && n == "ComboCount") return "NumericCounter";
            if (Has("ComboText/")) return "ComboFeedback";
            if (n == "CountTMP") return "BoosterCounter";
            if (n == "LevelTMP") return "UnlockTag";
            if (n == "NameTMP") return "BoosterCounter";   // booster name under the button (Baloo 2 ExtraBold, cream)
            if (n == "DialogueTMP") return "TutorialDialogue";
            if (n == "ContinueHint") return "ContinueHint";
            if (n == "VictoryTitleTMP") return "VictoryTitle";
            if (n == "SubtitleTMP") return "VictorySubtitle";
            if (n == "ProgressDescriptionTMP") return "BodyCream";
            if (n == "PromptTMP") return "VictorySubtitle"; // "Tap the chest to open it!": big outlined Baloo, readable over the bright rays
            if (Has("Badge/") && n == "LabelTMP") return "FantasyTitle";
            if (n == "AmountTMP") return "RewardQuantity";
            if (Has("Popup_Result/") && n == "Message") return "HeadingDark";
            if (n == "Message") return "BodyBold";
            if ((Has("Toggle") || p.StartsWith("PF_Toggle")) && n == "Label") return "BodyBold";
            if (Has("LoadingTip/")) return "LoadingTip";
            if (n == "LoadingStatus") return "LoadingStatus";
            if (n == "LoadingPercentage") return "LoadingPercent";
            if (Has("Tagline/")) return "Tagline";
            if (n == "Version") return "SmallCaption";
            return null;
        }

        private static int ApplyTo(GameObject root, UITheme theme, List<string> unknown)
        {
            int n = 0;
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
            {
                var tag = t.GetComponent<UITypography>();
                if (tag != null && tag.ManualOverride) continue;
                var id = Classify(t);
                if (id == null) { unknown.Add(HierPath(t.transform)); continue; }
                if (tag == null) tag = t.gameObject.AddComponent<UITypography>();
                tag.Set(theme, id);
                EditorUtility.SetDirty(tag);
                if (tag.Apply()) { EditorUtility.SetDirty(t); n++; }
            }
            return n;
        }

        public static List<string> ApplyToPrefabs(UITheme theme)
        {
            var log = new List<string>();
            var unknown = new List<string>();
            int total = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PotionPalsPaths.Root + "/Prefabs" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset.GetComponentInChildren<TMP_Text>(true) == null) continue;
                var root = PrefabUtility.LoadPrefabContents(path);
                try { total += ApplyTo(root, theme, unknown); PrefabUtility.SaveAsPrefabAsset(root, path); }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            log.Add("Prefabs: " + total + " texts styled" + (unknown.Count > 0 ? "; unclassified: " + string.Join(", ", unknown) : ""));
            return log;
        }

        /// <summary>SCN_Main + SCN_Loading (opened additively when needed, saved, then closed again).</summary>
        public static List<string> ApplyToBuiltScenes(UITheme theme)
        {
            var log = new List<string>();
            foreach (var path in new[] { PotionPalsPaths.MainScene, PotionPalsPaths.LoadingScene })
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = false;
                if (!scene.isLoaded) { scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive); opened = true; }
                log.Add(ApplyToScene(scene, theme));
                EditorSceneManager.SaveScene(scene);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
            return log;
        }

        public static string ApplyToScene(Scene scene, UITheme theme)
        {
            var unknown = new List<string>();
            int n = scene.GetRootGameObjects().Sum(g => ApplyTo(g, theme, unknown));
            EditorSceneManager.MarkSceneDirty(scene);
            var fit = FitReport(scene);
            return System.IO.Path.GetFileNameWithoutExtension(scene.path) + ": " + n + " texts styled" + (unknown.Count > 0 ? "; unclassified: " + string.Join(", ", unknown) : "") +
                   (fit.Count == 0 ? "; fit OK (no overflow, no heavy shrink)" : "; FIT ISSUES: " + string.Join(" | ", fit));
        }

        /// <summary>Lays every text out at its real rect: overflow, or auto-size pushed below 70 % of the style size.</summary>
        public static List<string> FitReport(Scene scene)
        {
            var issues = new List<string>();
            // layout-driven texts (HorizontalLayoutGroup rows) only get their real width after a layout pass
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TMP_Text>(true))) t.ForceMeshUpdate(true, true);
            foreach (var lg in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LayoutGroup>(true)))
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)lg.transform);
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TMP_Text>(true)))
            {
                t.ForceMeshUpdate(true, true);
                var tag = t.GetComponent<UITypography>();
                float target = t.enableAutoSizing ? t.fontSizeMax : t.fontSize;
                if (t.isTextOverflowing) issues.Add(t.name + " overflows");
                else if (t.enableAutoSizing && t.fontSize < target * 0.7f) issues.Add(t.name + " shrinks to " + t.fontSize.ToString("0") + "/" + target.ToString("0") + (tag != null ? " (" + tag.StyleId + ")" : ""));
            }
            return issues;
        }
    }
}

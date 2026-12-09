using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PotionPals.EditorTools;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionPals.Tests
{
    /// <summary>Typography system: real-weight static font assets, EN + VI coverage, atlas-bound presets, styled UI everywhere.</summary>
    public class TypographyTests
    {
        private static TMP_FontAsset Font(PotionPalsTypography.FontSpec s) => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(s.Path);

        [Test]
        public void FontAssets_AreStatic_RealWeights_WithEnglishAndVietnamese()
        {
            var needed = PotionPalsTypography.RequiredCharacters();
            foreach (var spec in PotionPalsTypography.Fonts)
            {
                var fa = Font(spec);
                Assert.NotNull(fa, spec.Path);
                Assert.AreEqual(AtlasPopulationMode.Static, fa.atlasPopulationMode, spec.Id);
                Assert.LessOrEqual(fa.atlasWidth, 2048); Assert.LessOrEqual(fa.atlasHeight, 2048);
                Assert.AreEqual(1, fa.atlasTextures.Length, "single atlas");
                StringAssert.Contains("/static/", spec.Ttf, "built from the static weight file, not the variable font");
                // every required char resolves in the font or its fallback chain
                var missing = needed.Where(c => !fa.HasCharacter(c, true, false)).ToArray();
                Assert.IsEmpty(missing, spec.Id + " missing: " + new string(missing));
                Assert.IsTrue(fa.HasCharacters("ĐđăâêôơưẮẰẲẴẶẤẦẨẪẬẾỀỂỄỆỐỒỔỖỘỚỜỞỠỢỨỪỬỮỰỲỴỶỸ", out _, true), spec.Id + " Vietnamese");
            }
        }

        [Test]
        public void FallbackChains_HaveNoCycles()
        {
            foreach (var spec in PotionPalsTypography.Fonts)
            {
                var seen = new HashSet<TMP_FontAsset>();
                void Walk(TMP_FontAsset f)
                {
                    Assert.IsTrue(seen.Add(f), "fallback cycle through " + f.name);
                    foreach (var fb in f.fallbackFontAssetTable ?? new List<TMP_FontAsset>()) Walk(fb);
                    seen.Remove(f);
                }
                Walk(Font(spec));
            }
        }

        [Test]
        public void ThemeStyles_UseMaterialsOfTheirOwnAtlas()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(PotionPalsArtPipeline.ThemePath);
            foreach (var id in PotionPalsTypography.StyleIds)
            {
                var s = theme.Style(id);
                Assert.NotNull(s, id);
                Assert.NotNull(s.font, id); Assert.NotNull(s.material, id);
                Assert.AreSame(s.font.atlasTexture, s.material.GetTexture(ShaderUtilities.ID_MainTex), id + " material bound to another atlas");
                Assert.GreaterOrEqual(s.size, s.autoSize ? s.minSize : 0f, id);
            }
            Assert.AreSame(theme.titleFont.atlasTexture, theme.buttonLightMaterial.GetTexture(ShaderUtilities.ID_MainTex));
            Assert.AreSame(theme.titleFont.atlasTexture, theme.buttonDarkMaterial.GetTexture(ShaderUtilities.ID_MainTex));
        }

        private static IEnumerable<TMP_Text> TextsIn(Scene scene) => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TMP_Text>(true));

        private static void AssertStyled(IEnumerable<TMP_Text> texts, string where)
        {
            var allowed = new HashSet<TMP_FontAsset>(PotionPalsTypography.Fonts.Select(Font));
            int n = 0;
            foreach (var t in texts)
            {
                n++;
                string name = where + ": " + t.name;
                Assert.IsTrue(allowed.Contains(t.font), name + " uses " + (t.font ? t.font.name : "no font"));
                Assert.AreSame(t.font.atlasTexture, t.fontSharedMaterial.GetTexture(ShaderUtilities.ID_MainTex), name + " material/atlas mismatch");
                Assert.AreEqual(0, (int)(t.fontStyle & (FontStyles.Bold | FontStyles.Italic)), name + " uses faux bold/italic");
                var tag = t.GetComponent<UITypography>();
                Assert.NotNull(tag, name + " has no typography style");
                Assert.IsTrue(PotionPalsTypography.StyleIds.Contains(tag.StyleId), name + " unknown style " + tag.StyleId);
            }
            Assert.Greater(n, 0, where);
        }

        [Test]
        public void Scenes_AllTextsStyled_NoAtlasMismatch()
        {
            foreach (var path in new[] { PotionPalsPaths.MainScene, PotionPalsPaths.LoadingScene })
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try { AssertStyled(TextsIn(scene), System.IO.Path.GetFileNameWithoutExtension(path)); }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
        }

        [Test]
        public void Scenes_TextsFitTheirRects_NoOverflowNoHeavyShrink()
        {
            foreach (var path in new[] { PotionPalsPaths.MainScene, PotionPalsPaths.LoadingScene })
            {
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var issues = PotionPalsTypography.FitReport(scene);
                    Assert.IsEmpty(issues, System.IO.Path.GetFileNameWithoutExtension(path) + ": " + string.Join(" | ", issues));
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
        }

        [Test]
        public void Prefabs_AllTextsStyled_NoAtlasMismatch()
        {
            var texts = AssetDatabase.FindAssets("t:Prefab", new[] { PotionPalsPaths.Root + "/Prefabs" })
                .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .SelectMany(go => go.GetComponentsInChildren<TMP_Text>(true));
            AssertStyled(texts, "prefabs");
        }

        [Test]
        public void Roles_MapToTheIntendedFamilies()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(PotionPalsArtPipeline.ThemePath);
            string Fam(string id) => theme.Style(id).font.name;
            foreach (var id in new[] { "ButtonPlay", "ButtonPrimary", "LevelTitle", "VictoryTitle", "ComboFeedback", "HeadingMedium", "BoosterCounter" })
                Assert.AreEqual("TMP_Baloo2_ExtraBold", Fam(id), id);
            foreach (var id in new[] { "NumericCounter", "LoadingPercent", "UnlockTag", "TutorialDialogue" }) Assert.AreEqual("TMP_Baloo2_Bold", Fam(id), id);
            foreach (var id in new[] { "BodyBold", "BodyCream", "LoadingStatus", "LoadingTip", "Tagline", "SettingsLabel" }) Assert.AreEqual("TMP_Nunito_Bold", Fam(id), id);
            foreach (var id in new[] { "SmallCaption", "HintCaption" }) Assert.AreEqual("TMP_Nunito_SemiBold", Fam(id), id);
            StringAssert.StartsWith("TMP_SansitaSwashed", Fam("FantasyTitle"));
        }

        [Test]
        public void VietnameseInput_IsComposedToNfc()
        {
            var decomposed = "Đừng để khay đầy".Normalize(System.Text.NormalizationForm.FormD);
            var composed = UIText.Normalize(decomposed);
            Assert.AreEqual("Đừng để khay đầy", composed);
            var nunito = Font(PotionPalsTypography.NunitoB);
            Assert.IsTrue(nunito.HasCharacters(composed, out _, true));
        }
    }
}

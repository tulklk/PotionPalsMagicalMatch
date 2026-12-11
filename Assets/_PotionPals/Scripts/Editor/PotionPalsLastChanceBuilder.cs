using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.LastChance;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using C = PotionPals.EditorTools.PotionPalsCryingCatBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// PF_LastChancePanel (idempotent): procedural countdown art (gold rim, dark disc, radial ring, rune ring, vignette), the
    /// panel hierarchy with anchors + safe area, PF_CryingWizardCat in the character slot, and the SCN_Main integration
    /// (panel in PopupLayer above the board, LastChanceController next to GameFlowController, wired as its defeat presenter).
    /// </summary>
    public static class PotionPalsLastChanceBuilder
    {
        public const string ArtFolder = PotionPalsPaths.Root + "/Art/UI/LastChance";
        public const string PanelPrefab = C.PrefabFolder + "/PF_LastChancePanel.prefab";
        public const string Ring = ArtFolder + "/LC_RadialRing.png", Rim = ArtFolder + "/LC_GoldRim.png", Disc = ArtFolder + "/LC_Disc.png";
        public const string Rune = ArtFolder + "/LC_RuneRing.png", Vignette = ArtFolder + "/LC_Vignette.png", Shade = ArtFolder + "/LC_Shade.png";
        public const string BarTrack = ArtFolder + "/LC_BarTrack.png", BarFill = ArtFolder + "/LC_BarFill.png";
        public const int PanelOrder = 100, CatOrder = 110;

        [MenuItem("Potion Pals/Last Chance/Build Panel + Integrate SCN_Main", priority = 161)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll(true)));

        public static List<string> BuildAll(bool integrate)
        {
            var log = new List<string>();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(C.CatPrefab) == null) log.AddRange(C.BuildAll());
            GenerateArt(log);
            BuildPanel(log);
            if (integrate) log.Add(IntegrateIntoMainScene());
            AssetDatabase.SaveAssets();
            return log;
        }

        // ================================================================== art (procedural, our own files)
        static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static void Write(string path, int w, int h, System.Func<float, float, Color> f, List<string> log, Vector4 border = default)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((x + 0.5f) / w, (y + 0.5f) / h);
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.spriteBorder = border;
            ti.SaveAndReimport();
            log.Add("Art: " + path);
        }

        static void GenerateArt(List<string> log)
        {
            PotionPalsArtPipeline.EnsureFolder(ArtFolder);
            const float aa = 0.004f;
            // radial progress ring (white, tinted lavender → warm gold at runtime)
            Write(Ring, 512, 512, (u, v) =>
            {
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                float a = SS(0.375f - aa, 0.375f + aa, r) * (1f - SS(0.445f - aa, 0.445f + aa, r));
                float shade = 0.82f + 0.18f * SS(0.375f, 0.43f, r);
                return new Color(shade, shade, shade, a);
            }, log);
            // gold rim with a soft bevel (light from the top-left)
            Write(Rim, 512, 512, (u, v) =>
            {
                var d = new Vector2(u - 0.5f, v - 0.5f); float r = d.magnitude;
                float a = SS(0.445f - aa, 0.445f + aa, r) * (1f - SS(0.495f - aa, 0.495f + aa, r));
                float bevel = Mathf.Clamp01(0.5f + 0.5f * Vector2.Dot(d.normalized, new Vector2(-0.6f, 0.8f)));
                float mid = 1f - Mathf.Abs((r - 0.47f) / 0.025f);
                var dark = new Color(0.62f, 0.36f, 0.1f); var gold = new Color(1f, 0.78f, 0.3f); var light = new Color(1f, 0.95f, 0.7f);
                var c = Color.Lerp(dark, gold, 0.35f + 0.65f * bevel);
                c = Color.Lerp(c, light, Mathf.Clamp01(mid) * 0.45f * bevel);
                c.a = a;
                return c;
            }, log);
            // deep purple disc with an inner glow
            Write(Disc, 512, 512, (u, v) =>
            {
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.52f));
                float a = 1f - SS(0.455f - aa, 0.455f + aa, Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)));
                var c = Color.Lerp(new Color(0.27f, 0.15f, 0.44f), new Color(0.11f, 0.05f, 0.2f), SS(0.05f, 0.45f, r));
                c = Color.Lerp(c, new Color(0.5f, 0.32f, 0.78f), 0.35f * SS(0.36f, 0.44f, r) * (1f - SS(0.44f, 0.455f, r)));
                c.a = a;
                return c;
            }, log);
            // thin rune circle: a fine ring, 24 dots and 8 small diamonds
            Write(Rune, 512, 512, (u, v) =>
            {
                var d = new Vector2(u - 0.5f, v - 0.5f); float r = d.magnitude;
                float ang = Mathf.Atan2(d.y, d.x);
                float ring = Mathf.Exp(-Mathf.Pow((r - 0.43f) / 0.0035f, 2f));
                float sector = Mathf.Repeat(ang / (2f * Mathf.PI) * 24f, 1f) - 0.5f;
                float dots = Mathf.Exp(-(Mathf.Pow(sector * 2f * Mathf.PI * 0.385f / 0.009f, 2f) + Mathf.Pow((r - 0.385f) / 0.009f, 2f)));
                float s8 = Mathf.Repeat(ang / (2f * Mathf.PI) * 8f + 0.5f, 1f) - 0.5f;
                float diamond = 1f - SS(0.012f, 0.016f, Mathf.Abs(s8 * 2f * Mathf.PI * 0.47f) + Mathf.Abs(r - 0.47f));
                float a = Mathf.Clamp01(ring * 0.9f + dots + diamond);
                return new Color(1f, 0.9f, 0.62f, a);
            }, log);
            // thick rounded progress bar: dark inset track with a thin gold rim, lavender → gold glossy fill (9-sliced pills)
            float Pill(float u, float v, float w, float h, float r)
            {
                float x = u * w, y = v * h;
                float cx = Mathf.Clamp(x, r, w - r), cy = h * 0.5f;
                return Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - (r - 1f);
            }
            Write(BarTrack, 128, 48, (u, v) =>
            {
                float d = Pill(u, v, 128, 48, 24);
                float a = 1f - SS(-0.8f, 0.8f, d);
                float rim = SS(-3.4f, -2.2f, d) * (1f - SS(-0.8f, 0.6f, d));
                var c = Color.Lerp(new Color(0.09f, 0.04f, 0.16f), new Color(0.2f, 0.11f, 0.32f), v); // inset: darker at the top
                c = Color.Lerp(c, new Color(1f, 0.78f, 0.36f), rim * 0.85f);
                c.a = a;
                return c;
            }, log, new Vector4(24, 0, 24, 0));
            Write(BarFill, 128, 40, (u, v) =>
            {
                float d = Pill(u, v, 128, 40, 20);
                float a = 1f - SS(-0.8f, 0.8f, d);
                var c = Color.Lerp(new Color(0.72f, 0.5f, 1f), new Color(0.92f, 0.8f, 1f), v);
                c = Color.Lerp(c, Color.white, 0.55f * SS(0.62f, 0.8f, v) * (1f - SS(0.8f, 0.92f, v))); // glossy line
                c.a = a;
                return c;
            }, log, new Vector4(20, 0, 20, 0));
            // vertical shade: opaque at the top edge → transparent (header / booster bar cover)
            Write(Shade, 8, 256, (u, v) => new Color(1f, 1f, 1f, SS(0f, 0.55f, v)), log);
            // soft vignette (transparent centre → dark edges)
            Write(Vignette, 256, 512, (u, v) =>
            {
                float dx = (u - 0.5f) / 0.5f, dy = (v - 0.52f) / 0.5f;
                float r = Mathf.Sqrt(dx * dx * 0.9f + dy * dy * 0.75f);
                return new Color(0.02f, 0f, 0.05f, SS(0.55f, 1.25f, r));
            }, log);
        }

        /// <summary>Project typography style (font, outline material, colour) + this panel's own size / colour / alignment.</summary>
        static void Style(UITheme theme, TMP_Text t, string id, float size, Color? color = null, bool auto = true, float min = 24f, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var tag = t.GetComponent<UITypography>();
            if (tag == null) tag = t.gameObject.AddComponent<UITypography>();
            tag.Set(theme, id);
            tag.Apply();
            t.fontStyle = FontStyles.Normal;
            t.enableAutoSizing = auto; t.fontSizeMax = size; t.fontSizeMin = Mathf.Min(min, size); t.fontSize = size;
            if (color.HasValue) t.color = color.Value;
            t.alignment = align;
            var so = new SerializedObject(tag);
            so.FindProperty("manualOverride").boolValue = true; // keeps the panel sizes when the typography pass runs again
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ================================================================== panel prefab
        static void BuildPanel(List<string> log)
        {
            var T = AssetDatabase.LoadAssetAtPath<UITheme>(PotionPalsArtPipeline.ThemePath);
            var glowMat = AssetDatabase.LoadAssetAtPath<Material>(PotionPalsVfxBuilder.MatGlow);
            var gold = new Color(1f, 0.8f, 0.36f);
            var root = B.NewRect("PF_LastChancePanel", null);
            try
            {
                B.Stretch(root);
                var canvas = root.gameObject.AddComponent<Canvas>();
                B.SetCanvasSorting(canvas, C.Layer, PanelOrder);
                root.gameObject.AddComponent<GraphicRaycaster>();
                var group = root.gameObject.AddComponent<CanvasGroup>();
                var view = root.gameObject.AddComponent<LastChanceView>();

                var overlay = B.Img(B.Child("DarkOverlay", root), null, new Color(0.08f, 0.03f, 0.15f, 0.78f), raycast: true);
                B.Stretch(overlay.rectTransform, -20, -20, -20, -20); // blocks every tap on the frozen board
                var vignette = B.Img(B.Child("Vignette", root), AssetDatabase.LoadAssetAtPath<Sprite>(Vignette), Color.white);
                B.Stretch(vignette.rectTransform, -20, -20, -20, -20);
                Image ShadeImg(string name, bool top)
                {
                    var img = B.Img(B.Child(name, root), AssetDatabase.LoadAssetAtPath<Sprite>(Shade), new Color(0.05f, 0.02f, 0.09f, 0.95f));
                    var rt = img.rectTransform;
                    rt.anchorMin = new Vector2(0f, top ? 1f : 0f); rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
                    rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
                    rt.sizeDelta = new Vector2(40f, top ? 620f : 560f); rt.anchoredPosition = new Vector2(0f, top ? 20f : -20f);
                    if (!top) rt.localScale = new Vector3(1f, -1f, 1f); // gradient opaque at the bottom edge
                    if (!top) rt.pivot = new Vector2(0.5f, 1f);
                    return img;
                }
                var topShade = ShadeImg("TopShade", true);
                var bottomShade = ShadeImg("BottomShade", false);
                var ambient = B.Img(B.Child("AmbientGlow", root), B.Sp(PA.Glow), new Color(0.62f, 0.36f, 1f, 0.4f));
                ambient.material = glowMat;
                ambient.rectTransform.anchorMin = ambient.rectTransform.anchorMax = new Vector2(0.5f, 0.52f);
                ambient.rectTransform.sizeDelta = new Vector2(1500f, 1500f);

                var safe = B.Child("SafeArea", root); B.Stretch(safe);
                safe.gameObject.AddComponent<SafeAreaFitter>();

                // ---------------------------------------------------------- header
                var header = B.Child("Header", safe); B.Place(header, new Vector2(0.5f, 1f), new Vector2(0, -150), new Vector2(1080, 260));
                var home = B.Instantiate(B.BtnIcon, header, "HomeButton"); B.Place(home, new Vector2(0.5f, 0.5f), new Vector2(-440, 60), new Vector2(112, 112));
                B.SetIcon(home, PA.IconHome);
                var level = B.Text(B.Child("LevelText", header), "LEVEL 5", T.bodyFont, null, 46, T.lavender, FontStyles.Normal);
                B.Place(level.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(700, 70));
                var title = B.Text(B.Child("LastChanceTitle", header), "LAST CHANCE!", T.titleFont, T.buttonLightMaterial, 96, gold, FontStyles.Normal);
                B.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(980, 130));
                title.enableAutoSizing = true; title.fontSizeMin = 60; title.fontSizeMax = 96; title.characterSpacing = 2;

                // ---------------------------------------------------------- countdown
                var cd = B.Child("CountdownSection", safe); B.Place(cd, new Vector2(0.5f, 1f), new Vector2(0, -470), new Vector2(330, 330));
                var cdGlow = B.Img(B.Child("SoftGlow", cd), B.Sp(PA.Glow), new Color(1f, 0.78f, 0.4f, 0.5f)); cdGlow.material = glowMat;
                B.Place(cdGlow.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 600));
                var disc = B.Img(B.Child("Disc", cd), AssetDatabase.LoadAssetAtPath<Sprite>(Disc), Color.white); B.Stretch(disc.rectTransform);
                var radial = B.Img(B.Child("RadialProgress", cd), AssetDatabase.LoadAssetAtPath<Sprite>(Ring), new Color(0.78f, 0.64f, 1f));
                B.Stretch(radial.rectTransform);
                radial.type = Image.Type.Filled; radial.fillMethod = Image.FillMethod.Radial360; radial.fillOrigin = (int)Image.Origin360.Top; radial.fillClockwise = true; radial.fillAmount = 1f;
                var rune = B.Img(B.Child("RuneRing", cd), AssetDatabase.LoadAssetAtPath<Sprite>(Rune), new Color(1f, 1f, 1f, 0.6f));
                B.Stretch(rune.rectTransform, 34, 34, 34, 34);
                var rim = B.Img(B.Child("OuterGoldBorder", cd), AssetDatabase.LoadAssetAtPath<Sprite>(Rim), Color.white); B.Stretch(rim.rectTransform, -6, -6, -6, -6);
                var star = B.Img(B.Child("OrbitingStar", cd), AssetDatabase.LoadAssetAtPath<Sprite>(C.Pack + "/06_Magic/FX_Star_Gold.png"), Color.white, preserve: true);
                star.material = glowMat;
                B.Place(star.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 128), new Vector2(70, 80));
                var number = B.Text(B.Child("CountdownText", cd), "5", T.titleFont, T.buttonLightMaterial, 150, T.creamIvory, FontStyles.Normal);
                B.Place(number.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(240, 200));
                var tagline = B.Text(B.Child("Tagline", cd), "One more spell, one more chance!", T.bodyFont, null, 40, T.lavender, FontStyles.Normal);
                B.Place(tagline.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, -52), new Vector2(980, 60));
                tagline.enableAutoSizing = true; tagline.fontSizeMin = 28; tagline.fontSizeMax = 40;

                // ---------------------------------------------------------- character
                var section = B.Child("CharacterSection", safe);
                section.anchorMin = new Vector2(0f, 0f); section.anchorMax = new Vector2(1f, 1f);
                section.offsetMin = new Vector2(0f, 620f); section.offsetMax = new Vector2(0f, -720f);
                var renderView = B.Child("CryingCatRenderView", section); B.Place(renderView, new Vector2(0.5f, 0f), new Vector2(0, 46), new Vector2(10, 10));
                var slot = B.Child("CharacterSlot", renderView); B.Place(slot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                var catGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(C.CatPrefab), slot);
                catGo.name = "PF_CryingWizardCat";
                catGo.transform.localPosition = Vector3.zero; catGo.transform.localScale = Vector3.one * C.PPU;
                var cat = catGo.GetComponent<CryingWizardCatController>();

                // ---------------------------------------------------------- progress
                var prog = B.Child("ProgressSection", safe); B.Place(prog, new Vector2(0.5f, 0f), new Vector2(0, 520), new Vector2(860, 150));
                var card = B.Img(B.Child("Card", prog), AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TrayFramePath), new Color(1f, 1f, 1f, 0.95f));
                card.type = Image.Type.Sliced; card.pixelsPerUnitMultiplier = 2.2f; B.Stretch(card.rectTransform); // tighter corners: a squarer card
                var pLabel = B.Text(B.Child("ProgressLabel", prog), "TILES CLEARED", T.bodyFont, null, 34, T.lavender, FontStyles.Normal, TextAlignmentOptions.Left);
                B.Place(pLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-120, 28), new Vector2(540, 56));
                var pText = B.Text(B.Child("ProgressText", prog), "0 / 0", T.titleFont, null, 42, T.creamIvory, FontStyles.Normal, TextAlignmentOptions.Right);
                B.Place(pText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(240, 28), new Vector2(280, 60));
                var barBg = B.Img(B.Child("ProgressBar", prog), AssetDatabase.LoadAssetAtPath<Sprite>(BarTrack), Color.white);
                barBg.type = Image.Type.Sliced; barBg.pixelsPerUnitMultiplier = 2f;
                B.Place(barBg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -30), new Vector2(760, 44));
                var fillArea = B.Child("FillArea", barBg.rectTransform); B.Stretch(fillArea, 5, 5, 5, 5);
                var fill = B.Img(B.Child("Fill", fillArea), AssetDatabase.LoadAssetAtPath<Sprite>(BarFill), Color.white);
                fill.type = Image.Type.Sliced; fill.pixelsPerUnitMultiplier = 2f;
                fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0.5f, 1f);
                fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero; fill.rectTransform.pivot = new Vector2(0f, 0.5f);

                // ---------------------------------------------------------- actions
                var actions = B.Child("ActionSection", safe); B.Place(actions, new Vector2(0.5f, 0f), new Vector2(0, 300), new Vector2(780, 260));
                var rGlow = B.Img(B.Child("ReviveGlow", actions), B.Sp(PA.Glow), new Color(1f, 0.78f, 0.35f, 0.45f)); rGlow.material = glowMat;
                B.Place(rGlow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(980, 360));
                var revive = B.Instantiate(B.BtnPrimary, actions, "ReviveButton"); B.Place(revive, new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(740, 176));
                var reviveBody = revive.Find("Body")?.GetComponent<Image>();
                var cleanPill = AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsSettingsArt.BtnPrimary);
                if (reviveBody != null && cleanPill != null) { reviveBody.sprite = cleanPill; reviveBody.type = Image.Type.Sliced; reviveBody.pixelsPerUnitMultiplier = 2.6f; } // squarer corners // gold pill without the decorative line
                var reviveLabel = revive.GetComponentInChildren<TextMeshProUGUI>(true);
                reviveLabel.name = "ReviveText"; reviveLabel.text = "REVIVE";
                reviveLabel.rectTransform.anchorMin = Vector2.zero; reviveLabel.rectTransform.anchorMax = Vector2.one;
                reviveLabel.rectTransform.offsetMin = new Vector2(132, 26); reviveLabel.rectTransform.offsetMax = new Vector2(-70, -22);
                reviveLabel.enableAutoSizing = true; reviveLabel.fontSizeMin = 36; reviveLabel.fontSizeMax = 64;
                var icon = B.Img(B.Child("ButtonIcon", revive), AssetDatabase.LoadAssetAtPath<Sprite>(C.Pack + "/06_Magic/Wand_Star.png"), Color.white, preserve: true);
                B.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(98, 4), new Vector2(92, 124));
                icon.rectTransform.localRotation = Quaternion.Euler(0, 0, -18f);
                var cost = B.Text(B.Child("CostText", revive), "", T.bodyFont, null, 30, T.darkText, FontStyles.Normal);
                cost.rectTransform.anchorMin = new Vector2(0f, 0f); cost.rectTransform.anchorMax = new Vector2(1f, 0f);
                cost.rectTransform.pivot = new Vector2(0.5f, 0f);
                cost.rectTransform.anchoredPosition = new Vector2(30, 20); cost.rectTransform.sizeDelta = new Vector2(-180, 40);
                var hint = B.Text(B.Child("RestartHint", actions), "Restarting in 5s", T.bodyFont, null, 34, T.lavender, FontStyles.Normal);
                B.Place(hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -126), new Vector2(900, 56));
                var notice = B.Text(B.Child("NoticeText", actions), "", T.bodyFont, null, 34, new Color(1f, 0.86f, 0.6f), FontStyles.Normal);
                B.Place(notice.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 122), new Vector2(980, 46));
                notice.enableAutoSizing = true; notice.fontSizeMin = 24; notice.fontSizeMax = 32;
                notice.alpha = 0f;
                B.Child("TransitionVFX", root);

                // ---------------------------------------------------------- typography (project styles, Vietnamese-ready fonts)
                Style(T, level, "NumericCounter", 46, T.lavender, false);
                Style(T, title, "VictoryTitle", 96, null, true, 60);
                Style(T, number, "VictoryTitle", 150, T.creamIvory, false);
                Style(T, tagline, "BodyCream", 42, T.creamIvory, true, 30); // clearer subtitle (outlined)
                Style(T, pLabel, "BodyBold", 34, T.lavender, true, 24, TextAlignmentOptions.Left);
                Style(T, pText, "NumericCounter", 42, T.creamIvory, false, 24, TextAlignmentOptions.Right);
                Style(T, cost, "SmallCaption", 30, T.darkText, true, 20);
                Style(T, hint, "BodyCream", 40, T.lavender, true, 28);
                Style(T, notice, "BodyCream", 32, new Color(1f, 0.86f, 0.6f), true, 24);
                notice.alpha = 0f;
                if (reviveLabel.GetComponent<UITypography>() == null) Style(T, reviveLabel, "ButtonPrimary", 64, null, true, 36);

                // ---------------------------------------------------------- wiring
                var so = new SerializedObject(view);
                void R(string f, Object v) { var p = so.FindProperty(f); if (p == null) Debug.LogError("[PotionPals] LastChanceView." + f + " missing"); else p.objectReferenceValue = v; }
                R("group", group); R("overlay", overlay); R("vignette", vignette); R("ambientGlow", ambient); R("topShade", topShade); R("bottomShade", bottomShade);
                R("header", header); R("homeButton", home.GetComponent<Button>()); R("levelText", level); R("titleText", title);
                R("countdownRoot", cd); R("radialProgress", radial); R("runeRing", rune.rectTransform); R("orbitStar", star.rectTransform);
                R("countdownGlow", cdGlow); R("countdownText", number); R("taglineText", tagline);
                R("characterSection", section); R("characterSlot", slot);
                R("progressRoot", prog); R("progressLabel", pLabel); R("progressText", pText); R("progressFill", fill);
                R("actionRoot", actions); R("reviveButton", revive.GetComponent<Button>()); R("reviveText", reviveLabel); R("costText", cost);
                R("reviveIcon", icon); R("reviveGlow", rGlow); R("restartHint", hint); R("noticeText", notice);
                so.FindProperty("orbitRadius").floatValue = 128f;
                so.ApplyModifiedPropertiesWithoutUndo();

                foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.GetComponentInParent<CryingWizardCatController>(true) == null) t.gameObject.layer = 5;
                PrefabUtility.SaveAsPrefabAsset(root.gameObject, PanelPrefab);
                log.Add("Saved " + PanelPrefab);
            }
            finally { Object.DestroyImmediate(root.gameObject); }
        }

        // ================================================================== scene
        public static string IntegrateIntoMainScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene) scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            var flow = Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include);
            if (flow == null) return "SCN_Main: GameFlowController not found";
            var fso = new SerializedObject(flow);
            var uiRoot = (RectTransform)fso.FindProperty("uiRoot").objectReferenceValue;
            var audio = (AudioManager)fso.FindProperty("audioManager").objectReferenceValue;
            Transform layer = uiRoot.Find("PopupLayer");
            if (layer == null) layer = uiRoot;
            var old = layer.Find("Popup_LastChance");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var panel = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PanelPrefab), layer);
            panel.name = "Popup_LastChance";
            B.Stretch((RectTransform)panel.transform);
            panel.transform.SetAsLastSibling();
            panel.SetActive(false);
            var view = panel.GetComponent<LastChanceView>();
            // gameplay HUD that would read twice behind the panel (LEVEL plate, booster bar): faded while open, restored after
            var hud = new List<CanvasGroup>();
            var gameplay = (CanvasGroup)fso.FindProperty("gameplayScreen").objectReferenceValue;
            foreach (var n in new[] { "LevelPlate", "BoosterBar" })
            {
                var t = gameplay != null ? gameplay.transform.Find(n) : null;
                if (t == null) continue;
                var cg = t.GetComponent<CanvasGroup>();
                if (cg == null) cg = t.gameObject.AddComponent<CanvasGroup>();
                hud.Add(cg);
            }
            var vso = new SerializedObject(view);
            var arr = vso.FindProperty("hideWhileOpen");
            arr.arraySize = hud.Count;
            for (int i = 0; i < hud.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = hud[i];
            vso.ApplyModifiedPropertiesWithoutUndo();
            var cat = panel.GetComponentInChildren<CryingWizardCatController>(true);

            // exactly one controller (re-running the integration never adds a second one)
            var all = Object.FindObjectsByType<LastChanceController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var ctrl = all.Length > 0 ? all[0] : null;
            for (int i = 1; i < all.Length; i++) Object.DestroyImmediate(all[i].gameObject);
            if (ctrl == null)
            {
                var hostGo = new GameObject("LastChance");
                hostGo.transform.SetParent(flow.transform.parent, false);
                ctrl = hostGo.AddComponent<LastChanceController>();
            }
            var host = ctrl.transform;
            var so = new SerializedObject(ctrl);
            so.FindProperty("flow").objectReferenceValue = flow;
            so.FindProperty("view").objectReferenceValue = view;
            so.FindProperty("cat").objectReferenceValue = cat;
            so.FindProperty("audioManager").objectReferenceValue = audio;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "SCN_Main: Popup_LastChance in " + layer.name + ", LastChanceController on '" + host.name + "' (defeat presenter)";
        }
    }
}

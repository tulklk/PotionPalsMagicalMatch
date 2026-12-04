using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Gameplay;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.U2D;
using Sel = PotionPals.EditorTools.PotionPalsArtSelection;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Phase 1 art pipeline (idempotent): import settings for the curated assets only, generated background,
    /// TMP fonts + material presets, UI Theme, Tile Definitions and Sprite Atlases (V2).
    /// </summary>
    public static class PotionPalsArtPipeline
    {
        public const string FontsFolder = PotionPalsPaths.Root + "/Art/Fonts";
        public const string TitleFontPath = FontsFolder + "/FA_Fraunces SDF.asset";
        public const string BodyFontPath = FontsFolder + "/FA_Andika SDF.asset";
        public const string LogoMatPath = PotionPalsPaths.Root + "/Materials/UI/MAT_Fraunces_Logo.mat";
        public const string ButtonLightMatPath = PotionPalsPaths.Root + "/Materials/UI/MAT_Fraunces_ButtonLight.mat";
        public const string ButtonDarkMatPath = PotionPalsPaths.Root + "/Materials/UI/MAT_Fraunces_ButtonDark.mat";
        public const string ThemePath = PotionPalsPaths.Root + "/Data/UITheme.asset";
        public const string TilesDataFolder = PotionPalsPaths.Root + "/Data/Tiles";
        public const string AtlasFolder = PotionPalsPaths.Root + "/Art/SpriteAtlases";

        private static readonly List<string> s_Log = new List<string>();

        [MenuItem("Tools/Potion Pals/Art/Run Art Pipeline", priority = 40)]
        public static void RunMenu()
        {
            var log = RunAll();
            Debug.Log("[PotionPals] Art pipeline: " + log.Count + " change(s)\n" + string.Join("\n", log.Take(60)));
        }

        public static List<string> RunAll()
        {
            s_Log.Clear();
            EnsureFolder(FontsFolder);
            GenerateBackground();
            ConfigureImports();
            CreateFonts();
            CreateTheme();
            CreateTileDefinitions();
            CreateAtlases();
            AssetDatabase.SaveAssets();
            return new List<string>(s_Log);
        }

        // ------------------------------------------------------------------ manifest (9-slice borders)
        [Serializable] private class Nine { public int l, t, r, b; }
        [Serializable] private class Entry { public string id; public string path; public Nine nine_slice_2x; }
        [Serializable] private class Manifest { public Entry[] sprites; }

        private static Dictionary<string, Vector4> LoadBorders()
        {
            var map = new Dictionary<string, Vector4>();
            var full = Path.GetFullPath(Sel.HBManifest);
            if (!File.Exists(full)) { Debug.LogWarning("[PotionPals] Hearthbrew manifest missing."); return map; }
            var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(full));
            foreach (var e in m.sprites)
                if (e.nine_slice_2x != null && (e.nine_slice_2x.l + e.nine_slice_2x.r + e.nine_slice_2x.t + e.nine_slice_2x.b) > 0)
                    map[e.path] = new Vector4(e.nine_slice_2x.l, e.nine_slice_2x.b, e.nine_slice_2x.r, e.nine_slice_2x.t); // Unity: L,B,R,T
            return map;
        }

        // ------------------------------------------------------------------ import settings
        public static void ConfigureImports()
        {
            var borders = LoadBorders();
            foreach (var rel in Sel.UIChrome)
            {
                borders.TryGetValue(rel, out var b);
                if (rel.StartsWith("bar/bar_fill")) b = new Vector4(17, 0, 17, 0); // pill caps for the clipped fill
                ConfigureSprite(Sel.HB2x + rel, 0, b);
            }
            foreach (var p in Sel.UIIconPaths()) ConfigureSprite(p, 128, Vector4.zero);
            foreach (var p in Sel.TilePaths()) ConfigureSprite(p, 256, Vector4.zero);
            ConfigureSprite(Sel.Mascot, 512, Vector4.zero);
            ConfigureSprite(Sel.Cauldron, 128, Vector4.zero);
            foreach (var p in Sel.PropPotions) ConfigureSprite(p, 256, Vector4.zero);
            // glows are shared with particle materials → standalone compressed textures (not atlas sources)
            foreach (var p in Sel.Glows) ConfigureSprite(p, 256, Vector4.zero, androidOverride: TextureImporterFormat.ASTC_6x6);
            ConfigureSprite(Sel.GeneratedBackground, 1024, Vector4.zero, androidOverride: TextureImporterFormat.ASTC_4x4);
        }

        /// <param name="maxSize">0 = nearest power of two that fits the source (never upscaled, never downscaled).</param>
        private static void ConfigureSprite(string path, int maxSize, Vector4 border, TextureImporterFormat? androidOverride = null)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { Debug.LogWarning("[PotionPals] Missing texture: " + path); return; }
            imp.GetSourceTextureWidthAndHeight(out int w, out int h);
            if (maxSize <= 0) maxSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(w, h)), 32, 2048);

            bool changed = false;
            void Set<T>(T current, T target, Action<T> apply, string label)
            {
                if (EqualityComparer<T>.Default.Equals(current, target)) return;
                apply(target); changed = true;
            }
            Set(imp.textureType, TextureImporterType.Sprite, v => imp.textureType = v, "type");
            Set(imp.spriteImportMode, SpriteImportMode.Single, v => imp.spriteImportMode = v, "mode");
            Set(imp.filterMode, FilterMode.Bilinear, v => imp.filterMode = v, "filter");
            Set(imp.wrapMode, TextureWrapMode.Clamp, v => imp.wrapMode = v, "wrap");
            Set(imp.mipmapEnabled, false, v => imp.mipmapEnabled = v, "mips");
            Set(imp.isReadable, false, v => imp.isReadable = v, "rw");
            Set(imp.alphaIsTransparency, true, v => imp.alphaIsTransparency = v, "alpha");
            Set(imp.spritePixelsPerUnit, 100f, v => imp.spritePixelsPerUnit = v, "ppu");
            Set(imp.maxTextureSize, maxSize, v => imp.maxTextureSize = v, "max");
            // Atlas-packed sprites stay uncompressed at the source; the Sprite Atlas applies ASTC once (no double compression).
            var compression = androidOverride.HasValue ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            Set(imp.textureCompression, compression, v => imp.textureCompression = v, "comp");
            Set(imp.spriteBorder, border, v => imp.spriteBorder = v, "border");

            var settings = new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect)
            { settings.spriteMeshType = SpriteMeshType.FullRect; imp.SetTextureSettings(settings); changed = true; }

            if (androidOverride.HasValue)
            {
                var ps = imp.GetPlatformTextureSettings("Android");
                if (!ps.overridden || ps.format != androidOverride.Value || ps.maxTextureSize != maxSize)
                {
                    ps.overridden = true; ps.format = androidOverride.Value; ps.maxTextureSize = maxSize;
                    imp.SetPlatformTextureSettings(ps); changed = true;
                }
            }

            if (!changed) return;
            imp.SaveAndReimport();
            s_Log.Add("Import: " + path.Replace("Assets/ThirdParty/", "TP/") + " (max " + maxSize + (border != Vector4.zero ? ", 9-slice " + border : "") + ")");
        }

        // ------------------------------------------------------------------ generated background (self-made)
        public static void GenerateBackground()
        {
            if (File.Exists(Path.GetFullPath(Sel.GeneratedBackground))) return;
            EnsureFolder(Path.GetDirectoryName(Sel.GeneratedBackground).Replace('\\', '/'));
            const int W = 540, H = 960;
            var top = new Color32(0x1E, 0x13, 0x34, 255);
            var mid = new Color32(0x42, 0x2C, 0x6E, 255);
            var floor = new Color32(0x24, 0x17, 0x38, 255);
            var glow = new Color32(0x76, 0x55, 0xB7, 255);
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var rng = new System.Random(7);
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1); // 0 bottom, 1 top
                Color baseCol = v > 0.55f ? Color.Lerp(mid, top, Mathf.SmoothStep(0, 1, (v - 0.55f) / 0.45f))
                                          : Color.Lerp(floor, mid, Mathf.SmoothStep(0, 1, (v - 0.22f) / 0.33f));
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)(W - 1);
                    // soft magic glow behind the stage
                    float dx = (u - 0.5f) * 1.1f, dy = (v - 0.47f) * 1.6f;
                    float g = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / 0.62f);
                    Color c = Color.Lerp(baseCol, glow, g * g * 0.55f);
                    // vignette
                    float vx = (u - 0.5f) * 2f, vy = (v - 0.5f) * 2f;
                    c *= Mathf.Lerp(1f, 0.62f, Mathf.Clamp01((vx * vx * 0.8f + vy * vy * 0.35f) - 0.15f));
                    // dithering against banding
                    float n = ((float)rng.NextDouble() - 0.5f) / 255f * 2f;
                    px[y * W + x] = new Color(c.r + n, c.g + n, c.b + n, 1f);
                }
            }
            tex.SetPixels32(px);
            File.WriteAllBytes(Path.GetFullPath(Sel.GeneratedBackground), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Sel.GeneratedBackground);
            s_Log.Add("Generated: " + Sel.GeneratedBackground);
        }

        // ------------------------------------------------------------------ fonts
        public static void CreateFonts()
        {
            var title = CreateFontAsset(Sel.FontFraunces, TitleFontPath);
            CreateFontAsset(Sel.FontAndika, BodyFontPath);
            if (title == null) return;
            var dark = new Color32(0x49, 0x30, 0x4F, 255);
            CreateTextMaterial(title, LogoMatPath, m =>
            {
                m.EnableKeyword("OUTLINE_ON");
                m.SetFloat("_OutlineWidth", 0.24f);
                m.SetColor("_OutlineColor", (Color)new Color32(0x3A, 0x22, 0x40, 255));
                m.SetFloat("_FaceDilate", 0.18f);
                m.EnableKeyword("UNDERLAY_ON");
                m.SetColor("_UnderlayColor", new Color(0.08f, 0.03f, 0.12f, 0.65f));
                m.SetFloat("_UnderlayOffsetY", -0.9f);
                m.SetFloat("_UnderlaySoftness", 0.25f);
                m.SetFloat("_UnderlayDilate", 0.25f);
            });
            CreateTextMaterial(title, ButtonLightMatPath, m =>
            {
                m.EnableKeyword("OUTLINE_ON");
                m.SetFloat("_OutlineWidth", 0.18f);
                m.SetColor("_OutlineColor", (Color)new Color32(0x2F, 0x4A, 0x22, 255));
                m.SetFloat("_FaceDilate", 0.12f);
                m.EnableKeyword("UNDERLAY_ON");
                m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.35f));
                m.SetFloat("_UnderlayOffsetY", -0.6f);
                m.SetFloat("_UnderlaySoftness", 0.2f);
            });
            CreateTextMaterial(title, ButtonDarkMatPath, m =>
            {
                m.SetFloat("_FaceDilate", 0.1f);
                m.DisableKeyword("OUTLINE_ON");
                m.DisableKeyword("UNDERLAY_ON");
                m.SetColor("_FaceColor", Color.white);
            });
        }

        private static TMP_FontAsset CreateFontAsset(string fontPath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null) { Debug.LogError("[PotionPals] Font not found: " + fontPath); return null; }
            var fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(fa, assetPath);
            fa.atlasTextures[0].name = fa.name + " Atlas";
            AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = fa.name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            // Pre-populate the glyphs used by the static UI so the first frame never rasterises them.
            fa.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?'\"-–…&()/+%", out _);
            EditorUtility.SetDirty(fa);
            s_Log.Add("Font asset: " + assetPath);
            return fa;
        }

        private static void CreateTextMaterial(TMP_FontAsset fa, string path, Action<Material> setup)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var m = new Material(fa.material) { name = Path.GetFileNameWithoutExtension(path) };
            setup(m);
            AssetDatabase.CreateAsset(m, path);
            s_Log.Add("Text material: " + path);
        }

        // ------------------------------------------------------------------ theme + data
        public static UITheme CreateTheme()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<UITheme>();
                AssetDatabase.CreateAsset(theme, ThemePath);
                s_Log.Add("Theme: " + ThemePath);
            }
            // Only fill empty references (never overwrite artist edits).
            if (theme.titleFont == null) theme.titleFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontPath);
            if (theme.bodyFont == null) theme.bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            if (theme.logoMaterial == null) theme.logoMaterial = AssetDatabase.LoadAssetAtPath<Material>(LogoMatPath);
            if (theme.buttonLightMaterial == null) theme.buttonLightMaterial = AssetDatabase.LoadAssetAtPath<Material>(ButtonLightMatPath);
            if (theme.buttonDarkMaterial == null) theme.buttonDarkMaterial = AssetDatabase.LoadAssetAtPath<Material>(ButtonDarkMatPath);
            EditorUtility.SetDirty(theme);
            return theme;
        }

        public static void CreateTileDefinitions()
        {
            EnsureFolder(TilesDataFolder);
            for (int i = 0; i < Sel.Tiles.Length; i++)
            {
                var t = Sel.Tiles[i];
                var path = TilesDataFolder + "/TD_" + (i + 1).ToString("00") + "_" + ToPascal(t.id) + ".asset";
                if (AssetDatabase.LoadAssetAtPath<TileDefinition>(path) != null) continue;
                var td = ScriptableObject.CreateInstance<TileDefinition>();
                td.id = t.id;
                td.displayName = t.name;
                td.icon = AssetDatabase.LoadAssetAtPath<Sprite>(PA.Tile + t.file);
                ColorUtility.TryParseHtmlString(t.accent, out td.themeColor);
                AssetDatabase.CreateAsset(td, path);
                s_Log.Add("Tile definition: " + path);
            }
        }

        public static TileDefinition[] LoadTileDefinitions() =>
            AssetDatabase.FindAssets("t:TileDefinition", new[] { TilesDataFolder })
                         .Select(g => AssetDatabase.LoadAssetAtPath<TileDefinition>(AssetDatabase.GUIDToAssetPath(g)))
                         .OrderBy(t => t.name).ToArray();

        private static string ToPascal(string id) =>
            string.Concat(id.Split('_').Select(s => char.ToUpperInvariant(s[0]) + s.Substring(1)));

        // ------------------------------------------------------------------ sprite atlases (V2)
        public static void CreateAtlases()
        {
            EnsureFolder(AtlasFolder);
            // Production Art: atlas contents are owned by PotionPalsProductionArt (exact sets, no legacy art re-added)
            PotionPalsProductionArt.SetAtlases();
        }

        private static void CreateAtlas(string name, IEnumerable<string> spritePaths, TextureImporterFormat androidFormat)
        {
            var path = AtlasFolder + "/" + name + ".spriteatlasv2";
            var sprites = spritePaths.Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).ToArray();

            if (!File.Exists(Path.GetFullPath(path)))
            {
                var asset = new SpriteAtlasAsset();
                asset.Add(sprites.Cast<UnityEngine.Object>().ToArray());
                SpriteAtlasAsset.Save(asset, path);
                AssetDatabase.ImportAsset(path);
                var imp = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
                imp.includeInBuild = true;
                imp.packingSettings = new SpriteAtlasPackingSettings
                { blockOffset = 1, padding = 4, enableRotation = false, enableTightPacking = false, enableAlphaDilation = true };
                imp.textureSettings = new SpriteAtlasTextureSettings
                { filterMode = FilterMode.Bilinear, generateMipMaps = false, readable = false, sRGB = true, anisoLevel = 1 };
                var ps = imp.GetPlatformSettings("Android");
                ps.overridden = true; ps.format = androidFormat; ps.maxTextureSize = 2048;
                ps.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SetPlatformSettings(ps);
                imp.SaveAndReimport();
                s_Log.Add("Atlas: " + path + " (" + sprites.Length + " sprites, Android " + androidFormat + ")");
                return;
            }

            // Existing atlas: only add sprites that are missing (never remove user additions).
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            var packed = new HashSet<UnityEngine.Object>(atlas != null ? atlas.GetPackables() : Array.Empty<UnityEngine.Object>());
            var missing = sprites.Where(s => !packed.Contains(s)).Cast<UnityEngine.Object>().ToArray();
            if (missing.Length == 0) return;
            var existing = SpriteAtlasAsset.Load(path);
            existing.Add(missing);
            SpriteAtlasAsset.Save(existing, path);
            AssetDatabase.ImportAsset(path);
            s_Log.Add("Atlas " + name + ": +" + missing.Length + " sprites");
        }

        // ------------------------------------------------------------------ util
        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Gameplay;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Sel = PotionPals.EditorTools.PotionPalsArtSelection;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Production Art pass (idempotent): renames Character_Props (GUID-safe), sets import settings per category,
    /// 9-slice borders, remaps the existing 8 TileDefinitions in place, and sets the 4 existing atlases to the new art.
    /// Old third-party art is never deleted — it simply stops being referenced / packed.
    /// </summary>
    public static class PotionPalsProductionArt
    {
        internal static readonly List<string> s_Log = new List<string>();

        [MenuItem("Tools/Potion Pals/Art/Apply Production Art (imports, renames, atlases, tiles)", priority = 39)]
        public static void RunMenu() => Debug.Log("[PotionPals] Production art: " + string.Join("\n", Run()));

        public static List<string> Run()
        {
            s_Log.Clear();
            RenameCharacters();
            ConfigureImports();
            RemapTileDefinitions();
            SetAtlases();
            TuneTextMaterials();
            AssetDatabase.SaveAssets();
            return new List<string>(s_Log);
        }

        // ------------------------------------------------------------------ renames (GUID + .meta kept)
        private static void RenameCharacters()
        {
            foreach (var (from, to) in PA.CharacterRenames)
            {
                var src = PA.Char + from + ".png";
                if (AssetDatabase.LoadMainAssetAtPath(PA.Char + to + ".png") != null) continue; // already renamed
                if (AssetDatabase.LoadMainAssetAtPath(src) == null) { s_Log.Add("Missing " + src); continue; }
                var err = AssetDatabase.RenameAsset(src, to);
                s_Log.Add(string.IsNullOrEmpty(err) ? "Renamed " + from + ".png → " + to + ".png" : "Rename failed " + from + ": " + err);
            }
        }

        // ------------------------------------------------------------------ import settings
        /// <summary>9-slice borders in source pixels (L, B, R, T), measured from the art (frame thickness + ornaments).</summary>
        public static readonly Dictionary<string, Vector4> Borders = new Dictionary<string, Vector4>
        {
            [PA.BtnPrimary] = new Vector4(96, 64, 96, 64),
            [PA.BtnSecondary] = new Vector4(96, 64, 96, 64),
            [PA.BtnDisabled] = new Vector4(96, 64, 96, 64),
            [PA.BarBG] = new Vector4(56, 44, 56, 44),
            [PA.BarFill] = new Vector4(56, 44, 56, 44),
            [PA.TrayFrame] = new Vector4(124, 84, 124, 84),
            [PA.PopupPanel] = new Vector4(112, 84, 112, 150),
        };

        internal enum Kind { Atlased, Standalone, Background, Vfx }

        private static void ConfigureImports()
        {
            foreach (var p in PA.AtlasUI.Concat(PA.AtlasTiles).Concat(Sel.TilePaths())) Configure(p, Kind.Atlased, 0);
            foreach (var p in PA.AtlasCharacters) Configure(p, Kind.Atlased, 1024);   // displayed ≤ 640 px
            foreach (var p in PA.Decorations) Configure(p, Kind.Atlased, 512);
            foreach (var p in PA.Cats) Configure(p, Kind.Standalone, 1024, TextureImporterFormat.ASTC_5x5);
            Configure(PA.Logo, Kind.Standalone, 1024, TextureImporterFormat.ASTC_4x4);
            foreach (var p in PA.Backgrounds) Configure(p, Kind.Background, 2048, TextureImporterFormat.ASTC_5x5);
            foreach (var p in PA.VfxTextures) Configure(p, Kind.Vfx, 512, TextureImporterFormat.ASTC_6x6);
        }

        internal static void Configure(string path, Kind kind, int maxSize, TextureImporterFormat android = TextureImporterFormat.ASTC_6x6)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) { s_Log.Add("Missing texture " + path); return; }
            imp.GetSourceTextureWidthAndHeight(out int w, out int h);
            if (maxSize <= 0) maxSize = Mathf.Clamp(Mathf.NextPowerOfTwo(Mathf.Max(w, h)), 32, 2048);
            Borders.TryGetValue(path, out var border);

            bool changed = false;
            void Set<T>(T cur, T val, System.Action<T> a) { if (!EqualityComparer<T>.Default.Equals(cur, val)) { a(val); changed = true; } }
            Set(imp.textureType, TextureImporterType.Sprite, v => imp.textureType = v);
            Set(imp.spriteImportMode, SpriteImportMode.Single, v => imp.spriteImportMode = v);
            Set(imp.spritePixelsPerUnit, 100f, v => imp.spritePixelsPerUnit = v);
            Set(imp.filterMode, FilterMode.Bilinear, v => imp.filterMode = v);
            Set(imp.wrapMode, TextureWrapMode.Clamp, v => imp.wrapMode = v);
            Set(imp.isReadable, false, v => imp.isReadable = v);
            Set(imp.mipmapEnabled, kind == Kind.Vfx, v => imp.mipmapEnabled = v);                 // particles shrink; UI never
            Set(imp.alphaIsTransparency, kind != Kind.Background, v => imp.alphaIsTransparency = v); // BGs are RGB
            Set(imp.sRGBTexture, true, v => imp.sRGBTexture = v);                                    // all colour art
            Set(imp.maxTextureSize, maxSize, v => imp.maxTextureSize = v);
            Set(imp.spriteBorder, border, v => imp.spriteBorder = v);
            // atlas sources stay uncompressed (the atlas compresses once); standalone art is compressed HQ
            Set(imp.textureCompression, kind == Kind.Atlased ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ, v => imp.textureCompression = v);

            var s = new TextureImporterSettings(); imp.ReadTextureSettings(s);
            if (s.spriteMeshType != SpriteMeshType.FullRect) { s.spriteMeshType = SpriteMeshType.FullRect; imp.SetTextureSettings(s); changed = true; }

            var ps = imp.GetPlatformTextureSettings("Android");
            if (kind != Kind.Atlased && (!ps.overridden || ps.format != android || ps.maxTextureSize != maxSize))
            { ps.overridden = true; ps.format = android; ps.maxTextureSize = maxSize; ps.textureCompression = TextureImporterCompression.CompressedHQ; imp.SetPlatformTextureSettings(ps); changed = true; }

            if (!changed) return;
            imp.SaveAndReimport();
            s_Log.Add("Import " + path.Replace(PA.Root, "PA/") + " (" + kind + ", max " + maxSize + (border != Vector4.zero ? ", 9-slice " + border : "") + ")");
        }

        // ------------------------------------------------------------------ tile data (existing assets, GUID kept)
        private static void RemapTileDefinitions()
        {
            var defs = PotionPalsArtPipeline.LoadTileDefinitions(); // sorted TD_01..TD_08 = LevelDefinition type order
            if (defs.Length != Sel.Tiles.Length) { s_Log.Add("Expected 8 TileDefinitions, found " + defs.Length); return; }
            for (int i = 0; i < defs.Length; i++)
            {
                var (id, name, file, accent) = Sel.Tiles[i];
                var td = defs[i];
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>(PA.Tile + file);
                ColorUtility.TryParseHtmlString(accent, out var theme);
                var hdr = theme * 2.2f; hdr.a = 1f;
                if (td.id != id || td.icon != icon || td.themeColor != theme)
                {
                    td.id = id; td.displayName = name; td.icon = icon; td.themeColor = theme; td.vfxColor = hdr;
                    EditorUtility.SetDirty(td);
                    s_Log.Add("TileDefinition " + td.name + " → " + name);
                }
                var wanted = "TD_" + (i + 1).ToString("00") + "_" + string.Concat(id.Split('_').Select(s => char.ToUpperInvariant(s[0]) + s.Substring(1)));
                if (td.name != wanted)
                {
                    var err = AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(td), wanted);
                    s_Log.Add(string.IsNullOrEmpty(err) ? "Renamed " + wanted : "Rename failed: " + err);
                }
            }
        }

        // ------------------------------------------------------------------ typography on the new gold / purple buttons
        private static void TuneTextMaterials()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(PotionPalsArtPipeline.ButtonLightMatPath);
            if (m == null) return;
            var outline = new Color32(0x3A, 0x21, 0x47, 0xFF);
            if (m.GetColor("_OutlineColor") == (Color)outline && Mathf.Approximately(m.GetFloat("_OutlineWidth"), 0.12f)) return;
            m.EnableKeyword("OUTLINE_ON");
            m.SetColor("_OutlineColor", outline);
            m.SetFloat("_OutlineWidth", 0.12f);
            m.SetFloat("_FaceDilate", 0.2f);
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", new Color(0.12f, 0.05f, 0.18f, 0.55f));
            m.SetFloat("_UnderlayOffsetY", -0.8f);
            m.SetFloat("_UnderlaySoftness", 0.15f);
            EditorUtility.SetDirty(m);
            s_Log.Add("Button text material: dark-purple outline + soft underlay (readable on gold / purple)");
        }

        // ------------------------------------------------------------------ atlases (existing 4, exact content)
        public static void SetAtlases()
        {
            SetAtlas("SA_Tiles", Sel.TilePaths().Concat(PA.AtlasTiles).Append(PotionPalsGameFeelBuilder.TileBaseThickPath)); // + the thick tile base
            SetAtlas("SA_UI", PA.AtlasUI);
            SetAtlas("SA_Characters", PA.AtlasCharacters);
            SetAtlas("SA_Props", PA.Decorations);
        }

        private static void SetAtlas(string name, IEnumerable<string> paths)
        {
            var path = PotionPalsArtPipeline.AtlasFolder + "/" + name + ".spriteatlasv2";
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            if (atlas == null) { s_Log.Add("Atlas missing (not created here): " + path); return; }
            var want = paths.Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).Cast<Object>().ToList();
            var have = atlas.GetPackables().ToList();
            var remove = have.Where(o => !want.Contains(o)).ToArray();
            var add = want.Where(o => !have.Contains(o)).ToArray();
            if (remove.Length == 0 && add.Length == 0) return;
            var asset = SpriteAtlasAsset.Load(path);
            if (remove.Length > 0) asset.Remove(remove);
            if (add.Length > 0) asset.Add(add);
            SpriteAtlasAsset.Save(asset, path);
            AssetDatabase.ImportAsset(path);
            s_Log.Add("Atlas " + name + ": +" + add.Length + " / -" + remove.Length + " (now production art only)");
        }
    }
}

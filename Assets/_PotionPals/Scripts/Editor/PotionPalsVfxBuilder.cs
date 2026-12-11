using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Gameplay;
using PotionPals.UI;
using PotionPals.VFX;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using Sel = PotionPals.EditorTools.PotionPalsArtSelection;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Phase 3 Technical Art assets: generated textures (noise, ring, rays), shared materials for the custom shaders,
    /// and 12 hand-authored VFX prefabs built from third-party textures / flipbooks. Idempotent; "Rebuild" overwrites.
    /// </summary>
    public static class PotionPalsVfxBuilder
    {
        public const string TexFolder = PotionPalsPaths.Root + "/VFX/Textures";
        public const string MatUI = PotionPalsPaths.Root + "/Materials/UI";
        public const string MatVFX = PotionPalsPaths.Root + "/Materials/VFX";
        public const string PrefabFolder = PotionPalsPaths.Root + "/Prefabs/VFX";

        public const string NoiseTex = TexFolder + "/T_Noise_FBM.png";
        public const string RingTex = TexFolder + "/T_Ring_Soft.png";
        public const string RaysTex = TexFolder + "/T_Rays.png";
        public const string RuneOuterTex = TexFolder + "/T_Rune_Outer.png";
        public const string RuneInnerTex = TexFolder + "/T_Rune_Inner.png";
        public const string SigilTex = TexFolder + "/T_Rune_Sigils.png";
        public const string ColumnTex = TexFolder + "/T_LightColumn.png";
        public const string LeafTex = TexFolder + "/T_Particle_Leaf.png";
        public const string DropletTex = TexFolder + "/T_Particle_Droplet.png";
        public const string CrystalTex = TexFolder + "/T_Particle_Crystal.png";

        public const string MatDissolve = MatUI + "/MAT_UI_TileDissolve.mat";
        public const string MatGlow = MatUI + "/MAT_UI_AdditiveGlow.mat";
        public const string MatGlowHDR = MatUI + "/MAT_UI_AdditiveGlow_HDR.mat";
        public const string MatTransition = MatUI + "/MAT_UI_MagicTransition.mat";

        private const string Almios = "Assets/ThirdParty/almios-free-vfx-flipbooks-lite-flipbooks/sheets/";
        private const string AlmiosReward = "Assets/ThirdParty/almios-free-reward-flipbooks-lite-flipbooks/sheets/";
        private const string Basics = "Assets/ThirdParty/VFX_2D_Effects_Basics_v1.1/VFX_2D_Effects_Basics/Sheets/";
        public static readonly string[] SheetTextures =
        {
            Almios + "hit_spark_magic.png", Almios + "sparkle_loop_magic.png", Almios + "energy_ball_loop_magic.png", Almios + "smoke_puff_smoke.png",
            AlmiosReward + "star_burst_gold.png", AlmiosReward + "fireworks_gold.png", Basics + "HitSpark_White.png",
        };

        public static readonly string[] Prefabs =
        {
            "VFX_TileSelect", "VFX_TileTrail", "VFX_TileLanding", "VFX_TileUnlock", "VFX_MatchBurst", "VFX_EnergyTransfer",
            "VFX_CauldronBubbles", "VFX_CauldronGlow", "VFX_AmbientMagicDust", "VFX_VictoryBurst", "VFX_DefeatSmoke", "VFX_ScreenTransition", "VFX_ResultConfetti",
            "VFX_ComboSpell", "VFX_ComboPillar", "VFX_IngredientBurst",
        };
        public static string PrefabPath(string name) => PrefabFolder + "/" + name + ".prefab";

        private static readonly List<string> s_Log = new List<string>();
        private static readonly Dictionary<string, Material> s_Mat = new Dictionary<string, Material>();

        [MenuItem("Tools/Potion Pals/VFX/Build VFX Assets (create missing)", priority = 80)]
        public static void BuildMenu() => Debug.Log("[PotionPals] VFX: " + string.Join("\n", BuildAll(false)));
        [MenuItem("Tools/Potion Pals/VFX/Rebuild VFX Prefabs (overwrite)", priority = 81)]
        public static void RebuildMenu() => Debug.Log("[PotionPals] VFX: " + string.Join("\n", BuildAll(true)));

        public static List<string> BuildAll(bool overwritePrefabs)
        {
            s_Log.Clear(); s_Mat.Clear();
            foreach (var f in new[] { TexFolder, MatUI, MatVFX, PrefabFolder }) PotionPalsArtPipeline.EnsureFolder(f);
            GenerateTextures();
            ConfigureSourceTextures();
            UnpackGlowsFromAtlas();
            BuildMaterials();
            BuildPrefabs(overwritePrefabs);
            AssetDatabase.SaveAssets();
            return new List<string>(s_Log);
        }

        // ================================================================== textures (self-made, procedural)
        private static void GenerateTextures()
        {
            WriteTexture(NoiseTex, 256, (u, v) => { float n = Fbm(u, v); return new Color(n, n, n, 1f); }, isNoise: true);
            WriteTexture(RingTex, 256, (u, v) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float a = Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.09f, 2f)) + 0.35f * Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.22f, 2f));
                return new Color(1, 1, 1, Mathf.Clamp01(a));
            });
            WriteTexture(RaysTex, 512, (u, v) =>
            {
                var p = new Vector2(u - 0.5f, v - 0.5f) * 2f;
                float r = p.magnitude, ang = Mathf.Atan2(p.y, p.x);
                float rays = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 7f)), 18f) * 0.85f + Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 7f + 0.22f)), 40f) * 0.4f;
                float fall = Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 4f);
                float core = Mathf.Exp(-r * r * 14f) * 0.6f;
                return new Color(1, 1, 1, Mathf.Clamp01(rays * fall + core));
            }, sprite: true);
            GenerateMagicTextures();
        }

        // ------------------------------------------------------------------ magic circle / ingredient textures (procedural, thin AA lines)
        /// <summary>GLSL-style smoothstep(edge0, edge1, x) (Mathf.SmoothStep is an interpolation, not this).</summary>
        private static float SS(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }
        private static bool s_RegenMagic;
        /// <summary>Rewrites the procedural magic-circle / ingredient textures in place (same files, same GUIDs).</summary>
        public static List<string> RegenerateMagicTextures()
        {
            s_Log.Clear(); s_RegenMagic = true;
            try { GenerateMagicTextures(); } finally { s_RegenMagic = false; }
            return new List<string>(s_Log);
        }
        private static float Line(float d, float w, float aa) => 1f - SS(w * 0.5f, w * 0.5f + aa, Mathf.Abs(d));
        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }
        private static Vector2 Rot(Vector2 p, float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return new Vector2(c * p.x + s * p.y, -s * p.x + c * p.y); }

        /// <summary>One small rune glyph (outline strokes), local coords ~[-1, 1].</summary>
        private static float Glyph(int kind, Vector2 q, float w, float aa)
        {
            switch (kind & 3)
            {
                case 0: return Line(Mathf.Abs(q.x) + Mathf.Abs(q.y) - 0.8f, w, aa);                                    // diamond
                case 1: return Mathf.Max(Line(q.magnitude - 0.75f, w, aa), 1f - SS(0.16f, 0.16f + aa, q.magnitude)); // ring + dot
                case 2:
                {
                    var a = new Vector2(0f, 0.85f); var b = new Vector2(-0.75f, -0.5f); var c = new Vector2(0.75f, -0.5f);
                    float d = Mathf.Min(SegDist(q, a, b), Mathf.Min(SegDist(q, b, c), SegDist(q, c, a)));
                    return Line(d, w, aa);                                                                               // triangle
                }
                default:
                    return Mathf.Max(Line(SegDist(q, new Vector2(0f, -0.85f), new Vector2(0f, 0.85f)), w, aa),          // rune "ᛉ"
                           Mathf.Max(Line(SegDist(q, new Vector2(0f, 0.1f), new Vector2(-0.6f, 0.75f)), w, aa),
                                     Line(SegDist(q, new Vector2(0f, 0.1f), new Vector2(0.6f, 0.75f)), w, aa)));
            }
        }

        private static void GenerateMagicTextures()
        {
            const float aa = 2.2f / 256f; // ~1 px antialias at 512
            // outer rune ring: two thin rings, fine ticks and 12 glyphs between them (open centre)
            WriteTexture(RuneOuterTex, 512, (u, v) =>
            {
                var p = new Vector2(u * 2f - 1f, v * 2f - 1f); float r = p.magnitude, ang = Mathf.Atan2(p.y, p.x);
                float a = Line(r - 0.95f, 0.014f, aa) + 0.85f * Line(r - 0.80f, 0.009f, aa);
                float step = Mathf.PI * 2f / 48f; float k = Mathf.Round(ang / step); bool glyphSlot = ((int)Mathf.Abs(k) % 4) == 2;
                if (!glyphSlot && r > 0.885f && r < 0.925f) a += 0.8f * Line((ang - k * step) * r, 0.006f, aa);
                float gStep = Mathf.PI * 2f / 12f; float gk = Mathf.Round((ang - gStep * 0.5f) / gStep); float gAng = gk * gStep + gStep * 0.5f;
                var c = new Vector2(Mathf.Cos(gAng), Mathf.Sin(gAng)) * 0.875f;
                var q = Rot(p - c, gAng - Mathf.PI * 0.5f) / 0.05f;
                if (q.sqrMagnitude < 2.5f) a += Glyph((int)gk + 12, q, 0.012f / 0.05f, aa / 0.05f);
                a += 0.45f * Line(r - 0.74f, 0.006f, aa) * (Mathf.Repeat(ang * 18f / Mathf.PI, 1f) < 0.55f ? 1f : 0f); // dashed inner trim
                return new Color(1, 1, 1, Mathf.Clamp01(a));
            });
            // inner magic circle: thin ring, hexagram, vertex dots, dashed core ring (centre left open)
            WriteTexture(RuneInnerTex, 512, (u, v) =>
            {
                var p = new Vector2(u * 2f - 1f, v * 2f - 1f); float r = p.magnitude, ang = Mathf.Atan2(p.y, p.x);
                float a = Line(r - 0.92f, 0.012f, aa);
                float d = 9f;
                for (int t = 0; t < 2; t++)
                    for (int i = 0; i < 3; i++)
                    {
                        float a0 = Mathf.PI * 0.5f + t * Mathf.PI / 3f + i * Mathf.PI * 2f / 3f, a1 = a0 + Mathf.PI * 2f / 3f;
                        d = Mathf.Min(d, SegDist(p, new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 0.88f, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 0.88f));
                    }
                a += 0.8f * Line(d, 0.009f, aa);
                for (int i = 0; i < 6; i++)
                {
                    float va = Mathf.PI * 0.5f + i * Mathf.PI / 3f;
                    a += 1f - SS(0.022f, 0.022f + aa, Vector2.Distance(p, new Vector2(Mathf.Cos(va), Mathf.Sin(va)) * 0.88f));
                }
                a += 0.7f * Line(r - 0.44f, 0.008f, aa) * (Mathf.Repeat(ang * 12f / Mathf.PI, 1f) < 0.6f ? 1f : 0f);
                return new Color(1, 1, 1, Mathf.Clamp01(a));
            });
            // floating symbols: 2×2 sheet of thin rune signs
            WriteTexture(SigilTex, 512, (u, v) =>
            {
                int cx = u < 0.5f ? 0 : 1, cy = v < 0.5f ? 0 : 1;
                var q = new Vector2((u * 2f - cx) * 2f - 1f, (v * 2f - cy) * 2f - 1f) / 0.8f;
                int kind = cy * 2 + cx;
                float w = 0.07f, a2 = 3f / 256f / 0.4f;
                float a;
                switch (kind)
                {
                    case 0: a = Mathf.Max(Line(q.magnitude - 0.85f, w, a2), Glyph(2, q * 1.6f, w * 1.6f, a2 * 1.6f)); break;           // triangle in a ring
                    case 1: a = Mathf.Max(Line(Mathf.Abs(q.x) + Mathf.Abs(q.y) - 0.9f, w, a2), Line(q.magnitude - 0.35f, w, a2)); break; // diamond + ring
                    case 2:
                        float m1 = q.magnitude - 0.8f, m2 = Vector2.Distance(q, new Vector2(0.35f, 0.15f)) - 0.68f;                   // crescent
                        a = Line(Mathf.Max(m1, -m2), w, a2); break;
                    default:
                        float st = Mathf.Pow(Mathf.Abs(q.x), 0.6f) + Mathf.Pow(Mathf.Abs(q.y), 0.6f) - 1.05f;                       // 4-point star
                        a = Line(st, w * 1.4f, a2 * 1.5f); break;
                }
                return new Color(1, 1, 1, Mathf.Clamp01(a));
            });
            // soft light column: gaussian across, long smooth fade at both ends (no hard line)
            WriteTexture(ColumnTex, 256, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f;
                float gx = Mathf.Exp(-x * x / 0.09f), gy = SS(0f, 1f, Mathf.Clamp01((1f - Mathf.Abs(y)) / 0.75f));
                return new Color(1, 1, 1, gx * gy);
            });
            // leaf: pointed vesica with a lighter centre vein
            WriteTexture(LeafTex, 128, (u, v) =>
            {
                var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                float d = Mathf.Max(Vector2.Distance(p, new Vector2(-0.62f, 0f)) - 1.0f, Vector2.Distance(p, new Vector2(0.62f, 0f)) - 1.0f);
                float a = 1f - SS(-0.02f, 0.02f, d);
                a *= 1f - SS(0.86f, 0.92f, Mathf.Abs(p.y));
                float vein = Line(p.x, 0.05f, 0.03f) * (Mathf.Abs(p.y) < 0.8f ? 1f : 0f);
                float shade = 0.78f + 0.22f * (0.5f + 0.5f * p.x) + 0.2f * vein;
                return new Color(shade, shade, shade, a);
            });
            // droplet: round bottom, pointed top, small highlight
            WriteTexture(DropletTex, 128, (u, v) =>
            {
                var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                float circle = Vector2.Distance(p, new Vector2(0f, -0.3f)) - 0.55f;
                float t = Mathf.Clamp01((p.y + 0.3f) / 1.15f);
                float cone = Mathf.Abs(p.x) - 0.55f * (1f - t) * Mathf.Sqrt(1f - t * 0.2f);
                float d = p.y > -0.3f ? Mathf.Min(circle, Mathf.Max(cone, p.y - 0.85f)) : circle;
                float a = 1f - SS(-0.03f, 0.03f, d);
                float hl = 1f - SS(0.06f, 0.16f, Vector2.Distance(p, new Vector2(-0.2f, -0.15f)));
                float shade = 0.75f + 0.25f * hl;
                return new Color(shade, shade, shade, a);
            });
            // crystal fragment: elongated diamond, two facets
            WriteTexture(CrystalTex, 128, (u, v) =>
            {
                var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                float d = Mathf.Abs(p.x) / 0.42f + Mathf.Abs(p.y) / 0.95f - 1f;
                float a = 1f - SS(-0.04f, 0.04f, d);
                float shade = p.x < 0f ? 0.72f : 1f;
                shade += 0.25f * (1f - SS(0f, 0.08f, Mathf.Abs(d + 0.08f)));
                return new Color(Mathf.Min(1f, shade), Mathf.Min(1f, shade), Mathf.Min(1f, shade), a);
            });
        }

        private static float Hash(int x, int y, int p)
        {
            x = ((x % p) + p) % p; y = ((y % p) + p) % p;
            uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u;
            return (h & 0xFFFF) / 65535f;
        }

        private static float ValueNoise(float x, float y, int period)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(xi, yi, period), b = Hash(xi + 1, yi, period), c = Hash(xi, yi + 1, period), d = Hash(xi + 1, yi + 1, period);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Tileable 4-octave fBm (each octave's lattice period divides the texture).</summary>
        private static float Fbm(float u, float v)
        {
            float sum = 0, amp = 0.5f, norm = 0; int period = 6;
            for (int o = 0; o < 4; o++) { sum += ValueNoise(u * period, v * period, period) * amp; norm += amp; amp *= 0.5f; period *= 2; }
            return sum / norm;
        }

        private static void WriteTexture(string path, int size, System.Func<float, float, Color> f, bool isNoise = false, bool sprite = false)
        {
            bool magic = path == RuneOuterTex || path == RuneInnerTex || path == SigilTex || path == ColumnTex || path == LeafTex || path == DropletTex || path == CrystalTex;
            if (!File.Exists(Path.GetFullPath(path)) || (magic && s_RegenMagic))
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = f(x / (float)size, y / (float)size);
                tex.SetPixels(px);
                File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                s_Log.Add("Generated " + path);
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            bool dirty = false;
            void Set<T>(T cur, T val, System.Action<T> a) { if (!EqualityComparer<T>.Default.Equals(cur, val)) { a(val); dirty = true; } }
            Set(imp.textureType, sprite ? TextureImporterType.Sprite : TextureImporterType.Default, v => imp.textureType = v);
            Set(imp.sRGBTexture, !isNoise, v => imp.sRGBTexture = v);
            Set(imp.wrapMode, isNoise ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, v => imp.wrapMode = v);
            Set(imp.alphaIsTransparency, !isNoise, v => imp.alphaIsTransparency = v);
            Set(imp.mipmapEnabled, !sprite, v => imp.mipmapEnabled = v);
            Set(imp.alphaSource, isNoise ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput, v => imp.alphaSource = v);
            var ps = imp.GetPlatformTextureSettings("Android");
            var fmt = isNoise ? TextureImporterFormat.R8 : TextureImporterFormat.ASTC_6x6;
            if (!ps.overridden || ps.format != fmt) { ps.overridden = true; ps.format = fmt; ps.maxTextureSize = size; imp.SetPlatformTextureSettings(ps); dirty = true; }
            if (dirty) imp.SaveAndReimport();
        }

        /// <summary>Flipbook sheets for particles: Default texture, mipmaps (particles shrink), Clamp, ASTC 6×6 on Android.</summary>
        private static void ConfigureSourceTextures()
        {
            foreach (var p in SheetTextures)
            {
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) { s_Log.Add("Missing sheet " + p); continue; }
                bool dirty = imp.textureType != TextureImporterType.Default || !imp.mipmapEnabled || imp.wrapMode != TextureWrapMode.Clamp || imp.maxTextureSize != 1024 || !imp.alphaIsTransparency;
                imp.textureType = TextureImporterType.Default; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Clamp;
                imp.maxTextureSize = 1024; imp.alphaIsTransparency = true;
                var ps = imp.GetPlatformTextureSettings("Android");
                if (!ps.overridden || ps.format != TextureImporterFormat.ASTC_6x6) { ps.overridden = true; ps.format = TextureImporterFormat.ASTC_6x6; ps.maxTextureSize = 1024; imp.SetPlatformTextureSettings(ps); dirty = true; }
                if (dirty) { imp.SaveAndReimport(); s_Log.Add("Import sheet " + Path.GetFileName(p)); }
            }
            // glow / sparkle sprites are shared by UI and particle materials → own compressed textures (not atlas sources)
            foreach (var p in Sel.Glows)
            {
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) continue;
                var ps = imp.GetPlatformTextureSettings("Android");
                if (imp.textureCompression == TextureImporterCompression.CompressedHQ && ps.overridden && ps.format == TextureImporterFormat.ASTC_6x6) continue;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                ps.overridden = true; ps.format = TextureImporterFormat.ASTC_6x6; ps.maxTextureSize = 256;
                imp.SetPlatformTextureSettings(ps);
                imp.SaveAndReimport();
                s_Log.Add("Glow texture compressed: " + Path.GetFileName(p));
            }
        }

        /// <summary>Glows are referenced by particle materials too; packing them would ship them twice (atlas + raw).</summary>
        private static void UnpackGlowsFromAtlas()
        {
            var path = PotionPalsArtPipeline.AtlasFolder + "/SA_Props.spriteatlasv2";
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            if (atlas == null) return;
            var glows = Sel.Glows.Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).Cast<Object>().ToArray();
            var packed = new HashSet<Object>(atlas.GetPackables());
            var remove = glows.Where(packed.Contains).ToArray();
            if (remove.Length == 0) return;
            var asset = SpriteAtlasAsset.Load(path);
            asset.Remove(remove);
            SpriteAtlasAsset.Save(asset, path);
            AssetDatabase.ImportAsset(path);
            s_Log.Add("SA_Props: removed " + remove.Length + " glow sprites (now standalone, compressed)");
        }

        // ================================================================== materials
        private static void BuildMaterials()
        {
            var noise = AssetDatabase.LoadAssetAtPath<Texture2D>(NoiseTex);
            Mat(MatDissolve, "PotionPals/UI/TileDissolve", m => { m.SetTexture("_NoiseTex", noise); m.SetFloat("_NoiseScale", 0.8f); });
            Mat(MatGlow, "PotionPals/UI/AdditiveGlow", m => m.SetFloat("_Intensity", 1f));
            Mat(MatGlowHDR, "PotionPals/UI/AdditiveGlow", m => m.SetFloat("_Intensity", 2.2f));
            Mat(MatTransition, "PotionPals/UI/MagicTransition", m => m.SetTexture("_NoiseTex", noise));

            Texture2D T(string p) => AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            ParticleMat("Soft", T(PA.Glow), true, 2.0f);
            ParticleMat("Dust", T(PA.Glow), true, 1.3f);
            ParticleMat("Star", T(PA.Star), true, 2.2f);
            ParticleMat("Ring", T(PA.Ring), true, 1.8f);
            ParticleMat("Trail", T(PA.Glow), true, 1.8f);
            ParticleMat("Swoosh", T(PA.Trail), true, 1.6f);
            ParticleMat("Confetti", T(PA.Confetti), false, 1.15f);
            ParticleMat("HitSpark", T(Basics + "HitSpark_White.png"), true, 2.2f);
            ParticleMat("MagicRing", T(Almios + "hit_spark_magic.png"), false, 1.35f);
            ParticleMat("Sparkle", T(Almios + "sparkle_loop_magic.png"), false, 1.45f);
            ParticleMat("Energy", T(Almios + "energy_ball_loop_magic.png"), false, 1.6f);
            ParticleMat("StarBurst", T(AlmiosReward + "star_burst_gold.png"), false, 1.45f);
            ParticleMat("Fireworks", T(AlmiosReward + "fireworks_gold.png"), false, 1.6f);
            ParticleMat("Smoke", T(PA.Smoke), false, 1.0f);
            ParticleMat("Rays", T(RaysTex), true, 1.1f);
            ParticleMat("RuneOuter", T(RuneOuterTex), true, 1.15f);
            ParticleMat("RuneInner", T(RuneInnerTex), true, 1.1f);
            ParticleMat("Sigil", T(SigilTex), true, 1.2f);
            ParticleMat("Column", T(ColumnTex), true, 0.9f);
            ParticleMat("Leaf", T(LeafTex), false, 1.0f);
            ParticleMat("Droplet", T(DropletTex), false, 1.05f);
            ParticleMat("Crystal", T(CrystalTex), false, 1.1f);
        }

        private static Material Mat(string path, string shaderName, System.Action<Material> setup)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find(shaderName);
            if (shader == null) { s_Log.Add("Shader missing: " + shaderName); return null; }
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); s_Log.Add("Material " + path); }
            m.shader = shader;
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void ParticleMat(string key, Texture2D tex, bool additive, float intensity)
        {
            var m = Mat(MatVFX + "/MAT_VFX_" + key + ".mat", "PotionPals/VFX/Particle", mm =>
            {
                mm.SetTexture("_MainTex", tex);
                mm.SetFloat("_Intensity", intensity);
                mm.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mm.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            });
            s_Mat[key] = m;
        }

        // ================================================================== prefabs
        private static void BuildPrefabs(bool overwrite)
        {
            Save("VFX_TileSelect", overwrite, () =>
            {
                var root = Root("VFX_TileSelect", 0.6f, out var fx);
                var ring = Sys(root, "Ring", "Ring", 20, life: 0.3f, size: 250f, count: 1);
                SizeCurve(ring, 0.45f, 1.05f); Fade(ring, 0.9f);
                var sparks = Sys(root, "Sparks", "Star", 21, life: 0.38f, size: 26f, sizeRange: 0.5f, speed: 340f, speedRange: 0.4f, count: 8);
                Circle(sparks, 46f); SizeCurve(sparks, 1f, 0f); RandomRotation(sparks);
                Tint(fx, ring, sparks);
                return root;
            });

            Save("VFX_TileTrail", overwrite, () =>
            {
                var root = Root("VFX_TileTrail", 0f, out var fx);
                var dust = Sys(root, "Dust", "Soft", 0, life: 0.38f, size: 40f, sizeRange: 0.35f, speed: 18f, loop: true, rate: 75f, world: true);
                SizeCurve(dust, 1f, 0f); Fade(dust, 0.85f);
                var stars = Sys(root, "Stars", "Star", 1, life: 0.5f, size: 24f, sizeRange: 0.5f, speed: 60f, speedRange: 0.6f, loop: true, rate: 24f, world: true);
                Circle(stars, 30f); SizeCurve(stars, 1f, 0f); RandomRotation(stars); Spin(stars, 240f);
                var swoosh = Sys(root, "Swoosh", "Swoosh", 1, life: 0.3f, size: 90f, sizeRange: 0.3f, speed: 0f, loop: true, rate: 9f, world: true);
                RandomRotation(swoosh); Fade(swoosh, 0.8f); SizeCurve(swoosh, 0.6f, 1.1f);
                var trail = root.AddComponent<TrailRenderer>();
                trail.time = 0.22f; trail.minVertexDistance = 0.008f; trail.sharedMaterial = s_Mat["Trail"];
                trail.widthCurve = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(1, 0f));
                trail.textureMode = LineTextureMode.Stretch; trail.alignment = LineAlignment.View; trail.numCapVertices = 4;
                trail.sortingLayerName = "UIEffects"; trail.sortingOrder = 0; trail.emitting = false;
                Tint(fx, dust, stars, swoosh);
                SetFx(fx, "trail", trail); SetFxFloat(fx, "trailWidthPx", 52f);
                return root;
            });

            Save("VFX_TileLanding", overwrite, () =>
            {
                var root = Root("VFX_TileLanding", 0.7f, out var fx);
                var ring = Sys(root, "MagicRing", "MagicRing", 22, life: 0.5f, size: 230f, count: 1);
                Sheet(ring, 1f);
                var halo = Sys(root, "Halo", "Ring", 21, life: 0.24f, size: 190f, count: 1);
                SizeCurve(halo, 0.55f, 1.1f); Fade(halo, 0.7f);
                var sparks = Sys(root, "Sparks", "Star", 23, life: 0.32f, size: 20f, sizeRange: 0.5f, speed: 220f, speedRange: 0.4f, count: 6);
                Circle(sparks, 30f); SizeCurve(sparks, 1f, 0f); RandomRotation(sparks);
                Tint(fx, halo, sparks);
                return root;
            });

            Save("VFX_TileUnlock", overwrite, () =>
            {
                var root = Root("VFX_TileUnlock", 0.8f, out var fx);
                var sparkle = Sys(root, "Sparkle", "Sparkle", 6, life: 0.65f, size: 210f, count: 1);
                Sheet(sparkle, 1f);
                var glow = Sys(root, "Glow", "Soft", 5, life: 0.35f, size: 240f, count: 1);
                SizeCurve(glow, 0.6f, 1.1f); Fade(glow, 0.45f);
                Tint(fx, glow);
                return root;
            });

            Save("VFX_MatchBurst", overwrite, () =>
            {
                var root = Root("VFX_MatchBurst", 1.3f, out var fx);
                var flash = Sys(root, "Flash", "Soft", 26, life: 0.16f, size: 210f, count: 1);
                SizeCurve(flash, 0.3f, 1.1f); Fade(flash, 0.7f);
                var glow = Sys(root, "Glow", "Soft", 20, life: 0.5f, size: 400f, count: 1);
                SizeCurve(glow, 0.6f, 1.2f); Fade(glow, 0.42f);
                var ring = Sys(root, "Ring", "Ring", 24, life: 0.42f, size: 470f, count: 1);
                SizeCurve(ring, 0.12f, 1f, easeOut: true); Fade(ring, 0.75f);
                var spark = Sys(root, "HitSpark", "HitSpark", 25, life: 0.36f, size: 400f, count: 1);
                Sheet(spark, 1f); RandomRotation(spark);
                var stars = Sys(root, "Sparks", "Star", 27, life: 0.6f, lifeRange: 0.35f, size: 40f, sizeRange: 0.55f, speed: 720f, speedRange: 0.45f, count: 16);
                Circle(stars, 24f); SizeCurve(stars, 1f, 0f); RandomRotation(stars); Spin(stars, 300f); Drag(stars, 0.12f);
                var dust = Sys(root, "Dust", "Dust", 23, life: 0.9f, lifeRange: 0.4f, size: 14f, sizeRange: 0.6f, speed: 180f, speedRange: 0.7f, count: 28);
                Circle(dust, 40f); Fade(dust, 1f); Drag(dust, 0.05f); Noise(dust, 60f, 0.8f);
                SetColor(dust, new Color(1f, 0.9f, 1f, 1f));
                Tint(fx, glow, ring, spark, stars);
                return root;
            });

            Save("VFX_EnergyTransfer", overwrite, () =>
            {
                var root = Root("VFX_EnergyTransfer", 0f, out var fx);
                var core = Sys(root, "Core", "Soft", 30, life: 0.14f, size: 120f, loop: true, rate: 40f);
                Fade(core, 0.8f);
                var swirl = Sys(root, "Swirl", "Energy", 31, life: 1.5f, size: 140f, loop: true, rate: 0.67f, max: 1, count: 1);
                Sheet(swirl, 1f);
                var trail = Sys(root, "TrailDust", "Soft", 29, life: 0.35f, size: 46f, sizeRange: 0.3f, speed: 10f, loop: true, rate: 90f, world: true);
                SizeCurve(trail, 1f, 0f); Fade(trail, 0.9f);
                var stars = Sys(root, "TrailStars", "Star", 32, life: 0.5f, size: 26f, sizeRange: 0.5f, speed: 70f, speedRange: 0.6f, loop: true, rate: 30f, world: true);
                Circle(stars, 26f); SizeCurve(stars, 1f, 0f); RandomRotation(stars);
                var swirlTrail = Sys(root, "Swoosh", "Swoosh", 31, life: 0.32f, size: 100f, sizeRange: 0.3f, speed: 0f, loop: true, rate: 12f, world: true);
                RandomRotation(swirlTrail); Fade(swirlTrail, 0.8f);
                var tr = root.AddComponent<TrailRenderer>();
                tr.time = 0.25f; tr.minVertexDistance = 0.008f; tr.sharedMaterial = s_Mat["Trail"];
                tr.widthCurve = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(1, 0f));
                tr.textureMode = LineTextureMode.Stretch; tr.alignment = LineAlignment.View; tr.numCapVertices = 4;
                tr.sortingLayerName = "UIEffects"; tr.sortingOrder = 28; tr.emitting = false;
                Tint(fx, core, trail, stars, swirlTrail);
                SetFx(fx, "trail", tr); SetFxFloat(fx, "trailWidthPx", 44f);
                return root;
            });

            Save("VFX_CauldronBubbles", overwrite, () =>
            {
                var root = Root("VFX_CauldronBubbles", 0f, out var fx);
                var ps = root.GetComponent<ParticleSystem>();
                Configure(ps, "Soft", 6, life: 1.2f, lifeRange: 0.35f, size: 26f, sizeRange: 0.55f, speed: 0f, loop: true, rate: 3f);
                ps.GetComponent<ParticleSystemRenderer>().enabled = true;
                var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(120f, 6f, 1f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-12f, 12f); vel.y = new ParticleSystem.MinMaxCurve(70f, 150f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var sol = ps.sizeOverLifetime; sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.75f, 1.1f), new Keyframe(1f, 0f)));
                Fade(ps, 0.9f);
                Noise(ps, 25f, 1.2f);
                var main = ps.main; main.playOnAwake = true;
                Tint(fx, ps);
                return root;
            });

            Save("VFX_CauldronGlow", overwrite, () =>
            {
                var go = new GameObject("VFX_CauldronGlow", typeof(RectTransform)) { layer = 5 };
                ((RectTransform)go.transform).sizeDelta = new Vector2(560, 560);
                var img = go.AddComponent<Image>();
                img.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PA.Glow);
                img.material = AssetDatabase.LoadAssetAtPath<Material>(MatGlowHDR);
                img.color = new Color(0.46f, 0.85f, 0.71f, 0.35f);
                img.raycastTarget = false;
                return go;
            });

            Save("VFX_AmbientMagicDust", overwrite, () =>
            {
                var root = Root("VFX_AmbientMagicDust", 0f, out var fx);
                var ps = root.GetComponent<ParticleSystem>();
                Configure(ps, "Dust", -5, life: 8f, lifeRange: 0.3f, size: 12f, sizeRange: 0.6f, speed: 0f, loop: true, rate: 7f, sortingLayer: "UI");
                ps.GetComponent<ParticleSystemRenderer>().enabled = true;
                var main = ps.main; main.prewarm = true; main.playOnAwake = true; main.maxParticles = 90;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.5f, 0.9f), new Color(0.86f, 0.76f, 1f, 0.9f));
                var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(1100f, 2200f, 1f);
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-8f, 8f); vel.y = new ParticleSystem.MinMaxCurve(12f, 38f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                Noise(ps, 18f, 0.25f);
                var col = ps.colorOverLifetime; col.enabled = true;
                col.color = Gradient(new[] { (0f, 0f), (0.2f, 1f), (0.75f, 0.8f), (1f, 0f) });
                var sol = ps.sizeOverLifetime; sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.5f, 1f), new Keyframe(1, 0.6f)));
                return root;
            });

            Save("VFX_VictoryBurst", overwrite, () =>
            {
                var root = Root("VFX_VictoryBurst", 2.4f, out var fx);
                var burst = Sys(root, "StarBurst", "StarBurst", 42, life: 0.9f, size: 640f, count: 1);
                Sheet(burst, 1f);
                var fw = Sys(root, "Fireworks", "Fireworks", 41, life: 1.1f, size: 380f, sizeRange: 0.3f, count: 3);
                Sheet(fw, 1f); Circle(fw, 300f);
                var m = fw.main; m.startDelay = new ParticleSystem.MinMaxCurve(0.08f, 0.4f); m.startSpeed = 0f;
                var rays = Sys(root, "Ring", "Ring", 40, life: 0.55f, size: 820f, count: 1);
                SizeCurve(rays, 0.1f, 1f, easeOut: true); Fade(rays, 0.6f);
                var glow = Sys(root, "Glow", "Soft", 39, life: 0.8f, size: 580f, count: 1);
                SizeCurve(glow, 0.5f, 1.2f); Fade(glow, 0.5f);
                // no multicoloured confetti here: it drifted over the victory screen as coloured dots (gold burst + fireworks only)
                Tint(fx, rays, glow);
                return root;
            });

            Save("VFX_DefeatSmoke", overwrite, () =>
            {
                var root = Root("VFX_DefeatSmoke", 2f, out var fx);
                var puffs = Sys(root, "Puffs", "Smoke", 25, life: 1.3f, lifeRange: 0.25f, size: 240f, sizeRange: 0.3f, speed: 0f, count: 6);
                Fade(puffs, 0.78f);
                RandomRotation(puffs); Spin(puffs, 25f); SizeCurve(puffs, 0.7f, 1.25f);
                var sh = puffs.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(900f, 40f, 1f);
                var vel = puffs.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-20f, 20f); vel.y = new ParticleSystem.MinMaxCurve(40f, 90f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                var m = puffs.main; m.startDelay = new ParticleSystem.MinMaxCurve(0f, 0.25f);
                var dust = Sys(root, "Ash", "Dust", 24, life: 1.2f, lifeRange: 0.4f, size: 12f, sizeRange: 0.5f, speed: 120f, speedRange: 0.6f, count: 20);
                var dsh = dust.shape; dsh.enabled = true; dsh.shapeType = ParticleSystemShapeType.Box; dsh.scale = new Vector3(900f, 40f, 1f);
                Fade(dust, 0.8f); SetColor(dust, new Color(0.7f, 0.66f, 0.8f, 1f));
                Tint(fx, puffs);
                return root;
            });

            Save("VFX_ResultConfetti", overwrite, () =>
            {
                var root = Root("VFX_ResultConfetti", 0f, out var fx);
                var conf = Sys(root, "Confetti", "Confetti", 10, life: 3.2f, lifeRange: 0.25f, size: 34f, sizeRange: 0.5f, speed: 0f, loop: false, rate: 34f);
                var m = conf.main; m.duration = 2.6f;
                m.startColor = FestiveColors();
                var sh = conf.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(1150f, 10f, 1f);
                var vel = conf.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-60f, 60f); vel.y = new ParticleSystem.MinMaxCurve(-520f, -330f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                RandomRotation(conf); Spin(conf, 360f); Noise(conf, 40f, 0.6f);
                var stars = Sys(root, "Stars", "Star", 11, life: 2.6f, lifeRange: 0.3f, size: 30f, sizeRange: 0.5f, speed: 0f, loop: false, rate: 10f);
                var sm = stars.main; sm.duration = 2.6f; sm.startColor = new Color(1f, 0.85f, 0.5f);
                var ssh = stars.shape; ssh.enabled = true; ssh.shapeType = ParticleSystemShapeType.Box; ssh.scale = new Vector3(1150f, 10f, 1f);
                var sv = stars.velocityOverLifetime; sv.enabled = true; sv.space = ParticleSystemSimulationSpace.Local;
                sv.x = new ParticleSystem.MinMaxCurve(-30f, 30f); sv.y = new ParticleSystem.MinMaxCurve(-380f, -240f); sv.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                Spin(stars, 180f); Fade(stars, 1f);
                foreach (var r in root.GetComponentsInChildren<ParticleSystemRenderer>()) r.sortingLayerName = "Overlay";
                var rootMain = root.GetComponent<ParticleSystem>().main; rootMain.playOnAwake = false;
                return root;
            });

            // combo spell: ONE layered prefab, each tier switches on its own layers (ComboProfile.layers) — thin rune circles turning
            // in opposite directions, floating symbols, orbiting stars, soft glow (low alpha, no white core), shockwaves, orb, star
            // burst, soft rays, swirl, dust. Sizes at spell scale 1 (MAGICAL ×1.3 ≈ 280 px: fits between the tray and the board); authored for 0.85 s, time-scaled per tier.
            Save("VFX_ComboSpell", overwrite, () =>
            {
                var root = Root("VFX_ComboSpell", 1.4f, out var fx);
                var L = new List<(ComboLayers, ParticleSystem, ComboSpellVfx.ColorRole, float, float, bool)>();
                var glow = Sys(root, "Glow", "Soft", 30, life: 0.7f, size: 240f, count: 1, max: 1);
                SizeCurve(glow, 0.5f, 1.1f); FadeInOut(glow, 0.15f, 0.55f);
                L.Add((ComboLayers.Glow, glow, ComboSpellVfx.ColorRole.Primary, 0.3f, 0f, false));
                var rays = Sys(root, "Rays", "Rays", 31, life: 0.6f, size: 250f, count: 1, max: 1);
                SizeCurve(rays, 0.5f, 1.05f, easeOut: true); FadeInOut(rays, 0.2f, 0.5f); RandomRotation(rays); SpinConst(rays, 25f);
                L.Add((ComboLayers.Rays, rays, ComboSpellVfx.ColorRole.Secondary, 0.3f, 0f, false));
                var inner = Sys(root, "InnerRune", "RuneInner", 33, life: 0.8f, size: 150f, count: 1, max: 1);
                SizeCurve(inner, 0.7f, 1f, easeOut: true); FadeInOut(inner, 0.12f, 0.7f); RandomRotation(inner); SpinConst(inner, -95f);
                L.Add((ComboLayers.InnerRune, inner, ComboSpellVfx.ColorRole.Primary, 0.9f, 0f, false));
                var outer = Sys(root, "OuterRune", "RuneOuter", 34, life: 0.85f, size: 215f, count: 1, max: 1);
                SizeCurve(outer, 0.82f, 1.02f, easeOut: true); FadeInOut(outer, 0.12f, 0.7f); RandomRotation(outer); SpinConst(outer, 55f);
                L.Add((ComboLayers.OuterRune, outer, ComboSpellVfx.ColorRole.Secondary, 0.9f, 0f, false));
                var symbols = Sys(root, "Symbols", "Sigil", 35, life: 0.75f, size: 24f, sizeRange: 0.25f, speed: 18f, count: 6, max: 8);
                Ring(symbols, 90f); FadeInOut(symbols, 0.2f, 0.6f); Sheet2x2(symbols);
                L.Add((ComboLayers.Symbols, symbols, ComboSpellVfx.ColorRole.Secondary, 0.95f, 0f, false));
                var orbit = Sys(root, "OrbitStars", "Star", 36, life: 0.8f, size: 18f, sizeRange: 0.4f, count: 8, max: 10);
                Ring(orbit, 102f); Orbit(orbit, 2.4f, 2.4f); FadeInOut(orbit, 0.15f, 0.65f); RandomRotation(orbit);
                L.Add((ComboLayers.OrbitStars, orbit, ComboSpellVfx.ColorRole.Highlight, 1f, 0f, true));
                var wave = Sys(root, "Shockwave", "Ring", 37, life: 0.45f, size: 240f, count: 1, max: 1);
                SizeCurve(wave, 0.2f, 1f, easeOut: true); Fade(wave, 1f);
                L.Add((ComboLayers.Shockwave, wave, ComboSpellVfx.ColorRole.Accent, 0.5f, 0f, false));
                var wave2 = Sys(root, "Shockwave2", "Ring", 37, life: 0.5f, size: 290f, count: 1, max: 1);
                SizeCurve(wave2, 0.2f, 1f, easeOut: true); Fade(wave2, 1f); var w2 = wave2.main; w2.startDelay = 0.12f;
                L.Add((ComboLayers.Shockwave2, wave2, ComboSpellVfx.ColorRole.Primary, 0.4f, 0f, false));
                var orb = Sys(root, "Orb", "Soft", 38, life: 0.6f, size: 70f, count: 1, max: 1);
                SizeCurve(orb, 0.4f, 0.9f); FadeInOut(orb, 0.15f, 0.5f);
                L.Add((ComboLayers.Orb, orb, ComboSpellVfx.ColorRole.Highlight, 0.45f, 0f, false));
                var orbSwirl = Sys(root, "OrbSwirl", "Energy", 38, life: 0.6f, size: 78f, count: 1, max: 1);
                Sheet(orbSwirl, 1f); FadeInOut(orbSwirl, 0.1f, 0.6f);
                L.Add((ComboLayers.Orb, orbSwirl, ComboSpellVfx.ColorRole.Fixed, 0.6f, 0f, false));
                var burst = Sys(root, "StarBurst", "Star", 39, life: 0.6f, lifeRange: 0.3f, size: 20f, sizeRange: 0.5f, speed: 250f, speedRange: 0.5f, count: 12, max: 40);
                Circle(burst, 20f); Drag(burst, 0.12f); SizeCurve(burst, 1f, 0f); RandomRotation(burst); Spin(burst, 240f);
                L.Add((ComboLayers.StarBurst, burst, ComboSpellVfx.ColorRole.Accent, 1f, 0.6f, true));
                var sparkles = Sys(root, "Sparkles", "Star", 39, life: 0.35f, lifeRange: 0.3f, size: 18f, sizeRange: 0.5f, speed: 170f, speedRange: 0.5f, count: 5, max: 20);
                Circle(sparkles, 16f); Drag(sparkles, 0.1f); SizeCurve(sparkles, 1f, 0f); RandomRotation(sparkles);
                L.Add((ComboLayers.Sparkles, sparkles, ComboSpellVfx.ColorRole.Accent, 1f, 1f, true));
                var rising = Sys(root, "RisingSparks", "Soft", 40, life: 0.8f, lifeRange: 0.35f, size: 12f, sizeRange: 0.5f, count: 8, max: 30);
                Circle(rising, 90f); Velocity(rising, new Vector2(-15f, 15f), new Vector2(60f, 170f)); Noise(rising, 20f, 0.8f); FadeInOut(rising, 0.15f, 0.6f);
                L.Add((ComboLayers.RisingSparks, rising, ComboSpellVfx.ColorRole.Secondary, 0.9f, 0.5f, false));
                var swirl = Sys(root, "Swirl", "Swoosh", 32, life: 0.6f, size: 76f, sizeRange: 0.3f, count: 5, max: 6);
                Ring(swirl, 50f); Orbit(swirl, 5f, 5f); RandomRotation(swirl); FadeInOut(swirl, 0.15f, 0.55f);
                L.Add((ComboLayers.Swirl, swirl, ComboSpellVfx.ColorRole.Primary, 0.55f, 0f, false));
                var dust = Sys(root, "Dust", "Dust", 41, life: 0.85f, lifeRange: 0.3f, size: 8f, sizeRange: 0.6f, speed: 20f, speedRange: 0.8f, count: 26, max: 30);
                Circle(dust, 120f); Noise(dust, 25f, 0.8f); FadeInOut(dust, 0.2f, 0.6f);
                L.Add((ComboLayers.Dust, dust, ComboSpellVfx.ColorRole.Highlight, 0.8f, 0f, false));
                SetSpellLayers(root, L, 0.85f);
                return root;
            });

            // MAGICAL! only: a soft golden column of light (gaussian across, long fade at both ends — no hard line), golden stars
            // rising along it and a faint base glow. ~440 px tall around the spell anchor, clipped to the gameplay VFX area.
            Save("VFX_ComboPillar", overwrite, () =>
            {
                var root = Root("VFX_ComboPillar", 1.4f, out var fx);
                var L = new List<(ComboLayers, ParticleSystem, ComboSpellVfx.ColorRole, float, float, bool)>();
                ParticleSystem Column(string name, int order, float w, float h)
                {
                    var b = Sys(root, name, "Column", order, life: 0.85f, size: 1f, count: 1, max: 1);
                    var m = b.main; m.startSize3D = true; m.startSizeX = w; m.startSizeY = h; m.startSizeZ = 1f;
                    var sol = b.sizeOverLifetime; sol.enabled = true; sol.separateAxes = true;
                    sol.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.35f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0.55f)));
                    sol.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.25f, 1f), new Keyframe(1f, 1f)));
                    sol.z = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 1f));
                    FadeInOut(b, 0.15f, 0.55f);
                    return b;
                }
                L.Add((ComboLayers.Rays, Column("Column", 29, 120f, 440f), ComboSpellVfx.ColorRole.Secondary, 0.42f, 0f, false));
                L.Add((ComboLayers.Rays, Column("Core", 29, 40f, 380f), ComboSpellVfx.ColorRole.Highlight, 0.28f, 0f, false));
                var baseGlow = Sys(root, "BaseGlow", "Soft", 28, life: 0.7f, size: 170f, count: 1, max: 1);
                SizeCurve(baseGlow, 0.6f, 1.1f); FadeInOut(baseGlow, 0.15f, 0.5f);
                L.Add((ComboLayers.Glow, baseGlow, ComboSpellVfx.ColorRole.Secondary, 0.22f, 0f, false));
                var stars = Sys(root, "RisingStars", "Star", 30, life: 0.8f, lifeRange: 0.3f, size: 16f, sizeRange: 0.5f, count: 10, max: 14);
                var ss = stars.shape; ss.enabled = true; ss.shapeType = ParticleSystemShapeType.Box; ss.scale = new Vector3(90f, 10f, 1f); ss.position = new Vector3(0f, -130f, 0f);
                Velocity(stars, new Vector2(-12f, 12f), new Vector2(200f, 380f)); FadeInOut(stars, 0.15f, 0.6f); SizeCurve(stars, 1f, 0.3f); RandomRotation(stars);
                var sm = stars.main; sm.startDelay = new ParticleSystem.MinMaxCurve(0f, 0.25f);
                L.Add((ComboLayers.StarBurst, stars, ComboSpellVfx.ColorRole.Secondary, 1f, 0f, true));
                SetSpellLayers(root, L, 0.85f);
                return root;
            });

            // what a matched ingredient bursts into — separate from the ceramic shards; one prefab, IngredientBurstVfx keeps the
            // layers of the tile's style (TileDefinition.burstStyle). Small, short (≤ 0.8 s), sized for a tray tile.
            Save("VFX_IngredientBurst", overwrite, () =>
            {
                var root = Root("VFX_IngredientBurst", 1f, out var fx);
                var L = new List<(IngredientFx, ParticleSystem, bool, float, int)>();
                const IngredientFx All = (IngredientFx)~0;
                var glow = Sys(root, "Glow", "Soft", 26, life: 0.3f, size: 160f, count: 1, max: 1);
                SizeCurve(glow, 0.5f, 1.1f); Fade(glow, 1f);
                L.Add((All, glow, false, 0.3f, 1));
                var sparks = Sys(root, "Sparks", "Star", 27, life: 0.45f, lifeRange: 0.3f, size: 18f, sizeRange: 0.5f, speed: 220f, speedRange: 0.5f, count: 6, max: 16);
                Circle(sparks, 20f); Drag(sparks, 0.1f); SizeCurve(sparks, 1f, 0f); RandomRotation(sparks);
                L.Add((IngredientFx.Sparks | IngredientFx.Embers | IngredientFx.Leaves | IngredientFx.Crystals | IngredientFx.Droplets | IngredientFx.Dust, sparks, true, 1f, 5));
                var embers = Sys(root, "Embers", "Soft", 27, life: 0.7f, lifeRange: 0.35f, size: 14f, sizeRange: 0.5f, speed: 60f, speedRange: 0.6f, count: 8, max: 16);
                Circle(embers, 30f); Velocity(embers, new Vector2(-20f, 20f), new Vector2(120f, 260f)); Noise(embers, 30f, 1f); FadeInOut(embers, 0.1f, 0.6f); SizeCurve(embers, 1f, 0.3f);
                L.Add((IngredientFx.Embers, embers, false, 1f, 8));
                var crystals = Sys(root, "Crystals", "Crystal", 27, life: 0.6f, lifeRange: 0.3f, size: 24f, sizeRange: 0.5f, speed: 260f, speedRange: 0.5f, count: 7, max: 14);
                Circle(crystals, 20f); Fall(crystals, -520f); RandomRotation(crystals); Spin(crystals, 420f); FadeInOut(crystals, 0.05f, 0.65f);
                L.Add((IngredientFx.Crystals, crystals, false, 1f, 7));
                var leaves = Sys(root, "Leaves", "Leaf", 27, life: 0.8f, lifeRange: 0.3f, size: 26f, sizeRange: 0.4f, speed: 180f, speedRange: 0.5f, count: 5, max: 10);
                Circle(leaves, 20f); Fall(leaves, -260f); RandomRotation(leaves); Spin(leaves, 300f); FadeInOut(leaves, 0.05f, 0.6f);
                L.Add((IngredientFx.Leaves, leaves, false, 1f, 5));
                var drops = Sys(root, "Droplets", "Droplet", 27, life: 0.55f, lifeRange: 0.3f, size: 18f, sizeRange: 0.5f, speed: 260f, speedRange: 0.5f, count: 8, max: 14);
                Circle(drops, 20f); Fall(drops, -700f); FadeInOut(drops, 0.05f, 0.6f);
                L.Add((IngredientFx.Droplets, drops, false, 1f, 8));
                var stars = Sys(root, "Stars", "Star", 28, life: 0.6f, lifeRange: 0.3f, size: 26f, sizeRange: 0.5f, speed: 240f, speedRange: 0.5f, count: 7, max: 14);
                Circle(stars, 20f); Drag(stars, 0.1f); Spin(stars, 200f); SizeCurve(stars, 1f, 0.2f); RandomRotation(stars);
                L.Add((IngredientFx.Stars, stars, false, 1f, 7));
                var dust = Sys(root, "Dust", "Dust", 26, life: 0.8f, lifeRange: 0.3f, size: 12f, sizeRange: 0.6f, speed: 50f, speedRange: 0.7f, count: 14, max: 24);
                Circle(dust, 40f); Noise(dust, 30f, 0.9f); FadeInOut(dust, 0.15f, 0.6f);
                L.Add((IngredientFx.Dust | IngredientFx.Leaves, dust, true, 0.9f, 12));
                var comp = root.AddComponent<IngredientBurstVfx>();
                var so = new SerializedObject(comp); var lp = so.FindProperty("layers"); lp.arraySize = L.Count;
                for (int i = 0; i < L.Count; i++)
                {
                    var e = lp.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("styles").intValue = (int)L[i].Item1;
                    e.FindPropertyRelative("system").objectReferenceValue = L[i].Item2;
                    e.FindPropertyRelative("useColorB").boolValue = L[i].Item3;
                    e.FindPropertyRelative("alpha").floatValue = L[i].Item4;
                    e.FindPropertyRelative("count").intValue = L[i].Item5;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                return root;
            });

            Save("VFX_ScreenTransition", overwrite, () =>
            {
                var go = new GameObject("VFX_ScreenTransition", typeof(RectTransform)) { layer = 5 };
                var rt = (RectTransform)go.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                var img = go.AddComponent<Image>();
                img.material = AssetDatabase.LoadAssetAtPath<Material>(MatTransition);
                img.raycastTarget = false;
                go.AddComponent<ScreenTransition>();
                return go;
            });
        }

        // ------------------------------------------------------------------ particle helpers (sizes / speeds in canvas pixels: scalingMode = Hierarchy)
        private static string s_Only;

        /// <summary>Rebuilds one VFX prefab in place (same path / GUID), leaving every other prefab untouched.</summary>
        public static List<string> RebuildOne(string name)
        {
            s_Only = name;
            try { return BuildAll(true); } finally { s_Only = null; }
        }

        private static void Save(string name, bool overwrite, System.Func<GameObject> build)
        {
            if (s_Only != null && s_Only != name) return;
            var path = PrefabPath(name);
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var go = build();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            s_Log.Add("VFX prefab " + path);
        }

        private static GameObject Root(string name, float lifetime, out VfxEffect fx)
        {
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            Configure(ps, "Soft", 0, life: 0.1f, size: 0f, count: 0);       // silent parent (drives Play/Clear of children)
            ps.GetComponent<ParticleSystemRenderer>().enabled = false;
            fx = go.AddComponent<VfxEffect>();
            SetFxFloat(fx, "lifetime", lifetime);
            return go;
        }

        private static ParticleSystem Sys(GameObject parent, string name, string mat, int order, float life, float size, float sizeRange = 0f,
                                          float speed = 0f, float speedRange = 0f, int count = 0, bool loop = false, float rate = 0f, bool world = false,
                                          float lifeRange = 0f, int max = 200)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            Configure(ps, mat, order, life, size, sizeRange, speed, speedRange, count, loop, rate, world, lifeRange, max);
            return ps;
        }

        private static void Configure(ParticleSystem ps, string mat, int order, float life, float size, float sizeRange = 0f, float speed = 0f,
                                      float speedRange = 0f, int count = 0, bool loop = false, float rate = 0f, bool world = false,
                                      float lifeRange = 0f, int max = 200, string sortingLayer = "UIEffects")
        {
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = loop;
            main.duration = loop ? 1f : Mathf.Max(0.05f, life);
            main.startLifetime = lifeRange > 0 ? new ParticleSystem.MinMaxCurve(life * (1 - lifeRange), life) : new ParticleSystem.MinMaxCurve(life);
            main.startSize = sizeRange > 0 ? new ParticleSystem.MinMaxCurve(size * (1 - sizeRange), size) : new ParticleSystem.MinMaxCurve(size);
            main.startSpeed = speedRange > 0 ? new ParticleSystem.MinMaxCurve(speed * (1 - speedRange), speed) : new ParticleSystem.MinMaxCurve(speed);
            main.startColor = Color.white;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = max;
            main.gravityModifier = 0f;
            var em = ps.emission;
            em.rateOverTime = rate;
            em.SetBursts(count > 0 ? new[] { new ParticleSystem.Burst(0f, (short)count) } : new ParticleSystem.Burst[0]);
            var shape = ps.shape;
            shape.enabled = speed > 0f;
            shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = 1f; shape.radiusThickness = 1f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = s_Mat.TryGetValue(mat, out var m) ? m : null;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.alignment = ParticleSystemRenderSpace.View;
            r.sortingLayerName = sortingLayer;
            r.sortingOrder = order;
            r.maxParticleSize = 4f;
            r.minParticleSize = 0f;
        }

        private static void Circle(ParticleSystem ps, float radius)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Circle; s.radius = radius; s.radiusThickness = 1f;
        }

        private static void SizeCurve(ParticleSystem ps, float from, float to, bool easeOut = false)
        {
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            var curve = easeOut
                ? new AnimationCurve(new Keyframe(0, from, 0, 3f), new Keyframe(1, to, 0, 0))
                : AnimationCurve.EaseInOut(0, from, 1, to);
            sol.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }

        private static void Fade(ParticleSystem ps, float startAlpha)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Gradient(new[] { (0f, startAlpha), (0.55f, startAlpha * 0.75f), (1f, 0f) });
        }

        private static ParticleSystem.MinMaxGradient Gradient((float t, float a)[] alpha)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      alpha.Select(k => new GradientAlphaKey(k.a, k.t)).ToArray());
            return new ParticleSystem.MinMaxGradient(g);
        }

        private static void RandomRotation(ParticleSystem ps) { var m = ps.main; m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f); }
        private static void Spin(ParticleSystem ps, float degPerSec)
        {
            var rol = ps.rotationOverLifetime; rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-degPerSec * Mathf.Deg2Rad, degPerSec * Mathf.Deg2Rad);
        }
        private static void Drag(ParticleSystem ps, float dampen)
        {
            var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 0f; lv.dampen = dampen;
        }
        private static void SetSpellLayers(GameObject root, List<(ComboLayers flag, ParticleSystem ps, ComboSpellVfx.ColorRole role, float alpha, float share, bool star)> L, float authored)
        {
            var comp = root.AddComponent<ComboSpellVfx>();
            var so = new SerializedObject(comp); var lp = so.FindProperty("layers"); lp.arraySize = L.Count;
            for (int i = 0; i < L.Count; i++)
            {
                var e = lp.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("flag").intValue = (int)L[i].flag;
                e.FindPropertyRelative("system").objectReferenceValue = L[i].ps;
                e.FindPropertyRelative("role").enumValueIndex = (int)L[i].role;
                e.FindPropertyRelative("alpha").floatValue = L[i].alpha;
                e.FindPropertyRelative("sparkShare").floatValue = L[i].share;
                e.FindPropertyRelative("themeStar").boolValue = L[i].star;
            }
            so.FindProperty("authoredDuration").floatValue = authored;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        /// <summary>Emit from the rim of a circle only.</summary>
        private static void Ring(ParticleSystem ps, float radius)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Circle; s.radius = radius; s.radiusThickness = 0f;
        }
        /// <summary>Fade in quickly, hold, fade out (alpha multiplier over the lifetime).</summary>
        private static void FadeInOut(ParticleSystem ps, float inEnd, float outStart)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Gradient(new[] { (0f, 0f), (inEnd, 1f), (outStart, 0.9f), (1f, 0f) });
        }
        /// <summary>Constant rotation (deg/s), always the same direction (counter-rotating circles).</summary>
        private static void SpinConst(ParticleSystem ps, float degPerSec)
        {
            var rol = ps.rotationOverLifetime; rol.enabled = true; rol.z = new ParticleSystem.MinMaxCurve(degPerSec * Mathf.Deg2Rad);
        }
        /// <summary>Velocity that goes from 0 to <paramref name="endVy"/> over the lifetime (a light, gravity-like fall).</summary>
        private static void Fall(ParticleSystem ps, float endVy)
        {
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            var zero = AnimationCurve.Constant(0f, 1f, 0f);
            v.x = new ParticleSystem.MinMaxCurve(1f, zero); v.z = new ParticleSystem.MinMaxCurve(1f, zero);
            v.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0f), new Keyframe(1, endVy)));
        }
        /// <summary>2×2 symbol sheet: one random symbol per particle.</summary>
        private static void Sheet2x2(ParticleSystem ps)
        {
            var t = ps.textureSheetAnimation; t.enabled = true;
            t.mode = ParticleSystemAnimationMode.Grid; t.numTilesX = 2; t.numTilesY = 2;
            t.animation = ParticleSystemAnimationType.WholeSheet;
            t.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            t.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
        }
        /// <summary>Constant random velocity in local space (x and y ranges, px/s).</summary>
        private static void Velocity(ParticleSystem ps, Vector2 x, Vector2 y)
        {
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(x.x, x.y); v.y = new ParticleSystem.MinMaxCurve(y.x, y.y); v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        }
        /// <summary>Spiral: particles orbit the emitter (rad/s) while flying out.</summary>
        private static void Orbit(ParticleSystem ps, float min, float max)
        {
            var v = ps.velocityOverLifetime; v.enabled = true; v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(0f, 0f); v.y = new ParticleSystem.MinMaxCurve(0f, 0f); v.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            v.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f); v.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f); v.orbitalZ = new ParticleSystem.MinMaxCurve(min, max);
        }
        private static void Noise(ParticleSystem ps, float strength, float frequency)
        {
            var n = ps.noise; n.enabled = true; n.strength = strength; n.frequency = frequency; n.scrollSpeed = 0.3f; n.damping = true;
        }
        /// <summary>Random festive confetti colours (gold, mint, lavender, rose, cream).</summary>
        private static ParticleSystem.MinMaxGradient FestiveColors()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.78f, 0.3f), 0f), new GradientColorKey(new Color(0.46f, 0.85f, 0.71f), 0.3f),
                              new GradientColorKey(new Color(0.75f, 0.6f, 1f), 0.55f), new GradientColorKey(new Color(1f, 0.55f, 0.7f), 0.8f),
                              new GradientColorKey(new Color(1f, 0.95f, 0.85f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        private static void SetColor(ParticleSystem ps, Color c) { var m = ps.main; m.startColor = c; }

        /// <summary>36-frame 6×6 flipbook over the particle lifetime.</summary>
        private static void Sheet(ParticleSystem ps, float cycles)
        {
            var t = ps.textureSheetAnimation; t.enabled = true;
            t.mode = ParticleSystemAnimationMode.Grid; t.numTilesX = 6; t.numTilesY = 6;
            t.animation = ParticleSystemAnimationType.WholeSheet;
            t.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0, 1, 0.9999f));
            t.cycleCount = Mathf.Max(1, Mathf.RoundToInt(cycles));
        }

        private static void Tint(VfxEffect fx, params ParticleSystem[] systems)
        {
            var so = new SerializedObject(fx);
            var p = so.FindProperty("tintable"); p.arraySize = systems.Length;
            for (int i = 0; i < systems.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = systems[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        private static void SetFx(VfxEffect fx, string field, Object v) { var so = new SerializedObject(fx); so.FindProperty(field).objectReferenceValue = v; so.ApplyModifiedPropertiesWithoutUndo(); }
        private static void SetFxFloat(VfxEffect fx, string field, float v) { var so = new SerializedObject(fx); so.FindProperty(field).floatValue = v; so.ApplyModifiedPropertiesWithoutUndo(); }
    }
}

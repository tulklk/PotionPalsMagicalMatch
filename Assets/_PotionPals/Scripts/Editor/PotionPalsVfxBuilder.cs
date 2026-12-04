using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            if (!File.Exists(Path.GetFullPath(path)))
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
                var confetti = Sys(root, "Confetti", "Confetti", 43, life: 1.5f, lifeRange: 0.4f, size: 40f, sizeRange: 0.55f, speed: 980f, speedRange: 0.5f, count: 44);
                Circle(confetti, 30f); RandomRotation(confetti); Spin(confetti, 420f); Drag(confetti, 0.08f); Fade(confetti, 1f);
                var cm = confetti.main;
                cm.startColor = FestiveColors();
                var vel = confetti.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
                // all three axes must use the same curve mode (Curve)
                var zero = AnimationCurve.Constant(0f, 1f, 0f);
                vel.x = new ParticleSystem.MinMaxCurve(1f, zero); vel.z = new ParticleSystem.MinMaxCurve(1f, zero);
                vel.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0f), new Keyframe(1, -420f)));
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
        private static void Save(string name, bool overwrite, System.Func<GameObject> build)
        {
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

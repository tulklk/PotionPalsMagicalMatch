using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.LastChance;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;
using Object = UnityEngine.Object;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// PF_CryingWizardCat from the imported Crying Wizard Cat Rig Pack (idempotent; the PNGs are never modified, only their
    /// import settings / sprite skinning data in the .meta).
    /// <list type="bullet">
    /// <item>Hybrid rig. Sprite Skin (generated grid mesh + bone weights through the Sprite Editor data providers, visible in
    /// the Skinning Editor): head (ear bones), hat (base → crown → tip → dangling star), body (hips → chest → neck), front cape
    /// (collar + 3 hem bones), back cape (top + 2 hem bones), tail (base → mid → tip). Rigid bone attachments with Sprite
    /// Resolver swaps: eyes, brows, muzzle, mouth, arms (complete pose variants), plus paw pads, blush, whiskers, wand.</item>
    /// <item>One transform skeleton (Root → Body → Chest → Neck → Head …) carries every renderer; per-part scale corrects the
    /// pack's inconsistent part sizes against 00_Reference (layout in reference px, <see cref="L"/>).</item>
    /// <item>SL_CryingWizardCat (Eyes, Eyebrows, Muzzle, Mouth, Arm_Left, Arm_Right), AC_CryingWizardCat with 12 clips
    /// (60 fps keys, unscaled time), tear streams / water / revival VFX.</item>
    /// </list>
    /// </summary>
    public static class PotionPalsCryingCatBuilder
    {
        public const string Pack = "Assets/ThirdParty/PotionPals_CryingWizardCat_Rig_Pack/PotionPals_CryingWizardCat_Rig_Pack";
        public const string PrefabFolder = PotionPalsPaths.Root + "/Prefabs/LastChance";
        public const string CatPrefab = PrefabFolder + "/PF_CryingWizardCat.prefab";
        public const string AnimFolder = PotionPalsPaths.Root + "/Animations/CryingCat";
        public const string ControllerPath = AnimFolder + "/AC_CryingWizardCat.controller";
        public const string LibraryPath = PotionPalsPaths.Root + "/Data/LastChance/SL_CryingWizardCat.asset";
        public const string MatFolder = PotionPalsPaths.Root + "/Materials/VFX";
        public const string MatTearStream = MatFolder + "/MAT_VFX_TearStream.mat";
        public const string MatTearDrop = MatFolder + "/MAT_VFX_TearDrop.mat";
        public const string MatTearRipple = MatFolder + "/MAT_VFX_TearRipple.mat";
        public const string AtlasPath = PotionPalsArtPipeline.AtlasFolder + "/SA_CryingWizardCat.spriteatlasv2";
        public const string Layer = "UIEffects";
        /// <summary>
        /// Sorting base inside the panel (canvas UIEffects 100). No SortingGroup: a SortingGroup under a Canvas stopped the
        /// SpriteRenderers from drawing, so every renderer carries the layer + (base + local order) itself.
        /// </summary>
        public const int BaseOrder = 110;
        public const string UnlitSpriteMat = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        public const float PPU = 100f;

        static string P(string rel) => Pack + "/" + rel + ".png";
        static Sprite S(string rel) => AssetDatabase.LoadAssetAtPath<Sprite>(P(rel));

        // ------------------------------------------------------------------ sprites used (validated) + rigid pivots
        static readonly (string rel, Vector2 pivot)[] Rigid =
        {
            ("02_Face/Eyes_Open", Center), ("02_Face/Eyes_Open_Alt", Center), ("02_Face/Eyes_Sad", Center), ("02_Face/Eyes_Crying", Center),
            ("02_Face/Eyes_Closed_Crying", Center), ("02_Face/Eyes_Squeezed", Center), ("02_Face/Eyes_Watery_Closed", Center), ("02_Face/Eyes_Closed_Soft", Center),
            ("02_Face/Brows_Sad", Center), ("02_Face/Brows_Soft", Center),
            ("02_Face/Muzzle_Neutral", new Vector2(0.5f, 0.78f)), ("02_Face/Muzzle_Smile", new Vector2(0.5f, 0.81f)), // nose
            ("02_Face/Mouth_O", new Vector2(0.5f, 0.89f)), ("02_Face/Mouth_Sad", new Vector2(0.5f, 0.86f)), ("02_Face/Mouth_Tremble", new Vector2(0.5f, 0.86f)),
            ("02_Face/Mouth_Sob", new Vector2(0.5f, 0.87f)), ("02_Face/Mouth_Crying", new Vector2(0.5f, 0.9f)), ("02_Face/Mouth_Wavy", new Vector2(0.5f, 0.75f)), // top edge
            ("02_Face/Blush_Pair", Center), ("02_Face/Whiskers_Pair", Center),
            // muzzles with the mouth drawn in (alternate face set, same art style): pivot on the nose so swaps never jump
            ("08_Alternate_Face/Muzzle_Surprised", Nose), ("08_Alternate_Face/Muzzle_Sad", Nose), ("08_Alternate_Face/Muzzle_Trembling", Nose),
            ("08_Alternate_Face/Muzzle_Worried", Nose), ("08_Alternate_Face/Muzzle_Sobbing", Nose), ("08_Alternate_Face/Muzzle_Crying", Nose), ("08_Alternate_Face/Muzzle_Happy", Nose),
            ("04_Limbs/Arm_Wipe_07", new Vector2(0.79f, 0.85f)),
            ("04_Limbs/Arm_Bent_05", new Vector2(0.51f, 0.86f)), ("04_Limbs/Arm_Bent_06", new Vector2(0.59f, 0.86f)),  // shoulder
            ("04_Limbs/Arm_Raised_01", new Vector2(0.78f, 0.86f)), ("04_Limbs/Arm_Raised_02", new Vector2(0.82f, 0.85f)),
            ("04_Limbs/Paw_Pad_01", Center),
            ("05_Tears/Tear_Splash_02", new Vector2(0.5f, 0.2f)), ("05_Tears/Tear_Puddle", Center), ("05_Tears/Tear_Ripple", Center),
            ("05_Tears/Tear_Drop_Medium", Center), ("05_Tears/Tear_Stream_Wide", Center),
            ("06_Magic/Wand_Star", new Vector2(0.74f, 0.2f)), ("06_Magic/FX_Magic_Ring", Center), ("06_Magic/FX_Star_Gold", Center), ("06_Magic/FX_Star_Purple", Center),
        };
        static Vector2 Center => new Vector2(0.5f, 0.5f);
        static Vector2 Nose => new Vector2(0.5f, 0.8f);
        /// <summary>Muzzle labels → sprites (02 = main set, 08 = muzzles with the mouth drawn in).</summary>
        static readonly (string label, string rel)[] Muzzles =
        {
            ("Neutral", "02_Face/Muzzle_Neutral"), ("Smile", "02_Face/Muzzle_Smile"), ("Surprised", "08_Alternate_Face/Muzzle_Surprised"),
            ("Sad", "08_Alternate_Face/Muzzle_Sad"), ("Trembling", "08_Alternate_Face/Muzzle_Trembling"), ("Worried", "08_Alternate_Face/Muzzle_Worried"),
            ("Sobbing", "08_Alternate_Face/Muzzle_Sobbing"), ("Crying", "08_Alternate_Face/Muzzle_Crying"), ("Happy", "08_Alternate_Face/Muzzle_Happy"),
        };
        /// <summary>Processed (our own) brow halves: the pack's brow pairs split per eye so each brow moves on its own.</summary>
        public const string BrowFolder = PotionPalsPaths.Root + "/Art/LastChance/Brows";
        static readonly (string label, string rel)[] BrowSources = { ("Worried", "02_Face/Brows_Worried"), ("Soft", "02_Face/Brows_Soft") };
        static string BrowPath(string label, bool right) => BrowFolder + "/Brow_" + label + (right ? "_R" : "_L") + ".png";

        /// <summary>Arm pose variants: shoulder pivot (sprite px from the bottom-left) → paw (sprite px).</summary>
        static readonly Dictionary<string, Vector2> PawPx = new Dictionary<string, Vector2>
        {
            ["04_Limbs/Arm_Bent_05"] = new Vector2(40, 18), ["04_Limbs/Arm_Bent_06"] = new Vector2(40, 15),
            ["04_Limbs/Arm_Raised_01"] = new Vector2(25, 25), ["04_Limbs/Arm_Raised_02"] = new Vector2(32, 18),
            ["04_Limbs/Arm_Wipe_07"] = new Vector2(28, 22),
        };
        static readonly (string label, string rel)[] ArmPoses = { ("Rest", "04_Limbs/Arm_Bent_05"), ("Hug", "04_Limbs/Arm_Bent_06"), ("Raise", "04_Limbs/Arm_Raised_02"), ("Reach", "04_Limbs/Arm_Raised_01"), ("Wipe", "04_Limbs/Arm_Wipe_07") };

        // ------------------------------------------------------------------ skins: bones in sprite px (absolute, y up)
        sealed class BoneSpec { public string name; public int parent; public Vector2 a, b; public BoneSpec(string n, int p, Vector2 a, Vector2 b) { name = n; parent = p; this.a = a; this.b = b; } }
        sealed class SkinSpec { public string rel; public BoneSpec[] bones; public Func<Vector2, int, float[]> weights; public int cell = 16; }

        static float Sm(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        static readonly SkinSpec[] Skins =
        {
            new SkinSpec
            {
                rel = "01_Head/Head_Base_Front", cell = 16,
                bones = new[] { new BoneSpec("Head", -1, new Vector2(140, 30), new Vector2(140, 150)), new BoneSpec("EarL", 0, new Vector2(82, 162), new Vector2(38, 232)), new BoneSpec("EarR", 0, new Vector2(198, 162), new Vector2(246, 232)) },
                weights = (v, n) =>
                {
                    float l = Sm((v.y - 148f) / 34f) * Sm((104f - v.x) / 34f), r = Sm((v.y - 148f) / 34f) * Sm((v.x - 176f) / 34f);
                    return new[] { Mathf.Max(0f, 1f - l - r), l, r };
                },
            },
            new SkinSpec
            {
                rel = "03_Outfit/Hat_Complete", cell = 16,
                bones = new[] { new BoneSpec("HatBase", -1, new Vector2(135, 40), new Vector2(140, 105)), new BoneSpec("HatCrown", 0, new Vector2(140, 105), new Vector2(165, 185)), new BoneSpec("HatTip", 1, new Vector2(165, 185), new Vector2(232, 150)), new BoneSpec("HatStar", 2, new Vector2(232, 150), new Vector2(256, 96)) },
                weights = (v, n) =>
                {
                    if (v.y < 80f) return new[] { 1f, 0f, 0f, 0f };
                    if (v.x > 214f && v.y < 145f) return new[] { 0f, 0f, 0.15f, 0.85f };
                    return null; // distance falloff
                },
            },
            new SkinSpec
            {
                rel = "03_Outfit/Body_Fluffy", cell = 14,
                bones = new[] { new BoneSpec("Hips", -1, new Vector2(80, 10), new Vector2(80, 78)), new BoneSpec("Chest", 0, new Vector2(80, 78), new Vector2(80, 130)), new BoneSpec("Neck", 1, new Vector2(80, 130), new Vector2(80, 162)) },
                weights = (v, n) =>
                {
                    float hips = 1f - Sm((v.y - 55f) / 40f), neck = Sm((v.y - 120f) / 30f);
                    return new[] { hips, Mathf.Max(0f, 1f - hips - neck), neck };
                },
            },
            new SkinSpec
            {
                rel = "03_Outfit/Cape_Front_Star", cell = 14,
                bones = new[] { new BoneSpec("Collar", -1, new Vector2(97, 132), new Vector2(97, 98)), new BoneSpec("HemL", 0, new Vector2(70, 98), new Vector2(28, 24)), new BoneSpec("HemM", 0, new Vector2(97, 98), new Vector2(97, 14)), new BoneSpec("HemR", 0, new Vector2(124, 98), new Vector2(166, 24)) },
                weights = (v, n) => v.y > 104f ? new[] { 1f, 0f, 0f, 0f } : null,
            },
            new SkinSpec
            {
                rel = "03_Outfit/Cape_Back", cell = 16,
                bones = new[] { new BoneSpec("CapeTop", -1, new Vector2(100, 182), new Vector2(100, 128)), new BoneSpec("BackL", 0, new Vector2(78, 128), new Vector2(34, 18)), new BoneSpec("BackR", 0, new Vector2(122, 128), new Vector2(166, 18)) },
                weights = (v, n) => v.y > 140f ? new[] { 1f, 0f, 0f } : null,
            },
            new SkinSpec
            {
                rel = "04_Limbs/Tail_Curl_01", cell = 14,
                bones = new[] { new BoneSpec("TailBase", -1, new Vector2(28, 100), new Vector2(88, 128)), new BoneSpec("TailMid", 0, new Vector2(88, 128), new Vector2(140, 92)), new BoneSpec("TailTip", 1, new Vector2(140, 92), new Vector2(108, 24)) },
                weights = null,
            },
        };

        // ------------------------------------------------------------------ layout: reference px (00_Reference, y down) → character units
        static class L
        {
            public static readonly Vector2 Origin = new Vector2(215, 470); // ground centre
            public static Vector2 R(float x, float y) => new Vector2((x - Origin.x) / PPU, (Origin.y - y) / PPU);
            // skeleton (world, character units)
            public static readonly Vector2 Body = R(215, 430), Chest = R(215, 350), Neck = R(212, 326), Head = R(205, 314), Hat = R(200, 165);
            public static readonly Vector2 ShoulderL = R(150, 350), ShoulderR = R(282, 350), FootL = R(150, 432), FootR = R(292, 432);
            public static readonly Vector2 Cape = R(220, 322), CapeBack = R(235, 326), TailBase = R(132, 446);
            public static readonly Vector2 EyeL = R(140, 218), EyeR = R(278, 218);
            // renderers (centre for skinned / centre-pivot parts, pivot point for custom pivots)
            public static readonly Vector2 HeadR = R(200, 232), HatR = R(200, 130), BodyR = R(215, 392), CapeR = R(220, 362), CapeBackR = R(250, 372), TailR = R(92, 428);
            public static readonly Vector2 Eyes = R(208, 205), BrowL = R(171, 186), BrowR = R(247, 186), Muzzle = R(216, 226), Mouth = R(216, 234), Blush = R(208, 246), Whiskers = R(212, 250);
            public const float HeadK = 0.98f, HatK = 1.24f, BodyK = 1.38f, CapeK = 1.1f, CapeBackK = 1.02f, TailK = 0.62f, ArmK = 1.0f, PawK = 0.66f;
            public const float ShoulderRest = 14f;
            public const float FaceDrop = 0.3f; // eyes / brows / muzzle sit a little lower on the head (visual QA: they read too high)
            public const float EyesK = 1.03f, BrowsK = 0.95f, MuzzleK = 1.08f, MouthK = 0.95f, BlushK = 1.65f, WhiskersK = 1.45f, WandK = 0.62f;
            public static readonly Vector2 GroundL = R(100, 466), GroundR = R(334, 466);
            public const float PuddleK = 2.2f, PuddleSquash = 0.7f, SplashK = 0.9f;
        }

        // local sorting order (added to BaseOrder on the UIEffects layer)
        public const int OPuddle = 0, ORipple = 1, OTail = 5, OCapeBack = 10, OBody = 20, OPaw = 24, OArm = 42, OCape = 40, OHat = 44, OHatGlow = 46, OHead = 50,
            OBlush = 51, OWhiskers = 52, OMuzzle = 53, OMuzzleGhost = 54, OMouth = 55, OEyes = 56, OEyesGhost = 57, OBrows = 58, OTear = 60, OSplash = 61, ODrop = 62, OArmFront = 66, OWand = 67, ORune = 70, OMagic = 71;

        [MenuItem("Potion Pals/Last Chance/Build Crying Wizard Cat", priority = 160)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static List<string> Validate()
        {
            var missing = new List<string>();
            foreach (var (rel, _) in Rigid) if (!File.Exists(P(rel))) missing.Add(P(rel));
            foreach (var s in Skins) if (!File.Exists(P(s.rel))) missing.Add(P(s.rel));
            return missing;
        }

        public static List<string> BuildAll()
        {
            var log = new List<string>();
            var missing = Validate();
            if (missing.Count > 0) { log.Add("Missing sprites:\n" + string.Join("\n", missing)); return log; }
            foreach (var f in new[] { PrefabFolder, AnimFolder, Path.GetDirectoryName(LibraryPath).Replace('\\', '/'), MatFolder }) PotionPalsArtPipeline.EnsureFolder(f);
            ProcessBrows(log);
            ConfigureImports(log);
            foreach (var s in Skins) ApplySkin(s, log);
            var lib = BuildLibrary(log);
            BuildMaterials(log);
            var go = BuildCharacter(lib, log);
            try
            {
                var ctrl = BuildAnimator(go, log);
                AssetDatabase.SaveAssets();
                go.GetComponent<Animator>().runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
                PrefabUtility.SaveAsPrefabAsset(go, CatPrefab);
                // bind the controller on the saved asset (assigning it on the temporary root before saving was not kept)
                var contents = PrefabUtility.LoadPrefabContents(CatPrefab);
                contents.GetComponent<Animator>().runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
                PrefabUtility.SaveAsPrefabAsset(contents, CatPrefab);
                PrefabUtility.UnloadPrefabContents(contents);
                log.Add("Saved " + CatPrefab);
            }
            finally { Object.DestroyImmediate(go); }
            BuildAtlas(log);
            AssetDatabase.SaveAssets();
            return log;
        }

        // ================================================================== processed brows (our own files)
        static void ProcessBrows(List<string> log)
        {
            PotionPalsArtPipeline.EnsureFolder(BrowFolder);
            foreach (var (label, rel) in BrowSources)
            {
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                src.LoadImage(File.ReadAllBytes(P(rel)));
                int w = src.width, h = src.height, half = w / 2;
                for (int side = 0; side < 2; side++)
                {
                    var outT = new Texture2D(half + 4, h, TextureFormat.RGBA32, false);
                    var px = new Color32[(half + 4) * h];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < half + 4; x++)
                        {
                            int sx = side == 0 ? x - 2 : half + x - 2;
                            px[y * (half + 4) + x] = sx >= 0 && sx < w && (side == 0 ? sx < half : sx >= half) ? src.GetPixel(sx, y) : new Color32(0, 0, 0, 0);
                        }
                    outT.SetPixels32(px); outT.Apply();
                    var path = BrowPath(label, side == 1);
                    File.WriteAllBytes(path, outT.EncodeToPNG());
                    Object.DestroyImmediate(outT);
                    AssetDatabase.ImportAsset(path);
                    Import(path, Center);
                }
                Object.DestroyImmediate(src);
            }
            log.Add("Brows: " + string.Join(", ", BrowSources.Select(b => b.label)) + " split into left / right halves (" + BrowFolder + ")");
        }

        // ================================================================== imports
        static void ConfigureImports(List<string> log)
        {
            int changed = 0;
            foreach (var (rel, pivot) in Rigid) if (Import(P(rel), pivot)) changed++;
            foreach (var s in Skins) if (Import(P(s.rel), Center)) changed++;
            log.Add("Import settings (Sprite, Single, PPU 100, no mips, bilinear, clamp, uncompressed for art QA): " + changed + " updated");
        }

        static bool Import(string path, Vector2 pivot)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null) return false;
            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            bool dirty = ti.textureType != TextureImporterType.Sprite || ti.spriteImportMode != SpriteImportMode.Single || Math.Abs(ti.spritePixelsPerUnit - PPU) > 0.01f
                         || ti.mipmapEnabled || !ti.alphaIsTransparency || ti.filterMode != FilterMode.Bilinear || ti.wrapMode != TextureWrapMode.Clamp
                         || ti.textureCompression != TextureImporterCompression.Uncompressed || s.spriteAlignment != (int)SpriteAlignment.Custom || (s.spritePivot - pivot).sqrMagnitude > 1e-6f
                         || s.spriteMeshType != SpriteMeshType.Tight;
            if (!dirty) return false;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = PPU;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.isReadable = false;
            ti.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            s.spriteMeshType = SpriteMeshType.Tight;
            ti.SetTextureSettings(s);
            ti.SaveAndReimport();
            return true;
        }

        // ================================================================== skinning (bones + grid mesh + weights)
        static void ApplySkin(SkinSpec spec, List<string> log)
        {
            string path = P(spec.rel);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(path)); // readable copy: the source PNG stays untouched
            int w = tex.width, h = tex.height;
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);

            // bones: root position in rect px, children relative to the parent's frame (rotation = bone direction)
            var bones = new List<SpriteBone>();
            var worldAngle = new float[spec.bones.Length];
            for (int i = 0; i < spec.bones.Length; i++)
            {
                var b = spec.bones[i];
                var d = b.b - b.a;
                float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                worldAngle[i] = ang;
                Vector3 pos; float localAng;
                if (b.parent < 0) { pos = new Vector3(b.a.x, b.a.y, 0f); localAng = ang; }
                else
                {
                    var pb = spec.bones[b.parent];
                    var rel = b.a - pb.a;
                    pos = Quaternion.Euler(0, 0, -worldAngle[b.parent]) * new Vector3(rel.x, rel.y, 0f);
                    localAng = ang - worldAngle[b.parent];
                }
                bones.Add(new SpriteBone
                {
                    name = b.name, guid = GUID.Generate().ToString(), position = pos, rotation = Quaternion.Euler(0, 0, localAng),
                    length = d.magnitude, parentId = b.parent, color = Color.HSVToRGB(i / (float)spec.bones.Length, 0.6f, 1f),
                });
            }

            // grid mesh over the opaque cells (alpha > 6), corners shared
            int c = spec.cell, cw = Mathf.CeilToInt(w / (float)c), ch = Mathf.CeilToInt(h / (float)c);
            var occ = new bool[cw, ch];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (px[y * w + x].a > 6) occ[x / c, y / c] = true;
            var index = new Dictionary<Vector2Int, int>();
            var verts = new List<Vector2>();
            int V(int gx, int gy)
            {
                var k = new Vector2Int(gx, gy);
                if (index.TryGetValue(k, out var i)) return i;
                i = verts.Count; index[k] = i;
                verts.Add(new Vector2(Mathf.Min(gx * c, w), Mathf.Min(gy * c, h)));
                return i;
            }
            var tris = new List<int>();
            var edgeCount = new Dictionary<(int, int), int>();
            void E(int a, int b) { var k = a < b ? (a, b) : (b, a); edgeCount[k] = edgeCount.TryGetValue(k, out var n) ? n + 1 : 1; }
            for (int gy = 0; gy < ch; gy++)
                for (int gx = 0; gx < cw; gx++)
                {
                    if (!occ[gx, gy]) continue;
                    int a = V(gx, gy), b = V(gx + 1, gy), cc = V(gx + 1, gy + 1), d = V(gx, gy + 1);
                    tris.AddRange(new[] { a, d, cc, a, cc, b });
                    E(a, b); E(b, cc); E(cc, d); E(d, a);
                }
            var edges = edgeCount.Where(kv => kv.Value == 1).Select(kv => new Vector2Int(kv.Key.Item1, kv.Key.Item2)).ToArray();

            var meta = new Vertex2DMetaData[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                var wts = spec.weights?.Invoke(verts[i], spec.bones.Length) ?? DistanceWeights(spec.bones, verts[i]);
                meta[i] = new Vertex2DMetaData { position = verts[i], boneWeight = ToBoneWeight(wts) };
            }

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dp = factory.GetSpriteEditorDataProviderFromObject(ti);
            dp.InitSpriteEditorDataProvider();
            var rect = dp.GetSpriteRects()[0];
            var guid = rect.spriteID;
            dp.GetDataProvider<ISpriteBoneDataProvider>().SetBones(guid, bones);
            var mesh = dp.GetDataProvider<ISpriteMeshDataProvider>();
            mesh.SetVertices(guid, meta);
            mesh.SetIndices(guid, tris.ToArray());
            mesh.SetEdges(guid, edges);
            dp.Apply();
            ti.SaveAndReimport();
            log.Add($"Sprite Skin {Path.GetFileName(path)}: {bones.Count} bones ({string.Join(", ", bones.Select(b => b.name))}), {verts.Count} vertices, {tris.Count / 3} triangles");
        }

        static float[] DistanceWeights(BoneSpec[] bones, Vector2 v)
        {
            var w = new float[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var a = bones[i].a; var ab = bones[i].b - a;
                float t = Mathf.Clamp01(Vector2.Dot(v - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                float d = (a + ab * t - v).magnitude;
                w[i] = 1f / Mathf.Pow(d + 6f, 3f);
            }
            return w;
        }

        static BoneWeight ToBoneWeight(float[] w)
        {
            var order = Enumerable.Range(0, w.Length).OrderByDescending(i => w[i]).Take(2).ToArray();
            float sum = order.Sum(i => Mathf.Max(0f, w[i]));
            if (sum <= 1e-6f) return new BoneWeight { boneIndex0 = 0, weight0 = 1f };
            var bw = new BoneWeight { boneIndex0 = order[0], weight0 = Mathf.Max(0f, w[order[0]]) / sum };
            if (order.Length > 1) { bw.boneIndex1 = order[1]; bw.weight1 = Mathf.Max(0f, w[order[1]]) / sum; }
            return bw;
        }

        // ================================================================== sprite library
        static SpriteLibraryAsset BuildLibrary(List<string> log)
        {
            var lib = AssetDatabase.LoadAssetAtPath<SpriteLibraryAsset>(LibraryPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<SpriteLibraryAsset>(); AssetDatabase.CreateAsset(lib, LibraryPath); }
            void Add(string cat, string label, string rel)
            {
                var s = S(rel);
                if (s == null) { log.Add("SL missing " + rel); return; }
                if (lib.GetSprite(cat, label) != s) lib.AddCategoryLabel(s, cat, label);
            }
            foreach (var e in new[] { "Eyes_Open", "Eyes_Open_Alt", "Eyes_Sad", "Eyes_Crying", "Eyes_Closed_Crying", "Eyes_Squeezed", "Eyes_Watery_Closed", "Eyes_Closed_Soft" })
                Add(CryingCatExpressionController.Eyes, e, "02_Face/" + e);
            foreach (var (label, _) in BrowSources)
            {
                var l = AssetDatabase.LoadAssetAtPath<Sprite>(BrowPath(label, false)); var r = AssetDatabase.LoadAssetAtPath<Sprite>(BrowPath(label, true));
                if (l != null && lib.GetSprite(CryingCatExpressionController.BrowLeft, label) != l) lib.AddCategoryLabel(l, CryingCatExpressionController.BrowLeft, label);
                if (r != null && lib.GetSprite(CryingCatExpressionController.BrowRight, label) != r) lib.AddCategoryLabel(r, CryingCatExpressionController.BrowRight, label);
            }
            foreach (var (label, rel) in Muzzles) Add(CryingCatExpressionController.Muzzle, label, rel);
            foreach (var e in new[] { "Mouth_O", "Mouth_Sad", "Mouth_Tremble", "Mouth_Sob", "Mouth_Crying", "Mouth_Wavy" }) Add(CryingCatExpressionController.Mouth, e, "02_Face/" + e);
            foreach (var (label, rel) in ArmPoses) { Add(CryingCatExpressionController.ArmLeft, label, rel); Add(CryingCatExpressionController.ArmRight, label, rel); }
            EditorUtility.SetDirty(lib);
            log.Add("Sprite Library " + LibraryPath + ": " + string.Join(", ", lib.GetCategoryNames().Select(c => c + " (" + lib.GetCategoryLabelNames(c).Count() + ")")));
            return lib;
        }

        // ================================================================== materials
        static void BuildMaterials(List<string> log)
        {
            Material Mat(string path, string shader, Texture tex, Action<Material> set)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                var sh = Shader.Find(shader);
                if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
                else if (m.shader != sh) m.shader = sh;
                m.mainTexture = tex;
                set?.Invoke(m);
                EditorUtility.SetDirty(m);
                return m;
            }
            Mat(MatTearStream, "PotionPals/VFX/TearStream", S("05_Tears/Tear_Stream_Wide").texture, m => { m.SetVector("_VRange", new Vector4(0.24f, 0.8f, 0, 0)); m.SetFloat("_Highlight", 0.55f); });
            Mat(MatTearDrop, "PotionPals/VFX/Particle", S("05_Tears/Tear_Drop_Medium").texture, m => { m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 10); m.SetFloat("_Intensity", 1.1f); });
            Mat(MatTearRipple, "PotionPals/VFX/Particle", S("05_Tears/Tear_Ripple").texture, m => { m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 10); m.SetFloat("_Intensity", 1f); });
            log.Add("Materials: TearStream (scrolling water shader), TearDrop, TearRipple");
        }

        // ================================================================== character
        static Transform Node(string name, Transform parent, Vector2 world, Vector2 parentWorld)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = world - parentWorld;
            return t;
        }

        static SpriteRenderer Part(string name, Transform parent, string rel, Vector2 world, Vector2 parentWorld, float k, int order, bool flipX = false)
        {
            var t = Node(name, parent, world, parentWorld);
            t.localScale = new Vector3(k, k, 1f);
            var sr = t.gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = S(rel);
            Sort(sr, order);
            sr.flipX = flipX;
            return sr;
        }

        static void Sort(Renderer r, int localOrder)
        {
            r.sortingLayerName = Layer;
            r.sortingOrder = BaseOrder + localOrder;
            if (r is SpriteRenderer sr) sr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(UnlitSpriteMat); // UI context: never depends on 2D lights
        }

        /// <summary>Bone transforms for a skinned sprite from its imported bind poses, bound through Sprite Skin.</summary>
        static Transform[] Skin(SpriteRenderer sr, string prefix)
        {
            var sprite = sr.sprite;
            var bones = sprite.GetBones();
            var poses = sprite.GetBindPoses().ToArray();
            var ts = new Transform[bones.Length];
            var world = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                world[i] = poses[i].inverse; // bone in sprite space (units, pivot-relative)
                var t = new GameObject(prefix + bones[i].name).transform;
                int p = bones[i].parentId;
                t.SetParent(p >= 0 ? ts[p] : sr.transform, false);
                var local = p >= 0 ? world[p].inverse * world[i] : world[i];
                t.localPosition = local.GetColumn(3);
                t.localRotation = Quaternion.LookRotation(local.GetColumn(2), local.GetColumn(1));
                ts[i] = t;
            }
            var skin = sr.gameObject.AddComponent<SpriteSkin>();
            skin.SetRootBone(ts[0]);
            skin.SetBoneTransforms(ts);
            return ts;
        }

        static GameObject BuildCharacter(SpriteLibraryAsset lib, List<string> log)
        {
            var root = new GameObject("PF_CryingWizardCat");
            int uiLayer = LayerMask.NameToLayer("UI");
            var animator = root.AddComponent<Animator>();
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var library = root.AddComponent<SpriteLibrary>();
            library.spriteLibraryAsset = lib;
            var ctrl = root.AddComponent<CryingWizardCatController>();
            var expr = root.AddComponent<CryingCatExpressionController>();
            var sec = root.AddComponent<CryingCatSecondaryMotion>();

            var charRoot = Node("CharacterRoot", root.transform, Vector2.zero, Vector2.zero);
            var skel = Node("SkeletonRoot", charRoot, Vector2.zero, Vector2.zero);
            var rootBone = Node("RootBone", skel, Vector2.zero, Vector2.zero);
            var body = Node("BodyBone", rootBone, L.Body, Vector2.zero);
            var chest = Node("ChestBone", body, L.Chest, L.Body);
            var neck = Node("NeckBone", chest, L.Neck, L.Chest);
            var head = Node("HeadBone", neck, L.Head, L.Neck);
            var hat = Node("HatBone", head, L.Hat, L.Head);
            var shL = Node("ShoulderLeftBone", chest, L.ShoulderL, L.Chest);
            var shR = Node("ShoulderRightBone", chest, L.ShoulderR, L.Chest);
            shL.localRotation = Quaternion.Euler(0, 0, L.ShoulderRest); shR.localRotation = Quaternion.Euler(0, 0, -L.ShoulderRest);
            var armL = Node("ArmLeftBone", shL, L.ShoulderL, L.ShoulderL);
            var armR = Node("ArmRightBone", shR, L.ShoulderR, L.ShoulderR);
            var cape = Node("CapeBone", chest, L.Cape, L.Chest);
            var capeBack = Node("CapeBackBone", body, L.CapeBack, L.Body);
            var footL = Node("FootLeftBone", body, L.FootL, L.Body);
            var footR = Node("FootRightBone", body, L.FootR, L.Body);
            var tail = Node("TailBaseBone", body, L.TailBase, L.Body);

            // visual layers bound to the bones (parented: the bones move the art)
            var tailR = Part("Tail", tail, "04_Limbs/Tail_Curl_01", L.TailR, L.TailBase, L.TailK, OTail);
            tailR.transform.localScale = new Vector3(-L.TailK, L.TailK, 1f); // mirrored (curls away from the body)
            var tailBones = Skin(tailR, "Tail_");
            var capeBackR = Part("CapeBack", capeBack, "03_Outfit/Cape_Back", L.CapeBackR, L.CapeBack, L.CapeBackK, OCapeBack);
            var capeBackBones = Skin(capeBackR, "CapeBack_");
            var bodyR = Part("Body", body, "03_Outfit/Body_Fluffy", L.BodyR, L.Body, L.BodyK, OBody);
            var bodyBones = Skin(bodyR, "Body_");
            Part("PawPadLeft", footL, "04_Limbs/Paw_Pad_01", L.FootL, L.FootL, L.PawK, OPaw);
            Part("PawPadRight", footR, "04_Limbs/Paw_Pad_01", L.FootR, L.FootR, L.PawK, OPaw);
            var armLR = Part("ArmLeft", armL, "04_Limbs/Arm_Bent_05", L.ShoulderL, L.ShoulderL, L.ArmK, OArm);
            var armRR = Part("ArmRight", armR, "04_Limbs/Arm_Bent_05", L.ShoulderR, L.ShoulderR, L.ArmK, OArm, flipX: true);
            var capeR = Part("CapeFront", cape, "03_Outfit/Cape_Front_Star", L.CapeR, L.Cape, L.CapeK, OCape);
            var capeBones = Skin(capeR, "Cape_");
            var hatR = Part("Hat", hat, "03_Outfit/Hat_Complete", L.HatR, L.Hat, L.HatK, OHat);
            var hatBones = Skin(hatR, "Hat_");
            var headR = Part("Head", head, "01_Head/Head_Base_Front", L.HeadR, L.Head, L.HeadK, OHead);
            var headBones = Skin(headR, "Head_");
            var face = Node("Face", head, L.Head - new Vector2(0f, L.FaceDrop), L.Head);
            var blush = Part("Blush", face, "02_Face/Blush_Pair", L.Blush, L.Head, L.BlushK, OBlush);
            blush.color = new Color(1f, 1f, 1f, 1f);
            Part("Whiskers", face, "02_Face/Whiskers_Pair", L.Whiskers, L.Head, L.WhiskersK, OWhiskers);
            var muzzle = Part("Muzzle", face, "08_Alternate_Face/Muzzle_Sobbing", L.Muzzle, L.Head, L.MuzzleK, OMuzzle);
            var muzzleGhost = Part("MuzzleGhost", face, "08_Alternate_Face/Muzzle_Sobbing", L.Muzzle, L.Head, L.MuzzleK, OMuzzleGhost);
            var mouth = Part("Mouth", face, "02_Face/Mouth_Sob", L.Mouth, L.Head, L.MouthK, OMouth);
            mouth.enabled = false; // muzzles carry the mouth; the separate layer stays for custom presets
            var eyes = Part("Eyes", face, "02_Face/Eyes_Closed_Crying", L.Eyes, L.Head, L.EyesK, OEyes);
            var eyesGhost = Part("EyesGhost", face, "02_Face/Eyes_Closed_Crying", L.Eyes, L.Head, L.EyesK, OEyesGhost);
            muzzleGhost.enabled = eyesGhost.enabled = false;
            SpriteRenderer Brow(string name, Vector2 at, bool right)
            {
                var b = Node(name, face, at, L.Head);
                b.localScale = new Vector3(0.88f, 0.74f, 1f); // ~25 % lighter than the pack art: soft, never angry
                var sr = b.gameObject.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BrowPath("Worried", right));
                Sort(sr, OBrows);
                return sr;
            }
            var browL = Brow("BrowLeft", L.BrowL, false);
            var browR = Brow("BrowRight", L.BrowR, true);
            var eyeL = Node("LeftEyeAnchor", head, L.EyeL - new Vector2(0f, L.FaceDrop), L.Head); // tears follow the lowered eyes
            var eyeR = Node("RightEyeAnchor", head, L.EyeR - new Vector2(0f, L.FaceDrop), L.Head);

            // paws (arm ends) + wand
            Vector2 PawLocal(string rel, bool mirror)
            {
                var s = S(rel); var pv = s.pivot; var paw = PawPx[rel];
                var o = (paw - pv) / PPU * L.ArmK;
                return mirror ? new Vector2(-o.x, o.y) : o;
            }
            var pawL = new GameObject("PawLeftBone").transform; pawL.SetParent(armL, false); pawL.localPosition = PawLocal("04_Limbs/Arm_Bent_05", false);
            var pawR = new GameObject("PawRightBone").transform; pawR.SetParent(armR, false); pawR.localPosition = PawLocal("04_Limbs/Arm_Bent_05", true);
            var wandAnchor = new GameObject("WandAnchor").transform; wandAnchor.SetParent(pawR, false);
            var wandRoot = new GameObject("MagicWand").transform; wandRoot.SetParent(wandAnchor, false);
            wandRoot.localScale = Vector3.zero; // shown by MagicRevival only
            wandRoot.localRotation = Quaternion.Euler(0, 0, 168f); // points along the hanging arm; the arm raise turns it up
            var wand = new GameObject("Wand").AddComponent<SpriteRenderer>();
            wand.transform.SetParent(wandRoot, false);
            wand.transform.localScale = new Vector3(L.WandK, L.WandK, 1f);
            wand.sprite = S("06_Magic/Wand_Star"); Sort(wand, OWand);
            var wandTip = new GameObject("WandTip").transform; wandTip.SetParent(wand.transform, false);
            wandTip.localPosition = (new Vector2(60, 245) - wand.sprite.pivot) / PPU;
            var hatGlow = new GameObject("HatStarGlow").AddComponent<SpriteRenderer>();
            hatGlow.transform.SetParent(hatR.transform, false);
            hatGlow.transform.localPosition = (new Vector2(124, 88) - hatR.sprite.pivot) / PPU;
            hatGlow.transform.localScale = Vector3.one * 2.2f;
            hatGlow.sprite = S("06_Magic/FX_Star_Gold"); Sort(hatGlow, OHatGlow); hatGlow.enabled = false;
            hatGlow.color = new Color(1f, 0.92f, 0.55f, 0f);

            // anchors (spec): eyes are above; paws, wand, ground
            var anchors = Node("EffectAnchors", charRoot, Vector2.zero, Vector2.zero);
            Node("GroundAnchor", anchors, Vector2.zero, Vector2.zero);

            // ---------------------------------------------------------- resolvers (face + arms)
            SpriteResolver Res(SpriteRenderer sr, string cat, string label)
            {
                var r = sr.gameObject.AddComponent<SpriteResolver>();
                r.SetCategoryAndLabel(cat, label);
                return r;
            }
            var rEyes = Res(eyes, CryingCatExpressionController.Eyes, "Eyes_Closed_Crying");
            var rBrowL = Res(browL, CryingCatExpressionController.BrowLeft, "Worried");
            var rBrowR = Res(browR, CryingCatExpressionController.BrowRight, "Worried");
            var rMuzzle = Res(muzzle, CryingCatExpressionController.Muzzle, "Sobbing");
            var rMouth = Res(mouth, CryingCatExpressionController.Mouth, "Mouth_Sob");
            var rArmL = Res(armLR, CryingCatExpressionController.ArmLeft, "Rest");
            var rArmR = Res(armRR, CryingCatExpressionController.ArmRight, "Rest");

            // ---------------------------------------------------------- tears (character space, not under the head: the
            // streams start at the eye anchors but land on the ground, the puddle never moves with the head)
            var tearRoot = Node("TearVFXRoot", root.transform, Vector2.zero, Vector2.zero);
            var tears = tearRoot.gameObject.AddComponent<CryingCatTearVfxController>();
            var puddle = Part("TearPuddle", tearRoot, "05_Tears/Tear_Puddle", new Vector2(0f, 0.01f), Vector2.zero, L.PuddleK, OPuddle);
            puddle.color = new Color(1f, 1f, 1f, 0f);
            puddle.transform.localScale = new Vector3(L.PuddleK, L.PuddleK * L.PuddleSquash, 1f); // flat on the floor: never reaches the progress card
            var ripples = PS("WaterRipples", tearRoot, MatTearRipple, ORipple, maxParticles: 12, sizeGrow: true, gravity: 0f);
            TearStreamRibbon Stream(string name, Transform eye, Vector2 ground, float side)
            {
                var t = Node(name, tearRoot, Vector2.zero, Vector2.zero);
                t.gameObject.AddComponent<MeshFilter>();
                var mr = t.gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MatTearStream);
                Sort(mr, OTear);
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                var ribbon = t.gameObject.AddComponent<TearStreamRibbon>();
                var so = new SerializedObject(ribbon);
                so.FindProperty("source").objectReferenceValue = eye;
                so.FindProperty("ground").vector2Value = ground;
                so.FindProperty("side").floatValue = side;
                so.FindProperty("phase").floatValue = side < 0f ? 0f : 0.37f;               // the two streams never move in lockstep
                so.FindProperty("outward").floatValue = side < 0f ? 1.0f : 0.9f;
                so.FindProperty("fallHeight").floatValue = side < 0f ? 0.75f : 0.82f;
                so.FindProperty("meanderWaves").floatValue = side < 0f ? 1.25f : 1.45f;
                so.FindProperty("meander").floatValue = side < 0f ? 0.085f : 0.075f;
                so.ApplyModifiedPropertiesWithoutUndo();
                return ribbon;
            }
            var streamL = Stream("TearStreamLeft", eyeL, L.GroundL, -1f);
            var streamR = Stream("TearStreamRight", eyeR, L.GroundR, 1f);
            var drops = PS("FallingDroplets", tearRoot, MatTearDrop, ODrop, maxParticles: 60, sizeGrow: false, gravity: 7.5f);
            var splashDrops = PS("SplashDrops", tearRoot, MatTearDrop, ODrop, maxParticles: 40, sizeGrow: false, gravity: 9f);
            var splashL = Part("GroundSplashLeft", tearRoot, "05_Tears/Tear_Splash_02", L.GroundL, Vector2.zero, L.SplashK, OSplash);
            var splashR = Part("GroundSplashRight", tearRoot, "05_Tears/Tear_Splash_02", L.GroundR, Vector2.zero, L.SplashK, OSplash, flipX: true);
            splashL.enabled = splashR.enabled = false;
            {
                var so = new SerializedObject(tears);
                so.FindProperty("streamLeft").objectReferenceValue = streamL;
                so.FindProperty("streamRight").objectReferenceValue = streamR;
                so.FindProperty("droplets").objectReferenceValue = drops;
                so.FindProperty("splashDrops").objectReferenceValue = splashDrops;
                so.FindProperty("ripples").objectReferenceValue = ripples;
                so.FindProperty("splashLeft").objectReferenceValue = splashL;
                so.FindProperty("splashRight").objectReferenceValue = splashR;
                so.FindProperty("puddle").objectReferenceValue = puddle;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // ---------------------------------------------------------- revival magic
            var magicRoot = Node("RevivalVFXRoot", root.transform, Vector2.zero, Vector2.zero);
            var rune = new GameObject("MagicRune").AddComponent<SpriteRenderer>();
            rune.transform.SetParent(magicRoot, false);
            rune.transform.localScale = Vector3.one * 1.1f;
            rune.sprite = S("06_Magic/FX_Magic_Ring"); Sort(rune, ORune); rune.enabled = false;
            rune.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PotionPalsVfxBuilder.MatVFX + "/MAT_VFX_MagicRing.mat") ?? rune.sharedMaterial;
            var stars = PS("MagicStars", magicRoot, PotionPalsVfxBuilder.MatVFX + "/MAT_VFX_Star.mat", OMagic, maxParticles: 40, sizeGrow: false, gravity: 0f, burstSpeed: 2.4f, size: 0.16f, life: 0.7f, color: new Color(1f, 0.85f, 0.4f));
            var dust = PS("MagicDust", magicRoot, PotionPalsVfxBuilder.MatVFX + "/MAT_VFX_Dust.mat", OMagic, maxParticles: 40, sizeGrow: false, gravity: 0f, burstSpeed: 0.8f, size: 0.1f, life: 0.6f, color: new Color(0.8f, 0.6f, 1f));
            var sparkles = PS("Sparkles", magicRoot, PotionPalsVfxBuilder.MatVFX + "/MAT_VFX_Sparkle.mat", OMagic + 1, maxParticles: 60, sizeGrow: false, gravity: 0f, burstSpeed: 1.4f, size: 0.12f, life: 0.6f, color: new Color(1f, 0.9f, 0.5f));

            // ---------------------------------------------------------- secondary motion (leaf bones the Animator never keys)
            T Find<T>(Transform[] arr, string suffix) where T : Object => arr.FirstOrDefault(t => t.name.EndsWith(suffix)) as T;
            var swing = new List<CryingCatSecondaryMotion.SwayBone>
            {
                Sway(Find<Transform>(hatBones, "HatTip"), 3.5f, 0.55f, 0.1f, 0.05f, 4f, 16f),
                Sway(Find<Transform>(hatBones, "HatStar"), 6f, 0.8f, 0.35f, 0.09f, 7f, 24f),
                Sway(Find<Transform>(hatBones, "HatCrown"), 1.2f, 0.5f, 0.2f, 0.02f, 1.5f, 6f),
                Sway(Find<Transform>(tailBones, "TailMid"), 4f, 0.45f, 0.6f, 0.04f, 3f, 14f),
                Sway(Find<Transform>(tailBones, "TailTip"), 6f, 0.45f, 0.85f, 0.06f, 4f, 18f),
                Sway(Find<Transform>(capeBones, "HemL"), 2f, 0.7f, 0.15f, 0.03f, 5f, 8f),
                Sway(Find<Transform>(capeBones, "HemM"), 1.5f, 0.65f, 0.4f, 0.03f, 4f, 6f),
                Sway(Find<Transform>(capeBones, "HemR"), 2f, 0.75f, 0.7f, 0.03f, 5f, 8f),
                Sway(Find<Transform>(capeBackBones, "BackL"), 2.5f, 0.5f, 0.25f, 0.03f, 5f, 9f),
                Sway(Find<Transform>(capeBackBones, "BackR"), 2.5f, 0.55f, 0.75f, 0.03f, 5f, 9f),
            };
            {
                var so = new SerializedObject(sec);
                var arr = so.FindProperty("bones");
                arr.arraySize = swing.Count;
                for (int i = 0; i < swing.Count; i++)
                {
                    var e = arr.GetArrayElementAtIndex(i); var b = swing[i];
                    e.FindPropertyRelative("bone").objectReferenceValue = b.bone;
                    e.FindPropertyRelative("idleAmplitude").floatValue = b.idleAmplitude;
                    e.FindPropertyRelative("idleFrequency").floatValue = b.idleFrequency;
                    e.FindPropertyRelative("phase").floatValue = b.phase;
                    e.FindPropertyRelative("inertia").floatValue = b.inertia;
                    e.FindPropertyRelative("drag").floatValue = b.drag;
                    e.FindPropertyRelative("maxAngle").floatValue = b.maxAngle;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // ---------------------------------------------------------- wiring
            {
                var so = new SerializedObject(expr);
                so.FindProperty("eyes").objectReferenceValue = rEyes;
                so.FindProperty("browLeft").objectReferenceValue = rBrowL; so.FindProperty("browRight").objectReferenceValue = rBrowR;
                so.FindProperty("eyesGhost").objectReferenceValue = eyesGhost; so.FindProperty("muzzleGhost").objectReferenceValue = muzzleGhost;
                so.FindProperty("muzzle").objectReferenceValue = rMuzzle; so.FindProperty("mouth").objectReferenceValue = rMouth;
                so.FindProperty("armLeft").objectReferenceValue = rArmL; so.FindProperty("armRight").objectReferenceValue = rArmR;
                so.FindProperty("blush").objectReferenceValue = blush;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            {
                var so = new SerializedObject(ctrl);
                so.FindProperty("animator").objectReferenceValue = animator; so.FindProperty("expressions").objectReferenceValue = expr;
                so.FindProperty("tears").objectReferenceValue = tears; so.FindProperty("secondary").objectReferenceValue = sec;
                so.FindProperty("characterRoot").objectReferenceValue = charRoot;
                so.FindProperty("wandRoot").objectReferenceValue = wandRoot; so.FindProperty("wandTip").objectReferenceValue = wandTip;
                so.FindProperty("rune").objectReferenceValue = rune; so.FindProperty("hatStarGlow").objectReferenceValue = hatGlow;
                so.FindProperty("magicStars").objectReferenceValue = stars; so.FindProperty("magicDust").objectReferenceValue = dust;
                so.FindProperty("sparkles").objectReferenceValue = sparkles;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = uiLayer;
            log.Add("PF_CryingWizardCat: skeleton " + skel.GetComponentsInChildren<Transform>(true).Length + " transforms; Sprite Skin on Head, Hat, Body, CapeFront, CapeBack, Tail; rigid: eyes, brows, muzzle, mouth, blush, whiskers, arms (Sprite Resolver), paw pads, wand");
            return root;
        }

        static CryingCatSecondaryMotion.SwayBone Sway(Transform bone, float amp, float freq, float phase, float inertia, float drag, float max) =>
            new CryingCatSecondaryMotion.SwayBone { bone = bone, idleAmplitude = amp, idleFrequency = freq, phase = phase, inertia = inertia, drag = drag, maxAngle = max };

        /// <summary>Emit-only particle system (EmitParams, local space, hierarchy scaling, unscaled time). Built inactive.</summary>
        static ParticleSystem PS(string name, Transform parent, string mat, int order, int maxParticles, bool sizeGrow, float gravity,
            float burstSpeed = 0f, float size = 0.1f, float life = 0.5f, Color? color = null)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.useUnscaledTime = true;
            main.maxParticles = maxParticles;
            main.startSize = size; main.startLifetime = life;
            main.startSpeed = burstSpeed;
            main.startColor = color ?? Color.white;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
            var sh = ps.shape; sh.enabled = burstSpeed > 0f; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.05f; sh.radiusThickness = 1f;
            if (gravity > 0f)
            {
                var f = ps.forceOverLifetime; f.enabled = true; f.space = ParticleSystemSimulationSpace.Local;
                f.x = 0f; f.y = -gravity; f.z = 0f;
            }
            if (burstSpeed > 0f)
            {
                var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.dampen = 0.12f; lv.limit = 0f;
            }
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.85f, 0.65f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = sizeGrow ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1.2f)) : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.55f));
            var rol = ps.rotationOverLifetime; rol.enabled = !sizeGrow; rol.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(mat);
            r.renderMode = ParticleSystemRenderMode.Billboard;
            Sort(r, order);
            r.maxParticleSize = 5f;
            go.SetActive(true);
            return ps;
        }

        // ================================================================== animation
        sealed class Clip
        {
            public string name; public float length; public bool loop;
            public readonly List<(string path, Type type, string prop, (float t, float v)[] keys, bool stepped)> curves = new List<(string, Type, string, (float, float)[], bool)>();
            public readonly List<AnimationEvent> events = new List<AnimationEvent>();
        }

        static AnimatorController BuildAnimator(GameObject root, List<string> log)
        {
            var t = root.transform;
            string PathOf(Transform x) => AnimationUtility.CalculateTransformPath(x, t);
            Transform F(string name) => t.GetComponentsInChildren<Transform>(true).First(x => x.name == name);
            var rest = new Dictionary<string, (Vector3 pos, float rot, Vector3 scale)>();
            void Rest(string n) { var x = F(n); rest[n] = (x.localPosition, x.localEulerAngles.z, x.localScale); }
            string[] keyed = { "CharacterRoot", "BodyBone", "ChestBone", "HeadBone", "HatBone", "CapeBone", "ShoulderLeftBone", "ShoulderRightBone", "ArmRightBone", "TailBaseBone", "Head_EarL", "Head_EarR", "MagicWand", "Muzzle" };
            foreach (var n in keyed) Rest(n);
            rest["MagicWand"] = (rest["MagicWand"].pos, rest["MagicWand"].rot, Vector3.one); // hidden at rest (scale 0): wand keys are absolute
            int armRestOrder = F("ArmRight").GetComponent<SpriteRenderer>().sortingOrder;

            Clip New(string name, float len, bool loop = false) => new Clip { name = name, length = len, loop = loop };
            // helpers (offsets from the rest pose; scale is a multiplier)
            void Pos(Clip c, string n, int axis, params (float, float)[] k) { var r = rest[n]; c.curves.Add((PathOf(F(n)), typeof(Transform), "m_LocalPosition." + "xyz"[axis], k.Select(q => (q.Item1, r.pos[axis] + q.Item2)).ToArray(), false)); }
            void Rot(Clip c, string n, params (float, float)[] k) { var r = rest[n]; c.curves.Add((PathOf(F(n)), typeof(Transform), "localEulerAnglesRaw.z", k.Select(q => (q.Item1, Wrap(r.rot) + q.Item2)).ToArray(), false)); }
            void Scl(Clip c, string n, int axis, params (float, float)[] k) { var r = rest[n]; c.curves.Add((PathOf(F(n)), typeof(Transform), "m_LocalScale." + "xyz"[axis], k.Select(q => (q.Item1, r.scale[axis] * q.Item2)).ToArray(), false)); }
            void Uni(Clip c, string n, params (float, float)[] k) { Scl(c, n, 0, k); Scl(c, n, 1, k); }
            void Tear(Clip c, params (float, float)[] k) => c.curves.Add(("TearVFXRoot", typeof(CryingCatTearVfxController), "tearFlow", k, false));
            void ArmOrder(Clip c, params (float, float)[] k) => c.curves.Add((PathOf(F("ArmRight")), typeof(SpriteRenderer), "m_SortingOrder", k, true));
            void Ev(Clip c, float time, string fn, string arg) => c.events.Add(new AnimationEvent { time = time, functionName = fn, stringParameter = arg });
            void Jaw(Clip c, params (float, float)[] k) { Scl(c, "Muzzle", 1, k); Scl(c, "Muzzle", 0, k.Select(q => (q.Item1, 1f + (q.Item2 - 1f) * 0.35f)).ToArray()); }
            void Breath(Clip c, params (float, float)[] k) { Scl(c, "ChestBone", 1, k); Scl(c, "ChestBone", 0, k.Select(q => (q.Item1, 1f - (q.Item2 - 1f) * 0.4f)).ToArray()); }
            void Ears(Clip c, params (float, float)[] k) { Rot(c, "Head_EarL", k); Rot(c, "Head_EarR", k.Select(q => (q.Item1, -q.Item2)).ToArray()); }
            void Shoulders(Clip c, float lag, params (float, float)[] k) { Pos(c, "ShoulderLeftBone", 1, k); Pos(c, "ShoulderRightBone", 1, k.Select(q => (Mathf.Min(q.Item1 + (q.Item1 > 0 ? lag : 0f), c.length), q.Item2)).ToArray()); }

            var clips = new List<Clip>();

            var entrance = New("Anim_Cat_DefeatEntrance", 0.36f); clips.Add(entrance);
            Uni(entrance, "CharacterRoot", (0f, 0.82f), (0.18f, 1.05f), (0.36f, 1f));
            Pos(entrance, "HeadBone", 1, (0f, 0f), (0.12f, 0.05f), (0.36f, -0.02f));
            Rot(entrance, "HeadBone", (0f, 0f), (0.12f, -3f), (0.36f, 2f));
            Ears(entrance, (0f, -6f), (0.12f, -9f), (0.36f, 8f));
            Tear(entrance, (0f, 0f), (0.36f, 0f));
            Ev(entrance, 0f, "Expr", "Surprised"); Ev(entrance, 0f, "ArmL", "Rest"); Ev(entrance, 0f, "ArmR", "Rest"); Ev(entrance, 0.24f, "Expr", "Sad");

            var sad = New("Anim_Cat_SadReaction", 0.45f); clips.Add(sad);
            Pos(sad, "HeadBone", 1, (0f, -0.02f), (0.45f, -0.05f));
            Rot(sad, "HeadBone", (0f, 2f), (0.45f, 4f));
            Shoulders(sad, 0f, (0f, 0f), (0.45f, -0.03f));
            Rot(sad, "ShoulderLeftBone", (0f, 0f), (0.45f, 8f)); Rot(sad, "ShoulderRightBone", (0f, 0f), (0.45f, -8f));
            Ears(sad, (0f, 8f), (0.45f, 16f));
            Rot(sad, "TailBaseBone", (0f, 0f), (0.45f, -8f));
            Breath(sad, (0f, 1f), (0.2f, 1.015f), (0.45f, 0.99f));
            Tear(sad, (0f, 0f), (0.25f, 0.15f), (0.45f, 0.5f));
            Ev(sad, 0.1f, "Expr", "WateryEyes");

            var loop = New("Anim_Cat_CryingLoop", 1.8f, true); clips.Add(loop);
            Breath(loop, (0f, 1f), (0.25f, 1.02f), (0.5f, 1.025f), (0.75f, 1f), (1f, 1.018f), (1.25f, 1.024f), (1.5f, 1f), (1.8f, 1f));
            Pos(loop, "HeadBone", 1, (0f, -0.05f), (0.25f, -0.02f), (0.5f, -0.01f), (0.75f, -0.06f), (1f, -0.04f), (1.25f, -0.015f), (1.5f, -0.05f), (1.8f, -0.05f));
            Rot(loop, "HeadBone", (0f, 4f), (0.25f, 1f), (0.5f, -1.5f), (0.75f, 5f), (1f, 2.5f), (1.25f, -1f), (1.5f, 3f), (1.8f, 4f));
            Shoulders(loop, 0.06f, (0f, -0.03f), (0.3f, 0f), (0.55f, 0.005f), (0.8f, -0.03f), (1.3f, 0.004f), (1.55f, -0.03f), (1.8f, -0.03f));
            Rot(loop, "ShoulderLeftBone", (0f, 8f), (0.5f, 11f), (0.95f, 28f), (1.2f, 44f), (1.45f, 22f), (1.8f, 8f)); // a paw drifts up to the chin
            Jaw(loop, (0f, 1f), (0.25f, 1.06f), (0.5f, 1.1f), (0.75f, 0.95f), (1f, 1f), (1.25f, 1.08f), (1.5f, 0.96f), (1.8f, 1f));
            Rot(loop, "ShoulderRightBone", (0f, -8f), (0.55f, -10f), (1.05f, -7f), (1.35f, -10f), (1.8f, -8f));
            Rot(loop, "Head_EarL", (0f, 16f), (0.33f, 13f), (0.58f, 17f), (0.83f, 19f), (1.08f, 15f), (1.33f, 13f), (1.58f, 18f), (1.8f, 16f));
            Rot(loop, "Head_EarR", (0f, -16f), (0.35f, -14f), (0.6f, -18f), (0.85f, -19f), (1.1f, -15f), (1.35f, -13f), (1.6f, -17f), (1.8f, -16f));
            Rot(loop, "TailBaseBone", (0f, -8f), (0.9f, -3f), (1.8f, -8f));
            Rot(loop, "HatBone", (0f, 0f), (0.33f, -1.5f), (0.58f, 1f), (0.85f, 2f), (1.33f, -1.5f), (1.6f, 1.5f), (1.8f, 0f));
            Rot(loop, "CapeBone", (0f, 0f), (0.4f, 1f), (0.9f, -1f), (1.4f, 1f), (1.8f, 0f));
            Tear(loop, (0f, 0.8f), (0.25f, 0.95f), (0.5f, 1.15f), (0.75f, 0.9f), (1f, 0.85f), (1.25f, 1.2f), (1.5f, 0.9f), (1.8f, 0.8f));
            Ev(loop, 0f, "Expr", "Crying"); Ev(loop, 0.22f, "Expr", "HeavyCrying"); Ev(loop, 0.68f, "Expr", "Crying"); Ev(loop, 1.2f, "Expr", "HeavyCrying"); Ev(loop, 1.55f, "Expr", "Crying");

            var heavy = New("Anim_Cat_HeavySobbing", 1f); clips.Add(heavy);
            Breath(heavy, (0f, 1f), (0.3f, 1.035f), (0.5f, 1.04f), (0.7f, 1f), (1f, 1f));
            Shoulders(heavy, 0.05f, (0f, -0.03f), (0.3f, 0.03f), (0.5f, 0.035f), (0.7f, -0.02f), (1f, -0.03f));
            Pos(heavy, "HeadBone", 1, (0f, -0.05f), (0.35f, 0f), (0.55f, 0.02f), (0.75f, -0.06f), (1f, -0.05f));
            Rot(heavy, "HeadBone", (0f, 4f), (0.35f, -1f), (0.55f, -5f), (0.8f, 5f), (1f, 4f));
            Ears(heavy, (0f, 16f), (0.4f, 12f), (0.65f, 20f), (1f, 16f));
            // both paws come up to the face on the big sob (left a little before right)
            Rot(heavy, "ShoulderLeftBone", (0f, 8f), (0.32f, 58f), (0.6f, 64f), (0.92f, 8f)); Rot(heavy, "ShoulderRightBone", (0f, -8f), (0.38f, -56f), (0.66f, -62f), (1f, -8f));
            Jaw(heavy, (0f, 1f), (0.3f, 1.04f), (0.5f, 1.14f), (0.7f, 0.97f), (1f, 1f));
            Rot(heavy, "TailBaseBone", (0f, -8f), (0.5f, -4f), (1f, -8f));
            Rot(heavy, "HatBone", (0f, 0f), (0.45f, -3f), (0.7f, 2.5f), (1f, 0f));
            Rot(heavy, "CapeBone", (0f, 0f), (0.5f, 1.5f), (1f, 0f));
            Tear(heavy, (0f, 0.8f), (0.3f, 1f), (0.5f, 1.5f), (0.7f, 1.2f), (1f, 0.85f));
            Ev(heavy, 0f, "Expr", "HeavyCrying"); Ev(heavy, 0.45f, "Fx", "SobBurst"); Ev(heavy, 0.8f, "Expr", "Crying");

            var look = New("Anim_Cat_LookAtPlayer", 0.75f); clips.Add(look);
            Pos(look, "HeadBone", 1, (0f, -0.05f), (0.2f, 0.02f), (0.6f, 0.02f), (0.75f, -0.03f));
            Rot(look, "HeadBone", (0f, 4f), (0.2f, -2f), (0.6f, -1f), (0.75f, 3f));
            Ears(look, (0f, 16f), (0.25f, 13f), (0.75f, 15f));
            Breath(look, (0f, 1f), (0.35f, 1.012f), (0.75f, 1f));
            Shoulders(look, 0f, (0f, -0.02f), (0.75f, -0.02f));
            Rot(look, "ShoulderLeftBone", (0f, 8f), (0.75f, 8f)); Rot(look, "ShoulderRightBone", (0f, -8f), (0.75f, -8f));
            Rot(look, "TailBaseBone", (0f, -6f), (0.75f, -6f));
            Tear(look, (0f, 0.8f), (0.2f, 0.45f), (0.6f, 0.45f), (0.75f, 0.7f));
            Ev(look, 0.1f, "Expr", "Sad"); Ev(look, 0.38f, "Expr", "Blink"); Ev(look, 0.46f, "Expr", "Sad"); Ev(look, 0.68f, "Expr", "Crying");

            var hope = New("Anim_Cat_HopefulIdle", 1.2f, true); clips.Add(hope);
            Pos(hope, "HeadBone", 1, (0f, 0f), (0.6f, 0.015f), (1.2f, 0f));
            Rot(hope, "HeadBone", (0f, -1f), (0.6f, 0f), (1.2f, -1f));
            Ears(hope, (0f, 6f), (0.6f, 4f), (1.2f, 6f));
            Breath(hope, (0f, 1f), (0.6f, 1.012f), (1.2f, 1f));
            Rot(hope, "ShoulderLeftBone", (0f, 6f), (1.2f, 6f)); Rot(hope, "ShoulderRightBone", (0f, -6f), (1.2f, -6f));
            Rot(hope, "TailBaseBone", (0f, -2f), (0.6f, 2f), (1.2f, -2f));
            Tear(hope, (0f, 0.15f), (1.2f, 0.15f));
            Ev(hope, 0f, "Expr", "Hopeful");

            var wipe = New("Anim_Cat_WipeTears", 0.4f); clips.Add(wipe);
            // Arm_Wipe paw up to the cheek, two little rubs, head leans into the paw, ears lift as it lowers
            Tear(wipe, (0f, 0.2f), (0.2f, 0.06f), (0.4f, 0f));
            Pos(wipe, "ShoulderRightBone", 1, (0f, 0f), (0.1f, 0.2f), (0.3f, 0.2f), (0.4f, 0.03f));
            Pos(wipe, "ShoulderRightBone", 0, (0f, 0f), (0.1f, -0.06f), (0.3f, -0.06f), (0.4f, 0f));
            Rot(wipe, "ShoulderRightBone", (0f, 0f), (0.1f, 166f), (0.17f, 177f), (0.24f, 160f), (0.31f, 173f), (0.4f, 10f));
            Uni(wipe, "ArmRightBone", (0f, 1f), (0.1f, 1.32f), (0.31f, 1.32f), (0.4f, 1f));
            ArmOrder(wipe, (0f, BaseOrder + OArmFront), (0.36f, armRestOrder));
            Pos(wipe, "HeadBone", 1, (0f, 0f), (0.15f, 0.02f), (0.4f, 0.015f));
            Rot(wipe, "HeadBone", (0f, -1f), (0.2f, -5f), (0.4f, 0f));
            Ears(wipe, (0f, 8f), (0.3f, 4f), (0.4f, -2f));
            Ev(wipe, 0f, "ArmR", "Wipe"); Ev(wipe, 0.05f, "Expr", "Wipe"); Ev(wipe, 0.2f, "Fx", "WipeSplash"); Ev(wipe, 0.34f, "ArmR", "Rest"); Ev(wipe, 0.35f, "Expr", "Relieved");

            var happy = New("Anim_Cat_HappyReaction", 0.28f); clips.Add(happy);
            Ears(happy, (0f, 2f), (0.105f, -10f), (0.28f, -6f));
            Pos(happy, "HeadBone", 1, (0f, 0.01f), (0.088f, 0.06f), (0.28f, 0.03f));
            Rot(happy, "HeadBone", (0f, 0f), (0.088f, -4f), (0.175f, 3f), (0.28f, 0f));
            Breath(happy, (0f, 1f), (0.088f, 1.03f), (0.28f, 1f));
            Rot(happy, "ShoulderLeftBone", (0f, 4f), (0.28f, 4f)); Rot(happy, "ShoulderRightBone", (0f, -4f), (0.28f, -4f));
            Rot(happy, "TailBaseBone", (0f, 0f), (0.07f, 12f), (0.14f, -6f), (0.21f, 10f), (0.28f, 0f));
            Uni(happy, "CharacterRoot", (0f, 1f), (0.088f, 1.04f), (0.28f, 1f));
            Tear(happy, (0f, 0f), (0.28f, 0f));
            Ev(happy, 0f, "Expr", "Happy"); Ev(happy, 0.018f, "Fx", "Sparkle");

            var magic = New("Anim_Cat_MagicRevival", 0.5f); clips.Add(magic);
            Pos(magic, "ShoulderRightBone", 1, (0f, 0f), (0.081f, 0.12f), (0.5f, 0.08f));
            Pos(magic, "ShoulderRightBone", 0, (0f, 0f), (0.081f, 0.04f), (0.5f, 0.04f));
            Rot(magic, "ShoulderRightBone", (0f, -4f), (0.121f, 105f), (0.226f, 95f), (0.306f, 178f), (0.363f, 168f), (0.5f, 160f));
            ArmOrder(magic, (0f, BaseOrder + OArmFront), (0.5f, BaseOrder + OArmFront));
            Uni(magic, "MagicWand", (0f, 0f), (0.065f, 0f), (0.161f, 1.1f), (0.21f, 1f), (0.5f, 1f));
            Rot(magic, "MagicWand", (0f, -10f), (0.306f, 10f), (0.5f, 5f));
            Pos(magic, "HeadBone", 1, (0f, 0.02f), (0.306f, 0.04f), (0.5f, 0.03f));
            Rot(magic, "HeadBone", (0f, 0f), (0.226f, -3f), (0.323f, 4f), (0.5f, 2f));
            Breath(magic, (0f, 1f), (0.226f, 1.02f), (0.363f, 0.99f), (0.5f, 1f));
            Ears(magic, (0f, -6f), (0.5f, -6f));
            Rot(magic, "TailBaseBone", (0f, 0f), (0.242f, 8f), (0.403f, -6f), (0.5f, 0f));
            Tear(magic, (0f, 0f), (0.5f, 0f));
            Ev(magic, 0f, "Expr", "Happy"); Ev(magic, 0f, "ArmR", "Rest"); Ev(magic, 0.081f, "Fx", "WandIn"); Ev(magic, 0.177f, "Fx", "Charge"); Ev(magic, 0.306f, "Fx", "Cast");

            var happyIdle = New("Anim_Cat_HappyIdle", 0.8f, true); clips.Add(happyIdle);
            Pos(happyIdle, "ShoulderRightBone", 1, (0f, 0.08f), (0.8f, 0.08f));
            Pos(happyIdle, "ShoulderRightBone", 0, (0f, 0.04f), (0.8f, 0.04f));
            Rot(happyIdle, "ShoulderRightBone", (0f, 160f), (0.4f, 166f), (0.8f, 160f));
            ArmOrder(happyIdle, (0f, BaseOrder + OArmFront), (0.8f, BaseOrder + OArmFront));
            Uni(happyIdle, "MagicWand", (0f, 1f), (0.8f, 1f));
            Rot(happyIdle, "MagicWand", (0f, 5f), (0.8f, 5f));
            Pos(happyIdle, "HeadBone", 1, (0f, 0.03f), (0.4f, 0.045f), (0.8f, 0.03f));
            Ears(happyIdle, (0f, -6f), (0.4f, -8f), (0.8f, -6f));
            Rot(happyIdle, "TailBaseBone", (0f, -6f), (0.4f, 8f), (0.8f, -6f));
            Tear(happyIdle, (0f, 0f), (0.8f, 0f));
            Ev(happyIdle, 0f, "Expr", "Happy");

            var timeout = New("Anim_Cat_TimeoutDisappointed", 0.25f); clips.Add(timeout);
            Pos(timeout, "HeadBone", 1, (0f, -0.05f), (0.25f, -0.09f));
            Rot(timeout, "HeadBone", (0f, 4f), (0.25f, 7f));
            Ears(timeout, (0f, 16f), (0.25f, 22f));
            Shoulders(timeout, 0f, (0f, -0.03f), (0.25f, -0.045f));
            Uni(timeout, "CharacterRoot", (0f, 1f), (0.25f, 0.96f));
            Tear(timeout, (0f, 0.6f), (0.25f, 0.2f));
            Ev(timeout, 0f, "Expr", "Trembling");

            var exit = New("Anim_Cat_Exit", 0.2f); clips.Add(exit);
            Tear(exit, (0f, 0f), (0.2f, 0f));

            // ---------------------------------------------------------- write clips (every clip keys the full property set)
            var allBindings = clips.SelectMany(c => c.curves.Select(k => (k.path, k.type, k.prop, k.stepped))).Distinct().ToList();
            var assets = new Dictionary<string, AnimationClip>();
            foreach (var c in clips)
            {
                string path = AnimFolder + "/" + c.name + ".anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (clip == null) { clip = new AnimationClip { name = c.name }; AssetDatabase.CreateAsset(clip, path); }
                clip.ClearCurves();
                clip.frameRate = 60f;
                foreach (var b in allBindings)
                {
                    var own = c.curves.FirstOrDefault(k => k.path == b.path && k.type == b.type && k.prop == b.prop);
                    (float t, float v)[] keys = own.keys ?? new[] { (0f, RestValue(t, b.path, b.type, b.prop)), (c.length, RestValue(t, b.path, b.type, b.prop)) };
                    var curve = new AnimationCurve(keys.Select(k => new Keyframe(k.t, k.v)).ToArray());
                    for (int i = 0; i < curve.length; i++)
                    {
                        var mode = b.stepped ? AnimationUtility.TangentMode.Constant : AnimationUtility.TangentMode.ClampedAuto;
                        AnimationUtility.SetKeyLeftTangentMode(curve, i, mode);
                        AnimationUtility.SetKeyRightTangentMode(curve, i, mode);
                    }
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(b.path, b.type, b.prop), curve);
                    if (b.prop == "localEulerAnglesRaw.z") // Euler curves need all three components
                    {
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(b.path, b.type, "localEulerAnglesRaw.x"), AnimationCurve.Constant(0f, c.length, 0f));
                        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(b.path, b.type, "localEulerAnglesRaw.y"), AnimationCurve.Constant(0f, c.length, 0f));
                    }
                }
                AnimationUtility.SetAnimationEvents(clip, c.events.OrderBy(e => e.time).ToArray());
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = c.loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
                assets[c.name] = clip;
            }
            log.Add("Clips (60 fps): " + string.Join(", ", clips.Select(c => c.name + " " + c.length.ToString("0.00") + "s" + (c.loop ? " loop" : ""))));

            // ---------------------------------------------------------- controller
            // reuse the asset (stable GUID, references keep working); its states / parameters are regenerated
            var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ac == null) ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var p in ac.parameters.ToArray()) ac.RemoveParameter(p);
            {
                var old = ac.layers[0].stateMachine;
                foreach (var t0 in old.anyStateTransitions.ToArray()) old.RemoveAnyStateTransition(t0);
                foreach (var s0 in old.states.ToArray()) old.RemoveState(s0.state);
            }
            ac.AddParameter("IsCrying", AnimatorControllerParameterType.Bool);
            ac.AddParameter("CryIntensity", AnimatorControllerParameterType.Float);
            foreach (var p in new[] { "ReviveRequested", "ReviveSucceeded", "ReviveFailed", "CountdownExpired", "ExitRequested", "HeavySob", "LookAtPlayer" }) ac.AddParameter(p, AnimatorControllerParameterType.Trigger);
            ac.AddParameter("IsWaiting", AnimatorControllerParameterType.Bool);
            var sm = ac.layers[0].stateMachine;
            AnimatorState St(string name, string clip, Vector2 pos)
            {
                var s = sm.AddState(name, new Vector3(pos.x, pos.y, 0f));
                s.motion = assets[clip]; s.writeDefaultValues = true;
                return s;
            }
            var sEntrance = St("Entrance", "Anim_Cat_DefeatEntrance", new Vector2(250, 0));
            var sSad = St("SadReaction", "Anim_Cat_SadReaction", new Vector2(250, 80));
            var sLoop = St("CryingLoop", "Anim_Cat_CryingLoop", new Vector2(250, 160));
            var sHeavy = St("HeavySobbing", "Anim_Cat_HeavySobbing", new Vector2(550, 120));
            var sLook = St("LookAtPlayer", "Anim_Cat_LookAtPlayer", new Vector2(550, 200));
            var sHope = St("HopefulIdle", "Anim_Cat_HopefulIdle", new Vector2(0, 260));
            var sWipe = St("WipeTears", "Anim_Cat_WipeTears", new Vector2(250, 320));
            var sHappy = St("HappyReaction", "Anim_Cat_HappyReaction", new Vector2(250, 400));
            var sMagic = St("MagicRevival", "Anim_Cat_MagicRevival", new Vector2(250, 480));
            var sHappyIdle = St("HappyIdle", "Anim_Cat_HappyIdle", new Vector2(250, 560));
            var sTimeout = St("TimeoutDisappointed", "Anim_Cat_TimeoutDisappointed", new Vector2(550, 320));
            var sExit = St("Exit", "Anim_Cat_Exit", new Vector2(550, 400));
            sm.defaultState = sEntrance;
            // slow, natural crying: the sad / crying states play below real time (the countdown is sized for it)
            sEntrance.speed = 0.8f; sSad.speed = 0.65f; sLoop.speed = 0.65f; sHeavy.speed = 0.7f; sLook.speed = 0.7f; sHope.speed = 0.8f;
            void Next(AnimatorState a, AnimatorState b, float dur)
            {
                var tr = a.AddTransition(b); tr.hasExitTime = true; tr.exitTime = 1f; tr.duration = dur; tr.hasFixedDuration = true;
            }
            void On(AnimatorState a, AnimatorState b, string trigger, float dur)
            {
                var tr = a.AddTransition(b); tr.hasExitTime = false; tr.duration = dur; tr.hasFixedDuration = true;
                tr.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            }
            void Any(AnimatorState b, string trigger, float dur)
            {
                var tr = sm.AddAnyStateTransition(b); tr.hasExitTime = false; tr.duration = dur; tr.hasFixedDuration = true; tr.canTransitionToSelf = false;
                tr.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            }
            Next(sEntrance, sSad, 0.05f); Next(sSad, sLoop, 0.08f);
            On(sLoop, sHeavy, "HeavySob", 0.25f); Next(sHeavy, sLoop, 0.25f);
            On(sLoop, sLook, "LookAtPlayer", 0.25f); Next(sLook, sLoop, 0.25f);
            On(sHope, sLoop, "ReviveFailed", 0.15f);
            Next(sWipe, sHappy, 0.04f); Next(sHappy, sMagic, 0.04f); Next(sMagic, sHappyIdle, 0.06f);
            // high priority, never waiting for the crying loop to finish
            Any(sWipe, "ReviveSucceeded", 0.08f);
            Any(sTimeout, "CountdownExpired", 0.06f);
            Any(sHope, "ReviveRequested", 0.15f);
            Any(sExit, "ExitRequested", 0.1f);
            EditorUtility.SetDirty(ac);
            log.Add("AC_CryingWizardCat: 12 states (Entrance, SadReaction, CryingLoop, HeavySobbing, LookAtPlayer, HopefulIdle, WipeTears, HappyReaction, MagicRevival, HappyIdle, TimeoutDisappointed, Exit)");
            return ac;
        }

        static float Wrap(float deg) { deg %= 360f; if (deg > 180f) deg -= 360f; if (deg < -180f) deg += 360f; return deg; }

        static float RestValue(Transform root, string path, Type type, string prop)
        {
            var t = string.IsNullOrEmpty(path) ? root : root.Find(path);
            if (t == null) return 0f;
            if (type == typeof(CryingCatTearVfxController)) return 0f;
            if (type == typeof(SpriteRenderer)) return t.GetComponent<SpriteRenderer>().sortingOrder;
            if (prop.StartsWith("m_LocalPosition.")) return t.localPosition["xyz".IndexOf(prop[prop.Length - 1])];
            if (prop.StartsWith("m_LocalScale.")) return t.localScale["xyz".IndexOf(prop[prop.Length - 1])];
            if (prop == "localEulerAnglesRaw.z") return Wrap(t.localEulerAngles.z);
            return 0f;
        }

        // ================================================================== atlas
        static void BuildAtlas(List<string> log)
        {
            var objs = Rigid.Select(r => r.rel).Concat(Skins.Select(sk => sk.rel))
                .Where(rel => !rel.Contains("Tear_Stream_Wide") && !rel.Contains("Tear_Drop_Medium") && !rel.Contains("Tear_Ripple")) // material textures stay outside
                .Select(rel => (Object)S(rel)).Where(o => o != null).ToArray();
            var existing = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AtlasPath);
            if (existing != null)
            {
                // add only what is missing (never removes anything)
                var packed = new HashSet<Object>(existing.GetPackables());
                var missing = objs.Where(o => !packed.Contains(o)).ToArray();
                if (missing.Length > 0) { var ea = SpriteAtlasAsset.Load(AtlasPath); ea.Add(missing); SpriteAtlasAsset.Save(ea, AtlasPath); AssetDatabase.ImportAsset(AtlasPath); }
                log.Add("SA_CryingWizardCat: +" + missing.Length + " sprites");
                return;
            }
            var a = new SpriteAtlasAsset();
            a.Add(objs);
            SpriteAtlasAsset.Save(a, AtlasPath);
            AssetDatabase.ImportAsset(AtlasPath);
            var imp = AssetImporter.GetAtPath(AtlasPath) as SpriteAtlasImporter;
            if (imp != null)
            {
                imp.includeInBuild = true;
                imp.packingSettings = new SpriteAtlasPackingSettings { enableRotation = false, enableTightPacking = false, padding = 4, blockOffset = 1, enableAlphaDilation = true };
                imp.textureSettings = new SpriteAtlasTextureSettings { generateMipMaps = false, filterMode = FilterMode.Bilinear, sRGB = true, readable = false };
                var android = imp.GetPlatformSettings("Android");
                android.overridden = true; android.format = TextureImporterFormat.ASTC_6x6; android.maxTextureSize = 2048; android.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SetPlatformSettings(android);
                imp.SaveAndReimport();
            }
            log.Add("SA_CryingWizardCat atlas (" + objs.Length + " textures; Android ASTC 6x6; tear textures used by materials stay outside)");
        }
    }
}

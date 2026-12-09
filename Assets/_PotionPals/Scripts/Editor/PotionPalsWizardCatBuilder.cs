using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.WizardCat;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Wizard Cat brewing character (idempotent). The parts are cut from the source sheet by Tools/WizardCatExtractor
    /// (component labelling, see its parts.json). This tool configures their import settings, packs SA_WizardCat, validates
    /// the parts and saves two prefabs:
    /// <list type="bullet">
    /// <item>PF_WizardCatBrewing — the character (tail, capes, body, both arms under the front cape, head with face swaps, hat).</item>
    /// <item>PF_WizardCatBrewingDiorama — floating platform, the nested cat, cauldron (flat potion surface inside the rim, drawn
    /// over the stick's bowl and the ingredients so they dip in), props, ingredients, chest anchor, VFX layer; the rig +
    /// animator live on its root (they drive layers in several branches of the hierarchy).</item>
    /// </list>
    /// Layout values are in UI units (one place: <see cref="L"/>), tuned against the reference illustration of the sheet.
    /// </summary>
    public static class PotionPalsWizardCatBuilder
    {
        public const string ArtRoot = PotionPalsPaths.Root + "/Art/WizardCat";
        public const string PrefabFolder = PotionPalsPaths.Root + "/Prefabs/WizardCat";
        public const string CatPrefab = PrefabFolder + "/PF_WizardCatBrewing.prefab";
        public const string DioramaPrefab = PrefabFolder + "/PF_WizardCatBrewingDiorama.prefab";
        public const string AtlasPath = PotionPalsArtPipeline.AtlasFolder + "/SA_WizardCat.spriteatlasv2";

        static string Art(string rel) => ArtRoot + "/" + rel + ".png";
        static Sprite S(string rel) => B.Sp(Art(rel));

        public static readonly string[] Expressions =
        {
            "Neutral", "WinkLeft", "Joy", "WinkRight", "Smile", "Focused", "Determined", "Curious", "Content", "Surprised", "EyesHalf", "EyesClosed",
        };

        /// <summary>Everything the rig uses (validated before building).</summary>
        public static IEnumerable<string> Required()
        {
            foreach (var e in Expressions) yield return Art("Characters/Head/Cat_Head_" + e);
            foreach (var p in new[]
            {
                "Characters/Hat/Cat_Hat_Main", "Characters/Hat/Cat_Hat_Front", "Characters/Ears/Cat_Ear_L_A", "Characters/Body/Cat_Body", "Characters/Cape/Cat_Cape_Front", "Characters/Cape/Cat_Cape_Back",
                "Characters/Arms/Cat_Arm_Reach", "Characters/Arms/Cat_Arm_Elbow", "Characters/Arms/Cat_Arm_Raised_A", "Characters/Arms/Cat_Arm_Raised_B",
                "Characters/Tail/Cat_Tail_D", "Cauldron/Cauldron_Body", "Cauldron/Potion_Liquid_A", "Cauldron/Potion_Liquid_B", "Props/Tools/Tool_Ladle", "Platform/Platform_Floating",
                "Platform/Platform_Crystal_A", "Platform/Platform_Crystal_B", "Props/Prop_Books", "Props/Prop_CrystalCluster",
                "Ingredients/Ingredient_Herbs", "Ingredients/Ingredient_Berries", "Ingredients/Ingredient_Mushroom", "Ingredients/Ingredient_Crystal",
                "Ingredients/Ingredient_Potion_Green", "Ingredients/Ingredient_Potion_Purple",
                "VFX/FX_Bubble_Green", "VFX/FX_Bubble_Clear", "VFX/FX_Steam_A", "VFX/FX_Steam_B", "VFX/FX_Sparkle_Gold_A", "VFX/FX_Sparkle_Gold_B",
                "VFX/FX_Sparkle_Purple_A", "VFX/FX_Star_Gold_A", "VFX/FX_MagicCircle", "VFX/FX_LightBeam", "VFX/FX_StarBurst", "VFX/FX_PotionPool", "VFX/FX_MagicRing",
            }) yield return Art(p);
        }

        // ------------------------------------------------------------------ layout (UI units, diorama space: origin at its centre)
        static class L
        {
            public static readonly Vector2 Platform = new Vector2(0, -205), PlatformSize = new Vector2(470, 294);
            public const float Surface = -96;                                  // top of the platform where things stand
            public static readonly Vector2 Cat = new Vector2(-34, Surface + 30); // the cat root (its hips), behind the cauldron
            public static readonly Vector2 Cauldron = new Vector2(40, Surface + 52), CauldronSize = new Vector2(214, 127);
            // inside of the cauldron rim, measured on Cauldron_Body (x 40..180, y 12..36 px from its top) → a flat potion surface
            public static readonly Vector2 Mouth = new Vector2(40, Surface + 92), MouthSize = new Vector2(142, 36);
            public static readonly Vector2 ChestAnchor = new Vector2(196, Surface + 46);
        }

        [MenuItem("Tools/Potion Pals/Wizard Cat/Build Wizard Cat Prefabs (Import, Atlas, Rig, Diorama)", priority = 160)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        [MenuItem("Tools/Potion Pals/Wizard Cat/Validate Wizard Cat Parts", priority = 161)]
        public static void ValidateMenu() { var e = Validate(); Debug.Log("[PotionPals] Wizard Cat parts: " + (e.Count == 0 ? "OK" : string.Join("\n", e))); }

        public static List<string> BuildAll()
        {
            var log = new List<string>();
            log.AddRange(ConfigureImports());
            var errors = Validate();
            if (errors.Count > 0) { log.Add("Wizard Cat parts missing: " + string.Join(", ", errors)); return log; }
            log.Add(BuildAtlas());
            PotionPalsArtPipeline.EnsureFolder(PrefabFolder);
            var temp = new GameObject("WizardCatBuild", typeof(RectTransform));
            try
            {
                var cat = BuildCat((RectTransform)temp.transform);
                PrefabUtility.SaveAsPrefabAsset(cat.gameObject, CatPrefab);
                Object.DestroyImmediate(cat.gameObject);
                var dio = BuildDiorama((RectTransform)temp.transform);
                PrefabUtility.SaveAsPrefabAsset(dio.gameObject, DioramaPrefab);
            }
            finally { Object.DestroyImmediate(temp); }
            AssetDatabase.SaveAssets();
            log.Add("Wizard Cat prefabs: " + CatPrefab + ", " + DioramaPrefab);
            return log;
        }

        // ================================================================== preview (editor only)
        /// <summary>
        /// Renders the diorama inside the Daily Magic Streak popup at a moment of an action (edit mode, nothing saved: the scene is
        /// re-opened afterwards). Used to review poses; returns the frames written.
        /// </summary>
        public static List<string> CapturePreview(string folder, params (CatAction action, float time)[] shots)
        {
            var written = new List<string>();
            var scenePath = PotionPalsPaths.MainScene;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
            try
            {
                var popup = Object.FindFirstObjectByType<PotionPals.UI.DailyStreakPopupController>(FindObjectsInactive.Include);
                var pso = new SerializedObject(popup); pso.FindProperty("audioManager").objectReferenceValue = null; pso.ApplyModifiedPropertiesWithoutUndo();
                popup.gameObject.SetActive(true);
                popup.GetComponent<CanvasGroup>().alpha = 1f;
                var dio = popup.transform.Find("Panel/Content/Diorama");
                WizardCatAnimator anim = dio.GetComponentInChildren<WizardCatAnimator>(true);
                if (anim == null)
                {
                    foreach (Transform c in dio) c.gameObject.SetActive(c.name == "BackGlow");
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(DioramaPrefab), dio);
                    ((RectTransform)inst.transform).anchoredPosition = Vector2.zero;
                    anim = inst.GetComponent<WizardCatAnimator>();
                }
                anim.InitForPreview(3);
                Directory.CreateDirectory(folder);
                foreach (var (action, time) in shots)
                {
                    anim.InitForPreview(3);
                    if (action != CatAction.IdleBrewing) anim.Play(action, 0.01f);
                    for (float t = 0f; t < time; t += 1f / 30f) anim.Step(1f / 30f);
                    Canvas.ForceUpdateCanvases();
                    var path = folder + "/wizardcat_" + action + "_" + time.ToString("0.00") + ".png";
                    B.Capture(1080, 2280, path);
                    written.Add(path + " face=" + anim.Face + " action=" + anim.Current);
                }
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single); }
            return written;
        }

        // ================================================================== import / atlas / validation
        public static List<string> ConfigureImports() => ConfigureImportsAt(ArtRoot, "Wizard Cat");

        /// <summary>Sprite import rules of an extracted part folder (shared by the Daily Streak and the Victory cats).</summary>
        internal static List<string> ConfigureImportsAt(string root, string label)
        {
            var log = new List<string>(); int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { root }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                bool reference = path.Contains("/Source/") || path.Contains("/References/");
                var android = imp.GetPlatformTextureSettings("Android");
                // atlas members stay uncompressed (SA_WizardCat compresses once, ASTC 4×4 on Android); references are never packed
                bool needs = imp.textureType != TextureImporterType.Sprite || imp.spriteImportMode != SpriteImportMode.Single || imp.mipmapEnabled
                             || imp.wrapMode != TextureWrapMode.Clamp || !imp.alphaIsTransparency
                             || (!reference && (imp.textureCompression != TextureImporterCompression.Uncompressed || android.overridden));
                if (!needs) continue;
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
                imp.alphaIsTransparency = true; imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp; imp.filterMode = FilterMode.Bilinear;
                imp.spritePixelsPerUnit = 100; imp.isReadable = false;
                if (!reference) { imp.textureCompression = TextureImporterCompression.Uncompressed; android.overridden = false; imp.SetPlatformTextureSettings(android); }
                imp.SaveAndReimport();
                changed++;
            }
            log.Add(label + " imports: " + changed + " updated");
            return log;
        }

        public static List<string> Validate()
        {
            var e = new List<string>();
            foreach (var p in Required()) if (AssetDatabase.LoadAssetAtPath<Sprite>(p) == null) e.Add(p);
            return e;
        }

        static string BuildAtlas() => BuildAtlasAt(ArtRoot, AtlasPath, new[] { "/Source/", "/References/", "/Eyes/", "/Mouth/" }) + " (unused eye / mouth parts excluded)";

        /// <summary>One atlas of a part folder (ASTC 4×4 on Android, the sources stay uncompressed). Shared with the Victory cat.</summary>
        internal static string BuildAtlasAt(string root, string atlasPath, string[] excluded)
        {
            PotionPalsArtPipeline.EnsureFolder(PotionPalsArtPipeline.AtlasFolder);
            var sprites = AssetDatabase.FindAssets("t:Sprite", new[] { root }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !excluded.Any(p.Contains))
                .Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).Distinct().ToArray();
            var asset = new SpriteAtlasAsset();
            asset.Add(sprites.Cast<Object>().ToArray());
            SpriteAtlasAsset.Save(asset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath);
            var imp = (SpriteAtlasImporter)AssetImporter.GetAtPath(atlasPath);
            imp.includeInBuild = true;
            imp.packingSettings = new SpriteAtlasPackingSettings { blockOffset = 1, padding = 4, enableRotation = false, enableTightPacking = false, enableAlphaDilation = true };
            imp.textureSettings = new SpriteAtlasTextureSettings { filterMode = FilterMode.Bilinear, generateMipMaps = false, readable = false, sRGB = true, anisoLevel = 1 };
            var ps = imp.GetPlatformSettings("Android");
            ps.overridden = true; ps.format = TextureImporterFormat.ASTC_4x4; ps.maxTextureSize = 2048; ps.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SetPlatformSettings(ps);
            imp.SaveAndReimport();
            return "Atlas " + atlasPath + ": " + sprites.Length + " sprites";
        }

        // ================================================================== helpers
        static Image Part(Transform parent, string name, string art, Vector2 pos, float width, Vector2 pivot, float rot = 0f, bool flipX = false)
        {
            var rt = B.Child(name, parent);
            var sp = S(art);
            var img = B.Img(rt, sp, Color.white);
            float h = sp != null ? width * sp.rect.height / sp.rect.width : width;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = pivot; rt.sizeDelta = new Vector2(width, h); rt.anchoredPosition = pos;
            rt.localRotation = Quaternion.Euler(0, 0, rot);
            if (flipX) rt.localScale = new Vector3(-1, 1, 1);
            return img;
        }

        static RectTransform Anchor(Transform parent, string name, Vector2 pos)
        {
            var rt = B.Child(name, parent); rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(8, 8); rt.anchoredPosition = pos;
            return rt;
        }

        /// <summary>Point inside a part, given in normalised sprite coordinates (0..1, y up) → local position in the part's rect.</summary>
        static Vector2 InPart(RectTransform part, Vector2 norm) => new Vector2((norm.x - part.pivot.x) * part.sizeDelta.x, (norm.y - part.pivot.y) * part.sizeDelta.y);

        // ================================================================== the cat (back layers)
        // pivots measured on the extracted sprites (normalised, y up)
        static readonly Vector2 ReachShoulder = new Vector2(0.24f, 0.76f), ReachPaw = new Vector2(0.76f, 0.24f);
        static readonly Vector2 ElbowShoulder = new Vector2(0.42f, 0.84f), ElbowPaw = new Vector2(0.80f, 0.28f);
        static readonly Vector2 RaisedAShoulder = new Vector2(0.36f, 0.14f), RaisedBShoulder = new Vector2(0.72f, 0.14f);
        static readonly Vector2 RaisedAPaw = new Vector2(0.64f, 0.78f), RaisedBPaw = new Vector2(0.28f, 0.76f);

        static RectTransform BuildCat(RectTransform parent)
        {
            var root = B.Child("WizardCatBrewing", parent); root.sizeDelta = new Vector2(300, 0); // zero height: children are placed from the hips
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f); root.pivot = new Vector2(0.5f, 0f);
            // tail behind everything; the S-curve tail mirrored so its base (pivot) tucks into the hip and the curl rises behind the back
            Part(root, "Tail", "Characters/Tail/Cat_Tail_D", new Vector2(-60, 16), 86, new Vector2(0.24f, 0.1f), -16f, flipX: true);
            var capeBack = Part(root, "CapeBack", "Characters/Cape/Cat_Cape_Back", new Vector2(0, 112), 156, new Vector2(0.5f, 0.92f));
            var body = B.Child("Body", root); body.anchorMin = body.anchorMax = new Vector2(0.5f, 0.5f); body.pivot = new Vector2(0.5f, 0f);
            body.sizeDelta = new Vector2(160, 0); body.anchoredPosition = Vector2.zero;
            Part(body, "Torso", "Characters/Body/Cat_Body", new Vector2(0, 0), 140, new Vector2(0.5f, 0f));
            // the stirring arm comes out from under the front cape (its sleeve top is hidden)
            var armR = Part(body, "ArmR", "Characters/Arms/Cat_Arm_Reach", new Vector2(42, 104), 80, ReachShoulder, 40f); // paw over the potion
            Anchor(armR.rectTransform, "PawR", InPart(armR.rectTransform, ReachPaw));
            Part(body, "CapeFront", "Characters/Cape/Cat_Cape_Front", new Vector2(0, 128), 150, new Vector2(0.5f, 0.92f));
            // the resting arm hangs on the cape's left shoulder, not mirrored: its paw curls toward the cauldron like the stirring paw
            var armL = Part(body, "ArmL", "Characters/Arms/Cat_Arm_Elbow", new Vector2(-52, 104), 78, ElbowShoulder, 0f);
            Anchor(armL.rectTransform, "PawL", InPart(armL.rectTransform, ElbowPaw));
            var head = B.Child("Head", body); head.anchorMin = head.anchorMax = new Vector2(0.5f, 0.5f); head.pivot = new Vector2(0.5f, 0.08f);
            var face = B.Img(head, S("Characters/Head/Cat_Head_Smile"), Color.white);
            head.sizeDelta = new Vector2(178, 178 * 116f / 140f); head.anchoredPosition = new Vector2(0, 112);
            // the head is inside the hat: Cat_Hat_Front is the hat with the lower part of its opening cut away (derive_hat_front.js),
            // so the inside of the hat hides the top of the head and the ears while the forehead and the eyes show.
            // Pivot on that cut, just above the eyes: the follow-through sway never moves it over the eyes.
            Part(head, "Hat", "Characters/Hat/Cat_Hat_Front", new Vector2(4, 14), 232, new Vector2(0.5f, 0.2f), 7f);
            // the left ear pokes out through the brim (the face's own ears stay inside the hat), drawn after it; no right ear
            Part(head, "EarL", "Characters/Ears/Cat_Ear_L_A", new Vector2(-60, 34), 56, new Vector2(0.5f, 0.1f), 14f);
            Anchor(body, "ShoulderR", new Vector2(42, 104));
            return root;
        }

        // ================================================================== the diorama
        static RectTransform BuildDiorama(RectTransform parent)
        {
            var root = B.Child("WizardCatBrewingDiorama", parent); root.sizeDelta = new Vector2(940, 440);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
            var stage = B.Child("Stage", root); B.Stretch(stage);

            // ---------------- floating platform + hanging crystals (glowing)
            var crystalGlows = new List<Image>();
            foreach (var (pos, size) in new[] { (new Vector2(-108, -282), 70f), (new Vector2(118, -276), 60f) })
            {
                var g = B.Img(B.Child("CrystalGlow", stage), B.Sp(PA.Glow), new Color(0.75f, 0.5f, 1f, 0.5f));
                B.Place(g.rectTransform, new Vector2(0.5f, 0.5f), pos + new Vector2(0, 12), Vector2.one * size * 2.2f);
                g.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
                crystalGlows.Add(g);
            }
            Part(stage, "CrystalLeft", "Platform/Platform_Crystal_A", new Vector2(-108, -282), 40, new Vector2(0.5f, 0.5f), -8f);
            Part(stage, "CrystalRight", "Platform/Platform_Crystal_B", new Vector2(118, -276), 28, new Vector2(0.5f, 0.5f), 10f);
            Part(stage, "Platform", "Platform/Platform_Floating", L.Platform, L.PlatformSize.x, new Vector2(0.5f, 0.5f));


            // ---------------- the cat (nested prefab)
            var catGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CatPrefab), stage);
            catGo.name = "WizardCatBrewing";
            var cat = (RectTransform)catGo.transform; cat.anchoredPosition = L.Cat;

            // ---------------- cauldron: body, held ingredient + stick (behind the potion surface), potion inside the rim, glow
            var cauldron = Part(stage, "CauldronBody", "Cauldron/Cauldron_Body", L.Cauldron, L.CauldronSize.x, new Vector2(0.5f, 0.5f));
            var item = B.Child("HeldItem", stage); item.anchorMin = item.anchorMax = new Vector2(0.5f, 0.5f); item.sizeDelta = new Vector2(52, 52);
            var itemImg = B.Img(item, S("Ingredients/Ingredient_Herbs"), Color.white, preserve: true); itemImg.enabled = false;
            // grip 78 % up the ladle (placed in the paw below); tilted so its bowl dips into the potion inside the rim
            var stick = Part(stage, "Stick", "Props/Tools/Tool_Ladle", L.Mouth, 25, new Vector2(0.5f, 0.78f), -24f);
            var grip = Anchor(stick.rectTransform, "Grip", Vector2.zero);
            var mouth = B.Child("PotionMouth", stage); mouth.anchorMin = mouth.anchorMax = new Vector2(0.5f, 0.5f);
            mouth.sizeDelta = L.MouthSize; mouth.anchoredPosition = L.Mouth;
            // the potion is a flat surface filling the rim's inside (no mask: the cauldron's own rim frames it)
            var liquid = Part(mouth, "Potion", "Cauldron/Potion_Liquid_A", Vector2.zero, L.MouthSize.x, new Vector2(0.5f, 0.5f));
            liquid.preserveAspect = false; liquid.rectTransform.sizeDelta = L.MouthSize;
            var glow = B.Img(B.Child("PotionGlow", stage), B.Sp(PA.Glow), new Color(0.55f, 1f, 0.45f, 0.35f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), L.Mouth + new Vector2(0, 14), new Vector2(230, 120));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);

            // rest pose: the stick's grip in the stirring paw (the arm lives in the cat, under its cape), the held item in the left paw
            var armR = (RectTransform)cat.Find("Body/ArmR"); var pawR = (RectTransform)cat.Find("Body/ArmR/PawR");
            stick.rectTransform.anchoredPosition = stage.InverseTransformPoint(pawR.position);
            item.anchoredPosition = stage.InverseTransformPoint(cat.Find("Body/ArmL/PawL").position);

            // ---------------- front props: ingredient pile (left) and the chest anchor (right)
            var props = new Image[5];
            // the cat's supplies on a book stack within paw's reach (left), nothing else: the cat stays the focus
            Part(stage, "Books", "Props/Prop_Books", new Vector2(-132, L.Surface - 6), 100, new Vector2(0.5f, 0f));
            float shelf = L.Surface + 44;
            props[4] = Part(stage, "PotionGreen", "Ingredients/Ingredient_Potion_Green", new Vector2(-166, shelf - 2), 30, new Vector2(0.5f, 0f));
            props[2] = Part(stage, "PileMushroom", "Ingredients/Ingredient_Mushroom", new Vector2(-104, shelf - 2), 30, new Vector2(0.5f, 0f));
            props[3] = Part(stage, "PileCrystal", "Ingredients/Ingredient_Crystal", new Vector2(-142, shelf + 2), 28, new Vector2(0.5f, 0f));
            props[0] = Part(stage, "PileHerbs", "Ingredients/Ingredient_Herbs", new Vector2(-150, shelf - 10), 40, new Vector2(0.5f, 0f));
            props[1] = Part(stage, "PileBerries", "Ingredients/Ingredient_Berries", new Vector2(-118, shelf - 12), 38, new Vector2(0.5f, 0f));
            var chestAnchor = Anchor(stage, "ChestAnchor", L.ChestAnchor);

            // ---------------- VFX layer (above everything in the diorama)
            var fxSpace = B.Child("Fx", root); B.Stretch(fxSpace);
            Image OneShot(string name, string art, Vector2 size, bool additive)
            {
                var img = B.Img(B.Child(name, fxSpace), S(art), Color.white, preserve: true);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); img.rectTransform.sizeDelta = size;
                if (additive) img.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
                img.enabled = false; return img;
            }
            var circle = OneShot("MagicCircle", "VFX/FX_MagicCircle", new Vector2(250, 170), false);
            var beam = OneShot("LightBeam", "VFX/FX_LightBeam", new Vector2(150, 260), true);
            beam.rectTransform.pivot = new Vector2(0.5f, 0.05f); beam.rectTransform.anchoredPosition = L.Mouth;
            var burst = OneShot("Burst", "VFX/FX_StarBurst", new Vector2(170, 170), true);
            var pool = OneShot("PotionPool", "VFX/FX_PotionPool", new Vector2(150, 90), false);
            var ring = OneShot("Ring", "VFX/FX_MagicRing", new Vector2(200, 80), true);
            var fx = fxSpace.gameObject.AddComponent<WizardCatVfx>();
            var so = new SerializedObject(fx);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("space", fxSpace); R("liquid", mouth); R("chestPoint", chestAnchor);
            R("headPoint", cat.Find("Body/Head"));
            R("bubble", S("VFX/FX_Bubble_Green")); R("bubbleClear", S("VFX/FX_Bubble_Clear")); R("steamA", S("VFX/FX_Steam_A")); R("steamB", S("VFX/FX_Steam_B"));
            R("sparkleGold", S("VFX/FX_Sparkle_Gold_A")); R("sparkleGoldB", S("VFX/FX_Sparkle_Gold_B")); R("sparklePurple", S("VFX/FX_Sparkle_Purple_A"));
            R("star", S("VFX/FX_Star_Gold_A")); R("drop", S("VFX/FX_Bubble_Green"));
            R("magicCircle", circle); R("lightBeam", beam); R("burst", burst); R("potionPool", pool); R("ring", ring);
            so.ApplyModifiedPropertiesWithoutUndo();

            // ---------------- rig + animator on the root
            var rig = root.gameObject.AddComponent<WizardCatRig>();
            rig.stage = stage;
            rig.body = (RectTransform)cat.Find("Body"); rig.head = (RectTransform)cat.Find("Body/Head"); rig.hat = (RectTransform)cat.Find("Body/Head/Hat");
            rig.tail = (RectTransform)cat.Find("Tail"); rig.capeBack = (RectTransform)cat.Find("CapeBack"); rig.capeFront = (RectTransform)cat.Find("Body/CapeFront");
            rig.armL = (RectTransform)cat.Find("Body/ArmL"); rig.pawL = (RectTransform)cat.Find("Body/ArmL/PawL"); rig.shoulderR = (RectTransform)cat.Find("Body/ShoulderR");
            rig.armR = armR; rig.pawR = pawR; rig.stick = stick.rectTransform; rig.stickGrip = grip; rig.heldItem = item;
            rig.headImage = rig.head.GetComponent<Image>(); rig.armLImage = rig.armL.GetComponent<Image>(); rig.armRImage = armR.GetComponent<Image>(); rig.heldItemImage = itemImg;
            rig.liquid = liquid; rig.liquidGlow = glow; rig.crystalGlows = crystalGlows.ToArray();
            rig.expressions = Expressions.Select(e => S("Characters/Head/Cat_Head_" + e)).ToArray();
            rig.armLPoses = new[] { S("Characters/Arms/Cat_Arm_Reach"), S("Characters/Arms/Cat_Arm_Elbow"), S("Characters/Arms/Cat_Arm_Raised_B") };
            rig.armRPoses = new[] { S("Characters/Arms/Cat_Arm_Reach"), S("Characters/Arms/Cat_Arm_Elbow"), S("Characters/Arms/Cat_Arm_Raised_A") };
            // the left arm is mirrored: its shoulder pivots are given in the sprite's own space (the flip happens on the transform)
            rig.armLPivots = new[] { ReachShoulder, ElbowShoulder, RaisedBShoulder };
            rig.armRPivots = new[] { ReachShoulder, ElbowShoulder, RaisedAShoulder };
            rig.armLPaws = new[] { ReachPaw, ElbowPaw, RaisedBPaw };
            rig.armRPaws = new[] { ReachPaw, ElbowPaw, RaisedAPaw };
            // per-pose angles (Reach, Elbow, Raised) relative to the rest rotation: the left arm reaches the books and is raised
            // slightly outward (still reaches the forehead to wipe it); the stirring arm, built at 40° to reach the potion, is
            // raised beside the head (−15° on screen) instead of across the face
            rig.armLPoseAngles = new[] { 0f, 0f, 8f };
            // the left arm reaches left (books) and is raised mirrored, but rests unmirrored with its paw toward the cauldron
            rig.armLPoseMirrored = new[] { true, false, true };
            rig.armRPoseAngles = new[] { 0f, 0f, -55f };
            rig.armLUnitsPerPixel = rig.armL.sizeDelta.x / S("Characters/Arms/Cat_Arm_Elbow").rect.width;
            rig.armRUnitsPerPixel = armR.sizeDelta.x / S("Characters/Arms/Cat_Arm_Reach").rect.width;
            // two flat surface frames of the same shape (the taller bubbling frames would stretch); the bubbles are VFX
            rig.liquidFrames = new[] { S("Cauldron/Potion_Liquid_A"), S("Cauldron/Potion_Liquid_B") };
            var anim = root.gameObject.AddComponent<WizardCatAnimator>();
            var aso = new SerializedObject(anim);
            aso.FindProperty("rig").objectReferenceValue = rig; aso.FindProperty("vfx").objectReferenceValue = fx;
            var spr = aso.FindProperty("ingredientSprites"); spr.arraySize = 5;
            string[] held = { "Ingredients/Ingredient_Herbs", "Ingredients/Ingredient_Berries", "Ingredients/Ingredient_Mushroom", "Ingredients/Ingredient_Crystal", "Ingredients/Ingredient_Potion_Green" };
            for (int i = 0; i < 5; i++) spr.GetArrayElementAtIndex(i).objectReferenceValue = S(held[i]);
            var pr = aso.FindProperty("ingredientProps"); pr.arraySize = 5;
            for (int i = 0; i < 5; i++) pr.GetArrayElementAtIndex(i).objectReferenceValue = props[i];
            aso.ApplyModifiedPropertiesWithoutUndo();
            _ = cauldron;
            return root;
        }
    }
}

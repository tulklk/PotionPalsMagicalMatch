using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Audio;
using PotionPals.UI;
using PotionPals.VictoryCat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Victory (win panel) Wizard Cat, idempotent. The parts are cut from CatAnimation_WinPanel.png by
    /// Tools/WizardCatExtractor (victory_parts.json: component labelling, no grid). This tool configures their import settings,
    /// packs SA_VictoryCat, validates the parts, saves two prefabs and wires the diorama into Screen_Victory:
    /// <list type="bullet">
    /// <item>PF_VictoryWizardCat — the rigged cat: tail, body, arms with open paws under the cape, head with face swaps, hat.</item>
    /// <item>PF_VictoryWizardCatDiorama — golden halo, laurels (left / right), the nested cat, the VFX layer (pooled sparkles,
    /// stars, confetti, dust, magic rings); rig + animator on its root.</item>
    /// </list>
    /// The win panel keeps its own rays, banner + TextMeshPro title, subtitle, reward track and buttons: the animator only
    /// drives the rays' intensity and the banner's sway / punch. The old single cat sprite and branch sprite are deactivated
    /// (kept, not deleted). Layout values are in UI units, tuned on an offline composite of the real sprites.
    /// </summary>
    public static class PotionPalsVictoryCatBuilder
    {
        public const string ArtRoot = PotionPalsPaths.Root + "/Art/VictoryCat";
        public const string PrefabFolder = PotionPalsPaths.Root + "/Prefabs/VictoryCat";
        public const string CatPrefab = PrefabFolder + "/PF_VictoryWizardCat.prefab";
        public const string DioramaPrefab = PrefabFolder + "/PF_VictoryWizardCatDiorama.prefab";
        public const string AtlasPath = PotionPalsArtPipeline.AtlasFolder + "/SA_VictoryCat.spriteatlasv2";
        public const string DioramaName = "VictoryWizardCatDiorama";

        /// <summary>Face sprite names in <see cref="VictoryFace"/> order.</summary>
        public static readonly string[] Faces = { "Happy", "Laugh", "Content", "LaughBig", "Smile", "ClosedSmile", "EyesHalf", "StarEyes", "Neutral", "ClosedEyes", "Surprised", "Focused" };

        static string Art(string rel) => ArtRoot + "/" + rel + ".png";
        static Sprite S(string rel) => B.Sp(Art(rel));

        /// <summary>Everything the rig and the VFX use (validated before building).</summary>
        public static IEnumerable<string> Required()
        {
            foreach (var f in Faces) yield return Art("Character/Head/VictoryCat_Head_" + f);
            foreach (var p in new[]
            {
                "Character/Hat/VictoryCat_Hat_Closed", "Character/Ears/VictoryCat_Ear_L", "Character/Body/VictoryCat_Body", "Character/Cape/VictoryCat_Cape_Front",
                "Character/Arms/VictoryCat_Arm_Curl", "Character/Arms/VictoryCat_Arm_Raised", "Character/Paws/VictoryCat_Paw_Open_L",
                "Character/Paws/VictoryCat_Paw_Open_R", "Character/Tail/VictoryCat_Tail_S", "Laurels/Victory_Laurel_L", "Laurels/Victory_Laurel_R",
                "VFX/FX_GoldenStar_A", "VFX/FX_GoldenStar_B", "VFX/FX_GoldenStar_C", "VFX/FX_GoldenStar_D", "VFX/FX_GoldenStar_Small",
                "VFX/FX_Confetti_Gold_A", "VFX/FX_Confetti_Gold_B", "VFX/FX_Confetti_Gold_C", "VFX/FX_Confetti_Purple_A",
                "VFX/FX_Confetti_Purple_B", "VFX/FX_Confetti_Purple_C", "VFX/FX_Confetti_Lilac", "VFX/FX_MagicRing_Gold", "VFX/FX_MagicRing_Purple",
            }) yield return Art(p);
        }

        public static List<string> Validate() => Required().Where(p => AssetDatabase.LoadAssetAtPath<Sprite>(p) == null).ToList();

        // ------------------------------------------------------------------ layout (UI units). The stage is scaled so the cat
        // sits on the win panel's banner exactly like the offline composite (banner centre 270 below the stage origin).
        const float PartScale = 1.6f;                 // source px → stage units
        static readonly Vector2 StagePos = new Vector2(0, 20);
        const float StageScale = 900f / 760f;         // the panel's banner is 900 wide (760 in the composite)
        static readonly Vector2 CatPos = new Vector2(0, -260);
        static readonly Vector2 LaurelPos = new Vector2(185, -110);
        const float LaurelRot = 8f;

        [MenuItem("Tools/Potion Pals/Victory Cat/Build Victory Wizard Cat (Import, Atlas, Prefabs, Win Panel)", priority = 165)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        [MenuItem("Tools/Potion Pals/Victory Cat/Validate Victory Cat Parts", priority = 166)]
        public static void ValidateMenu() { var e = Validate(); Debug.Log("[PotionPals] Victory cat parts: " + (e.Count == 0 ? "OK" : string.Join("\n", e))); }

        public static List<string> BuildAll()
        {
            var log = new List<string>();
            log.AddRange(PotionPalsWizardCatBuilder.ConfigureImportsAt(ArtRoot, "Victory cat"));
            var errors = Validate();
            if (errors.Count > 0) { log.Add("Victory cat parts missing (run Tools/WizardCatExtractor/extract_parts.js victory_parts.json): " + string.Join(", ", errors)); return log; }
            log.Add(PotionPalsWizardCatBuilder.BuildAtlasAt(ArtRoot, AtlasPath, new[] { "/Source/", "/References/", "/Eyes/", "/Mouth/", "Ear_R", "Ear_Fluff", "Hat_Front", "Hat_Main", "_WithTailStub" }));
            PotionPalsArtPipeline.EnsureFolder(PrefabFolder);
            var temp = new GameObject("VictoryCatBuild", typeof(RectTransform));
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
            log.Add("Victory cat prefabs: " + CatPrefab + ", " + DioramaPrefab);
            log.Add(IntegrateIntoMainScene());
            return log;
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

        static float W(string art) { var s = S(art); return s != null ? s.rect.width * PartScale : 100f; }
        static float H(string art) { var s = S(art); return s != null ? s.rect.height * PartScale : 100f; }

        // ================================================================== the cat
        static RectTransform BuildCat(RectTransform parent)
        {
            var root = B.Child("VictoryWizardCat", parent); root.sizeDelta = new Vector2(300, 0); // zero height: children are placed from the hips
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f); root.pivot = new Vector2(0.5f, 0f);
            // tail behind everything, pivot at its base
            Part(root, "Tail", "Character/Tail/VictoryCat_Tail_S", new Vector2(58, 110), W("Character/Tail/VictoryCat_Tail_S") * 0.62f, new Vector2(0.15f, 0.1f), -18f);
            var body = B.Child("Body", root); body.anchorMin = body.anchorMax = new Vector2(0.5f, 0.5f); body.pivot = new Vector2(0.5f, 0f);
            body.sizeDelta = new Vector2(200, 0); body.anchoredPosition = new Vector2(0, 95);
            Part(body, "Torso", "Character/Body/VictoryCat_Body", Vector2.zero, W("Character/Body/VictoryCat_Body"), new Vector2(0.5f, 0f));
            // arms (complete sleeve poses) raised beside the cheeks, open paws (pink pads) over their paw ends; the shoulders
            // start under the cape. Pivots / paw points measured on the sprites (normalised, y up).
            var armL = Part(body, "ArmL", "Character/Arms/VictoryCat_Arm_Curl", new Vector2(-62, 112), W("Character/Arms/VictoryCat_Arm_Curl"), new Vector2(0.72f, 0.1f));
            Paw(armL.rectTransform, "PawL", "Character/Paws/VictoryCat_Paw_Open_L", new Vector2(0.3f, 0.74f));
            var armR = Part(body, "ArmR", "Character/Arms/VictoryCat_Arm_Raised", new Vector2(62, 112), W("Character/Arms/VictoryCat_Arm_Raised"), new Vector2(0.32f, 0.1f));
            Paw(armR.rectTransform, "PawR", "Character/Paws/VictoryCat_Paw_Open_R", new Vector2(0.64f, 0.72f));
            Part(body, "Cape", "Character/Cape/VictoryCat_Cape_Front", new Vector2(0, 150), W("Character/Cape/VictoryCat_Cape_Front"), new Vector2(0.5f, 0.86f));
            var head = B.Child("Head", body); head.anchorMin = head.anchorMax = new Vector2(0.5f, 0.5f); head.pivot = new Vector2(0.5f, 0.05f);
            head.sizeDelta = new Vector2(W("Character/Head/VictoryCat_Head_Happy"), H("Character/Head/VictoryCat_Head_Happy")); head.anchoredPosition = new Vector2(0, 128);
            var face = B.Img(B.Child("Face", head), S("Character/Head/VictoryCat_Head_Happy"), Color.white); B.Stretch(face.rectTransform);
            // the left ear comes out from under the left side of the brim (its base hidden by the brim, drawn after the face and
            // before the hat), leaning slightly outwards, its tip about level with the star
            Part(head, "EarL", "Character/Ears/VictoryCat_Ear_L", new Vector2(-78, 43), W("Character/Ears/VictoryCat_Ear_L") * 0.7f, new Vector2(0.5f, 0.2f), 14f);
            // the hat worn on the head, seen from the front: Hat_Closed is Hat_Main without its dark opening (a thick brim with a
            // gold lip along one gentle curve, no hooked tips; Tools/WizardCatExtractor/derive_hat_closed.js, KEEP=0.3 DROOP=6). The brim sits just above the eyes, centred
            // on the face (slight tilt); pivot near the brim: it lags behind the head (follow-through)
            // a slightly taller crown (×1.12 height); the brim sits on the forehead, clear of the eyes
            var hat = Part(head, "Hat", "Character/Hat/VictoryCat_Hat_Closed", new Vector2(-2, 40f), W("Character/Hat/VictoryCat_Hat_Closed") * 0.9f, new Vector2(0.5f, 0.3f), 4f).rectTransform;
            hat.sizeDelta = new Vector2(hat.sizeDelta.x, hat.sizeDelta.y * 1.12f);
            return root;
        }

        static void Paw(RectTransform arm, string name, string art, Vector2 norm)
        {
            var pos = new Vector2((norm.x - 0.5f) * arm.sizeDelta.x, (norm.y - 0.5f) * arm.sizeDelta.y); // from the arm rect centre
            Part(arm, name, art, pos, W(art) * 0.72f, new Vector2(0.5f, 0.5f)); // small paws (cute proportions)
        }

        // ================================================================== the diorama
        static RectTransform BuildDiorama(RectTransform parent)
        {
            var root = B.Child(DioramaName, parent); B.Stretch(root);
            var stage = B.Child("Stage", root); stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f); stage.sizeDelta = Vector2.zero;
            stage.anchoredPosition = StagePos; stage.localScale = Vector3.one * StageScale;

            // golden halo behind the cat (soft glow, gentle pulse)
            var halo = B.Img(B.Child("GoldenHalo", stage), B.Sp(PA.Glow), new Color(1f, 0.8f, 0.42f, 0.5f));
            B.Place(halo.rectTransform, new Vector2(0.5f, 0.5f), CatPos + new Vector2(0, 260), new Vector2(560, 560));
            halo.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow); halo.raycastTarget = false;
            // golden laurels behind the cat (pivots on their stems: they open outwards)
            Part(stage, "LaurelL", "Laurels/Victory_Laurel_L", new Vector2(-LaurelPos.x, LaurelPos.y), W("Laurels/Victory_Laurel_L"), new Vector2(0.6f, 0.05f), LaurelRot);
            Part(stage, "LaurelR", "Laurels/Victory_Laurel_R", LaurelPos, W("Laurels/Victory_Laurel_R"), new Vector2(0.4f, 0.05f), -LaurelRot);

            var catGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CatPrefab), stage);
            catGo.name = "VictoryWizardCat";
            var cat = (RectTransform)catGo.transform; cat.anchoredPosition = CatPos;

            // VFX layer above the cat (the panel's banner and title are drawn after the whole diorama)
            var fxSpace = B.Child("Fx", root); B.Stretch(fxSpace);
            Image Ring(string name, string art)
            {
                var img = B.Img(B.Child(name, fxSpace), S(art), Color.white, preserve: true);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                img.rectTransform.sizeDelta = new Vector2(460, 150); img.raycastTarget = false; img.enabled = false;
                img.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
                return img;
            }
            var ringGold = Ring("MagicRingGold", "VFX/FX_MagicRing_Gold");
            var ringPurple = Ring("MagicRingPurple", "VFX/FX_MagicRing_Purple");
            var fx = fxSpace.gameObject.AddComponent<VictoryCatVfx>();
            var so = new SerializedObject(fx);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            void Arr(string f, params string[] arts) { var p = so.FindProperty(f); p.arraySize = arts.Length; for (int i = 0; i < arts.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = S(arts[i]); }
            R("space", fxSpace); R("ringGold", ringGold); R("ringPurple", ringPurple); R("dust", S("VFX/FX_GoldenStar_Small"));
            R("additive", AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow));
            Arr("stars", "VFX/FX_GoldenStar_A", "VFX/FX_GoldenStar_B", "VFX/FX_GoldenStar_C", "VFX/FX_GoldenStar_D", "VFX/FX_GoldenStar_Small");
            Arr("confettiGold", "VFX/FX_Confetti_Gold_A", "VFX/FX_Confetti_Gold_B", "VFX/FX_Confetti_Gold_C");
            Arr("confettiPurple", "VFX/FX_Confetti_Purple_A", "VFX/FX_Confetti_Purple_B", "VFX/FX_Confetti_Purple_C", "VFX/FX_Confetti_Lilac");
            so.ApplyModifiedPropertiesWithoutUndo();

            // rig + animator on the root
            var rig = root.gameObject.AddComponent<VictoryCatRig>();
            rig.stage = stage; rig.catRoot = cat;
            rig.body = (RectTransform)cat.Find("Body"); rig.head = (RectTransform)cat.Find("Body/Head"); rig.hat = (RectTransform)cat.Find("Body/Head/Hat");
            rig.tail = (RectTransform)cat.Find("Tail"); rig.cape = (RectTransform)cat.Find("Body/Cape");
            rig.armL = (RectTransform)cat.Find("Body/ArmL"); rig.armR = (RectTransform)cat.Find("Body/ArmR");
            rig.pawL = (RectTransform)cat.Find("Body/ArmL/PawL"); rig.pawR = (RectTransform)cat.Find("Body/ArmR/PawR");
            rig.laurelL = (RectTransform)stage.Find("LaurelL"); rig.laurelR = (RectTransform)stage.Find("LaurelR");
            rig.faceImage = cat.Find("Body/Head/Face").GetComponent<Image>(); rig.halo = halo;
            rig.faces = Faces.Select(f => S("Character/Head/VictoryCat_Head_" + f)).ToArray();
            var anim = root.gameObject.AddComponent<VictoryCatAnimator>();
            var aso = new SerializedObject(anim);
            aso.FindProperty("rig").objectReferenceValue = rig; aso.FindProperty("vfx").objectReferenceValue = fx;
            aso.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        // ================================================================== win panel integration
        /// <summary>Opens SCN_Main when needed (refuses to discard unsaved changes of another scene), integrates and saves.</summary>
        public static string IntegrateIntoMainScene()
        {
            var active = EditorSceneManager.GetActiveScene();
            string previous = active.path;
            if (previous != PotionPalsPaths.MainScene)
            {
                if (active.isDirty) return "Win panel NOT integrated: save " + previous + " first (it has unsaved changes), then run the menu again.";
                EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            }
            var scene = EditorSceneManager.GetActiveScene();
            var ui = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "UIRoot");
            var audio = scene.GetRootGameObjects().Select(g => g.GetComponent<AudioManager>()).FirstOrDefault(a => a != null);
            var victory = ui != null ? ui.transform.Find("PopupLayer/Screen_Victory") as RectTransform : null;
            string msg = Integrate(victory, audio);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (!string.IsNullOrEmpty(previous) && previous != PotionPalsPaths.MainScene) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            return msg;
        }

        /// <summary>Puts the diorama into Screen_Victory (between the rays and the banner) and wires it. Idempotent.</summary>
        public static string Integrate(RectTransform victoryRoot, AudioManager audio)
        {
            if (victoryRoot == null) return "Win panel NOT integrated: Screen_Victory not found";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DioramaPrefab);
            if (prefab == null) return "Win panel NOT integrated: " + DioramaPrefab + " missing";
            var celeb = victoryRoot.Find("SafeArea/CelebrationRoot");
            if (celeb == null) return "Win panel NOT integrated: CelebrationRoot not found";
            var old = celeb.Find(DioramaName); if (old != null) Object.DestroyImmediate(old.gameObject);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, celeb);
            inst.name = DioramaName;
            B.Stretch((RectTransform)inst.transform);
            var rays = celeb.Find("Rays");
            inst.transform.SetSiblingIndex(rays != null ? rays.GetSiblingIndex() + 1 : 0);
            // the old single cat sprite and branch sprite are replaced by the rig (deactivated, not deleted)
            foreach (var n in new[] { "WizardCatCelebration", "MagicBranches" }) { var t = celeb.Find(n); if (t != null) t.gameObject.SetActive(false); }
            var rig = inst.GetComponent<VictoryCatRig>();
            rig.rays = rays != null ? rays.GetComponent<Image>() : null;
            rig.banner = celeb.Find("VictoryRibbon") as RectTransform;
            EditorUtility.SetDirty(rig);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
            var anim = inst.GetComponent<VictoryCatAnimator>();
            var aso = new SerializedObject(anim); aso.FindProperty("audioManager").objectReferenceValue = audio; aso.ApplyModifiedPropertiesWithoutUndo();
            var ctrl = victoryRoot.GetComponent<VictoryScreenController>();
            if (ctrl != null) { var cso = new SerializedObject(ctrl); cso.FindProperty("victoryCat").objectReferenceValue = anim; cso.ApplyModifiedPropertiesWithoutUndo(); }
            return "Win panel: " + DioramaName + " in Screen_Victory/SafeArea/CelebrationRoot (old cat + branch sprites deactivated), VictoryScreenController wired";
        }

        // ================================================================== preview (editor only)
        /// <summary>
        /// Renders the win panel at moments of actions (edit mode, nothing saved: the scene is re-opened afterwards). The panel is
        /// shown with a sample Info (presentation only: no progression, no reward).
        /// </summary>
        public static List<string> CapturePreview(string folder, params (VictoryAction action, float time)[] shots)
        {
            var written = new List<string>();
            var scenePath = PotionPalsPaths.MainScene;
            var active = EditorSceneManager.GetActiveScene();
            if (active.path != scenePath && active.isDirty) { written.Add("save " + active.path + " first"); return written; }
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            try
            {
                var screen = Object.FindFirstObjectByType<VictoryScreenController>(FindObjectsInactive.Include);
                screen.gameObject.SetActive(true);
                screen.GetComponent<CanvasGroup>().alpha = 1f;
                foreach (var t in screen.GetComponentsInChildren<RectTransform>(true)) if (t.localScale == Vector3.zero) t.localScale = Vector3.one;
                var title = screen.transform.Find("SafeArea/CelebrationRoot/VictoryRibbon/VictoryTitleTMP")?.GetComponent<TMPro.TextMeshProUGUI>();
                if (title != null) title.alpha = 1f;
                var anim = screen.GetComponentInChildren<VictoryCatAnimator>(true);
                Directory.CreateDirectory(folder);
                foreach (var (action, time) in shots)
                {
                    anim.InitForPreview(5);
                    if (action != VictoryAction.Idle) anim.Play(action, 0.01f);
                    for (float t = 0f; t < time; t += 1f / 30f) anim.Step(1f / 30f);
                    Canvas.ForceUpdateCanvases();
                    var path = folder + "/victorycat_" + action + "_" + time.ToString("0.00") + ".png";
                    B.Capture(1080, 2280, path);
                    written.Add(path + " face=" + anim.Face + " action=" + anim.Current);
                }
            }
            finally
            {
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                if (active.path != scenePath && !string.IsNullOrEmpty(active.path)) EditorSceneManager.OpenScene(active.path, OpenSceneMode.Single);
            }
            return written;
        }
    }
}

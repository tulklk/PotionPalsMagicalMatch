using System.Collections.Generic;
using System.Linq;
using PotionPals.Core;
using PotionPals.Loading;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Builds SCN_Loading (idempotent: only the tool-owned root objects are replaced) and puts it first in the build list.
    /// Layout uses fractional anchors of the safe area (top tip, middle scene, bottom logo / bar / status) so it holds
    /// from 9:16 to 9:20. Sorting: base canvas (bg, moon, back clouds) → broom trail particles (UI 2) → character canvas (5)
    /// → sparkle burst (6) → front clouds (8) → UI (10) → transition (50) → error (60).
    /// </summary>
    public static class PotionPalsLoadingBuilder
    {
        public const string L = "Assets/ThirdParty/PotionPals_Additional_Assets/PotionPals_Additional_Assets/Loading/";
        public const string BG = L + "BG_Loading.png", Cat = L + "Wizard_Cat_Flying_Broom.png", Moon = L + "Moon.png";
        public const string Cloud1 = L + "Cloud_Foreground_01.png", Cloud2 = L + "Cloud_Foreground_02.png";
        public const string AmbienceClip = "Assets/ThirdParty/puzzle-loops-vol1/puzzle-loops-vol1/01_tide_clock_puzzle_loop.ogg";
        private const string ChimeClip = "Assets/ThirdParty/chisper-magic-sound-effects/Chisper Magic Sound Effects/OGG/twinkle-star-sparkle.ogg";
        private const string WhooshClip = "Assets/ThirdParty/softpop-ui-sounds-free-1.0.0/softpop-free/ogg/whoosh/whoosh_01.ogg";

        private static readonly string[] OwnedRoots = { "Main Camera", "Global Volume", "LoadingBootstrap", "LoadingAudio", "EventSystem", "Canvas_Loading" };

        [MenuItem("Tools/Potion Pals/Loading/Build SCN_Loading", priority = 30)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", Build()));

        public static List<string> Build()
        {
            var log = new List<string>();
            var active = EditorSceneManager.GetActiveScene();
            if (active.isDirty) { log.Add("Save the open scene first."); return log; }

            ConfigureImports(log);

            var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(PotionPalsPaths.LoadingScene) != null
                ? EditorSceneManager.OpenScene(PotionPalsPaths.LoadingScene, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects().Where(g => OwnedRoots.Contains(g.name)).ToArray()) Object.DestroyImmediate(go);

            var T = PotionPalsArtPipeline.CreateTheme();
            var glow = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var glowHdr = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlowHDR);
            Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
            var deep = Hex("#25183F"); var lavender = Hex("#B69AE4"); var gold = Hex("#FFD477"); var cream = Hex("#FFF1D6"); var mint = Hex("#7DE5B2");

            // ---------------- camera, volume, systems
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.position = new Vector3(0, 0, -10);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = 5; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = deep;
            camGo.AddComponent<AudioListener>();
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            var volGo = new GameObject("Global Volume");
            var vol = volGo.AddComponent<Volume>(); vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PotionPalsPaths.VolumeProfile);

            var boot = new GameObject("LoadingBootstrap");
            boot.AddComponent<GameBootstrap>();               // frame rate + DOTween init (same single owner as SCN_Main)
            var controller = boot.AddComponent<LoadingController>();

            var audioGo = new GameObject("LoadingAudio");
            var amb = new GameObject("Ambience", typeof(AudioSource)).GetComponent<AudioSource>(); amb.transform.SetParent(audioGo.transform);
            var sfx = new GameObject("SFX", typeof(AudioSource)).GetComponent<AudioSource>(); sfx.transform.SetParent(audioGo.transform);
            var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>(PotionPalsAudioSetup.MixerPath);
            amb.outputAudioMixerGroup = PotionPalsAudioSetup.Group(mixer, "BGM");
            sfx.outputAudioMixerGroup = PotionPalsAudioSetup.Group(mixer, "Magic");
            amb.playOnAwake = sfx.playOnAwake = false;
            var la = audioGo.AddComponent<LoadingAudio>();
            B.SetRef(la, "ambience", amb); B.SetRef(la, "sfx", sfx);
            B.SetRef(la, "ambienceClip", AssetDatabase.LoadAssetAtPath<AudioClip>(AmbienceClip));
            B.SetRef(la, "openChime", AssetDatabase.LoadAssetAtPath<AudioClip>(ChimeClip));
            B.SetRef(la, "transitionWhoosh", AssetDatabase.LoadAssetAtPath<AudioClip>(WhooshClip));

            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();

            // ---------------- canvas
            var canvasGo = new GameObject("Canvas_Loading", typeof(RectTransform)) { layer = 5 };
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 5f;
            canvas.sortingLayerName = "UI";
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 0f; scaler.referencePixelsPerUnit = 100;
            canvasGo.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)canvasGo.transform;

            Image Deco(RectTransform parent, string name, string sprite, Vector2 anchor, Vector2 size, Color c, Material m = null)
            {
                var img = B.Img(B.Child(name, parent), B.Sp(sprite), c, preserve: true);
                B.Place(img.rectTransform, anchor, Vector2.zero, size);
                if (m != null) img.material = m;
                return img;
            }

            // background (full bleed, cover-fit, never stretched)
            var bgRoot = B.Child("BackgroundRoot", root); B.Stretch(bgRoot);
            var bgGroup = bgRoot.gameObject.AddComponent<CanvasGroup>();
            B.CoverImage(bgRoot, "BG_Loading", BG);
            var sky = Deco(bgRoot, "SkyGlow", PA.Glow, new Vector2(0.5f, 0.72f), new Vector2(1400, 1200), B.WithA(lavender, 0.22f), glow);
            sky.preserveAspect = false;
            // soft dark scrim behind the bar + status so the text reads over the lit village
            var scrim = Deco(bgRoot, "BottomScrim", PA.Glow, new Vector2(0.5f, 0.075f), new Vector2(1500, 560), new Color(0.08f, 0.04f, 0.18f, 0.6f));
            scrim.preserveAspect = false;

            // celestial
            var cel = B.Child("CelestialRoot", root); B.Stretch(cel);
            var moonGlow = Deco(cel, "MoonGlow", PA.Glow, new Vector2(0.6f, 0.665f), new Vector2(900, 900), B.WithA(gold, 0.5f), glowHdr);
            var moon = Deco(cel, "Moon", Moon, new Vector2(0.6f, 0.665f), new Vector2(560, 560), Color.white);
            var stars = B.Child("AmbientStars", cel); B.Stretch(stars);
            var rng = new System.Random(7);
            for (int i = 0; i < 10; i++)
            {
                var a = new Vector2(0.06f + (float)rng.NextDouble() * 0.88f, 0.42f + (float)rng.NextDouble() * 0.38f);
                if (Vector2.Distance(a, new Vector2(0.55f, 0.6f)) < 0.2f) a.x = a.x < 0.55f ? a.x * 0.4f : 0.82f + (a.x - 0.55f) * 0.3f;
                var s = Deco(stars, "Star" + i, PA.Star, a, Vector2.one * (22 + (float)rng.NextDouble() * 34), B.WithA(i % 3 == 0 ? cream : gold, 0.85f), glowHdr);
                B.Idle(s.gameObject, UIIdleMotion.Motion.Twinkle, 0.55f, 1.6f + (float)rng.NextDouble() * 1.8f);
            }

            // back clouds (softer, smaller, tinted towards the sky)
            var cloudBack = B.Child("CloudBackRoot", root); B.Stretch(cloudBack);
            var cb1 = Deco(cloudBack, "Cloud_Back_01", Cloud1, new Vector2(0.14f, 0.585f), new Vector2(500, 250), new Color(0.82f, 0.76f, 0.98f, 0.78f));
            var cb2 = Deco(cloudBack, "Cloud_Back_02", Cloud2, new Vector2(0.9f, 0.7f), new Vector2(440, 220), new Color(0.82f, 0.76f, 0.98f, 0.7f));

            // broom trail particles (between base canvas and character canvas)
            var charRoot = B.Child("CharacterRoot", root); B.Stretch(charRoot);
            Nested(charRoot, 5, false);
            var catRoot = B.Child("WizardCat", charRoot);
            var catSize = new Vector2(760, 507) * 1.1f; // loading polish: +10 %
            B.Place(catRoot, new Vector2(0.5f, 0.565f), Vector2.zero, catSize);
            var catFloat = B.Child("Float", catRoot); B.Stretch(catFloat);
            var catVisual = B.Img(B.Child("Visual", catFloat), B.Sp(Cat), Color.white, preserve: true); B.Stretch(catVisual.rectTransform);
            var tailLocal = new Vector3(-0.39f * catSize.x, -0.2f * catSize.y, 0f); // broom bristles, measured on the sprite
            var trail = BuildTrail(catFloat, tailLocal, gold, mint, lavender);
            trail.transform.SetAsFirstSibling();
            var burst = BuildBurst(catFloat, tailLocal + new Vector3(30f, 10f, 0f));
            var floaters = B.Child("FloatingIngredients", charRoot); B.Stretch(floaters);
            foreach (var (icon, a, size, dur) in new[] { (PA.Tile + "Tile_Icon_SunStar.png", new Vector2(0.17f, 0.69f), 86f, 2.6f),
                                                          (PA.Tile + "Tile_Icon_ManaPotion.png", new Vector2(0.86f, 0.535f), 80f, 3.1f),
                                                          (PA.Tile + "Tile_Icon_MagicLeaf.png", new Vector2(0.24f, 0.47f), 72f, 2.9f) })
            {
                var f = Deco(floaters, "Float_" + System.IO.Path.GetFileNameWithoutExtension(icon), icon, a, Vector2.one * size, new Color(1, 1, 1, 0.92f));
                B.Idle(f.gameObject, UIIdleMotion.Motion.Bob, 14f, dur);
            }
            floaters.gameObject.SetActive(false); // the star / potion / leaf floaters are no longer shown (kept, wired, inactive)

            // front clouds (faster parallax, above the character, clear of the logo)
            var cloudFront = B.Child("CloudFrontRoot", root); B.Stretch(cloudFront);
            Nested(cloudFront, 8, false);
            var cf1 = Deco(cloudFront, "Cloud_Front_01", Cloud1, new Vector2(0.06f, 0.475f), new Vector2(620, 310), Color.white);
            var cf2 = Deco(cloudFront, "Cloud_Front_02", Cloud2, new Vector2(0.97f, 0.455f), new Vector2(560, 280), Color.white);

            // ---------------- UI inside the safe area
            var safe = B.Child("SafeAreaRoot", root); B.Stretch(safe);
            Nested(safe, 10, true);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            var tipRt = B.Child("LoadingTip", safe);
            B.Place(tipRt, new Vector2(0.5f, 0.885f), Vector2.zero, new Vector2(960, 150));
            var tipGroup = tipRt.gameObject.AddComponent<CanvasGroup>();
            var tip = B.Text(B.Child("Text", tipRt), "A little magic awaits...", T.bodyFont, null, 50, cream, FontStyles.Normal); // typography: LoadingTip (Nunito Bold 50)
            B.Stretch(tip.rectTransform); tip.textWrappingMode = TextWrappingModes.Normal;

            var logo = B.Child("GameLogo", safe);
            B.Place(logo, new Vector2(0.5f, 0.27f), Vector2.zero, new Vector2(660, 412) * 1.13f); // +13 %, lifted clear of the thicker bar
            logo.gameObject.AddComponent<CanvasGroup>();
            var logoImg = B.Img(logo, B.Sp(PA.Logo), Color.white, preserve: true);
            logo.gameObject.AddComponent<Mask>().showMaskGraphic = true;          // shine is clipped to the logo's own alpha
            var shine = B.Img(B.Child("Shine", logo), B.Sp(PA.Glow), new Color(1f, 0.95f, 0.8f, 0.55f));
            shine.material = glowHdr; shine.preserveAspect = false;
            B.Place(shine.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-700, 0), new Vector2(150, 700));
            shine.rectTransform.localRotation = Quaternion.Euler(0, 0, 18f);

            var barRoot = B.Child("ProgressBarRoot", safe);
            B.Place(barRoot, new Vector2(0.5f, 0.11f), Vector2.zero, new Vector2(820, 86)); // thicker bar (was 780×62)
            var barGroup = barRoot.gameObject.AddComponent<CanvasGroup>();
            var bar = B.Instantiate(B.ProgressBar, barRoot, "ProgressBar"); B.Stretch(bar);
            bar.Find("Frame").name = "ProgressBackground";
            B.Stretch((RectTransform)bar.Find("FillArea"), 9, 9, 9, 9);
            var fill = bar.Find("FillArea/Fill"); fill.name = "ProgressFill";
            // turquoise potion liquid (same family as the cauldron brew): tint the mint fill sprite towards teal
            fill.GetComponent<Image>().color = Hex("#B4FFF1");
            bar.GetComponent<UIProgressBar>().SetValue(0f);                     // scene starts at 0 % (matches the label)
            // soft turquoise glow over the liquid (additive, spills a little past the caps)
            var fillGlow = B.Img(B.Child("ProgressGlow", fill), B.Sp(PA.Glow), B.WithA(Hex("#5FF2D2"), 0.3f));
            fillGlow.material = glowHdr; fillGlow.preserveAspect = false; fillGlow.raycastTarget = false;
            B.Stretch(fillGlow.rectTransform, -22, -26, -22, -26);
            B.Idle(fillGlow.gameObject, UIIdleMotion.Motion.Pulse, 0.25f, 1.4f);
            // the leading edge: a glow + a four-point sparkle star (as in the mock-up)
            var head = B.Img(B.Child("ProgressShine", fill), B.Sp(PA.Glow), new Color(0.85f, 1f, 0.96f, 0.9f));
            head.material = glowHdr;
            head.rectTransform.anchorMin = head.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            head.rectTransform.sizeDelta = new Vector2(110, 110); head.rectTransform.anchoredPosition = new Vector2(-12, 0);
            B.Idle(head.gameObject, UIIdleMotion.Motion.Pulse, 0.35f, 0.9f);
            var spark = B.Img(B.Child("ProgressSparkle", fill), B.Sp(PA.Star), new Color(1f, 0.97f, 0.86f, 1f));
            spark.material = glowHdr; spark.raycastTarget = false;
            spark.rectTransform.anchorMin = spark.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            spark.rectTransform.sizeDelta = new Vector2(120, 120); spark.rectTransform.anchoredPosition = new Vector2(-12, 0);
            B.Idle(spark.gameObject, UIIdleMotion.Motion.Breathe, 0.14f, 1.1f);

            var row = B.Child("StatusRow", safe);
            B.Place(row, new Vector2(0.5f, 0.052f), Vector2.zero, new Vector2(960, 72));
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter; hlg.spacing = 14; hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false; hlg.childForceExpandHeight = true;
            var status = B.Text(B.Child("LoadingStatus", row), "Brewing a little magic...", T.bodyFont, null, 46, Color.white, FontStyles.Normal);
            var pct = B.Text(B.Child("LoadingPercentage", row), "0%", T.titleFont, null, 50, gold, FontStyles.Bold);

            // transition + error (own canvases on top)
            var transLayer = B.Child("TransitionOverlay", root); B.Stretch(transLayer);
            Nested(transLayer, 50, true);
            var trans = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath("VFX_ScreenTransition")), transLayer);
            B.Stretch((RectTransform)trans.transform);

            var errLayer = B.Child("ErrorPanel", root); B.Stretch(errLayer);
            Nested(errLayer, 60, true);
            var err = B.Instantiate(B.PopupBase, errLayer, "Popup_Error"); B.Stretch(err);
            err.Find("Panel/CloseButton").gameObject.SetActive(false);
            ((RectTransform)err.Find("Panel")).sizeDelta = new Vector2(820, 760);
            err.Find("Panel/TitlePlate").GetComponentInChildren<TextMeshProUGUI>().text = "Oops!";
            var content = err.Find("Panel/Content");
            var msg = B.Text(B.Child("Message", content), "The magic fizzled out. Please try again.", T.bodyFont, null, 44, T.darkText, FontStyles.Bold);
            msg.textWrappingMode = TextWrappingModes.Normal; msg.rectTransform.sizeDelta = new Vector2(0, 170);
            var retry = B.Instantiate(B.BtnPrimary, content, "RetryButton");
            retry.sizeDelta = new Vector2(0, 150);
            retry.GetComponentInChildren<TextMeshProUGUI>().text = "Retry";
            B.AddLeadingIcon(retry, PA.IconReplay);
            err.gameObject.SetActive(false);

            // ---------------- wiring
            var view = canvasGo.AddComponent<LoadingScreenView>();
            var so = new SerializedObject(view);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("background", bgGroup); R("moon", moon.rectTransform); R("moonGlow", moonGlow);
            R("cloudBack1", cb1.rectTransform); R("cloudBack2", cb2.rectTransform); R("cloudFront1", cf1.rectTransform); R("cloudFront2", cf2.rectTransform);
            R("catRoot", catRoot); R("catFloat", catFloat); R("catVisual", catVisual.rectTransform); R("sparkleBurst", burst); R("floatingIcons", floaters);
            R("tipGroup", tipGroup); R("tip", tip); R("logo", logo); R("logoShine", shine.rectTransform);
            R("progressGroup", barGroup); R("progressBar", bar.GetComponent<UIProgressBar>()); R("status", status); R("percentage", pct);
            R("transition", trans.GetComponent<ScreenTransition>());
            R("errorPopup", err.GetComponent<UIPopup>()); R("errorMessage", msg); R("retryButton", retry.GetComponent<Button>());
            so.ApplyModifiedPropertiesWithoutUndo();
            B.SetRef(controller, "view", view); B.SetRef(controller, "loadingAudio", la);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, PotionPalsPaths.LoadingScene);
            log.Add("SCN_Loading built: " + PotionPalsPaths.LoadingScene);

            PotionPalsProjectSetup.ApplyBuildScenes();
            log.Add("Build list: " + string.Join(", ", EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path))));
            EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            log.AddRange(PotionPalsTypography.BuildAll()); // Loading texts get the typography styles too
            return log;
        }

        private static void Nested(RectTransform rt, int order, bool raycaster)
        {
            var c = rt.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true; c.sortingLayerName = "UI"; c.sortingOrder = order;
            if (raycaster) rt.gameObject.AddComponent<GraphicRaycaster>();
        }

        private static void ConfigureImports(List<string> log)
        {
            PotionPalsProductionArt.s_Log.Clear();
            PotionPalsProductionArt.Configure(BG, PotionPalsProductionArt.Kind.Background, 2048, TextureImporterFormat.ASTC_5x5);
            PotionPalsProductionArt.Configure(Cat, PotionPalsProductionArt.Kind.Standalone, 1024, TextureImporterFormat.ASTC_4x4);
            PotionPalsProductionArt.Configure(Moon, PotionPalsProductionArt.Kind.Standalone, 512, TextureImporterFormat.ASTC_5x5);
            PotionPalsProductionArt.Configure(Cloud1, PotionPalsProductionArt.Kind.Standalone, 1024, TextureImporterFormat.ASTC_5x5);
            PotionPalsProductionArt.Configure(Cloud2, PotionPalsProductionArt.Kind.Standalone, 1024, TextureImporterFormat.ASTC_5x5);
            log.AddRange(PotionPalsProductionArt.s_Log);
            ConfigureAmbienceImport(log);
        }

        /// <summary>
        /// The 2-minute ambience loop streams: Decompress On Load (without preload) made AudioSource.Play() decode ~22 MB
        /// of PCM on the main thread right as the loading animation starts. Streaming keeps a small buffer instead.
        /// </summary>
        public static void ConfigureAmbienceImport(List<string> log)
        {
            if (!(AssetImporter.GetAtPath(AmbienceClip) is AudioImporter imp)) return;
            var s = imp.defaultSampleSettings;
            if (s.loadType == AudioClipLoadType.Streaming && s.compressionFormat == AudioCompressionFormat.Vorbis
                && !imp.ContainsSampleSettingsOverride("Android")) return;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            imp.defaultSampleSettings = s;
            imp.ClearSampleSettingOverride("Android");
            imp.SaveAndReimport();
            log?.Add("Loading ambience: Streaming (Vorbis q" + s.quality.ToString("0.0") + ")");
        }

        // ------------------------------------------------------------------ particles (canvas pixels, Hierarchy scaling)
        private static ParticleSystem NewPs(Transform parent, string name, string mat, int order, Vector3 local)
        {
            var go = new GameObject(name) { layer = 5 };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.playOnAwake = true; main.scalingMode = ParticleSystemScalingMode.Hierarchy; main.startColor = Color.white;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(V.MatVFX + "/MAT_VFX_" + mat + ".mat");
            r.sortingLayerName = "UI"; r.sortingOrder = order; r.maxParticleSize = 3f;
            return ps;
        }

        private static ParticleSystem.MinMaxGradient Mix(params Color[] colors)
        {
            var g = new Gradient();
            g.SetKeys(colors.Select((c, i) => new GradientColorKey(c, i / (float)Mathf.Max(1, colors.Length - 1))).ToArray(),
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
        }

        private static void FadeShrink(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1f, 1, 0.2f));
        }

        /// <summary>Soft stars + magic-trail streaks streaming back from the broom (world space → they lag behind the bob).</summary>
        private static GameObject BuildTrail(Transform parent, Vector3 local, Color gold, Color mint, Color lavender)
        {
            var stars = NewPs(parent, "BroomMagicTrail", "Star", 2, local);
            var m = stars.main; m.loop = true; m.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            m.startSpeed = 0f; m.startSize = new ParticleSystem.MinMaxCurve(12f, 28f); m.maxParticles = 40;
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = Mix(gold, mint, lavender);
            var em = stars.emission; em.rateOverTime = 16f;
            var sh = stars.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 18f;
            var vel = stars.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(-260f, -150f); vel.y = new ParticleSystem.MinMaxCurve(-30f, 25f); vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var rot = stars.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
            FadeShrink(stars);

            var streak = NewPs(stars.transform, "TrailStreaks", "Swoosh", 1, Vector3.zero);
            var sm = streak.main; sm.loop = true; sm.startLifetime = 0.8f; sm.startSpeed = 0f; sm.startSize = new ParticleSystem.MinMaxCurve(110f, 160f);
            sm.maxParticles = 8; sm.simulationSpace = ParticleSystemSimulationSpace.World; sm.startColor = Mix(gold, lavender);
            sm.startRotation = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            var sem = streak.emission; sem.rateOverTime = 3.5f;
            var sv = streak.velocityOverLifetime; sv.enabled = true; sv.space = ParticleSystemSimulationSpace.Local;
            sv.x = new ParticleSystem.MinMaxCurve(-220f, -160f); sv.y = new ParticleSystem.MinMaxCurve(-10f, 10f); sv.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            FadeShrink(streak);
            return stars.gameObject;
        }

        /// <summary>Emit-on-demand sparkle burst (LoadingScreenView calls Emit at random intervals).</summary>
        private static ParticleSystem BuildBurst(Transform parent, Vector3 local)
        {
            var ps = NewPs(parent, "SparkleBurst", "Star", 6, local);
            var m = ps.main; m.loop = false; m.playOnAwake = false; m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(90f, 220f); m.startSize = new ParticleSystem.MinMaxCurve(14f, 30f); m.maxParticles = 24;
            m.startColor = new Color(1f, 0.9f, 0.6f);
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 12f;
            var lv = ps.limitVelocityOverLifetime; lv.enabled = true; lv.limit = 0f; lv.dampen = 0.08f;
            FadeShrink(ps);
            return ps;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using PotionPals.Core;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PotionPals.EditorTools
{
    /// <summary>Read-only validation of the technical setup. Never modifies the project.</summary>
    public static class PotionPalsProjectValidator
    {
        public readonly struct Check
        {
            public readonly string Category, Name, Detail;
            public readonly bool Passed;
            public Check(string category, string name, bool passed, string detail) { Category = category; Name = name; Passed = passed; Detail = detail; }
            public override string ToString() => (Passed ? "PASS " : "FAIL ") + "[" + Category + "] " + Name + (string.IsNullOrEmpty(Detail) ? "" : " — " + Detail);
        }

        [MenuItem("Tools/Potion Pals/Validate Project", priority = 1)]
        public static void ValidateMenu()
        {
            var all = ValidateSettings();
            all.AddRange(ValidateMainSceneOpeningIfNeeded());
            int fails = all.Count(c => !c.Passed);
            var msg = "[PotionPals] Validation: " + (all.Count - fails) + "/" + all.Count + " passed\n" + string.Join("\n", all.OrderBy(c => c.Passed));
            if (fails > 0) Debug.LogWarning(msg); else Debug.Log(msg);
        }

        static Check C(string cat, string name, bool ok, object actual = null) =>
            new Check(cat, name, ok, actual == null ? null : "actual: " + actual);

        // ------------------------------------------------------------------ project-level settings
        public static List<Check> ValidateSettings()
        {
            var r = new List<Check>();
            var a = NamedBuildTarget.Android;
            const string PS = "Player";
            r.Add(C(PS, "Product Name", PlayerSettings.productName == PotionPalsPaths.ProductName, PlayerSettings.productName));
            r.Add(C(PS, "Version 0.1.0", PlayerSettings.bundleVersion == PotionPalsPaths.Version, PlayerSettings.bundleVersion));
            r.Add(C(PS, "Package Name", PlayerSettings.GetApplicationIdentifier(a) == PotionPalsPaths.PackageName, PlayerSettings.GetApplicationIdentifier(a)));
            r.Add(C(PS, "Bundle Version Code >= 1", PlayerSettings.Android.bundleVersionCode >= 1, PlayerSettings.Android.bundleVersionCode));
            r.Add(C(PS, "Active build target Android", EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android, EditorUserBuildSettings.activeBuildTarget));
            r.Add(C(PS, "Orientation Portrait", PlayerSettings.defaultInterfaceOrientation == UIOrientation.Portrait, PlayerSettings.defaultInterfaceOrientation));
            r.Add(C(PS, "Fullscreen Window", PlayerSettings.fullScreenMode == FullScreenMode.FullScreenWindow, PlayerSettings.fullScreenMode));
            r.Add(C(PS, "Hide Navigation Bar", PlayerSettings.Android.startInFullscreen));
            r.Add(C(PS, "Render Outside Safe Area", PlayerSettings.Android.renderOutsideSafeArea));
            r.Add(C(PS, "Optimized Frame Pacing", PlayerSettings.Android.optimizedFramePacing));
            r.Add(C(PS, "Linear Color Space", PlayerSettings.colorSpace == ColorSpace.Linear, PlayerSettings.colorSpace));
            r.Add(C(PS, "IL2CPP", PlayerSettings.GetScriptingBackend(a) == ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(a)));
            r.Add(C(PS, ".NET Standard 2.1", PlayerSettings.GetApiCompatibilityLevel(a) == ApiCompatibilityLevel.NET_Standard, PlayerSettings.GetApiCompatibilityLevel(a)));
            r.Add(C(PS, "ARM64 only", PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64, PlayerSettings.Android.targetArchitectures));
            r.Add(C(PS, "Min API 26", PlayerSettings.Android.minSdkVersion == AndroidSdkVersions.AndroidApiLevel26, PlayerSettings.Android.minSdkVersion));
            r.Add(C(PS, "Target API Automatic", PlayerSettings.Android.targetSdkVersion == AndroidSdkVersions.AndroidApiLevelAuto, PlayerSettings.Android.targetSdkVersion));
            r.Add(C(PS, "Incremental GC", PlayerSettings.gcIncremental));
            r.Add(C(PS, "Managed Stripping Minimal", PlayerSettings.GetManagedStrippingLevel(a) == ManagedStrippingLevel.Minimal, PlayerSettings.GetManagedStrippingLevel(a)));
            r.Add(C(PS, "Strip Engine Code", PlayerSettings.stripEngineCode));
            r.Add(C(PS, "Internet Access Auto", !PlayerSettings.Android.forceInternetPermission));
            r.Add(C(PS, "Write Permission Internal", !PlayerSettings.Android.forceSDCardPermission));
            r.Add(C(PS, "App Category Game", PlayerSettings.Android.appCategory.ToString().ToLowerInvariant() == "game", PlayerSettings.Android.appCategory));
            r.Add(C(PS, "Unity Splash hidden", !PlayerSettings.SplashScreen.show));
            r.Add(C(PS, "Unsafe Code disabled", !PlayerSettings.allowUnsafeCode));
            r.Add(C(PS, "Auto Graphics API", PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android)));
            r.Add(C(PS, "Android texture compression includes ASTC", PlayerSettings.Android.textureCompressionFormats.Contains(TextureCompressionFormat.ASTC), string.Join(",", PlayerSettings.Android.textureCompressionFormats)));
            var ps = PotionPalsProjectSetup.ProjectSettingsObject("ProjectSettings.asset");
            r.Add(C(PS, "Resolution Scaling disabled", ps.FindProperty("resolutionScalingMode").intValue == 0));
            r.Add(C(PS, "Active Input Handling = Input System (New)", ps.FindProperty("activeInputHandler").intValue == 1, ps.FindProperty("activeInputHandler").intValue));

            // Graphics / Quality
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PotionPalsPaths.UrpAsset);
            r.Add(C("Graphics", "UniversalRP asset exists (single)", urp != null && AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }).Length == 1));
            r.Add(C("Graphics", "Default Render Pipeline = UniversalRP", GraphicsSettings.defaultRenderPipeline == urp, GraphicsSettings.defaultRenderPipeline ? GraphicsSettings.defaultRenderPipeline.name : "None"));
            r.Add(C("Graphics", "Current pipeline active", GraphicsSettings.currentRenderPipeline == urp));
            r.Add(C("Graphics", "URP_COMPATIBILITY_MODE not defined", !PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Contains("URP_COMPATIBILITY_MODE")));

            int medium = System.Array.IndexOf(QualitySettings.names, PotionPalsPaths.QualityLevelName);
            r.Add(C("Quality", "Medium level exists", medium >= 0));
            if (medium >= 0)
            {
                var qs = PotionPalsProjectSetup.ProjectSettingsObject("QualitySettings.asset");
                var defaults = qs.FindProperty("m_PerPlatformDefaultQuality");
                int androidDefault = -1;
                for (int i = 0; i < defaults.arraySize; i++)
                    if (defaults.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == "Android")
                        androidDefault = defaults.GetArrayElementAtIndex(i).FindPropertyRelative("second").intValue;
                r.Add(C("Quality", "Android default = Medium", androidDefault == medium, androidDefault));
                var l = qs.FindProperty("m_QualitySettings").GetArrayElementAtIndex(medium);
                SerializedProperty Q(string n) => l.FindPropertyRelative(n);
                r.Add(C("Quality", "Medium RP = UniversalRP", Q("customRenderPipeline").objectReferenceValue == urp));
                r.Add(C("Quality", "Realtime Reflection Probes off", !Q("realtimeReflectionProbes").boolValue));
                r.Add(C("Quality", "Fixed DPI Factor 1", Mathf.Approximately(Q("resolutionScalingFixedDPIFactor").floatValue, 1f)));
                r.Add(C("Quality", "Realtime GI CPU Low", Q("realtimeGICPUUsage").intValue == 25, Q("realtimeGICPUUsage").intValue));
                r.Add(C("Quality", "VSync Don't Sync", Q("vSyncCount").intValue == 0));
                r.Add(C("Quality", "Adaptive VSync off", !Q("adaptiveVsync").boolValue));
                r.Add(C("Quality", "Mipmap limit Full Res", Q("globalTextureMipmapLimit").intValue == 0));
                r.Add(C("Quality", "Anisotropic Per Texture", Q("anisotropicTextures").intValue == 1));
                r.Add(C("Quality", "Mipmap Streaming off", !Q("streamingMipmapsActive").boolValue));
                r.Add(C("Quality", "Particle Raycast Budget 64", Q("particleRaycastBudget").intValue == 64));
                r.Add(C("Quality", "Async Upload 2ms / 16MB / persistent", Q("asyncUploadTimeSlice").intValue == 2 && Q("asyncUploadBufferSize").intValue == 16 && Q("asyncUploadPersistentBuffer").boolValue));
            }

            // URP asset
            if (urp != null)
            {
                var r2d = AssetDatabase.LoadAssetAtPath<Renderer2DData>(PotionPalsPaths.Renderer2DAsset);
                var u = new SerializedObject(urp);
                var list = u.FindProperty("m_RendererDataList");
                int idx = u.FindProperty("m_DefaultRendererIndex").intValue;
                r.Add(C("URP", "Default Renderer = Renderer2D", r2d != null && idx < list.arraySize && list.GetArrayElementAtIndex(idx).objectReferenceValue == r2d));
                r.Add(C("URP", "HDR on", urp.supportsHDR));
                r.Add(C("URP", "Render Scale 1.0", Mathf.Approximately(urp.renderScale, 1f), urp.renderScale));
                r.Add(C("URP", "MSAA disabled", urp.msaaSampleCount == 1, urp.msaaSampleCount));
                r.Add(C("URP", "Depth/Opaque texture off", !urp.supportsCameraDepthTexture && !urp.supportsCameraOpaqueTexture));
                r.Add(C("URP", "SRP Batcher on", urp.useSRPBatcher));
                r.Add(C("URP", "GPU Resident Drawer off", u.FindProperty("m_GPUResidentDrawerMode").intValue == 0));
                r.Add(C("URP", "Terrain Holes off", !urp.supportsTerrainHoles));
                r.Add(C("URP", "LOD Cross Fade off", !u.FindProperty("m_EnableLODCrossFade").boolValue));
                r.Add(C("URP", "Shadows off (main + additional)", !u.FindProperty("m_MainLightShadowsSupported").boolValue && !u.FindProperty("m_AdditionalLightShadowsSupported").boolValue));
                r.Add(C("URP", "Color Grading LDR, LUT 32", urp.colorGradingMode == ColorGradingMode.LowDynamicRange && urp.colorGradingLutSize == 32));
                r.Add(C("URP", "Alpha processing / lens flares / adaptive perf off",
                    !u.FindProperty("m_AllowPostProcessAlphaOutput").boolValue && !u.FindProperty("m_SupportDataDrivenLensFlare").boolValue
                    && !u.FindProperty("m_SupportScreenSpaceLensFlare").boolValue && !u.FindProperty("m_UseAdaptivePerformance").boolValue));

                if (r2d != null)
                {
                    var d = new SerializedObject(r2d);
                    r.Add(C("Renderer2D", "Post-process data assigned", d.FindProperty("m_PostProcessData").objectReferenceValue != null));
                    r.Add(C("Renderer2D", "No extra renderer features", d.FindProperty("m_RendererFeatures").arraySize == 0, d.FindProperty("m_RendererFeatures").arraySize));
                    r.Add(C("Renderer2D", "Camera Sorting Layer Texture off", !d.FindProperty("m_UseCameraSortingLayersTexture").boolValue));
                    r.Add(C("Renderer2D", "Depth/Stencil buffer on (Sprite Mask support)", d.FindProperty("m_UseDepthStencilBuffer").boolValue));
                    r.Add(C("Renderer2D", "Default material Sprite-Lit", d.FindProperty("m_DefaultMaterialType").intValue == 0));
                }
            }

            // Sorting layers
            var names = SortingLayer.layers.Select(s => s.name).ToList();
            var ordered = PotionPalsPaths.SortingLayers.All(names.Contains) &&
                          PotionPalsPaths.SortingLayers.Select(n => names.IndexOf(n)).SequenceEqual(PotionPalsPaths.SortingLayers.Select(n => names.IndexOf(n)).OrderBy(i => i));
            r.Add(C("Sorting", "Sorting layers present and ordered", ordered, string.Join("|", names)));

            // Folders / assets
            r.Add(C("Folders", "Folder structure present", PotionPalsPaths.Folders.All(f => AssetDatabase.IsValidFolder(PotionPalsPaths.Root + "/" + f)) && AssetDatabase.IsValidFolder("Assets/ThirdParty")));
            var vp = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PotionPalsPaths.VolumeProfile);
            r.Add(C("Volume", "VP_PotionPals_Global exists", vp != null));
            if (vp != null)
            {
                r.Add(C("Volume", "Bloom present & active", vp.TryGet(out Bloom b) && b.active && b.intensity.overrideState));
                r.Add(C("Volume", "Bloom quarter-res, HQ filtering off (mobile GPU)", b != null && b.downscale.overrideState && b.downscale.value == BloomDownscaleMode.Quarter && !b.highQualityFiltering.value));
                r.Add(C("Volume", "Color Adjustments present", vp.Has<ColorAdjustments>()));
                r.Add(C("Volume", "Vignette disabled", !vp.TryGet(out Vignette v) || !v.active));
                r.Add(C("Volume", "No gameplay-hostile effects", !vp.Has<MotionBlur>() && !vp.Has<DepthOfField>() && !vp.Has<FilmGrain>() && !vp.Has<LensDistortion>() && !vp.Has<ChromaticAberration>()));
            }

            // Build list
            var scenes = EditorBuildSettings.scenes;
            r.Add(C("Build", "SCN_Loading first, SCN_Main second (both enabled)", scenes.Length > 1 && scenes[0].path == PotionPalsPaths.LoadingScene && scenes[0].enabled && scenes[1].path == PotionPalsPaths.MainScene && scenes[1].enabled, string.Join(",", scenes.Take(2).Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path)))));
            r.Add(C("Build", "Every build-list scene exists", scenes.All(s => AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path) != null)));
            var amb = AssetImporter.GetAtPath(PotionPalsLoadingBuilder.AmbienceClip) as AudioImporter;
            r.Add(C("Audio", "Loading ambience loop streams (no main-thread decode on Play)", amb != null && amb.defaultSampleSettings.loadType == AudioClipLoadType.Streaming && !amb.ContainsSampleSettingsOverride("Android")));

            // DOTween
            var settings = Resources.Load<ScriptableObject>("DOTweenSettings");
            r.Add(C("DOTween", "DOTweenSettings found", settings != null));
            if (settings != null) r.Add(C("DOTween", "Safe Mode on", new SerializedObject(settings).FindProperty("useSafeMode").boolValue));
            // DOTween's editor re-applies this flag whenever its folder is (re)imported, e.g. on a fresh clone: with it off it
            // deletes DOTween.Modules.asmdef, and every asmdef referencing "DOTween.Modules" stops compiling.
            if (settings != null) r.Add(C("DOTween", "createASMDEF on (keeps DOTween.Modules.asmdef on a clean clone)",
                new SerializedObject(settings).FindProperty("createASMDEF").boolValue && AssetDatabase.LoadAssetAtPath<UnityEditorInternal.AssemblyDefinitionAsset>("Assets/Plugins/Demigiant/DOTween/Modules/DOTween.Modules.asmdef") != null));
            // Referencing the module types makes this a compile-time check; the assembly name proves they live in the DOTween.Modules asmdef.
            var moduleAssemblies = new[] { typeof(DOTweenModuleUI), typeof(DOTweenModuleSprite), typeof(DOTweenModuleAudio), typeof(DOTweenModulePhysics), typeof(DOTweenModulePhysics2D) }
                .Select(t => t.Assembly.GetName().Name).Distinct().ToArray();
            r.Add(C("DOTween", "Modules compiled in DOTween.Modules (UI/Sprite/Audio/Physics/Physics2D)", moduleAssemblies.Length == 1 && moduleAssemblies[0] == "DOTween.Modules", string.Join(",", moduleAssemblies)));
            r.Add(C("DOTween", "DOTWEEN define on Android", PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';').Contains("DOTWEEN")));
            return r;
        }

        // ------------------------------------------------------------------ scene checks
        public static List<Check> ValidateMainSceneOpeningIfNeeded()
        {
            var scene = SceneManager.GetSceneByPath(PotionPalsPaths.MainScene);
            bool opened = false;
            if (!scene.IsValid() || !scene.isLoaded)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(PotionPalsPaths.MainScene) == null)
                    return new List<Check> { C("Scene", "SCN_Main exists", false) };
                scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Additive);
                opened = true;
            }
            try { return ValidateScene(scene); }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        public static List<Check> ValidateScene(Scene scene)
        {
            var r = new List<Check>();
            const string S = "Scene";
            var roots = scene.GetRootGameObjects();
            T[] All<T>() where T : Component => roots.SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();

            var cams = All<Camera>();
            r.Add(C(S, "Exactly one Camera", cams.Length == 1, cams.Length));
            if (cams.Length > 0)
            {
                var cam = cams[0];
                r.Add(C(S, "Camera tagged MainCamera", cam.CompareTag("MainCamera")));
                r.Add(C(S, "Camera orthographic, size 5", cam.orthographic && Mathf.Approximately(cam.orthographicSize, 5f), cam.orthographicSize));
                r.Add(C(S, "Camera at (0,0,-10), no rotation", cam.transform.position == new Vector3(0, 0, -10) && cam.transform.rotation == Quaternion.identity));
                r.Add(C(S, "Camera clip 0.1 / 100", Mathf.Approximately(cam.nearClipPlane, 0.1f) && Mathf.Approximately(cam.farClipPlane, 100f)));
                r.Add(C(S, "Camera background #30204D", (Color32)cam.backgroundColor is var c && c.r == 0x30 && c.g == 0x20 && c.b == 0x4D, cam.backgroundColor));
                r.Add(C(S, "Camera HDR + MSAA use pipeline", cam.allowHDR && cam.allowMSAA));
                var data = cam.GetComponent<UniversalAdditionalCameraData>();
                r.Add(C(S, "Camera post-processing on", data != null && data.renderPostProcessing));
                r.Add(C(S, "Camera uses default renderer (Renderer2D)", data != null && new SerializedObject(data).FindProperty("m_RendererIndex").intValue == -1));
            }
            var listeners = All<AudioListener>();
            r.Add(C(S, "Exactly one AudioListener", listeners.Length == 1, listeners.Length));

            var globals = All<Light2D>().Where(l => l.lightType == Light2D.LightType.Global).ToArray();
            r.Add(C(S, "One Global Light 2D per blend style", globals.GroupBy(l => l.blendStyleIndex).All(g => g.Count() == 1) && globals.Length >= 1, globals.Length));
            if (globals.Length > 0)
            {
                var g = globals[0];
                var layers = new SerializedObject(g).FindProperty("m_ApplyToSortingLayers");
                var ids = Enumerable.Range(0, layers.arraySize).Select(i => layers.GetArrayElementAtIndex(i).intValue).ToList();
                r.Add(C(S, "Global Light white / 1 / blend 0", g.color == Color.white && Mathf.Approximately(g.intensity, 1f) && g.blendStyleIndex == 0));
                r.Add(C(S, "Global Light targets all sorting layers", SortingLayer.layers.All(l => ids.Contains(l.id)), ids.Count + "/" + SortingLayer.layers.Length));
            }

            var vols = All<Volume>().Where(v => v.isGlobal).ToArray();
            r.Add(C(S, "One Global Volume using VP_PotionPals_Global", vols.Length == 1 && vols[0].sharedProfile != null && AssetDatabase.GetAssetPath(vols[0].sharedProfile) == PotionPalsPaths.VolumeProfile, vols.Length));

            var systems = All<EventSystem>();
            r.Add(C(S, "Exactly one EventSystem", systems.Length == 1, systems.Length));
            if (systems.Length == 1)
                r.Add(C(S, "EventSystem uses InputSystemUIInputModule only", systems[0].GetComponent<InputSystemUIInputModule>() != null && systems[0].GetComponent<StandaloneInputModule>() == null));

            r.Add(C(S, "Exactly one GameBootstrap", All<GameBootstrap>().Length == 1, All<GameBootstrap>().Length));

            // root = no Canvas above it (isRootCanvas is unreliable for nested canvases under inactive objects)
            var canvases = All<Canvas>().Where(c => c.transform.parent == null || c.transform.parent.GetComponentInParent<Canvas>(true) == null).ToArray();
            r.Add(C(S, "Root Canvas present", canvases.Length >= 1, canvases.Length));
            foreach (var cv in canvases)
            {
                var sc = cv.GetComponent<CanvasScaler>();
                r.Add(C(S, cv.name + ": Scale With Screen Size 1080x1920, match width (0), PPU 100",
                    sc != null && sc.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize && sc.referenceResolution == new Vector2(1080, 1920)
                    && Mathf.Approximately(sc.matchWidthOrHeight, 0f) && Mathf.Approximately(sc.referencePixelsPerUnit, 100f)));
                if (cv.renderMode == RenderMode.ScreenSpaceCamera)
                    r.Add(C(S, cv.name + ": Screen Space Camera has camera", cv.worldCamera != null));
            }
            r.Add(C(S, "SafeAreaFitter present", All<SafeAreaFitter>().Length >= 1));

            // Missing scripts / references
            int missingScripts = roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                                      .Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
            r.Add(C(S, "No missing scripts", missingScripts == 0, missingScripts));
            var missingRefs = new List<string>();
            foreach (var comp in All<Component>())
            {
                if (comp == null) continue;
                var it = new SerializedObject(comp).GetIterator();
                while (it.NextVisible(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                        missingRefs.Add(comp.name + "." + comp.GetType().Name + "." + it.propertyPath);
            }
            r.Add(C(S, "No missing object references", missingRefs.Count == 0, string.Join(", ", missingRefs)));
            return r;
        }
    }
}

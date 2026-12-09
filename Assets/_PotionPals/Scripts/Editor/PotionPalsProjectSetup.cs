using System.Collections.Generic;
using System.Linq;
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
using UnityEngine.UI;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Idempotent project setup. Every step only writes values that differ from the target and
    /// only creates assets/objects that do not exist yet, so it is safe to run repeatedly.
    /// Each change is logged as "Setting: before -> after".
    /// </summary>
    public static class PotionPalsProjectSetup
    {
        private static readonly List<string> s_Changes = new List<string>();

        [MenuItem("Tools/Potion Pals/Apply Project Setup", priority = 0)]
        public static void ApplyAllMenu()
        {
            var changes = ApplyAll();
            Debug.Log("[PotionPals] Setup finished. " + changes.Count + " change(s):\n" + string.Join("\n", changes));
        }

        public static List<string> ApplyAll()
        {
            s_Changes.Clear();
            ApplyPlayerSettings();
            ApplyGraphicsAndQuality();
            ApplyUrpAsset();
            ApplySortingLayers();
            ApplyFolders();
            ApplyVolumeProfile();
            ApplyMainScene();
            ApplyBuildScenes();
            AssetDatabase.SaveAssets();
            return new List<string>(s_Changes);
        }

        // ---------------------------------------------------------------- helpers
        private static void Record(string setting, object before, object after) =>
            s_Changes.Add(setting + ": " + before + " -> " + after);

        // Explicit Unity null check: GetComponent can return a "fake null" object in the Editor, which ?? would not catch.
        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            if (c != null) return c;
            Record("Component", "missing", typeof(T).Name + " on " + go.name);
            return go.AddComponent<T>();
        }

        private static void SetBool(SerializedObject so, string path, bool value, string label)
        {
            var p = so.FindProperty(path);
            if (p == null) { Debug.LogWarning("[PotionPals] Property not found: " + label + " (" + path + ")"); return; }
            if (p.boolValue == value) return;
            Record(label, p.boolValue, value);
            p.boolValue = value;
        }

        private static void SetInt(SerializedObject so, string path, int value, string label)
        {
            var p = so.FindProperty(path);
            if (p == null) { Debug.LogWarning("[PotionPals] Property not found: " + label + " (" + path + ")"); return; }
            if (p.intValue == value) return;
            Record(label, p.intValue, value);
            p.intValue = value;
        }

        private static void SetFloat(SerializedObject so, string path, float value, string label)
        {
            var p = so.FindProperty(path);
            if (p == null) { Debug.LogWarning("[PotionPals] Property not found: " + label + " (" + path + ")"); return; }
            if (Mathf.Approximately(p.floatValue, value)) return;
            Record(label, p.floatValue, value);
            p.floatValue = value;
        }

        internal static SerializedObject ProjectSettingsObject(string file) =>
            new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/" + file)[0]);

        // ---------------------------------------------------------------- Player Settings
        public static void ApplyPlayerSettings()
        {
            var android = NamedBuildTarget.Android;

            if (PlayerSettings.productName != PotionPalsPaths.ProductName)
            { Record("Product Name", PlayerSettings.productName, PotionPalsPaths.ProductName); PlayerSettings.productName = PotionPalsPaths.ProductName; }
            if (PlayerSettings.bundleVersion != PotionPalsPaths.Version)
            { Record("Version", PlayerSettings.bundleVersion, PotionPalsPaths.Version); PlayerSettings.bundleVersion = PotionPalsPaths.Version; }
            var id = PlayerSettings.GetApplicationIdentifier(android);
            if (id != PotionPalsPaths.PackageName)
            { Record("Android Package Name", id, PotionPalsPaths.PackageName); PlayerSettings.SetApplicationIdentifier(android, PotionPalsPaths.PackageName); }
            if (PlayerSettings.Android.bundleVersionCode < 1)
            { Record("Bundle Version Code", PlayerSettings.Android.bundleVersionCode, 1); PlayerSettings.Android.bundleVersionCode = 1; }
            if (PlayerSettings.defaultInterfaceOrientation != UIOrientation.Portrait)
            { Record("Default Orientation", PlayerSettings.defaultInterfaceOrientation, UIOrientation.Portrait); PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait; }
            if (PlayerSettings.fullScreenMode != FullScreenMode.FullScreenWindow)
            { Record("Fullscreen Mode", PlayerSettings.fullScreenMode, FullScreenMode.FullScreenWindow); PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow; }
            if (!PlayerSettings.Android.startInFullscreen)
            { Record("Hide Navigation Bar", false, true); PlayerSettings.Android.startInFullscreen = true; }
            if (!PlayerSettings.Android.renderOutsideSafeArea)
            { Record("Render Outside Safe Area", false, true); PlayerSettings.Android.renderOutsideSafeArea = true; }
            if (!PlayerSettings.Android.optimizedFramePacing)
            { Record("Optimized Frame Pacing", false, true); PlayerSettings.Android.optimizedFramePacing = true; }
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            { Record("Color Space", PlayerSettings.colorSpace, ColorSpace.Linear); PlayerSettings.colorSpace = ColorSpace.Linear; }
            if (PlayerSettings.GetScriptingBackend(android) != ScriptingImplementation.IL2CPP)
            { Record("Scripting Backend", PlayerSettings.GetScriptingBackend(android), "IL2CPP"); PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP); }
            if (PlayerSettings.GetApiCompatibilityLevel(android) != ApiCompatibilityLevel.NET_Standard)
            { Record("API Compatibility", PlayerSettings.GetApiCompatibilityLevel(android), ".NET Standard 2.1"); PlayerSettings.SetApiCompatibilityLevel(android, ApiCompatibilityLevel.NET_Standard); }
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
            { Record("Target Architectures", PlayerSettings.Android.targetArchitectures, "ARM64"); PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64; }
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel26)
            { Record("Minimum API", PlayerSettings.Android.minSdkVersion, "API 26"); PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26; }
            if (PlayerSettings.Android.targetSdkVersion != AndroidSdkVersions.AndroidApiLevelAuto)
            { Record("Target API", PlayerSettings.Android.targetSdkVersion, "Automatic"); PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto; }
            if (!PlayerSettings.gcIncremental)
            { Record("Incremental GC", false, true); PlayerSettings.gcIncremental = true; }
            if (PlayerSettings.GetManagedStrippingLevel(android) != ManagedStrippingLevel.Minimal)
            { Record("Managed Stripping", PlayerSettings.GetManagedStrippingLevel(android), "Minimal"); PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Minimal); }
            if (!PlayerSettings.stripEngineCode)
            { Record("Strip Engine Code", false, true); PlayerSettings.stripEngineCode = true; }
            if (PlayerSettings.Android.forceInternetPermission)
            { Record("Internet Access", "Require", "Auto"); PlayerSettings.Android.forceInternetPermission = false; }
            if (PlayerSettings.Android.forceSDCardPermission)
            { Record("Write Permission", "External", "Internal"); PlayerSettings.Android.forceSDCardPermission = false; }
            if (PlayerSettings.SplashScreen.show)
            { Record("Show Unity Splash", true, false); PlayerSettings.SplashScreen.show = false; } // no-op/locked on Personal licences
            if (PlayerSettings.allowUnsafeCode)
            { Record("Allow Unsafe Code", true, false); PlayerSettings.allowUnsafeCode = false; }
            if (!PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android))
            { Record("Auto Graphics API", false, true); PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, true); }

            // Settings without a public API: edit through SerializedObject.
            var so = ProjectSettingsObject("ProjectSettings.asset");
            SetInt(so, "resolutionScalingMode", 0, "Resolution Scaling (0 = Disabled)");
            SetInt(so, "activeInputHandler", 1, "Active Input Handling (1 = Input System Package)");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- Graphics + Quality
        public static void ApplyGraphicsAndQuality()
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PotionPalsPaths.UrpAsset);
            if (urp == null) { Debug.LogError("[PotionPals] URP asset missing at " + PotionPalsPaths.UrpAsset); return; }

            if (GraphicsSettings.defaultRenderPipeline != urp)
            {
                Record("Graphics Default Render Pipeline", GraphicsSettings.defaultRenderPipeline ? GraphicsSettings.defaultRenderPipeline.name : "None", urp.name);
                GraphicsSettings.defaultRenderPipeline = urp;
            }

            var names = QualitySettings.names;
            int medium = System.Array.IndexOf(names, PotionPalsPaths.QualityLevelName);
            if (medium < 0) { Debug.LogError("[PotionPals] Quality level 'Medium' not found."); return; }

            var qs = ProjectSettingsObject("QualitySettings.asset");
            var level = qs.FindProperty("m_QualitySettings").GetArrayElementAtIndex(medium);
            string P(string n) => level.propertyPath + "." + n;

            var rp = qs.FindProperty(P("customRenderPipeline"));
            if (rp.objectReferenceValue != urp) { Record("Medium RP Asset", rp.objectReferenceValue ? rp.objectReferenceValue.name : "None", urp.name); rp.objectReferenceValue = urp; }
            SetBool(qs, P("realtimeReflectionProbes"), false, "Medium Realtime Reflection Probes");
            SetFloat(qs, P("resolutionScalingFixedDPIFactor"), 1f, "Medium Fixed DPI Factor");
            SetInt(qs, P("realtimeGICPUUsage"), 25, "Medium Realtime GI CPU Usage (25 = Low)");
            SetInt(qs, P("vSyncCount"), 0, "Medium VSync Count");
            SetBool(qs, P("adaptiveVsync"), false, "Medium Adaptive VSync");
            SetInt(qs, P("globalTextureMipmapLimit"), 0, "Medium Global Mipmap Limit");
            SetInt(qs, P("anisotropicTextures"), 1, "Medium Anisotropic (1 = Per Texture)");
            SetBool(qs, P("streamingMipmapsActive"), false, "Medium Mipmap Streaming");
            SetInt(qs, P("particleRaycastBudget"), 64, "Medium Particle Raycast Budget");
            SetInt(qs, P("asyncUploadTimeSlice"), 2, "Medium Async Upload Time Slice");
            SetInt(qs, P("asyncUploadBufferSize"), 16, "Medium Async Upload Buffer Size");
            SetBool(qs, P("asyncUploadPersistentBuffer"), true, "Medium Async Upload Persistent Buffer");

            // Android default quality level = Medium.
            var defaults = qs.FindProperty("m_PerPlatformDefaultQuality");
            for (int i = 0; i < defaults.arraySize; i++)
            {
                var e = defaults.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("first").stringValue != "Android") continue;
                var v = e.FindPropertyRelative("second");
                if (v.intValue != medium) { Record("Android Default Quality", names[Mathf.Clamp(v.intValue, 0, names.Length - 1)], names[medium]); v.intValue = medium; }
            }
            qs.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- URP asset
        public static void ApplyUrpAsset()
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PotionPalsPaths.UrpAsset);
            var r2d = AssetDatabase.LoadAssetAtPath<Renderer2DData>(PotionPalsPaths.Renderer2DAsset);
            if (urp == null || r2d == null) { Debug.LogError("[PotionPals] URP asset or Renderer2D missing."); return; }

            var so = new SerializedObject(urp);
            var list = so.FindProperty("m_RendererDataList");
            int idx = so.FindProperty("m_DefaultRendererIndex").intValue;
            if (list.arraySize == 0 || idx >= list.arraySize || list.GetArrayElementAtIndex(idx).objectReferenceValue != r2d)
                Debug.LogError("[PotionPals] Default renderer of UniversalRP is not Renderer2D. Fix manually in the URP asset (not auto-changed to avoid breaking renderer indices).");

            SetBool(so, "m_RequireDepthTexture", false, "URP Depth Texture");
            SetBool(so, "m_RequireOpaqueTexture", false, "URP Opaque Texture");
            SetBool(so, "m_SupportsHDR", true, "URP HDR");
            SetFloat(so, "m_RenderScale", 1f, "URP Render Scale");
            SetInt(so, "m_MSAA", 1, "URP MSAA (1 = Disabled)");
            SetInt(so, "m_UpscalingFilter", 0, "URP Upscaling Filter (0 = Automatic)");
            SetInt(so, "m_GPUResidentDrawerMode", 0, "URP GPU Resident Drawer");
            SetBool(so, "m_SupportsTerrainHoles", false, "URP Terrain Holes");
            SetBool(so, "m_EnableLODCrossFade", false, "URP LOD Cross Fade");
            SetBool(so, "m_UseSRPBatcher", true, "URP SRP Batcher");
            SetBool(so, "m_MainLightShadowsSupported", false, "URP Main Light Cast Shadows");
            SetBool(so, "m_AdditionalLightShadowsSupported", false, "URP Additional Light Shadows");
            SetInt(so, "m_ColorGradingMode", 0, "URP Color Grading Mode (0 = LDR)");
            SetInt(so, "m_ColorGradingLutSize", 32, "URP LUT Size");
            SetBool(so, "m_AllowPostProcessAlphaOutput", false, "URP Alpha Processing");
            SetBool(so, "m_SupportDataDrivenLensFlare", false, "URP Data Driven Lens Flare");
            SetBool(so, "m_SupportScreenSpaceLensFlare", false, "URP Screen Space Lens Flare");
            SetBool(so, "m_UseAdaptivePerformance", false, "URP Adaptive Performance");
            so.ApplyModifiedPropertiesWithoutUndo();
            // Renderer2D is intentionally not modified: its current values (Default sort mode, 4 blend styles,
            // HDR emulation 1, light RT scale 0.5, depth/stencil on, no features, sorting-layer texture off) already match the target.
        }

        // ---------------------------------------------------------------- Sorting layers
        public static void ApplySortingLayers()
        {
            var tm = ProjectSettingsObject("TagManager.asset");
            var arr = tm.FindProperty("m_SortingLayers");

            var existing = new List<(string name, uint id, bool locked)>();
            for (int i = 0; i < arr.arraySize; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                existing.Add((e.FindPropertyRelative("name").stringValue, e.FindPropertyRelative("uniqueID").uintValue, e.FindPropertyRelative("locked").boolValue));
            }

            var usedIds = new HashSet<uint>(existing.Select(x => x.id));
            var desired = new List<(string name, uint id, bool locked)>();
            foreach (var name in PotionPalsPaths.SortingLayers)
            {
                var found = existing.FirstOrDefault(x => x.name == name);
                if (found.name != null) { desired.Add(found); continue; }
                uint id = (uint)Animator.StringToHash("PotionPals.SortingLayer." + name);
                while (id == 0 || usedIds.Contains(id)) id++;
                usedIds.Add(id);
                desired.Add((name, id, false));
            }
            // Keep any user-created layer that is not in our list (appended on top, never deleted).
            desired.AddRange(existing.Where(x => !PotionPalsPaths.SortingLayers.Contains(x.name)));

            bool same = desired.Count == existing.Count && desired.Select(x => x.name).SequenceEqual(existing.Select(x => x.name));
            if (same) return;

            Record("Sorting Layers", string.Join("|", existing.Select(x => x.name)), string.Join("|", desired.Select(x => x.name)));
            arr.arraySize = desired.Count;
            for (int i = 0; i < desired.Count; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("name").stringValue = desired[i].name;
                e.FindPropertyRelative("uniqueID").uintValue = desired[i].id;
                e.FindPropertyRelative("locked").boolValue = desired[i].locked;
            }
            tm.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- Folders
        public static void ApplyFolders()
        {
            EnsureFolder("Assets/ThirdParty");
            foreach (var f in PotionPalsPaths.Folders) EnsureFolder(PotionPalsPaths.Root + "/" + f);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
            Record("Folder", "missing", path);
        }

        // ---------------------------------------------------------------- Volume profile
        public static VolumeProfile ApplyVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PotionPalsPaths.VolumeProfile);
            if (profile == null)
            {
                EnsureFolder(System.IO.Path.GetDirectoryName(PotionPalsPaths.VolumeProfile).Replace('\\', '/'));
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PotionPalsPaths.VolumeProfile);
                Record("Volume Profile", "missing", PotionPalsPaths.VolumeProfile);
            }

            // Starting values are written only when the override is first added, so later art tuning is never overwritten.
            if (!profile.Has<Bloom>())
            {
                var b = AddComponent<Bloom>(profile);
                b.threshold.Override(1.0f);
                b.intensity.Override(0.35f);
                b.scatter.Override(0.6f);
                b.tint.Override(Color.white);
                b.highQualityFiltering.Override(false);
                Record("VP Bloom", "missing", "threshold 1, intensity 0.35, scatter 0.6, HQ off");
            }
            if (!profile.Has<ColorAdjustments>())
            {
                var c = AddComponent<ColorAdjustments>(profile);
                c.postExposure.Override(0f);
                c.contrast.Override(0f);
                c.saturation.Override(0f);
                c.colorFilter.Override(Color.white);
                c.hueShift.Override(0f);
                Record("VP Color Adjustments", "missing", "neutral");
            }
            if (!profile.Has<Vignette>())
            {
                var v = AddComponent<Vignette>(profile);
                v.intensity.Override(0.2f);
                v.active = false;
                Record("VP Vignette", "missing", "added, disabled (intensity 0.2 when enabled)");
            }
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T AddComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = profile.Add<T>(false);
            c.name = typeof(T).Name;
            c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        // ---------------------------------------------------------------- Main scene
        public static void ApplyMainScene()
        {
            var active = EditorSceneManager.GetActiveScene();
            if (active.isDirty && active.path != PotionPalsPaths.MainScene)
            {
                Debug.LogError("[PotionPals] Save the currently open scene before running scene setup.");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(PotionPalsPaths.MainScene) == null)
            {
                // Copy (not move/rename) so SampleScene and its GUID stay untouched as a backup.
                if (!AssetDatabase.CopyAsset(PotionPalsPaths.SampleScene, PotionPalsPaths.MainScene))
                { Debug.LogError("[PotionPals] Could not create " + PotionPalsPaths.MainScene); return; }
                Record("Scene", "missing", PotionPalsPaths.MainScene + " (copied from SampleScene)");
            }

            var scene = active.path == PotionPalsPaths.MainScene ? active : EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            GameObject Root(string name)
            {
                var go = roots.FirstOrDefault(r => r.name == name);
                if (go != null) return go;
                go = new GameObject(name);
                Record("Scene object", "missing", name);
                return go;
            }

            // Camera
            var camGo = roots.FirstOrDefault(r => r.GetComponent<Camera>() != null) ?? Root("Main Camera");
            var cam = GetOrAdd<Camera>(camGo);
            if (!camGo.CompareTag("MainCamera")) camGo.tag = "MainCamera";
            camGo.transform.SetPositionAndRotation(new Vector3(0, 0, -10), Quaternion.identity);
            var camSo = new SerializedObject(cam);
            SetBool(camSo, "orthographic", true, "Camera Orthographic");
            SetFloat(camSo, "orthographic size", 5f, "Camera Ortho Size");
            SetFloat(camSo, "near clip plane", 0.1f, "Camera Near Clip");
            SetFloat(camSo, "far clip plane", 100f, "Camera Far Clip");
            SetInt(camSo, "m_ClearFlags", (int)CameraClearFlags.SolidColor, "Camera Clear Flags");
            SetBool(camSo, "m_HDR", true, "Camera HDR (use pipeline)");
            SetBool(camSo, "m_AllowMSAA", true, "Camera MSAA (use pipeline)");
            camSo.ApplyModifiedPropertiesWithoutUndo();
            Color bg = PotionPalsPaths.CameraBackground;
            if (cam.backgroundColor != bg) { Record("Camera Background", cam.backgroundColor, "#30204D"); cam.backgroundColor = bg; }
            var camData = cam.GetUniversalAdditionalCameraData();
            if (!camData.renderPostProcessing) { Record("Camera Post Processing", false, true); camData.renderPostProcessing = true; }
            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (listeners.Length == 0) { camGo.AddComponent<AudioListener>(); Record("AudioListener", "missing", "on Main Camera"); }

            // Global Light 2D – target every sorting layer so lit sprites never go dark, white/1 keeps colours neutral.
            var light = roots.Select(r => r.GetComponent<Light2D>()).FirstOrDefault(l => l != null && l.lightType == Light2D.LightType.Global);
            if (light == null)
            {
                var lgo = Root("Global Light 2D");
                light = lgo.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Global;
            }
            var lso = new SerializedObject(light);
            var layers = lso.FindProperty("m_ApplyToSortingLayers");
            var ids = SortingLayer.layers.Select(l => l.id).ToArray();
            bool layersMatch = layers.arraySize == ids.Length && Enumerable.Range(0, ids.Length).All(i => layers.GetArrayElementAtIndex(i).intValue == ids[i]);
            if (!layersMatch)
            {
                Record("Global Light 2D target layers", layers.arraySize + " layer(s)", "all " + ids.Length + " layers");
                layers.arraySize = ids.Length;
                for (int i = 0; i < ids.Length; i++) layers.GetArrayElementAtIndex(i).intValue = ids[i];
            }
            SetFloat(lso, "m_Intensity", 1f, "Global Light Intensity");
            SetInt(lso, "m_BlendStyleIndex", 0, "Global Light Blend Style");
            lso.ApplyModifiedPropertiesWithoutUndo();
            if (light.color != Color.white) { Record("Global Light Color", light.color, Color.white); light.color = Color.white; }

            // Global Volume
            var volGo = Root("Global Volume");
            var vol = GetOrAdd<Volume>(volGo);
            vol.isGlobal = true;
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PotionPalsPaths.VolumeProfile);
            if (vol.sharedProfile != profile) { Record("Global Volume profile", vol.sharedProfile ? vol.sharedProfile.name : "None", profile ? profile.name : "None"); vol.sharedProfile = profile; }

            // Systems
            var systems = Root("Systems");
            if (systems.GetComponent<GameBootstrap>() == null) { systems.AddComponent<GameBootstrap>(); Record("GameBootstrap", "missing", "on Systems"); }

            Root("Environment");
            Root("GameplayRoot");

            // UI root: Screen Space - Camera so gameplay UI can share the camera with particles / post-processing.
            var uiRoot = roots.FirstOrDefault(r => r.name == "UIRoot");
            if (uiRoot == null)
            {
                uiRoot = new GameObject("UIRoot", typeof(RectTransform));
                Record("Scene object", "missing", "UIRoot (Canvas)");
            }
            uiRoot.layer = LayerMask.NameToLayer("UI");
            var canvas = GetOrAdd<Canvas>(uiRoot);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 5f;
            canvas.sortingLayerName = "UI";
            var scaler = GetOrAdd<CanvasScaler>(uiRoot);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f; // match width: portrait 9:16..9:20 never crops horizontally
            scaler.referencePixelsPerUnit = 100;
            if (uiRoot.GetComponent<GraphicRaycaster>() == null) uiRoot.AddComponent<GraphicRaycaster>();

            var safe = uiRoot.transform.Find("SafeArea");
            if (safe == null)
            {
                var sgo = new GameObject("SafeArea", typeof(RectTransform));
                sgo.layer = uiRoot.layer;
                sgo.transform.SetParent(uiRoot.transform, false);
                var rt = (RectTransform)sgo.transform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                safe = sgo.transform;
                Record("Scene object", "missing", "UIRoot/SafeArea");
            }
            if (safe.GetComponent<SafeAreaFitter>() == null) safe.gameObject.AddComponent<SafeAreaFitter>();

            Root("VFXRoot");
            Root("AudioRoot");

            // EventSystem with Input System UI module only.
            var es = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            if (es == null) { es = Root("EventSystem").AddComponent<EventSystem>(); }
            var legacy = es.GetComponent<StandaloneInputModule>();
            if (legacy != null) { Object.DestroyImmediate(legacy); Record("EventSystem", "StandaloneInputModule", "removed"); }
            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                var module = es.gameObject.AddComponent<InputSystemUIInputModule>();
                module.AssignDefaultActions();
                Record("EventSystem", "no input module", "InputSystemUIInputModule");
            }

            // Hierarchy order.
            string[] order = { "Main Camera", "Global Light 2D", "Global Volume", "Systems", "Environment", "GameplayRoot", "UIRoot", "VFXRoot", "AudioRoot", "EventSystem" };
            int sibling = 0;
            foreach (var n in order)
            {
                var go = scene.GetRootGameObjects().FirstOrDefault(r => r.name == n);
                if (go != null) go.transform.SetSiblingIndex(sibling++);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ---------------------------------------------------------------- Build scene list
        public static void ApplyBuildScenes()
        {
            // SCN_Loading boots first (when it exists), then SCN_Main; any other scene is kept but disabled.
            var wanted = new List<string>();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(PotionPalsPaths.LoadingScene) != null) wanted.Add(PotionPalsPaths.LoadingScene);
            wanted.Add(PotionPalsPaths.MainScene);
            var current = EditorBuildSettings.scenes.ToList();
            bool ok = current.Count >= wanted.Count
                      && wanted.Select((p, i) => current[i].path == p && current[i].enabled).All(b => b)
                      && current.Skip(wanted.Count).All(s => !s.enabled);
            if (ok) return;

            var list = wanted.Select(p => new EditorBuildSettingsScene(p, true)).ToList();
            list.AddRange(current.Where(s => !wanted.Contains(s.path)).Select(s => new EditorBuildSettingsScene(s.path, false)));
            Record("Build Scene List", string.Join(",", current.Select(s => s.path + (s.enabled ? "" : "(off)"))), string.Join(",", list.Select(s => s.path + (s.enabled ? "" : "(off)"))));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Presentation;
using PotionPals.UI;
using PotionPals.VFX;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;
using Sel = PotionPals.EditorTools.PotionPalsArtSelection;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Phase 3 scene assembly on top of the Phase 2 scene: canvas layering for VFX, pooled VFX, cauldron / mascot /
    /// tray-warning views, result reveal, additive glows, audio mixer wiring and GameFeedbackController.
    /// Always run after PotionPalsGameplayBuilder (RebuildAll does).
    /// </summary>
    public static class PotionPalsPolishBuilder
    {
        [MenuItem("Tools/Potion Pals/Rebuild Game Scene + Polish (full)", priority = 4)]
        public static void RebuildEverythingMenu() => Debug.Log("[PotionPals] " + string.Join("\n", RebuildEverything()));

        public static List<string> RebuildEverything()
        {
            var log = new List<string>();
            log.AddRange(V.BuildAll(false));
            log.AddRange(PotionPalsGameplayBuilder.RebuildAll());
            log.AddRange(BuildPolish());
            log.AddRange(PotionPalsFtueBuilder.BuildAll()); // Expansion Phase 2 layout + FTUE wiring sit on top of the rebuilt screens
            return log;
        }

        public static List<string> BuildPolish()
        {
            var log = new List<string>();
            var T = PotionPalsArtPipeline.CreateTheme();
            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var uiRoot = roots.First(g => g.name == "UIRoot").transform as RectTransform;
            var safe = uiRoot.Find("SafeArea") as RectTransform;
            var gameplay = safe.Find("Screen_Gameplay") as RectTransform;
            var systems = roots.First(g => g.name == "Systems");
            var motion = UpgradeMotion(log);
            var glow = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var glowHdr = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlowHDR);
            GameObject Pf(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath(name));
            VfxEffect Fx(string name) => Pf(name).GetComponent<VfxEffect>();

            // ---------------- canvas layering
            var mainCanvas = uiRoot.GetComponent<Canvas>();
            const AdditionalCanvasShaderChannels dissolveChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2 | AdditionalCanvasShaderChannels.TexCoord3;
            mainCanvas.additionalShaderChannels |= dissolveChannels;
            Nested(uiRoot.Find("Home_Background"), "UI", -10, false, 0);                 // ambient dust (UI -5) sits between bg and UI
            Nested(gameplay.Find("TrayTiles"), "UIEffects", 10, false, dissolveChannels); // tray tiles above their trails (order 0)
            Nested(uiRoot.Find("PopupLayer"), "Overlay", 0, true, dissolveChannels);       // popups above gameplay VFX

            // VFX layer + pool
            var vfxLayer = uiRoot.Find("VFXLayer") as RectTransform;
            if (vfxLayer == null) { vfxLayer = B.Child("VFXLayer", uiRoot); B.Stretch(vfxLayer); }
            vfxLayer.SetSiblingIndex(uiRoot.Find("PopupLayer").GetSiblingIndex());
            foreach (Transform c in vfxLayer.Cast<Transform>().ToArray()) Object.DestroyImmediate(c.gameObject);
            var dust = (GameObject)PrefabUtility.InstantiatePrefab(Pf("VFX_AmbientMagicDust"), vfxLayer);
            dust.transform.localPosition = Vector3.zero;
            foreach (var p in systems.GetComponents<VfxPool>()) Object.DestroyImmediate(p);
            var pool = systems.AddComponent<VfxPool>();
            B.SetRef(pool, "container", vfxLayer);

            // transition layer
            var transLayer = uiRoot.Find("TransitionLayer") as RectTransform;
            if (transLayer != null) Object.DestroyImmediate(transLayer.gameObject);
            transLayer = B.Child("TransitionLayer", uiRoot); B.Stretch(transLayer); transLayer.SetAsLastSibling();
            Nested(transLayer, "Overlay", 50, true, 0);
            var trans = (GameObject)PrefabUtility.InstantiatePrefab(Pf("VFX_ScreenTransition"), transLayer);
            B.Stretch((RectTransform)trans.transform);

            // ---------------- additive glows (UI): soft lights & stars become light, not paint
            var glowSprites = new HashSet<Sprite>(new[] { PA.Glow, PA.Star, PA.CauldronGlow }.Concat(Sel.Glows.Where(p => !p.Contains("circle_a"))).Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null));
            int converted = 0;
            foreach (var img in uiRoot.GetComponentsInChildren<Image>(true))
            {
                if (img.sprite == null || !glowSprites.Contains(img.sprite) || img.GetComponent<ScreenTransition>() != null) continue;
                if (img.name.Contains("Shade") || img.name.Contains("Shadow")) continue; // dark backings stay alpha-blended
                bool star = img.sprite.name.StartsWith("star") || img.sprite.name.StartsWith("Star");
                img.material = star ? glowHdr : glow;
                if (!star) img.color = new Color(img.color.r, img.color.g, img.color.b, img.color.a * 0.75f); // additive reads brighter
                converted++;
            }
            log.Add("Additive glow material on " + converted + " UI images");

            // ---------------- cauldron (gameplay)
            var cauldronRt = gameplay.Find("CauldronArea/Cauldron") as RectTransform;
            foreach (var n in new[] { "Glow", "Bubble0", "Bubble1", "Bubble2", "Bubble3", "VFX_CauldronGlow", "VFX_CauldronBubbles" })
            { var t = cauldronRt.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
            var cg = (GameObject)PrefabUtility.InstantiatePrefab(Pf("VFX_CauldronGlow"), cauldronRt);
            ((RectTransform)cg.transform).anchoredPosition = new Vector2(0, 40);
            cg.transform.SetAsFirstSibling();
            var bubbles = (GameObject)PrefabUtility.InstantiatePrefab(Pf("VFX_CauldronBubbles"), cauldronRt);
            bubbles.transform.localPosition = new Vector3(0f, 52f, 0f); // cauldron mouth (0.16 × 320)
            foreach (var c in cauldronRt.GetComponents<CauldronView>()) Object.DestroyImmediate(c);
            var cauldron = cauldronRt.gameObject.AddComponent<CauldronView>();
            B.SetRef(cauldron, "visual", cauldronRt.Find("Visual"));
            B.SetRef(cauldron, "glow", cauldronRt.Find("Visual/Glow").GetComponent<Image>()); // Cauldron_Glow dome reacts to progress
            B.SetRef(cauldron, "bubbles", bubbles.GetComponent<ParticleSystem>());

            // ---------------- mascot (gameplay): pose acting replaces the generic idle
            var mascotImg = gameplay.Find("CauldronArea/Mascot").GetComponent<Image>();
            foreach (var c in mascotImg.GetComponents<UIIdleMotion>()) Object.DestroyImmediate(c);
            foreach (var c in mascotImg.GetComponents<MascotView>()) Object.DestroyImmediate(c);
            var mascot = mascotImg.gameObject.AddComponent<MascotView>();
            B.SetRef(mascot, "body", mascotImg.rectTransform); B.SetRef(mascot, "image", mascotImg);
            B.SetRef(mascot, "idle", B.Sp(PA.CatIdle)); B.SetRef(mascot, "happy", B.Sp(PA.CatHappy)); B.SetRef(mascot, "excited", B.Sp(PA.CatExcited));
            B.SetRef(mascot, "worried", B.Sp(PA.CatWorried)); B.SetRef(mascot, "sad", B.Sp(PA.CatSad));

            // ---------------- tray warning glow
            var tray = gameplay.Find("Tray") as RectTransform;
            var oldWarn = tray.Find("WarningGlow"); if (oldWarn != null) Object.DestroyImmediate(oldWarn.gameObject);
            var warn = B.Img(B.Child("WarningGlow", tray), B.Sp(PA.Glow), new Color(1f, 0.6f, 0.3f, 0f));
            warn.material = glowHdr;
            B.Place(warn.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500, 620));
            warn.transform.SetAsFirstSibling();
            foreach (var c in tray.GetComponents<TrayWarningView>()) Object.DestroyImmediate(c);
            var warning = tray.gameObject.AddComponent<TrayWarningView>();
            B.SetRef(warning, "glow", warn); B.SetRef(warning, "tray", tray);

            // ---------------- result popup: icon group with golden rays
            var result = uiRoot.Find("PopupLayer/Popup_Result");
            var content = result.Find("Panel/Content");
            var icon = content.Find("Icon").GetComponent<Image>();
            var group = B.Child("IconGroup", content);
            group.SetSiblingIndex(icon.transform.GetSiblingIndex());
            group.sizeDelta = new Vector2(0, 260);
            icon.transform.SetParent(group, false);
            B.Stretch(icon.rectTransform);
            var rays = B.Img(B.Child("Rays", group), AssetDatabase.LoadAssetAtPath<Sprite>(V.RaysTex), new Color(1f, 0.8f, 0.45f, 0f));
            rays.material = glowHdr;
            B.Place(rays.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560, 560));
            rays.transform.SetAsFirstSibling();
            B.Idle(rays.gameObject, UIIdleMotion.Motion.Spin, 0f, 14f);
            var resultCtrl = result.GetComponent<ResultController>();
            B.SetRef(resultCtrl, "iconGroup", group); B.SetRef(resultCtrl, "rays", rays);
            var confetti = (GameObject)PrefabUtility.InstantiatePrefab(Pf("VFX_ResultConfetti"), result);
            confetti.transform.localPosition = new Vector3(0f, 1050f, 0f);
            B.SetRef(resultCtrl, "victoryConfetti", confetti.GetComponent<ParticleSystem>());

            // settings popup content pops in one item after another
            var settingsPopup = uiRoot.Find("PopupLayer/Popup_Settings").GetComponent<UIPopup>();
            B.SetRef(settingsPopup, "content", settingsPopup.transform.Find("Panel/Content"));

            // ---------------- audio
            var audio = roots.First(g => g.name == "AudioRoot").GetComponent<AudioManager>();
            PotionPalsAudioSetup.Configure(audio, log);

            // ---------------- feedback controller + flow tweaks
            var flow = systems.GetComponent<GameFlowController>();
            var fso = new SerializedObject(flow);
            fso.FindProperty("cauldron").objectReferenceValue = null; // the CauldronView owns cauldron reactions now
            fso.FindProperty("motion").objectReferenceValue = motion;
            fso.ApplyModifiedPropertiesWithoutUndo();
            foreach (var c in systems.GetComponents<GameFeedbackController>()) Object.DestroyImmediate(c);
            var fb = systems.AddComponent<GameFeedbackController>();
            var so = new SerializedObject(fb);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("flow", flow); R("motion", motion); R("audioManager", audio); R("pool", pool);
            R("cauldron", cauldron); R("mascot", mascot); R("trayWarning", warning);
            R("transition", trans.GetComponent<ScreenTransition>()); R("trayRect", tray);
            R("settingsPopup", settingsPopup); R("resultPopup", result.GetComponent<UIPopup>());
            R("tileSelect", Fx("VFX_TileSelect")); R("tileTrail", Fx("VFX_TileTrail")); R("tileLanding", Fx("VFX_TileLanding"));
            R("tileUnlock", Fx("VFX_TileUnlock")); R("matchBurst", Fx("VFX_MatchBurst")); R("energyTransfer", Fx("VFX_EnergyTransfer"));
            R("comboSpell", Fx("VFX_ComboSpell")); R("comboPillar", Fx("VFX_ComboPillar")); R("ingredientBurst", Fx("VFX_IngredientBurst"));
            R("victoryBurst", Fx("VFX_VictoryBurst")); R("defeatSmoke", Fx("VFX_DefeatSmoke"));
            so.ApplyModifiedPropertiesWithoutUndo();

            TuneBloom(log);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Add("Phase 3 polish built");
            return log;
        }

        private static void Nested(Transform t, string layer, int order, bool raycaster, AdditionalCanvasShaderChannels channels)
        {
            if (t == null) return;
            var c = t.GetComponent<Canvas>();
            if (c == null) c = t.gameObject.AddComponent<Canvas>();
            B.SetCanvasSorting(c, layer, order); // serialized write: the setter is ignored while the screen is inactive
            c.additionalShaderChannels |= channels;
            if (raycaster && t.GetComponent<GraphicRaycaster>() == null) t.gameObject.AddComponent<GraphicRaycaster>();
        }

        private static MotionSettings UpgradeMotion(List<string> log)
        {
            var m = AssetDatabase.LoadAssetAtPath<MotionSettings>(PotionPalsGameplayBuilder.MotionPath);
            if (m == null || m.version >= 3) return m;
            var fresh = ScriptableObject.CreateInstance<MotionSettings>();
            EditorUtility.CopySerialized(fresh, m);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(m);
            log.Add("MotionSettings upgraded to Phase 3 timings (v3)");
            return m;
        }

        /// <summary>
        /// Threshold 1.3 with URP's soft knee keeps LDR UI (≤ 1.0, white text, tile icons) out of the bloom;
        /// only HDR VFX (particle intensity 1.3–2.4, glow 2.2, dissolve edge 2.6) glow.
        /// </summary>
        private static void TuneBloom(List<string> log)
        {
            var vp = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PotionPalsPaths.VolumeProfile);
            if (vp == null || !vp.TryGet(out Bloom b)) return;
            if (!Mathf.Approximately(b.threshold.value, 1.3f) || !Mathf.Approximately(b.intensity.value, 0.7f))
            {
                b.threshold.Override(1.3f);
                b.intensity.Override(0.7f);
                b.scatter.Override(0.68f);
                b.tint.Override(new Color(1f, 0.93f, 0.85f));
                EditorUtility.SetDirty(vp);
                log.Add("Bloom tuned: threshold 1.3, intensity 0.7, scatter 0.68, warm tint");
            }
            if (OptimizeBloom(b)) { EditorUtility.SetDirty(vp); log.Add("Bloom: quarter-resolution pyramid (mobile GPU)"); }
        }

        /// <summary>
        /// Mobile cost: bloom only lifts soft HDR VFX glows, so a quarter-resolution pyramid looks the same while the
        /// prefilter and blur passes touch ~4x fewer pixels at 1080x2400 (bandwidth-bound on Mali/Adreno).
        /// </summary>
        public static bool OptimizeBloom(Bloom b)
        {
            if (b.downscale.overrideState && b.downscale.value == BloomDownscaleMode.Quarter && b.highQualityFiltering.overrideState && !b.highQualityFiltering.value) return false;
            b.downscale.Override(BloomDownscaleMode.Quarter);
            b.highQualityFiltering.Override(false);
            return true;
        }
    }
}

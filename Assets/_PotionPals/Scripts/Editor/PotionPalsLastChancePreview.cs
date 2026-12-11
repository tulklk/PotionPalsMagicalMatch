using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.LastChance;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using C = PotionPals.EditorTools.PotionPalsCryingCatBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Editor-only preview of PF_CryingWizardCat (Potion Pals → Last Chance → Preview): renders any clip at any time into a
    /// PNG / contact sheet in an isolated preview scene. Never touches gameplay, save data, coins, boosters or ads.
    /// </summary>
    public static class PotionPalsLastChancePreview
    {
        public const string Folder = "Logs/Captures/LastChance";

        public sealed class Shot
        {
            public string clip; public float time; public float tearSeconds = 1.2f; public string label;
            public Shot(string clip, float time, string label = null, float tearSeconds = 1.2f) { this.clip = clip; this.time = time; this.label = label ?? clip + " " + time.ToString("0.00"); this.tearSeconds = tearSeconds; }
        }

        [MenuItem("Potion Pals/Last Chance/Preview Contact Sheet", priority = 170)]
        public static void PreviewMenu()
        {
            var path = ContactSheet("cat_contact.png", DefaultShots());
            EditorUtility.RevealInFinder(path);
        }

        public static Shot[] DefaultShots() => new[]
        {
            new Shot("Anim_Cat_DefeatEntrance", 0.1f, "Entrance", 0f), new Shot("Anim_Cat_SadReaction", 0.4f, "SadReaction", 0.3f),
            new Shot("Anim_Cat_CryingLoop", 0.0f, "CryingLoop 0.0"), new Shot("Anim_Cat_CryingLoop", 0.5f, "CryingLoop 0.5"),
            new Shot("Anim_Cat_CryingLoop", 1.25f, "CryingLoop 1.25"), new Shot("Anim_Cat_HeavySobbing", 0.5f, "HeavySob"),
            new Shot("Anim_Cat_LookAtPlayer", 0.3f, "LookAtPlayer"), new Shot("Anim_Cat_HopefulIdle", 0.3f, "Hopeful"),
            new Shot("Anim_Cat_WipeTears", 0.2f, "WipeTears", 0.6f), new Shot("Anim_Cat_HappyReaction", 0.12f, "Happy", 0f),
            new Shot("Anim_Cat_MagicRevival", 0.4f, "MagicRevival", 0f), new Shot("Anim_Cat_TimeoutDisappointed", 0.25f, "Timeout"),
        };

        /// <summary>Renders one pose: clip sampled at time (events up to that time applied), water simulated for tearSeconds.</summary>
        public static Texture2D Render(Shot s, int w = 440, int h = 540)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(C.CatPrefab);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = Vector3.zero;
                var ctrl = go.GetComponent<CryingWizardCatController>();
                var anim = go.GetComponent<Animator>();
                var clip = anim.runtimeAnimatorController.animationClips.First(c => c.name == s.clip);
                // events up to the time (expressions / arms), then the pose
                foreach (var e in AnimationUtility.GetAnimationEvents(clip).Where(e => e.time <= s.time + 1e-4f).OrderBy(e => e.time))
                    switch (e.functionName) { case "Expr": ctrl.Expressions.SetExpression(e.stringParameter, instant: true); break; case "ArmL": ctrl.ArmL(e.stringParameter); break; case "ArmR": ctrl.ArmR(e.stringParameter); break; }
                var tears = ctrl.Tears;
                float flow = Flow(go, clip, s.time);
                tears.ResetWater();
                const float dt = 1f / 30f;
                for (float t = 0f; t < s.tearSeconds; t += dt)
                {
                    clip.SampleAnimation(go, Mathf.Repeat(s.time - s.tearSeconds + t, clip.length));
                    tears.tearFlow = flow;
                    ctrl.Secondary.Step(dt);
                    ctrl.Expressions.Step(dt);
                    tears.Step(dt);
                    foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.Simulate(dt, false, false, false);
                }
                clip.SampleAnimation(go, s.time);
                foreach (var r in go.GetComponentsInChildren<UnityEngine.U2D.Animation.SpriteSkin>(true)) { r.enabled = false; r.enabled = true; }
                tears.tearFlow = flow; tears.Step(dt);

                var camGo = new GameObject("PreviewCam");
                SceneManager.MoveGameObjectToScene(camGo, scene);
                var cam = camGo.AddComponent<Camera>();
                cam.scene = scene;
                cam.orthographic = true; cam.orthographicSize = 2.7f;
                cam.transform.position = new Vector3(0f, 2.35f, -10f);
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.16f, 0.09f, 0.26f, 1f);
                cam.cullingMask = ~0;
                var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                RenderTexture.active = prev; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                return tex;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static float Flow(GameObject go, AnimationClip clip, float time)
        {
            var b = AnimationUtility.GetCurveBindings(clip).FirstOrDefault(x => x.propertyName == "tearFlow");
            var c = b.propertyName != null ? AnimationUtility.GetEditorCurve(clip, b) : null;
            return c != null ? c.Evaluate(time) : 0f;
        }

        // ================================================================== play mode (real SCN_Main, paused + stepped by hand)
        static double s_clock;
        static System.Reflection.MethodInfo s_deform;
        static object s_deformer;

        public static LastChanceController Controller => Object.FindFirstObjectByType<LastChanceController>(FindObjectsInactive.Include);

        /// <summary>Play mode: starts the level if needed and loses it on purpose (preview only; progress is never written by a defeat).</summary>
        public static string PlayDefeat(int maxTaps = 120)
        {
            if (!EditorApplication.isPlaying) return "Enter play mode first";
            EditorApplication.isPaused = true;
            var flow = Object.FindFirstObjectByType<PotionPals.Core.GameFlowController>(FindObjectsInactive.Include);
            var lc = Controller;
            s_clock = 1000.0;
            lc.Clock = () => s_clock;
            if (flow.State == PotionPals.Core.FlowState.Home) { flow.StartLevel(); StepAll(2.5f); }
            int taps = 0;
            while (flow.State != PotionPals.Core.FlowState.Defeat && flow.State != PotionPals.Core.FlowState.Victory && taps < maxTaps)
            {
                if (flow.State == PotionPals.Core.FlowState.Playing && flow.PendingMoves == 0)
                {
                    var s = flow.Session;
                    var inTray = s.Tray.Select(t => s.Layout.Types[t]).ToList();
                    var pick = s.SelectableTiles().OrderBy(t => inTray.Count(x => x == s.Layout.Types[t])).ThenBy(t => t).First();
                    flow.Board.Views[pick].OnPointerClick(null);
                    taps++;
                }
                StepAll(0.1f);
            }
            for (int i = 0; i < 60 && lc.State != LastChanceState.CountingDown; i++) StepAll(1f / 30f);
            return "flow=" + flow.State + " lastChance=" + lc.State + " taps=" + taps + " level=" + flow.Level.levelNumber;
        }

        /// <summary>Advances tweens, the countdown clock, the cat (Animator, water, secondary motion, magic) and Sprite Skin deformation.</summary>
        public static void StepAll(float seconds, float dt = 1f / 30f)
        {
            var lc = Controller;
            for (float e = 0f; e < seconds - 1e-4f; e += dt)
            {
                s_clock += dt;
                PotionPalsPhaseRewardPreview.Advance(dt, dt);
                if (lc != null)
                {
                    lc.Tick(dt);
                    var cat = lc.Cat;
                    if (cat != null && cat.gameObject.activeInHierarchy && cat.Animator.enabled)
                    {
                        cat.Animator.Update(dt);
                        cat.Secondary.Step(dt);
                        cat.Tears.Step(dt);
                        cat.StepMagic(dt);
                        cat.Expressions.Step(dt);
                        foreach (var ps in cat.GetComponentsInChildren<ParticleSystem>()) ps.Simulate(dt, false, false, false);
                    }
                }
            }
            Deform();
        }

        static void Deform()
        {
            if (s_deform == null)
            {
                var t = typeof(UnityEngine.U2D.Animation.SpriteSkin).Assembly.GetType("UnityEngine.U2D.Animation.DeformationManager");
                s_deformer = t.GetProperty("instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).GetValue(null);
                s_deform = t.GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            }
            s_deform.Invoke(s_deformer, null);
        }

        /// <summary>Steps to each time (seconds from now) and captures the screen (1080×2280).</summary>
        public static string CaptureTimeline(string prefix, float[] times, RectInt crop = default)
        {
            float t = 0f;
            var outp = new List<string>();
            foreach (var at in times)
            {
                StepAll(Mathf.Max(0f, at - t));
                t = at;
                var p = Path.Combine(Folder, prefix + "_" + at.ToString("0.00") + ".png");
                PotionPalsPhaseRewardPreview.Capture(p, crop);
                outp.Add(p);
            }
            return string.Join("\n", outp);
        }

        public static string ContactSheet(string file, IList<Shot> shots, int cols = 4, int w = 440, int h = 540)
        {
            Directory.CreateDirectory(Folder);
            int rows = Mathf.CeilToInt(shots.Count / (float)cols);
            var sheet = new Texture2D(cols * w, rows * h, TextureFormat.RGBA32, false);
            for (int i = 0; i < shots.Count; i++)
            {
                var t = Render(shots[i], w, h);
                sheet.SetPixels((i % cols) * w, (rows - 1 - i / cols) * h, w, h, t.GetPixels());
                Object.DestroyImmediate(t);
            }
            sheet.Apply();
            var path = Path.Combine(Folder, file);
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            return Path.GetFullPath(path);
        }
    }
}

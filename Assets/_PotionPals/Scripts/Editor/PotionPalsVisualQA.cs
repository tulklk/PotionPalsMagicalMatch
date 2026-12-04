using System.Collections.Generic;
using System.Linq;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.UI;
using PotionPals.VFX;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Visual QA checkpoints: stages a game state in Edit Mode (board/tray from real GameSession moves, VFX frozen with
    /// ParticleSystem.Simulate, shader parameters set), captures Main Camera WITH post-processing, then reloads the
    /// scene without saving. Output: Docs/Screenshots/Phase3_*.png
    /// </summary>
    public static class PotionPalsVisualQA
    {
        private const string Dir = "Docs/Screenshots/";

        [MenuItem("Tools/Potion Pals/QA/Capture Phase 3 Checkpoints", priority = 90)]
        public static void CaptureMenu() => Debug.Log("[PotionPals] " + string.Join("\n", CaptureAll()));

        public static List<string> CaptureAll()
        {
            var log = new List<string>();
            log.Add(Stage("Phase3_Home", () => { SimulateDust(6f); }));
            log.Add(Stage("Phase3_Settings", () => { SimulateDust(6f); OpenPopup("PopupLayer/Popup_Settings"); }));
            log.Add(Stage("Phase3_Gameplay_MatchVFX", () => MidGame()));
            log.Add(Stage("Phase3_Dissolve_Steps", () => DissolveSteps()));
            log.Add(Stage("Phase3_Defeat_Moment", () => Defeat(false)));
            log.Add(Stage("Phase3_Defeat_Result", () => Defeat(true)));
            log.Add(Stage("Phase3_Victory_Burst", () => Victory(false)));
            log.Add(Stage("Phase3_Victory_Result", () => Victory(true)));
            EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            return log;
        }

        private static string Stage(string name, System.Action setup)
        {
            EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            setup();
            Canvas.ForceUpdateCanvases();
            return name + ": " + PotionPalsUIBuilder.Capture(1080, 1920, Dir + name + ".png");
        }

        // ------------------------------------------------------------------ helpers
        private static Transform UI => GameObject.Find("UIRoot").transform;
        private static T Find<T>() where T : Object => Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
        private static GameObject Pf(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsVfxBuilder.PrefabPath(n));

        private static void SimulateDust(float t)
        {
            foreach (var ps in UI.Find("VFXLayer").GetComponentsInChildren<ParticleSystem>(true)) ps.Simulate(t, true, true, false);
        }

        private static ParticleSystem Vfx(string prefab, Vector3 world, Color tint, float t)
        {
            var go = (GameObject)Object.Instantiate(Pf(prefab), UI.Find("VFXLayer"));
            var p = world; p.z = go.transform.parent.position.z; go.transform.position = p;
            var fx = go.GetComponent<VfxEffect>();
            var so = new SerializedObject(fx);
            var tint_ = so.FindProperty("tintable");
            for (int i = 0; i < tint_.arraySize; i++)
            {
                var ps = (ParticleSystem)tint_.GetArrayElementAtIndex(i).objectReferenceValue;
                var main = ps.main; var c = tint; c.a = 1f; main.startColor = c;
            }
            var root = go.GetComponent<ParticleSystem>();
            root.Simulate(t, true, true, false);
            return root;
        }

        private static void OpenPopup(string path)
        {
            var p = UI.Find(path).gameObject;
            p.SetActive(true);
            p.GetComponent<CanvasGroup>().alpha = 1f;
        }

        private class Ctx
        {
            public LevelDefinition Level; public GameSession Session; public BoardController Board; public TrayController Tray;
            public RectTransform Gameplay; public CauldronView Cauldron; public MascotView Mascot; public Image Warn; public List<TileView> TrayViews = new List<TileView>();
        }

        private static Ctx Gameplay(System.Func<GameSession, bool> stopWhen, int[] seq)
        {
            var c = new Ctx();
            UI.Find("SafeArea/Screen_Home").gameObject.SetActive(false);
            c.Gameplay = (RectTransform)UI.Find("SafeArea/Screen_Gameplay");
            c.Gameplay.gameObject.SetActive(true);
            foreach (var n in new[] { "BG_Home", "Deco_Books", "Deco_Lantern" }) UI.Find("Home_Background/" + n).gameObject.SetActive(false);
            c.Level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsLevelTool.LevelPath);
            c.Session = new GameSession(c.Level.ToLayout());
            seq = seq ?? LevelSolver.Analyze(c.Session.Layout, randomPlayouts: 0).WinningSequence;
            foreach (var id in seq) { if (stopWhen(c.Session)) break; c.Session.Select(id); }
            var motion = AssetDatabase.LoadAssetAtPath<MotionSettings>(PotionPalsGameplayBuilder.MotionPath);
            c.Board = c.Gameplay.GetComponentInChildren<BoardController>();
            c.Board.Build(c.Level, c.Session, motion, false);
            foreach (var id in Enumerable.Range(0, c.Session.Layout.TileCount).Where(i => !c.Session.IsOnBoard(i)).ToArray())
                Object.DestroyImmediate(c.Board.Detach(id).gameObject);
            c.Tray = c.Gameplay.GetComponentInChildren<TrayController>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsUIBuilder.Tile).GetComponent<TileView>();
            var layer = c.Gameplay.Find("TrayTiles");
            for (int k = 0; k < c.Session.Tray.Count; k++)
            {
                var v = Object.Instantiate(prefab, layer);
                v.Bind(c.Session.Tray[k], c.Level.tileTypes[c.Session.Layout.Types[c.Session.Tray[k]]]);
                var rt = (RectTransform)v.transform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = Vector2.one * 184; rt.localScale = Vector3.one * (124f / 184f);
                c.TrayViews.Add(v);
            }
            Canvas.ForceUpdateCanvases();
            for (int k = 0; k < c.TrayViews.Count; k++) ((RectTransform)c.TrayViews[k].transform).anchoredPosition = c.Tray.SlotPosition(k);
            c.Gameplay.Find("ProgressLabel").GetComponent<TextMeshProUGUI>().text = "MAGIC PROGRESS " + c.Session.MatchesCompleted + "/8";
            c.Gameplay.Find("ProgressBar").GetComponent<UIProgressBar>().SetValue(c.Session.MatchesCompleted / 8f);
            c.Cauldron = c.Gameplay.GetComponentInChildren<CauldronView>(true);
            c.Cauldron.SetProgress(c.Session.MatchesCompleted / 8f, false);
            c.Cauldron.GetComponentInChildren<ParticleSystem>().Simulate(2f, true, true, false);
            c.Mascot = c.Gameplay.GetComponentInChildren<MascotView>(true);
            c.Warn = c.Gameplay.Find("Tray/WarningGlow").GetComponent<Image>();
            SimulateDust(6f);
            return c;
        }

        private static void Warn(Ctx c, Color col, float a) { col.a = a; c.Warn.color = col; }

        private static void MidGame()
        {
            var c = Gameplay(s => s.MatchesCompleted >= 4 && s.Tray.Count >= 2, null);
            // one tray tile mid-dissolve (shader), match burst + landing ring on the tray, energy orb half-way, selection on the board
            var dissolving = c.TrayViews.Last();
            dissolving.Dissolve = 0.45f;
            dissolving.SetDissolveEdge(dissolving.Definition.themeColor);
            var trayPos = c.Tray.SlotWorldPosition(c.TrayViews.Count - 1);
            Vfx("VFX_MatchBurst", trayPos, dissolving.Definition.themeColor, 0.2f);
            var cauldronPos = c.Cauldron.Visual.position;
            Vfx("VFX_EnergyTransfer", Vector3.Lerp(trayPos, cauldronPos, 0.55f) + new Vector3(-1.2f, 0.4f, 0f), dissolving.Definition.themeColor, 0.5f);
            var free = c.Board.Views.Values.First(v => !v.IsBlocked);
            free.SetHighlighted(true);
            ((RectTransform)free.transform).localScale = Vector3.one * 1.1f;
            Vfx("VFX_TileSelect", free.transform.position, free.Definition.themeColor, 0.1f);
            if (c.TrayViews.Count > 1) Vfx("VFX_TileLanding", c.Tray.SlotWorldPosition(0), c.TrayViews[0].Definition.themeColor, 0.15f);
            var unlocked = c.Board.Views.Values.Where(v => !v.IsBlocked && c.Session.Layout.Layers[v.TileId] == 0).Take(1);
            foreach (var u in unlocked) Vfx("VFX_TileUnlock", u.transform.position, new Color(0.9f, 0.82f, 1f), 0.25f);
            Warn(c, new Color(1f, 0.72f, 0.3f), c.Session.Tray.Count >= 5 ? 0.45f : 0f);
        }

        /// <summary>Shader close-up: tray tiles at dissolve 0.25 / 0.5 / 0.75, no VFX on top.</summary>
        private static void DissolveSteps()
        {
            var c = Gameplay(s => s.Tray.Count >= 5, null);
            float[] steps = { 0f, 0.25f, 0.5f, 0.75f, 0.9f };
            for (int i = 0; i < c.TrayViews.Count && i < steps.Length; i++)
            {
                c.TrayViews[i].SetDissolveEdge(c.TrayViews[i].Definition.themeColor);
                c.TrayViews[i].Dissolve = steps[i];
            }
        }

        private static void Defeat(bool panel)
        {
            var c = Gameplay(s => s.State != SessionStatus.Playing, LevelSolver.Analyze(AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsLevelTool.LevelPath).ToLayout(), randomPlayouts: 0).LosingSequence);
            Warn(c, new Color(1f, 0.32f, 0.25f), 0.85f);
            var body = (RectTransform)c.Mascot.transform;
            body.localScale = new Vector3(1.03f, 0.94f, 1f); body.localRotation = Quaternion.Euler(0, 0, 5f);
            c.Mascot.GetComponent<Image>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PA.CatSad);
            Vfx("VFX_DefeatSmoke", c.Gameplay.Find("Tray").position, new Color(0.78f, 0.72f, 0.9f), panel ? 1.0f : 0.55f);
            if (panel) ShowResult(false);
        }

        private static void Victory(bool panel)
        {
            var c = Gameplay(s => s.State != SessionStatus.Playing, null);
            c.Cauldron.SetProgress(1f, false);
            var body = (RectTransform)c.Mascot.transform;
            body.anchoredPosition += new Vector2(0, 40f); c.Mascot.GetComponent<Image>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PA.CatExcited);
            Vfx("VFX_VictoryBurst", c.Cauldron.Visual.position, new Color(1f, 0.78f, 0.4f), panel ? 0.9f : 0.32f);
            if (panel) ShowResult(true);
        }

        private static void ShowResult(bool victory)
        {
            var r = UI.Find("PopupLayer/Popup_Result");
            OpenPopup("PopupLayer/Popup_Result");
            var ctrl = r.GetComponent<ResultController>();
            var so = new SerializedObject(ctrl);
            ((TextMeshProUGUI)so.FindProperty("title").objectReferenceValue).text = victory ? "Magical!" : "Try Again!";
            ((TextMeshProUGUI)so.FindProperty("message").objectReferenceValue).text = victory ? "Potion Complete!" : "Your tray is full!";
            var icon = (Image)so.FindProperty("icon").objectReferenceValue;
            icon.sprite = (Sprite)so.FindProperty(victory ? "victoryIcon" : "defeatIcon").objectReferenceValue;
            var bg = (Image)so.FindProperty("background").objectReferenceValue;
            if (bg != null) bg.sprite = (Sprite)so.FindProperty(victory ? "victoryBackground" : "defeatBackground").objectReferenceValue;
            var confetti = (ParticleSystem)so.FindProperty("victoryConfetti").objectReferenceValue;
            if (victory && confetti != null) confetti.Simulate(1.4f, true, true, false);
            var rays = (Image)so.FindProperty("rays").objectReferenceValue;
            rays.gameObject.SetActive(victory); var rc = rays.color; rc.a = 0.85f; rays.color = rc;
            if (!victory) ((RectTransform)so.FindProperty("iconGroup").objectReferenceValue).localRotation = Quaternion.Euler(0, 0, -6f);
        }
    }
}

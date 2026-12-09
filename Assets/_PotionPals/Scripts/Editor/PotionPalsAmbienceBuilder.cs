using System.Collections.Generic;
using System.Linq;
using PotionPals.Core;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Living background (MagicAmbienceView) inside the shared Home_Background: light rays, magic fog, fireflies,
    /// twinkling dust and shooting stars behind Home and Gameplay. Idempotent: kills and re-adds one named object,
    /// placed right above BG_Home (below the foreground props, the Home screen and the gameplay dim).
    /// </summary>
    public static class PotionPalsAmbienceBuilder
    {
        public const string LayerName = "MagicAmbience";

        [MenuItem("Tools/Potion Pals/Build Magic Ambience Background", priority = 163)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static List<string> BuildAll()
        {
            var log = new List<string>();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene) { log.Add("Open " + PotionPalsPaths.MainScene + " first"); return log; }
            var bg = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<RectTransform>(true)).FirstOrDefault(r => r.name == "Home_Background");
            if (bg == null) { log.Add("Home_Background not found"); return log; }
            Add(bg, Object.FindFirstObjectByType<GameFlowController>(FindObjectsInactive.Include));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Add("Magic ambience background built under " + bg.name + " (rays, fog, fireflies, dust, shooting stars)");
            return log;
        }

        /// <summary>Adds the ambience layer under the shared background (also called by the full UI build).</summary>
        internal static MagicAmbienceView Add(RectTransform background, GameFlowController flow)
        {
            var old = background.Find(LayerName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var layer = B.Child(LayerName, background); B.Stretch(layer);
            var home = background.Find("BG_Home");
            if (home != null) layer.SetSiblingIndex(home.GetSiblingIndex() + 1);
            layer.gameObject.AddComponent<Canvas>(); // own batch: per-frame motion never rebuilds the main UI canvas
            var view = layer.gameObject.AddComponent<MagicAmbienceView>();
            B.SetRef(view, "glowSprite", B.Sp(PA.Glow));
            B.SetRef(view, "starSprite", B.Sp(PA.Star));
            B.SetRef(view, "additive", AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow));
            if (flow != null) B.SetRef(view, "flow", flow);
            return view;
        }
    }
}

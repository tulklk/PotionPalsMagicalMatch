using System.IO;
using System.Linq;
using System.Reflection;
using PotionPals.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Editor-only preview of the phase reward screen in Play mode. Visual only: the claim handler is replaced by a no-op,
    /// so nothing is granted, unlocked or saved. Tweens can be stepped deterministically (works even when the editor window
    /// is not focused and the player loop is idle) and the screen captured to PNG.
    /// </summary>
    public static class PotionPalsPhaseRewardPreview
    {
        private static MethodInfo s_update;
        private static object s_normal;

        [MenuItem("Tools/Potion Pals/Phase Reward/Preview (Play mode, no save)", priority = 42)]
        public static void PreviewMenu() => Debug.Log("[PotionPals] " + Begin());

        public static ApprenticeChestController Controller =>
            Object.FindFirstObjectByType<ApprenticeChestController>(FindObjectsInactive.Include);

        /// <summary>Shows the screen in preview mode (no save writes). Play mode only.</summary>
        public static string Begin()
        {
            if (!EditorApplication.isPlaying) return "Enter Play mode first";
            var c = Controller;
            if (c == null) return "no ApprenticeChestController";
            c.ClaimHandler = () => false; // preview: never commits anything
            c.Show(false);
            return "preview: " + c.State + ", rewards " + c.RewardCount + ", title " + c.HasTitle;
        }

        /// <summary>Advances every DOTween tween by <paramref name="seconds"/> in steps of <paramref name="dt"/>.</summary>
        public static void Advance(float seconds, float dt = 1f / 60f)
        {
            if (s_update == null)
            {
                var t = typeof(DG.Tweening.DOTween).Assembly.GetType("DG.Tweening.Core.TweenManager");
                s_update = t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    .First(m => m.Name == "Update" && m.GetParameters().Length == 3 && m.GetParameters()[0].ParameterType.IsEnum);
                s_normal = System.Enum.Parse(s_update.GetParameters()[0].ParameterType, "Normal");
            }
            for (float e = 0f; e < seconds - 1e-4f; e += dt) s_update.Invoke(null, new[] { s_normal, (object)dt, (object)dt });
            Canvas.ForceUpdateCanvases();
        }

        /// <summary>Renders the main camera at 1080×2280 (optionally cropped, in pixels from the top-left) to a PNG.</summary>
        public static string Capture(string path, RectInt crop = default)
        {
            var cam = Camera.main;
            if (cam == null) return "no camera";
            int w = 1080, h = 2280;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            if (crop.width <= 0) crop = new RectInt(0, 0, w, h);
            var tex = new Texture2D(crop.width, crop.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(crop.x, h - crop.y - crop.height, crop.width, crop.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null; cam.targetTexture = prev;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            foreach (var s in Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None)) { s.enabled = false; s.enabled = true; }
            return path;
        }
    }
}

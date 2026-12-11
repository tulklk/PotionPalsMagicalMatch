using System.Collections.Generic;
using System.IO;
using PotionPals.Core;
using PotionPals.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Home cauldron: replaces the frozen splash picture with a living boil (idempotent, non-destructive: the old Liquid
    /// image and the floating glow "bubbles" are only switched off). A glossy potion surface (procedural, same greens as
    /// the production art) heaves in the mouth; CauldronBoil drives bubbles (FX_Bubble_Green / Clear), ripple rings
    /// (FX_PotionPool), droplets and steam curls (FX_Steam_A / B) from the imported WizardCat VFX set.
    /// </summary>
    public static class PotionPalsCauldronBoilBuilder
    {
        public const string SurfacePath = PotionPalsPaths.Root + "/Art/UI/Home/Home_PotionSurface.png";
        const string Vfx = PotionPalsPaths.Root + "/Art/WizardCat/VFX/";
        /// <summary>Surface size relative to the old liquid rect (measured on the cauldron mouth: ~1.15 x 0.33).</summary>
        public const float SurfaceWidth = 1.09f, SurfaceHeight = 0.31f;

        [MenuItem("Potion Pals/Home/Build Boiling Cauldron", priority = 150)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static List<string> BuildAll(bool saveScene = true)
        {
            var log = new List<string>();
            WriteSurface(log);
            log.Add(Integrate(saveScene));
            return log;
        }

        static float SS(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>Glossy potion pool seen from above at an angle: bright lime front lip, teal centre, darker back, white glints.</summary>
        static void WriteSurface(List<string> log)
        {
            PotionPalsArtPipeline.EnsureFolder(Path.GetDirectoryName(SurfacePath).Replace('\\', '/'));
            const int w = 512, h = 176;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f; // -1..1
                    float r = Mathf.Sqrt(u * u + v * v * 1.0f);
                    float a = 1f - SS(0.93f, 1f, r);
                    var deep = new Color(0.03f, 0.42f, 0.27f);
                    var mid = new Color(0.12f, 0.78f, 0.5f);
                    var centre = new Color(0.45f, 0.98f, 0.8f);
                    var lip = new Color(0.78f, 1f, 0.45f);
                    var c = Color.Lerp(mid, deep, SS(0.0f, 1f, (v + 1f) * 0.5f) * 0.65f);              // darker towards the back
                    c = Color.Lerp(c, centre, (1f - SS(0f, 0.55f, r)) * 0.55f);                       // bright teal centre
                    float ring = Mathf.Sin(r * 22f) * 0.5f + 0.5f;                                     // faint concentric swirls
                    c = Color.Lerp(c, centre, ring * 0.12f * (1f - SS(0.6f, 0.9f, r)));
                    c = Color.Lerp(c, lip, SS(0.62f, 0.9f, r) * SS(0.05f, -0.75f, v) * 0.85f);        // glowing front lip
                    c = Color.Lerp(c, deep * 0.7f, SS(0.82f, 0.95f, r) * 0.7f);                        // edge shadow under the rim
                    float g1 = Mathf.Exp(-(Mathf.Pow((u + 0.62f) / 0.1f, 2f) + Mathf.Pow((v - 0.2f) / 0.16f, 2f)));
                    float g2 = Mathf.Exp(-(Mathf.Pow((u - 0.66f) / 0.08f, 2f) + Mathf.Pow((v - 0.1f) / 0.13f, 2f)));
                    c = Color.Lerp(c, Color.white, Mathf.Clamp01((g1 + g2) * 0.85f));                  // glints like the art
                    c.a = a;
                    px[y * w + x] = c;
                }
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(SurfacePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(SurfacePath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(SurfacePath);
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single; ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            log.Add("Art: " + SurfacePath);
        }

        public static string Integrate(bool saveScene = true)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene) scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            var home = Object.FindFirstObjectByType<HomeScreenController>(FindObjectsInactive.Include);
            var cauldron = home != null ? home.transform.Find("Stage/Cauldron") as RectTransform : null;
            if (cauldron == null) return "Home cauldron not found";
            var visual = cauldron.Find("Visual") as RectTransform;
            var liquid = visual != null ? visual.Find("Liquid") as RectTransform : null;
            if (liquid == null) return "Cauldron/Visual/Liquid not found";

            // the pool of the old picture: centred ~38 % up its rect, 90 % of its width
            float size = liquid.sizeDelta.x;
            Vector2 poolCentre = liquid.anchoredPosition + new Vector2(0f, (0.38f - 0.5f) * size);

            var surf = visual.Find("PotionSurface") as RectTransform;
            if (surf == null) surf = B.Child("PotionSurface", visual);
            surf.SetSiblingIndex(liquid.GetSiblingIndex() + 1);
            var img = surf.GetComponent<Image>(); if (img == null) img = surf.gameObject.AddComponent<Image>();
            img.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SurfacePath); img.raycastTarget = false; img.preserveAspect = false;
            B.Place(surf, liquid.anchorMin, poolCentre, new Vector2(size * SurfaceWidth, size * SurfaceHeight)); // fills the cauldron mouth edge to edge

            var surfFx = visual.Find("SurfaceFx") as RectTransform;
            if (surfFx == null) surfFx = B.Child("SurfaceFx", visual);
            surfFx.SetSiblingIndex(surf.GetSiblingIndex() + 1);
            B.Place(surfFx, liquid.anchorMin, Vector2.zero, Vector2.zero);
            var airFx = cauldron.Find("AirFx") as RectTransform;
            if (airFx == null) airFx = B.Child("AirFx", cauldron);
            airFx.SetAsLastSibling();
            B.Place(airFx, liquid.anchorMin, Vector2.zero, Vector2.zero);

            liquid.gameObject.SetActive(false); // the frozen splash picture (kept, off)
            var dome = visual.Find("Glow"); if (dome != null) dome.gameObject.SetActive(false); // the pulsing glow dome (hidden by the old picture) would show as a blurry flicker
            int off = 0;
            for (int i = 0; i < 8; i++) { var b = cauldron.Find("Bubble" + i); if (b != null && b.gameObject.activeSelf) { b.gameObject.SetActive(false); off++; } }

            var boil = cauldron.GetComponent<CauldronBoil>(); if (boil == null) boil = cauldron.gameObject.AddComponent<CauldronBoil>();
            var so = new SerializedObject(boil);
            so.FindProperty("surface").objectReferenceValue = surf;
            so.FindProperty("surfaceCentre").vector2Value = poolCentre + new Vector2(0f, size * 0.02f);
            so.FindProperty("surfaceRadii").vector2Value = new Vector2(size * SurfaceWidth * 0.39f, size * SurfaceHeight * 0.36f);
            so.FindProperty("surfaceLayer").objectReferenceValue = surfFx;
            so.FindProperty("airLayer").objectReferenceValue = airFx;
            var bubbles = so.FindProperty("bubbleSprites"); bubbles.arraySize = 3;
            bubbles.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Vfx + "FX_Bubble_Green.png");
            bubbles.GetArrayElementAtIndex(1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Vfx + "FX_Bubble_Clear.png");
            bubbles.GetArrayElementAtIndex(2).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Vfx + "FX_Bubble_Green.png");
            so.FindProperty("smallBubblesPerSecond").floatValue = 9f;
            so.FindProperty("bigBubblesPerSecond").floatValue = 0.9f;
            so.FindProperty("steamPerSecond").floatValue = 1.2f;
            so.FindProperty("heave").floatValue = 0.05f;
            so.FindProperty("rippleSprite").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Vfx + "FX_PotionPool.png");
            var steam = so.FindProperty("steamSprites"); steam.arraySize = 2;
            steam.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Vfx + "FX_Steam_A.png");
            steam.GetArrayElementAtIndex(1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(Vfx + "FX_Steam_B.png");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            if (saveScene) EditorSceneManager.SaveScene(scene);
            return "Home cauldron: boiling surface + bubbles / ripples / steam (old Liquid off, " + off + " glow bubbles off); pool " + poolCentre + " size " + size;
        }
    }
}

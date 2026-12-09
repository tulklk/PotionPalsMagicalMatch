using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using A = PotionPals.EditorTools.PotionPalsSettingsArt;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using S = PotionPals.EditorTools.PotionPalsSettingsBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;
using MS = PotionPals.EditorTools.PotionPalsShopSkin;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Magic Profile setup (idempotent, SCN_Main): profile art, import settings of the 44 cosmetic sprites (sources untouched),
    /// the cosmetic catalog (scanned by numeric prefix, stable ids "avatar_01" / "frame_24"; prices / rarity / animation are
    /// written on creation or when <see cref="DefaultsVersion"/> rises — later Inspector edits are kept), the frame windows and
    /// avatar art rects measured from the PNGs, the profile panel + purchase + name popups, the Home profile button and the
    /// header layout (profile top-left; coins, Shop, Settings top-right). Running it again replaces only these objects.
    /// </summary>
    public static class PotionPalsProfileBuilder
    {
        public const string CatalogPath = PotionPalsPaths.Root + "/Data/Profile/CC_Cosmetics.asset";
        public const string SourceRoot = "Assets/ThirdParty/PotionPals_Profile";
        public const string PanelName = "Popup_Profile", PurchaseName = "Popup_ProfilePurchase", NameName = "Popup_ProfileName", HomeButtonName = "ProfileButton";
        public const int DefaultsVersion = 1;

        static UITheme T;
        static readonly Color Cream = new Color(1f, 0.945f, 0.835f, 1f);

        [MenuItem("Tools/Potion Pals/Profile/Build Magic Profile", priority = 170)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static CosmeticCatalog LoadCatalog() => AssetDatabase.LoadAssetAtPath<CosmeticCatalog>(CatalogPath);

        public static List<string> BuildAll()
        {
            var log = A.GenerateProfile();
            log.AddRange(MS.Configure());
            log.AddRange(ConfigureSources());
            T = PotionPalsArtPipeline.CreateTheme();
            var catalog = EnsureCatalog(log);

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene)
            {
                if (scene.isDirty) { log.Add("Save the open scene first."); return log; }
                scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            }
            var roots = scene.GetRootGameObjects();
            var uiRoot = roots.First(g => g.name == "UIRoot").transform as RectTransform;
            var popupLayer = uiRoot.Find("PopupLayer") as RectTransform;
            var systems = roots.First(g => g.name == "Systems");
            var audio = roots.First(g => g.name == "AudioRoot").GetComponent<AudioManager>();
            var flow = systems.GetComponent<GameFlowController>();
            var homeRt = (RectTransform)uiRoot.GetComponentsInChildren<HomeScreenController>(true).First().transform;
            var shop = popupLayer.GetComponentsInChildren<ShopController>(true).FirstOrDefault();

            S.Kill(popupLayer, PanelName); S.Kill(popupLayer, PurchaseName); S.Kill(popupLayer, NameName);
            var panel = BuildPanel(popupLayer, catalog, out var controller);
            var purchase = BuildPurchasePopup(popupLayer, catalog);
            var rename = BuildNamePopup(popupLayer);
            // below the shop (Get Coins opens the shop on top of the profile), above Settings
            int at = shop != null ? shop.transform.GetSiblingIndex() : popupLayer.childCount - 1;
            panel.SetSiblingIndex(at);
            purchase.transform.SetSiblingIndex(panel.GetSiblingIndex() + 1);
            rename.transform.SetSiblingIndex(purchase.transform.GetSiblingIndex() + 1);

            S.Kill(homeRt, HomeButtonName);
            var homeButton = BuildHomeButton(homeRt, catalog);
            LayoutHeader(homeRt);

            B.SetRef(controller, "catalog", catalog);
            B.SetRef(controller, "homeButton", homeButton);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(homeButton.onClick, controller.Open); // the panel root starts inactive: a persistent call wakes it
            B.SetRef(controller, "flow", flow);
            B.SetRef(controller, "shop", shop);
            B.SetRef(controller, "audioManager", audio);
            B.SetRef(controller, "purchasePopup", purchase);
            B.SetRef(controller, "namePopup", rename);

            // Daily auto-open waits while any of these popups is open
            var dailyButton = homeRt.GetComponentInChildren<DailyRewardHomeButton>(true);
            if (dailyButton != null)
                SetArray(dailyButton, "modals", popupLayer.GetComponentsInChildren<UIPopup>(true).Where(p => p.name != PotionPalsDailyRewardBuilder.PanelName).Cast<Object>().ToArray());

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AddRange(PotionPalsTypography.BuildAll());
            log.Add($"Magic Profile built: {catalog.Count(CosmeticType.Avatar)} avatars, {catalog.Count(CosmeticType.Frame)} frames, panel + purchase + name popups, Home profile button");
            return log;
        }

        // ==================================================================== source sprites (import settings only)
        static IEnumerable<string> SourcePaths() =>
            new[] { "Avatars", "Frames", "Frames_Bonus" }.SelectMany(f => Directory.Exists(SourceRoot + "/" + f)
                ? Directory.GetFiles(SourceRoot + "/" + f, "*.png").Select(p => p.Replace('\\', '/')) : Enumerable.Empty<string>()).OrderBy(p => p);

        static List<string> ConfigureSources()
        {
            int changed = 0, n = 0;
            foreach (var path in SourcePaths())
            {
                n++;
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                var android = imp.GetPlatformTextureSettings("Android");
                bool needs = imp.textureType != TextureImporterType.Sprite || imp.spriteImportMode != SpriteImportMode.Single || imp.mipmapEnabled || imp.isReadable
                             || imp.wrapMode != TextureWrapMode.Clamp || imp.maxTextureSize != 512 || !android.overridden || android.format != TextureImporterFormat.ASTC_4x4;
                if (!needs) continue;
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.isReadable = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Bilinear;
                imp.maxTextureSize = 512;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                android.overridden = true; android.maxTextureSize = 512; android.format = TextureImporterFormat.ASTC_4x4;
                imp.SetPlatformTextureSettings(android);
                imp.SaveAndReimport();
                changed++;
            }
            return new List<string> { $"Profile sprites: {n} found, {changed} import settings updated (PNG sources untouched, GUIDs kept)" };
        }

        // ==================================================================== catalog
        static readonly int[] Prices = { 0, 0, 0, 0, 0, 300, 450, 600, 800, 1000, 1300, 1600, 2000, 2500, 3000, 3800, 4800, 6000, 8000, 12000, 15000, 18000, 22000, 30000 };

        static CosmeticRarity AvatarRarity(int n) => n <= 5 ? CosmeticRarity.Common : n <= 10 ? CosmeticRarity.Uncommon : n <= 14 ? CosmeticRarity.Rare
                                                   : n <= 17 ? CosmeticRarity.Epic : n <= 19 ? CosmeticRarity.Legendary : CosmeticRarity.Mythic;
        static CosmeticRarity FrameRarity(int n) => n <= 5 ? CosmeticRarity.Common : n <= 10 ? CosmeticRarity.Uncommon : n <= 14 ? CosmeticRarity.Rare
                                                  : n <= 18 ? CosmeticRarity.Epic : n <= 23 ? CosmeticRarity.Legendary : CosmeticRarity.Mythic;


        /// <summary>Bonus frames without a number in the file name, mapped by keyword (first match wins).</summary>
        static readonly (string keyword, int number)[] BonusFrameKeywords =
        {
            ("angel", 21), ("wings", 21), ("kitsune", 22), ("clover", 23), ("lucky", 23), ("legendary", 24), ("gemstone", 24),
        };

        /// <summary>Avatar_NN / Frame_NN by numeric prefix; un-numbered files in Frames_Bonus by keyword (see <see cref="BonusFrameKeywords"/>).</summary>
        public static bool TryMap(string path, out bool isAvatar, out int number)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var m = Regex.Match(name, @"^(Avatar|Frame)_(\d+)", RegexOptions.IgnoreCase);
            if (m.Success) { isAvatar = m.Groups[1].Value.ToLowerInvariant() == "avatar"; number = int.Parse(m.Groups[2].Value); return true; }
            isAvatar = false; number = 0;
            if (!path.Replace(Path.DirectorySeparatorChar, '/').Contains("/Frames_Bonus/")) return false;
            var lower = name.ToLowerInvariant();
            foreach (var (keyword, n) in BonusFrameKeywords) if (lower.Contains(keyword)) { number = n; return true; }
            return false;
        }
        static CosmeticCatalog EnsureCatalog(List<string> log)
        {
            var c = LoadCatalog();
            if (c == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(CatalogPath)));
                c = ScriptableObject.CreateInstance<CosmeticCatalog>();
                AssetDatabase.CreateAsset(c, CatalogPath);
                log.Add("Created " + CatalogPath);
            }
            bool applyDefaults = c.defaultsVersion < DefaultsVersion;
            int avatars = 0, frames = 0;
            foreach (var path in SourcePaths())
            {
                if (!TryMap(path, out bool isAvatar, out int n)) { log.Add("Profile sprite not mapped (no number / known keyword): " + path); continue; }
                string id = (isAvatar ? "avatar_" : "frame_") + n.ToString("00");
                var d = c.Find(id);
                bool fresh = d == null;
                if (fresh) { d = new CosmeticDefinition { id = id }; c.items.Add(d); }
                d.type = isAvatar ? CosmeticType.Avatar : CosmeticType.Frame;
                d.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                d.contentRect = isAvatar ? OpaqueRect(path) : WindowRect(path);
                if (isAvatar)
                {
                    // animated avatars: plate / character / rim layers cut by Tools/AvatarLayerSplitter (only the character moves)
                    string layer = PotionPalsPaths.Root + "/Art/Profile/AvatarLayers/" + Path.GetFileNameWithoutExtension(path);
                    d.layerPlate = AssetDatabase.LoadAssetAtPath<Sprite>(layer + "_Plate.png");
                    d.layerCharacter = AssetDatabase.LoadAssetAtPath<Sprite>(layer + "_Character.png");
                    d.layerRim = AssetDatabase.LoadAssetAtPath<Sprite>(layer + "_Rim.png");
                }
                if (!fresh && !applyDefaults && !isAvatar && d.animation != null && d.animation.accents != null && d.animation.accents.Length > 0)
                    d.animation.accents = PinkGems(path, 4); // replaced artwork: gem glows follow the new gems
                if (fresh || applyDefaults)
                {
                    d.nameKey = "cos_" + id; d.descriptionKey = "cos_" + id + "_desc";
                    d.rarity = isAvatar ? AvatarRarity(n) : FrameRarity(n);
                    d.coinPrice = n >= 1 && n <= Prices.Length ? Prices[n - 1] : 0;
                    d.defaultOwned = n <= 5;
                    d.sortOrder = n;
                    d.animation = isAvatar ? AvatarFx(n) : FrameFx(n, path);
                }
                if (isAvatar) avatars++; else frames++;
            }
            c.items.Sort((a, b) => a.type != b.type ? a.type.CompareTo(b.type) : a.sortOrder.CompareTo(b.sortOrder));
            c.fx.glow = B.Sp(PA.Glow); c.fx.star = B.Sp(PA.Star);
            c.fx.sparkle = B.Sp(A.FxSparkle); c.fx.leaf = B.Sp(A.FxLeaf); c.fx.petal = B.Sp(A.FxPetal); c.fx.snow = B.Sp(A.FxSnow);
            c.fx.bubble = B.Sp(A.FxBubble); c.fx.crystal = B.Sp(A.FxCrystal); c.fx.ring = B.Sp(A.FxRing); c.fx.aura = B.Sp(A.FxAura); c.fx.sweep = B.Sp(A.FxSweep);
            c.fx.additive = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            if (applyDefaults) c.defaultsVersion = DefaultsVersion;
            EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            log.Add(c.Validate(out var err) ? $"Cosmetic catalog: {avatars} avatars, {frames} frames mapped (valid)" : "Cosmetic catalog INVALID: " + err);
            return c;
        }

        // ------------------------------------------------------------------ measurements (read from the PNG file, importer stays non-readable)
        static Texture2D ReadPng(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(path));
            return tex;
        }

        /// <summary>Avatar art: the opaque bounding box (normalized, y up).</summary>
        static Rect OpaqueRect(string path)
        {
            var tex = ReadPng(path);
            int w = tex.width, h = tex.height, x0 = w, y0 = h, x1 = -1, y1 = -1;
            var px = tex.GetPixels32();
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                    if (px[y * w + x].a > 128) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y); }
            Object.DestroyImmediate(tex);
            if (x1 < 0) return new Rect(0, 0, 1, 1);
            return Rect.MinMaxRect(x0 / (float)w, y0 / (float)h, (x1 + 2) / (float)w, (y1 + 2) / (float)h);
        }

        /// <summary>
        /// Frame window: walks out from the centre along three rows and three columns (±12 %) until the border becomes opaque and
        /// keeps the tightest extents — the avatar never shows outside the inner edge, even on ornate frames.
        /// </summary>
        static Rect WindowRect(string path)
        {
            var tex = ReadPng(path);
            int w = tex.width, h = tex.height;
            var px = tex.GetPixels32();
            // 1) flood the see-through window from the centre on a 128² grid: ornaments that reach into the window
            //    (palm trees, flowers…) are skipped and the window keeps its full extent
            {
                const int G = 128;
                var open = new bool[G * G];
                for (int gy = 0; gy < G; gy++)
                    for (int gx = 0; gx < G; gx++)
                        open[gy * G + gx] = px[Mathf.Min(h - 1, (gy * h + h / 2) / G) * w + Mathf.Min(w - 1, (gx * w + w / 2) / G)].a <= 90;
                var seen = new bool[G * G];
                var queue = new Queue<int>();
                int start = (G / 2) * G + G / 2;
                if (open[start]) { queue.Enqueue(start); seen[start] = true; }
                int fx0 = G, fy0 = G, fx1 = -1, fy1 = -1;
                bool leaked = false;
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue(), gx = i % G, gy = i / G;
                    fx0 = Mathf.Min(fx0, gx); fx1 = Mathf.Max(fx1, gx); fy0 = Mathf.Min(fy0, gy); fy1 = Mathf.Max(fy1, gy);
                    if (gx == 0 || gy == 0 || gx == G - 1 || gy == G - 1) { leaked = true; break; } // open frame: fall back below
                    foreach (int j in new[] { i - 1, i + 1, i - G, i + G })
                        if (!seen[j] && open[j]) { seen[j] = true; queue.Enqueue(j); }
                }
                if (!leaked && fx1 > fx0 && fy1 > fy0)
                {
                    var flood = Rect.MinMaxRect(fx0 / (float)G, fy0 / (float)G, (fx1 + 1) / (float)G, (fy1 + 1) / (float)G);
                    if (flood.width >= 0.3f && flood.height >= 0.3f) { Object.DestroyImmediate(tex); return flood; }
                }
            }
            // 2) fallback: walk out from the centre along three rows / columns and keep the tightest extents
            bool Solid(int x, int y) => px[Mathf.Clamp(y, 0, h - 1) * w + Mathf.Clamp(x, 0, w - 1)].a > 90;
            int cx = w / 2, cy = h / 2, dx = Mathf.RoundToInt(w * 0.12f), dy = Mathf.RoundToInt(h * 0.12f);
            int left = 0, right = w - 1, bottom = 0, top = h - 1;
            foreach (int oy in new[] { -dy, 0, dy })
            {
                int y = cy + oy, l = cx, r = cx;
                while (l > 0 && !Solid(l, y)) l--;
                while (r < w - 1 && !Solid(r, y)) r++;
                left = Mathf.Max(left, l); right = Mathf.Min(right, r);
            }
            foreach (int ox in new[] { -dx, 0, dx })
            {
                int x = cx + ox, b = cy, t = cy;
                while (b > 0 && !Solid(x, b)) b--;
                while (t < h - 1 && !Solid(x, t)) t++;
                bottom = Mathf.Max(bottom, b); top = Mathf.Min(top, t);
            }
            Object.DestroyImmediate(tex);
            var rect = Rect.MinMaxRect(left / (float)w, bottom / (float)h, right / (float)w, top / (float)h);
            if (rect.width < 0.3f || rect.height < 0.3f) rect = new Rect(0.18f, 0.18f, 0.64f, 0.64f); // unexpected art: safe centre window
            return rect;
        }

        /// <summary>Centroids of the pink gem pixels on the border (Mythic frame accents), normalized y up.</summary>
        static Vector2[] PinkGems(string path, int max)
        {
            var tex = ReadPng(path);
            int w = tex.width, h = tex.height, cells = 8;
            var px = tex.GetPixels32();
            var sum = new Vector2[cells * cells]; var cnt = new int[cells * cells];
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                {
                    var p = px[y * w + x];
                    if (p.a < 200 || p.r < 200 || p.b < 120 || p.g > 140 || p.r - p.g < 90) continue;
                    int i = Mathf.Min(cells - 1, y * cells / h) * cells + Mathf.Min(cells - 1, x * cells / w);
                    sum[i] += new Vector2(x / (float)w, y / (float)h); cnt[i]++;
                }
            Object.DestroyImmediate(tex);
            return Enumerable.Range(0, cells * cells).Where(i => cnt[i] > 30).OrderByDescending(i => cnt[i]).Take(max).Select(i => sum[i] / cnt[i]).ToArray();
        }

        // ------------------------------------------------------------------ animation profiles (one per item, richer with rarity)
        static Color C(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        static CosmeticAnimationProfile Fx(string a, string b, CosmeticFx particle, CosmeticFxMotion motion, int count, float sMin, float sMax, CosmeticReveal reveal)
            => new CosmeticAnimationProfile
            {
                animated = true, primary = C(a), secondary = C(b), particle = particle, motion = motion, particleCount = count,
                particleSize = new Vector2(sMin, sMax), reveal = reveal,
            };

        static CosmeticAnimationProfile AvatarFx(int n)
        {
            CosmeticAnimationProfile p;
            switch (n)
            {
                // ---- Uncommon: one gentle theme + soft glow
                case 6: p = Fx("#FFD76A", "#FFF3C4", CosmeticFx.Sparkle, CosmeticFxMotion.Twinkle, 6, 16, 26, CosmeticReveal.Sparkle); p.glow = true; p.glowAlpha = 0.22f; p.sweep = true; p.sweepPeriod = 5.5f; break; // reading sparkles
                case 7: p = Fx("#FF9A3C", "#FFD27A", CosmeticFx.Ember, CosmeticFxMotion.Rise, 7, 14, 24, CosmeticReveal.Sparkle); p.glow = true; p.glowAlpha = 0.24f; break;           // warm sparks
                case 8: p = Fx("#8FE07A", "#D8FFB0", CosmeticFx.Leaf, CosmeticFxMotion.Fall, 5, 22, 32, CosmeticReveal.Sparkle); p.glow = true; p.glowAlpha = 0.18f; break;           // floating leaves
                case 9: p = Fx("#FFB3D1", "#FFE4F0", CosmeticFx.Petal, CosmeticFxMotion.Fall, 6, 20, 30, CosmeticReveal.Sparkle); p.glow = true; p.glowAlpha = 0.2f; break;           // petals
                case 10: p = Fx("#E8F6FF", "#B9E2FF", CosmeticFx.Snow, CosmeticFxMotion.Fall, 7, 14, 22, CosmeticReveal.Sparkle); p.glow = true; p.glowAlpha = 0.2f; p.sweep = true; break; // snow
                // ---- Rare: own magic particles + glow pulse
                case 11: p = Fx("#7CF29A", "#C6FFDA", CosmeticFx.Bubble, CosmeticFxMotion.Rise, 9, 18, 34, CosmeticReveal.Burst); p.glow = true; p.glowAlpha = 0.32f; p.glowPeriod = 2.6f; p.shimmer = true; p.shimmerAlpha = 0.18f; break;
                case 12: p = Fx("#FFD35C", "#FFF1B8", CosmeticFx.Dust, CosmeticFxMotion.Drift, 10, 14, 26, CosmeticReveal.Burst); p.glow = true; p.glowAlpha = 0.28f; p.sweep = true; p.sweepPeriod = 4f; p.shimmer = true; p.shimmerAlpha = 0.2f; break;
                case 13: p = Fx("#FFC2E8", "#BFE6FF", CosmeticFx.Sparkle, CosmeticFxMotion.Twinkle, 10, 16, 28, CosmeticReveal.Burst); p.glow = true; p.glowAlpha = 0.3f; p.orbiters = 2; p.orbitSpeed = 24f; break;
                case 14: p = Fx("#E07CFF", "#FFB3F2", CosmeticFx.Bubble, CosmeticFxMotion.Rise, 9, 16, 30, CosmeticReveal.Burst); p.glow = true; p.glowAlpha = 0.36f; p.glowPeriod = 2.2f; p.shimmer = true; p.shimmerAlpha = 0.22f; break;
                // ---- Epic: aura + orbit + elemental particles
                case 15: p = Fx("#5FC8FF", "#B8ECFF", CosmeticFx.Sparkle, CosmeticFxMotion.Drift, 10, 16, 28, CosmeticReveal.Ring); p.glow = true; p.glowAlpha = 0.38f; p.aura = true; p.auraSpeed = 22f; p.orbiters = 3; break;
                case 16: p = Fx("#FF7A2E", "#FFD15C", CosmeticFx.Ember, CosmeticFxMotion.Rise, 12, 14, 28, CosmeticReveal.Ring); p.glow = true; p.glowAlpha = 0.44f; p.glowPeriod = 1.6f; p.aura = true; p.auraSpeed = 30f; break;
                case 17: p = Fx("#FF9AD8", "#8FE3FF", CosmeticFx.Star, CosmeticFxMotion.Twinkle, 10, 18, 30, CosmeticReveal.Ring); p.glow = true; p.glowAlpha = 0.36f; p.aura = true; p.orbiters = 4; p.sweep = true; break;
                // ---- Legendary: magical ring, traveling shimmer, layered particles
                case 18: p = Fx("#7EE8FF", "#C79BFF", CosmeticFx.Crystal, CosmeticFxMotion.Drift, 10, 18, 30, CosmeticReveal.Ring); p.glow = true; p.glowAlpha = 0.42f; p.aura = true; p.ring = true; p.orbiters = 4; p.orbitSpeed = 36f; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.22f; break;
                case 19: p = Fx("#FFD56A", "#9AB4FF", CosmeticFx.Star, CosmeticFxMotion.Orbit, 10, 14, 26, CosmeticReveal.Ring); p.glow = true; p.glowAlpha = 0.4f; p.aura = true; p.ring = true; p.orbiters = 5; p.orbitSpeed = 40f; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.24f; break;
                // ---- Mythic: Kitsune spirit magic
                case 20:
                    p = Fx("#FFC94D", "#FF4D5E", CosmeticFx.Spirit, CosmeticFxMotion.Rise, 12, 18, 34, CosmeticReveal.Mythic);
                    p.glow = true; p.glowAlpha = 0.5f; p.glowPeriod = 4.5f; p.glowScale = 1.4f; p.aura = true; p.auraSpeed = 16f; p.ring = true; p.ringSpeed = 32f;
                    p.orbiters = 6; p.orbitSpeed = 28f; p.shimmer = true; p.shimmerAlpha = 0.28f; p.sweep = true; p.sweepPeriod = 5f; p.breathe = 0.012f;
                    break;
                default: return new CosmeticAnimationProfile(); // Common 01–05: static
            }
            return p;
        }

        static CosmeticAnimationProfile FrameFx(int n, string path)
        {
            CosmeticAnimationProfile p;
            switch (n)
            {
                // ---- Uncommon: shimmer + soft glow + tiny elemental particles
                case 6: p = Fx("#FF6A3C", "#FFC65C", CosmeticFx.Ember, CosmeticFxMotion.Rise, 6, 14, 22, CosmeticReveal.Sparkle); p.shimmer = true; p.shimmerAlpha = 0.28f; break;  // fire
                case 7: p = Fx("#FFB3D1", "#FFE4F0", CosmeticFx.Petal, CosmeticFxMotion.Fall, 6, 18, 26, CosmeticReveal.Sparkle); p.shimmer = true; p.shimmerAlpha = 0.24f; break; // flower
                case 8: p = Fx("#9BE9FF", "#E0FAFF", CosmeticFx.Bubble, CosmeticFxMotion.Rise, 6, 14, 26, CosmeticReveal.Sparkle); p.shimmer = true; p.shimmerAlpha = 0.24f; break; // ocean
                case 9: p = Fx("#D6C2FF", "#FFF2B8", CosmeticFx.Star, CosmeticFxMotion.Twinkle, 6, 16, 26, CosmeticReveal.Sparkle); p.shimmer = true; p.shimmerAlpha = 0.26f; break; // moon
                case 10: p = Fx("#FFD56A", "#FFF3C4", CosmeticFx.Sparkle, CosmeticFxMotion.Twinkle, 6, 16, 26, CosmeticReveal.Sparkle); p.shimmer = true; p.shimmerAlpha = 0.3f; break; // crown
                // ---- Rare: animated glow, moving sparkles, light sweep along the border
                case 11: p = Fx("#FFC86A", "#FFF1C4", CosmeticFx.Sparkle, CosmeticFxMotion.Twinkle, 6, 14, 24, CosmeticReveal.Burst); p.sweep = true; p.travelers = 1; p.travelSpeed = 0.18f; p.shimmer = true; p.shimmerAlpha = 0.2f; break; // mechanical highlights
                case 12: p = Fx("#D8B8FF", "#FFE08A", CosmeticFx.Sparkle, CosmeticFxMotion.Drift, 8, 14, 24, CosmeticReveal.Burst); p.sweep = true; p.travelers = 1; break;              // spellbook
                case 13: p = Fx("#8BF2A8", "#FF9AE0", CosmeticFx.Bubble, CosmeticFxMotion.Rise, 8, 14, 26, CosmeticReveal.Burst); p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.22f; break; // alchemy
                case 14: p = Fx("#FF8A2E", "#B26BFF", CosmeticFx.Ember, CosmeticFxMotion.Rise, 8, 14, 24, CosmeticReveal.Burst); p.glow = true; p.glowAlpha = 0.22f; p.primary = C("#FF8A2E"); p.sweep = true; break; // halloween
                // ---- Epic: elemental aura, layered glow, richer particles, premium border motion
                case 15: p = Fx("#DFF4FF", "#9BD8FF", CosmeticFx.Snow, CosmeticFxMotion.Fall, 10, 14, 24, CosmeticReveal.Ring); p.aura = true; p.travelers = 1; p.shimmer = true; p.shimmerAlpha = 0.26f; p.glow = true; p.glowAlpha = 0.22f; break;
                case 16: p = Fx("#FF9AD8", "#8FE3FF", CosmeticFx.Star, CosmeticFxMotion.Twinkle, 8, 16, 26, CosmeticReveal.Ring); p.aura = true; p.travelers = 2; p.shimmer = true; p.shimmerAlpha = 0.24f; break; // rainbow shimmer
                case 17: p = Fx("#FFB8D6", "#FFE6F1", CosmeticFx.Petal, CosmeticFxMotion.Fall, 11, 18, 28, CosmeticReveal.Ring); p.aura = true; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.22f; break;
                case 18: p = Fx("#B98CFF", "#E8D6FF", CosmeticFx.Crystal, CosmeticFxMotion.Drift, 9, 16, 28, CosmeticReveal.Ring); p.aura = true; p.travelers = 2; p.shimmer = true; p.shimmerAlpha = 0.28f; break;
                // ---- Legendary: energy, traveling highlights, themed trails, premium equip
                case 19: p = Fx("#7EE07A", "#FFE08A", CosmeticFx.Leaf, CosmeticFxMotion.Drift, 9, 18, 28, CosmeticReveal.Ring); p.travelers = 2; p.glow = true; p.glowAlpha = 0.3f; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.24f; break;
                case 20: p = Fx("#7FE8E0", "#FF9AB8", CosmeticFx.Bubble, CosmeticFxMotion.Rise, 10, 14, 28, CosmeticReveal.Ring); p.travelers = 2; p.aura = true; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.22f; break;
                case 21: p = Fx("#FFF6D8", "#FFD56A", CosmeticFx.Sparkle, CosmeticFxMotion.Twinkle, 10, 16, 28, CosmeticReveal.Ring); p.travelers = 2; p.aura = true; p.glow = true; p.glowAlpha = 0.32f; p.shimmer = true; p.shimmerAlpha = 0.26f; break;
                case 22: p = Fx("#FF5A5A", "#FFC94D", CosmeticFx.Spirit, CosmeticFxMotion.Rise, 10, 16, 28, CosmeticReveal.Ring); p.travelers = 2; p.aura = true; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.24f; break;
                case 23: p = Fx("#7CE07A", "#FFE58A", CosmeticFx.Sparkle, CosmeticFxMotion.Drift, 10, 16, 26, CosmeticReveal.Ring); p.travelers = 2; p.aura = true; p.sweep = true; p.shimmer = true; p.shimmerAlpha = 0.24f; break;
                // ---- Mythic: Legendary Gold — divine golden light + pink crystal pulse
                case 24:
                    p = Fx("#FFD15C", "#FF7AC2", CosmeticFx.Spirit, CosmeticFxMotion.Rise, 8, 16, 28, CosmeticReveal.Mythic);
                    p.sweep = true; p.sweepPeriod = 3.6f; p.shimmer = true; p.shimmerAlpha = 0.32f; p.shimmerPeriod = 4.2f;
                    p.travelers = 3; p.travelSpeed = 0.2f; p.aura = true; p.auraSpeed = 14f; p.ring = true; p.ringSpeed = 24f;
                    p.orbiters = 5; p.orbitSpeed = 26f; p.glow = true; p.glowAlpha = 0.3f; p.glowScale = 1.35f; p.breathe = 0.008f;
                    p.accents = PinkGems(path, 4); p.accentColor = C("#FF6FC0");
                    break;
                default: return new CosmeticAnimationProfile(); // Common 01–05: static
            }
            return p;
        }

        // ==================================================================== widget (avatar behind frame, fx layers)
        internal static ProfileAvatarWidget BuildWidget(RectTransform parent, string name, float size, CosmeticCatalog cat, CosmeticDisplayMode mode, bool follow, bool frameMask)
        {
            var root = B.Child(name, parent); root.sizeDelta = new Vector2(size, size);
            var back = B.Child("BackFx", root); B.Stretch(back);
            var portrait = B.Child("Portrait", root); B.Stretch(portrait);
            portrait.gameObject.AddComponent<RectMask2D>();
            var artBox = B.Child("ArtBox", portrait); B.Stretch(artBox);
            var fitter = artBox.gameObject.AddComponent<AspectRatioFitter>(); fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fitter.aspectRatio = 1f; // whole avatar, never cropped (the widget lays the box out itself)
            var avatar = B.Img(B.Child("Avatar", artBox), null, Color.white); B.Stretch(avatar.rectTransform);
            var aShimmer = B.Img(B.Child("Shimmer", avatar.rectTransform), null, Color.white); B.Stretch(aShimmer.rectTransform);
            aShimmer.material = cat.fx.additive; aShimmer.enabled = false;
            var aSweep = B.Img(B.Child("Sweep", portrait), null, Color.white); B.Place(aSweep.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60, 300));
            aSweep.material = cat.fx.additive; aSweep.enabled = false;
            var frameRoot = B.Child("FrameRoot", root); B.Stretch(frameRoot);
            var frame = B.Img(B.Child("Frame", frameRoot), null, Color.white); B.Stretch(frame.rectTransform);
            if (frameMask) frame.gameObject.AddComponent<Mask>().showMaskGraphic = true; // sweep / shimmer follow the border only
            var fShimmer = B.Img(B.Child("Shimmer", frame.rectTransform), null, Color.white); B.Stretch(fShimmer.rectTransform);
            fShimmer.material = cat.fx.additive; fShimmer.enabled = false;
            var fSweep = B.Img(B.Child("Sweep", frame.rectTransform), null, Color.white); B.Place(fSweep.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60, 300));
            fSweep.material = cat.fx.additive; fSweep.enabled = false;
            var front = B.Child("FrontFx", root); B.Stretch(front);
            var w = root.gameObject.AddComponent<ProfileAvatarWidget>();
            var so = new SerializedObject(w);
            so.FindProperty("catalog").objectReferenceValue = cat;
            so.FindProperty("mode").enumValueIndex = (int)mode;
            so.FindProperty("followEquipped").boolValue = follow;
            so.FindProperty("backFx").objectReferenceValue = back;
            so.FindProperty("portrait").objectReferenceValue = portrait;
            so.FindProperty("artBox").objectReferenceValue = fitter;
            so.FindProperty("avatar").objectReferenceValue = avatar;
            so.FindProperty("avatarShimmer").objectReferenceValue = aShimmer;
            so.FindProperty("avatarSweep").objectReferenceValue = aSweep;
            so.FindProperty("frameRoot").objectReferenceValue = frameRoot;
            so.FindProperty("frame").objectReferenceValue = frame;
            so.FindProperty("frameShimmer").objectReferenceValue = fShimmer;
            so.FindProperty("frameSweep").objectReferenceValue = fSweep;
            so.FindProperty("frontFx").objectReferenceValue = front;
            so.ApplyModifiedPropertiesWithoutUndo();
            w.Show(cat.DefaultOf(CosmeticType.Avatar), cat.DefaultOf(CosmeticType.Frame)); // laid out in the scene (no fx in edit mode)
            return w;
        }

        // ==================================================================== Home entry + header layout
        static Button BuildHomeButton(RectTransform home, CosmeticCatalog cat)
        {
            var root = B.Child(HomeButtonName, home);
            B.Place(root, new Vector2(0f, 1f), new Vector2(104, -100), new Vector2(170, 170));
            var hit = B.Img(root, null, new Color(1f, 1f, 1f, 0f), raycast: true);
            var body = B.Child("Body", root); B.Stretch(body);
            var shadow = B.Img(B.Child("Shadow", body), B.Sp(PA.Glow), new Color(0.05f, 0.02f, 0.1f, 0.55f)); B.Stretch(shadow.rectTransform, -26, -34, -26, -18);
            var widget = BuildWidget(body, "Widget", 170, cat, CosmeticDisplayMode.Lite, true, true);
            B.Stretch((RectTransform)widget.transform);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = hit; btn.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", body);
            return btn;
        }

        /// <summary>Top-left: profile, then a small Settings button next to it. Top-right (right → left): Shop circle, coin bar tucked under it.</summary>
        static void LayoutHeader(RectTransform home)
        {
            var settings = home.Find("SettingsButton") as RectTransform;
            if (settings != null) { settings.anchorMin = settings.anchorMax = new Vector2(0f, 1f); settings.anchoredPosition = new Vector2(256, -100); settings.sizeDelta = new Vector2(104, 104); }
            var shopBtn = home.Find(PotionPalsShopBuilder.HomeButtonName) as RectTransform;
            if (shopBtn != null) { shopBtn.anchorMin = shopBtn.anchorMax = new Vector2(1f, 1f); shopBtn.anchoredPosition = new Vector2(-96, -96); }
            var hud = home.Find(PotionPalsDailyRewardBuilder.HudName) as RectTransform;
            if (hud != null)
            {
                hud.anchorMin = hud.anchorMax = new Vector2(1f, 1f); hud.anchoredPosition = new Vector2(-256, -96);
                if (shopBtn != null && hud.GetSiblingIndex() > shopBtn.GetSiblingIndex()) hud.SetSiblingIndex(shopBtn.GetSiblingIndex());
            }
        }

        // ==================================================================== shells / small parts
        static RectTransform Shell(RectTransform layer, string name, Vector2 size, string titleKey, out RectTransform panel, out Button close, bool stretch)
        {
            var root = B.Child(name, layer); B.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var dim = B.Img(B.Child("Dimmer", root), null, new Color(0.05f, 0.02f, 0.1f, 0.82f), raycast: true); B.Stretch(dim.rectTransform, -300, -500, -300, -500);
            var safe = B.Child("SafeArea", root); B.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            panel = B.Child("Panel", safe);
            if (stretch) B.Stretch(panel, 22, 26, 22, 30); else B.Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var shadow = B.Img(B.Child("Shadow", panel), B.Sp(PA.Glow), new Color(0.04f, 0.01f, 0.09f, 0.6f)); B.Stretch(shadow.rectTransform, -80, -100, -80, -60);
            var bg = B.Img(B.Child("Background", panel), B.Sp(A.PfPanel), Color.white, raycast: true); B.Stretch(bg.rectTransform);
            bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 1f;
            // raised purple header plaque with a gold rim, a larger title and a star at each end
            float pw = Mathf.Min(680, size.x - 250);
            var plaque = B.Child("HeaderPlaque", panel); B.Place(plaque, new Vector2(0.5f, 1f), new Vector2(0, -86), new Vector2(pw, 118));
            Sliced(B.Child("Plaque", plaque), A.PfHeader, Color.white, ppu: 1.1f); B.Stretch((RectTransform)plaque.Find("Plaque"));
            var title = Label(plaque, stretch ? "PF_Title" : "PF_PopupTitle", titleKey, stretch ? 80 : 64, TextAlignmentOptions.Center);
            B.Stretch(title.rectTransform, 92, 18, 92, 12);
            foreach (int sgn in new[] { -1, 1 })
            {
                var star = B.Img(B.Child("Star", plaque), B.Sp(MS.SparkleSmall), Color.white, preserve: true);
                B.Place(star.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(sgn * (pw / 2f - 54), 4), new Vector2(52, 52));
                B.Idle(star.gameObject, UIIdleMotion.Motion.Twinkle, 0.18f, 2.4f + sgn * 0.3f);
            }
            var closeRt = B.Child("CloseButton", panel); B.Place(closeRt, new Vector2(1f, 1f), new Vector2(-74, -74), new Vector2(120, 120));
            var cImg = B.Img(closeRt, B.Sp(MS.Close), Color.white, raycast: true, preserve: true);
            close = closeRt.gameObject.AddComponent<Button>(); close.targetGraphic = cImg; close.transition = Selectable.Transition.None;
            var fb = closeRt.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", closeRt);
            var popup = root.gameObject.AddComponent<UIPopup>();
            B.SetRef(popup, "dimmer", dim); B.SetRef(popup, "panel", panel); B.SetRef(popup, "closeButton", close);
            root.gameObject.SetActive(false);
            return root;
        }

        static TextMeshProUGUI Label(RectTransform parent, string name, string key, float size, TextAlignmentOptions align)
        {
            var t = B.Text(B.Child(name, parent), key != null ? Loc.T(key) : "", T.titleFont, null, size, Cream, FontStyles.Normal, align);
            if (key != null) SetKey(t.gameObject.AddComponent<LocalizedText>(), key);
            return t;
        }

        static void SetKey(LocalizedText lt, string key)
        {
            var so = new SerializedObject(lt);
            so.FindProperty("key").stringValue = key;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Image Sliced(RectTransform rt, string sprite, Color c, bool raycast = false, float ppu = 1f)
        {
            var img = B.Img(rt, B.Sp(sprite), c, raycast);
            img.type = Image.Type.Sliced;
            // squarer buttons / tabs / pills: smaller rendered corners (same sprites, higher pixels-per-unit on the slices)
            if (sprite == A.PfPill) ppu = Mathf.Max(ppu, 2f);
            else if (sprite == A.PfBtnGold || sprite == A.PfBtnGreen || sprite == A.PfBtnMuted || sprite == A.PfBtnPurple || sprite == A.PfTabActive || sprite == A.PfTabInactive) ppu = Mathf.Max(ppu, 2.6f);
            img.pixelsPerUnitMultiplier = ppu;
            return img;
        }

        static Button PillButton(RectTransform parent, string name, string sprite, string key, Vector2 anchor, Vector2 pos, Vector2 size, out Image bg, out TextMeshProUGUI label)
        {
            var root = B.Child(name, parent); B.Place(root, anchor, pos, size);
            var body = B.Child("Body", root); B.Stretch(body);
            bg = Sliced(body, sprite, Color.white, true, 1.2f);
            label = Label(body, "PF_Button", key, 52, TextAlignmentOptions.Center);
            B.Stretch(label.rectTransform, 30, 22, 30, 14);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = bg; btn.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", body);
            return btn;
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ==================================================================== profile panel
        static RectTransform TopBand(RectTransform parent, string name, float top, float bottom, float inset = 34)
        {
            var rt = B.Child(name, parent);
            rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(inset, -bottom); rt.offsetMax = new Vector2(-inset, -top);
            return rt;
        }

        static void TopLeft(RectTransform rt, Vector2 pos, Vector2 size, Vector2 pivot)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        static RectTransform BuildPanel(RectTransform layer, CosmeticCatalog cat, out ProfilePanelController controller)
        {
            var root = Shell(layer, PanelName, new Vector2(1000, 0), "profile_title", out var panel, out _, true);

            // ---- player preview (a little lower: more air under the header)
            var section = TopBand(panel, "PreviewSection", 168, 548);
            Sliced(section, A.PfSection, Color.white);
            var glow = B.Img(B.Child("PreviewGlow", section), B.Sp(A.PfPreviewBg), Color.white); B.Place(glow.rectTransform, new Vector2(0f, 0.5f), new Vector2(200, 0), new Vector2(380, 380));
            var preview = BuildWidget(section, "Preview", 320, cat, CosmeticDisplayMode.Full, false, true);
            B.Place((RectTransform)preview.transform, new Vector2(0f, 0.5f), new Vector2(200, 4), new Vector2(320, 320));
            var tapImg = preview.gameObject.AddComponent<Image>(); tapImg.color = new Color(1, 1, 1, 0); tapImg.raycastTarget = true;
            var previewBtn = preview.gameObject.AddComponent<Button>(); previewBtn.targetGraphic = tapImg; previewBtn.transition = Selectable.Transition.None;

            var name = Label(section, "PF_Name", null, 50, TextAlignmentOptions.MidlineLeft); name.richText = false;
            TopLeft(name.rectTransform, new Vector2(390, -98), new Vector2(430, 72), new Vector2(0f, 0.5f));
            var editRt = B.Child("EditNameButton", section); TopLeft(editRt, new Vector2(860, -98), new Vector2(76, 76), new Vector2(0.5f, 0.5f));
            var editBg = Sliced(editRt, A.PfPill, ProfileStyle.Secondary, true);
            var editIcon = B.Img(B.Child("Icon", editRt), B.Sp(A.PfEdit), Color.white, preserve: true); B.Stretch(editIcon.rectTransform, 12, 12, 12, 12);
            var editBtn = editRt.gameObject.AddComponent<Button>(); editBtn.targetGraphic = editBg; editBtn.transition = Selectable.Transition.None;
            var efb = editRt.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(efb, "body", editRt);
            var rank = Label(section, "PF_Rank", null, 30, TextAlignmentOptions.MidlineLeft);
            TopLeft(rank.rectTransform, new Vector2(392, -156), new Vector2(540, 44), new Vector2(0f, 0.5f));

            var levelRt = B.Child("LevelChip", section); TopLeft(levelRt, new Vector2(388, -246), new Vector2(220, 78), new Vector2(0f, 0.5f));
            Sliced(levelRt, A.PfPill, new Color(0.55f, 0.4f, 0.86f, 1f));
            var level = Label(levelRt, "PF_Level", null, 40, TextAlignmentOptions.Center); B.Stretch(level.rectTransform, 16, 10, 16, 8);
            var coinRt = B.Child("CoinChip", section); TopLeft(coinRt, new Vector2(626, -246), new Vector2(300, 78), new Vector2(0f, 0.5f));
            Sliced(coinRt, A.PfPill, ProfileStyle.Dark);
            var coin = B.Img(B.Child("Coin", coinRt), B.Sp(MS.Coin), Color.white, preserve: true); B.Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(38, 2), new Vector2(76, 76));
            var coins = Label(coinRt, "PF_Coins", null, 40, TextAlignmentOptions.Center); B.Stretch(coins.rectTransform, 74, 10, 18, 8);

            // ---- tabs
            var tabs = TopBand(panel, "Tabs", 566, 676);
            var avatarTab = Tab(tabs, "Tab_Avatars", "profile_tab_avatars", 0f, out var avatarTabBg);
            var frameTab = Tab(tabs, "Tab_Frames", "profile_tab_frames", 1f, out var frameTabBg);

            // ---- collection progress (label + bar + complete reward) and filters
            var progressRow = TopBand(panel, "ProgressRow", 690, 802, 44);
            var progress = Label(progressRow, "PF_Progress", null, 32, TextAlignmentOptions.MidlineLeft);
            TopLeft(progress.rectTransform, new Vector2(0, -22), new Vector2(430, 44), new Vector2(0f, 0.5f));
            var track = B.Img(B.Child("ProgressTrack", progressRow), B.Sp(A.PfProgress), ProfileStyle.Dark);
            TopLeft(track.rectTransform, new Vector2(0, -58), new Vector2(430, 20), new Vector2(0f, 0.5f));
            var fill = B.Img(B.Child("Fill", track.rectTransform), B.Sp(A.PfProgress), ProfileStyle.Gold); B.Stretch(fill.rectTransform, 2, 2, 2, 2);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillOrigin = 0; fill.fillAmount = 0.25f;
            var reward = Label(progressRow, "PF_Reward", null, 28, TextAlignmentOptions.MidlineLeft);
            TopLeft(reward.rectTransform, new Vector2(0, -92), new Vector2(430, 36), new Vector2(0f, 0.5f));
            var filters = new Button[3]; var filterBgs = new Image[3];
            string[] fKeys = { "profile_filter_all", "profile_filter_owned", "profile_filter_locked" };
            for (int i = 0; i < 3; i++)
            {
                var chip = B.Child("Filter_" + i, progressRow);
                chip.anchorMin = chip.anchorMax = new Vector2(1f, 1f); chip.pivot = new Vector2(1f, 0.5f);
                chip.anchoredPosition = new Vector2(-(2 - i) * 158, -46); chip.sizeDelta = new Vector2(150, 66);
                var body = B.Child("Body", chip); B.Stretch(body);
                filterBgs[i] = Sliced(body, A.PfPill, i == 0 ? ProfileStyle.Gold : ProfileStyle.Secondary, true);
                var l = Label(body, "PF_Filter", fKeys[i], 32, TextAlignmentOptions.Center); B.Stretch(l.rectTransform, 12, 10, 12, 6);
                filters[i] = chip.gameObject.AddComponent<Button>(); filters[i].targetGraphic = filterBgs[i]; filters[i].transition = Selectable.Transition.None;
                var ffb = chip.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(ffb, "body", body);
            }

            // ---- grid (scrolls between the progress row and the fixed footer)
            var scrollRt = B.Child("Collection", panel);
            B.Stretch(scrollRt, 34, 368, 34, 814);
            var well = Sliced(B.Child("Well", scrollRt), A.PfSection, new Color(0.75f, 0.7f, 0.9f, 0.55f)); B.Stretch(well.rectTransform);
            var viewport = B.Child("Viewport", scrollRt); B.Stretch(viewport, 8, 8, 8, 8);
            viewport.gameObject.AddComponent<RectMask2D>();
            B.Img(viewport, null, new Color(1, 1, 1, 0), raycast: true);
            var content = B.Child("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(282, 330); grid.spacing = new Vector2(22, 26);
            grid.padding = new RectOffset(12, 12, 26, 30);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3;
            grid.childAlignment = TextAnchor.UpperCenter;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic; scroll.scrollSensitivity = 30f; scroll.decelerationRate = 0.12f;
            var template = BuildCard(content, cat);

            // ---- footer (fixed): rarity badge + Animated tag, name, description / missing coins, one full-width action
            var footer = B.Child("Footer", panel);
            footer.anchorMin = new Vector2(0f, 0f); footer.anchorMax = new Vector2(1f, 0f); footer.pivot = new Vector2(0.5f, 0f);
            footer.offsetMin = new Vector2(34, 30); footer.offsetMax = new Vector2(-34, 352);
            Sliced(footer, A.PfSection, Color.white);
            var rarityRt = B.Child("RarityBadge", footer); TopLeft(rarityRt, new Vector2(26, -44), new Vector2(230, 56), new Vector2(0f, 0.5f));
            var rarityImg = Sliced(rarityRt, A.PfPill, Color.white);
            var rarityLabel = Label(rarityRt, "PF_Badge", null, 30, TextAlignmentOptions.Center); B.Stretch(rarityLabel.rectTransform, 14, 6, 14, 4);
            var animRt = B.Child("AnimatedTag", footer);
            animRt.anchorMin = animRt.anchorMax = new Vector2(1f, 1f); animRt.pivot = new Vector2(1f, 0.5f); animRt.anchoredPosition = new Vector2(-26, -44); animRt.sizeDelta = new Vector2(250, 50);
            var animIcon = B.Img(B.Child("Icon", animRt), B.Sp(MS.SparkleSmall), Color.white, preserve: true); B.Place(animIcon.rectTransform, new Vector2(1f, 0.5f), new Vector2(-24, 0), new Vector2(46, 46)); // star only (no "Animated" text)
            var itemName = Label(footer, "PF_ItemName", null, 48, TextAlignmentOptions.MidlineLeft);
            itemName.rectTransform.anchorMin = new Vector2(0f, 1f); itemName.rectTransform.anchorMax = new Vector2(1f, 1f); itemName.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            itemName.rectTransform.offsetMin = new Vector2(28, -140); itemName.rectTransform.offsetMax = new Vector2(-356, -80);
            var priceRow = B.Child("RequiredRow", footer);
            priceRow.anchorMin = priceRow.anchorMax = new Vector2(1f, 1f); priceRow.pivot = new Vector2(1f, 0.5f); priceRow.anchoredPosition = new Vector2(-26, -110); priceRow.sizeDelta = new Vector2(330, 60);
            var reqLabel = Label(priceRow, "PF_Required", "profile_required", 28, TextAlignmentOptions.MidlineRight); B.Stretch(reqLabel.rectTransform, 0, 8, 210, 8);
            var reqCoin = B.Img(B.Child("Coin", priceRow), B.Sp(MS.Coin), Color.white, preserve: true); B.Place(reqCoin.rectTransform, new Vector2(0f, 0.5f), new Vector2(150, 2), new Vector2(50, 50));
            var reqPrice = Label(priceRow, "PF_Price", null, 40, TextAlignmentOptions.MidlineRight); B.Stretch(reqPrice.rectTransform, 182, 6, 0, 6);
            var desc = Label(footer, "PF_Desc", null, 30, TextAlignmentOptions.MidlineLeft);
            desc.rectTransform.anchorMin = new Vector2(0f, 1f); desc.rectTransform.anchorMax = new Vector2(1f, 1f); desc.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            desc.rectTransform.offsetMin = new Vector2(28, -192); desc.rectTransform.offsetMax = new Vector2(-28, -148);
            var action = B.Child("ActionButton", footer);
            action.anchorMin = new Vector2(0f, 0f); action.anchorMax = new Vector2(1f, 0f); action.pivot = new Vector2(0.5f, 0f);
            action.offsetMin = new Vector2(24, 22); action.offsetMax = new Vector2(-24, 124);
            var aBody = B.Child("Body", action); B.Stretch(aBody);
            var actionBg = Sliced(aBody, A.PfBtnGold, Color.white, true, 1.2f);
            var actionLabel = Label(aBody, "PF_Button", null, 52, TextAlignmentOptions.Center); B.Stretch(actionLabel.rectTransform, 40, 22, 40, 14);
            var actionBtn = action.gameObject.AddComponent<Button>(); actionBtn.targetGraphic = actionBg; actionBtn.transition = Selectable.Transition.None;
            var afb = action.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(afb, "body", aBody);
            var actionCoin = B.Img(B.Child("Coin", aBody), B.Sp(MS.Coin), Color.white, preserve: true);
            B.Place(actionCoin.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-110, 4), new Vector2(74, 74));
            actionCoin.gameObject.SetActive(false);

            // ---- toast (above the footer)
            var toast = B.Child("Toast", panel); B.Place(toast, new Vector2(0.5f, 0f), new Vector2(0, 420), new Vector2(700, 96));
            Sliced(toast, A.PfPill, ProfileStyle.Green);
            toast.gameObject.AddComponent<CanvasGroup>();
            var toastLabel = Label(toast, "PF_Toast", null, 40, TextAlignmentOptions.Center); B.Stretch(toastLabel.rectTransform, 24, 10, 24, 8);
            toast.gameObject.SetActive(false);

            controller = root.gameObject.AddComponent<ProfilePanelController>();
            var so = new SerializedObject(controller);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("popup", root.GetComponent<UIPopup>());
            R("preview", preview); R("previewButton", previewBtn); R("nameLabel", name); R("editNameButton", editBtn); R("rankLabel", rank);
            R("levelLabel", level); R("coinsLabel", coins);
            R("avatarTab", avatarTab); R("frameTab", frameTab); R("avatarTabBg", avatarTabBg); R("frameTabBg", frameTabBg);
            R("tabActive", B.Sp(A.PfTabActive)); R("tabInactive", B.Sp(A.PfTabInactive));
            R("progressLabel", progress); R("progressFill", fill); R("rewardLabel", reward);
            var fb = so.FindProperty("filterButtons"); fb.arraySize = 3; var fg = so.FindProperty("filterBgs"); fg.arraySize = 3;
            for (int i = 0; i < 3; i++) { fb.GetArrayElementAtIndex(i).objectReferenceValue = filters[i]; fg.GetArrayElementAtIndex(i).objectReferenceValue = filterBgs[i]; }
            R("scroll", scroll); R("gridContent", content); R("cardTemplate", template);
            R("footerRarity", rarityImg); R("footerRarityLabel", rarityLabel); R("footerAnimated", animRt.gameObject); R("footerName", itemName);
            R("footerDesc", desc); R("footerPriceRow", priceRow.gameObject); R("footerPrice", reqPrice);
            R("actionButton", actionBtn); R("actionBg", actionBg); R("actionLabel", actionLabel); R("actionCoin", actionCoin.rectTransform);
            R("btnGold", B.Sp(A.PfBtnGold)); R("btnGreen", B.Sp(A.PfBtnGreen)); R("btnMuted", B.Sp(A.PfBtnMuted));
            R("toast", toast); R("toastLabel", toastLabel);
            so.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        static Button Tab(RectTransform parent, string name, string key, float side, out Image bg)
        {
            var root = B.Child(name, parent);
            root.anchorMin = new Vector2(side * 0.5f, 0f); root.anchorMax = new Vector2(side * 0.5f + 0.5f, 1f);
            root.offsetMin = new Vector2(side > 0 ? 10 : 0, 0); root.offsetMax = new Vector2(side > 0 ? 0 : -10, 0);
            var body = B.Child("Body", root); B.Stretch(body);
            bg = Sliced(body, side > 0 ? A.PfTabInactive : A.PfTabActive, Color.white, true, 1.1f);
            var label = Label(body, "PF_Tab", key, 46, TextAlignmentOptions.Center); B.Stretch(label.rectTransform, 30, 18, 30, 12);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = bg; btn.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", body);
            return btn;
        }

        static CosmeticItemView BuildCard(RectTransform content, CosmeticCatalog cat)
        {
            var root = B.Child("CardTemplate", content); root.sizeDelta = new Vector2(282, 330);
            var hit = B.Img(root, null, new Color(1, 1, 1, 0), raycast: true);
            var body = B.Child("Body", root); B.Stretch(body);
            var selected = B.Child("Selected", body); B.Stretch(selected, -16, -16, -16, -16); // previewing: gold glow (equipped = green bar)
            Sliced(selected, A.PfCardSelected, Color.white);
            selected.gameObject.SetActive(false);
            var card = Sliced(B.Child("Card", body), A.PfCard, Color.white); B.Stretch(card.rectTransform);
            var border = Sliced(B.Child("Border", body), A.PfCardBorder, Color.white); B.Stretch(border.rectTransform);
            var widget = BuildWidget(body, "Preview", 252, cat, CosmeticDisplayMode.Static, false, false); // the avatar nearly fills the card
            B.Place((RectTransform)widget.transform, new Vector2(0.5f, 1f), new Vector2(0, -134), new Vector2(252, 252));
            var gem = B.Img(B.Child("Gem", body), B.Sp(A.PfGem), Color.white, preserve: true); B.Place(gem.rectTransform, new Vector2(0f, 1f), new Vector2(30, -30), new Vector2(42, 42));
            var animTag = B.Img(B.Child("AnimatedTag", body), B.Sp(MS.SparkleSmall), Color.white, preserve: true); B.Place(animTag.rectTransform, new Vector2(1f, 1f), new Vector2(-30, -30), new Vector2(48, 48));
            var newBadge = B.Child("NewBadge", body); B.Place(newBadge, new Vector2(0.5f, 1f), new Vector2(0, -26), new Vector2(112, 46));
            Sliced(newBadge, A.PfPill, ProfileStyle.Red);
            var newLabel = Label(newBadge, "PF_New", "profile_new", 28, TextAlignmentOptions.Center); B.Stretch(newLabel.rectTransform, 10, 4, 10, 2);
            newBadge.gameObject.SetActive(false);

            var bar = B.Child("StatusBar", body);
            bar.anchorMin = new Vector2(0f, 0f); bar.anchorMax = new Vector2(1f, 0f); bar.pivot = new Vector2(0.5f, 0f);
            bar.offsetMin = new Vector2(14, 10); bar.offsetMax = new Vector2(-14, 70);
            var barImg = Sliced(bar, A.PfStatusBar, ProfileStyle.Dark);
            var icon = B.Img(B.Child("Icon", bar), B.Sp(A.PfCheck), Color.white, preserve: true); B.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(34, 1), new Vector2(40, 40));
            var sCoin = B.Img(B.Child("Coin", bar), B.Sp(MS.Coin), Color.white, preserve: true); B.Place(sCoin.rectTransform, new Vector2(0f, 0.5f), new Vector2(72, 1), new Vector2(46, 46));
            var label = Label(bar, "PF_Status", null, 34, TextAlignmentOptions.Center); B.Stretch(label.rectTransform, 60, 8, 12, 6);

            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = hit; btn.transition = Selectable.Transition.None;
            var view = root.gameObject.AddComponent<CosmeticItemView>();
            var so = new SerializedObject(view);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("button", btn); R("body", body); R("border", border); R("rarityGem", gem); R("preview", widget); R("selected", selected.gameObject);
            R("animatedTag", animTag.gameObject); R("newBadge", newBadge.gameObject);
            R("statusBar", barImg); R("statusIcon", icon); R("statusCoin", sCoin.gameObject); R("statusLabel", label); R("statusLabelRect", label.rectTransform);
            R("checkSprite", B.Sp(A.PfCheck)); R("lockSprite", B.Sp(MS.Lock));
            so.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return view;
        }

        // ==================================================================== purchase popup
        static CosmeticPurchasePopup BuildPurchasePopup(RectTransform layer, CosmeticCatalog cat)
        {
            var root = Shell(layer, PurchaseName, new Vector2(860, 1120), "profile_buy_title", out var panel, out var close, false);
            var glow = B.Img(B.Child("PreviewGlow", panel), B.Sp(A.PfPreviewBg), Color.white); B.Place(glow.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -350), new Vector2(420, 420));
            var preview = BuildWidget(panel, "Preview", 330, cat, CosmeticDisplayMode.Full, false, true);
            B.Place((RectTransform)preview.transform, new Vector2(0.5f, 1f), new Vector2(0, -350), new Vector2(330, 330));
            var name = Label(panel, "PF_ItemName", null, 50, TextAlignmentOptions.Center); B.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -580), new Vector2(720, 80));
            var rarityRt = B.Child("RarityPill", panel); B.Place(rarityRt, new Vector2(0.5f, 1f), new Vector2(0, -654), new Vector2(240, 60));
            var rarityImg = Sliced(rarityRt, A.PfPill, Color.white);
            var rarityLabel = Label(rarityRt, "PF_Rarity", null, 30, TextAlignmentOptions.Center); B.Stretch(rarityLabel.rectTransform, 14, 6, 14, 4);
            var priceRt = B.Child("PriceRow", panel); B.Place(priceRt, new Vector2(0.5f, 1f), new Vector2(0, -750), new Vector2(380, 96));
            Sliced(priceRt, A.PfPill, ProfileStyle.Dark);
            var coin = B.Img(B.Child("Coin", priceRt), B.Sp(MS.Coin), Color.white, preserve: true); B.Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(46, 2), new Vector2(86, 86));
            var price = Label(priceRt, "PF_PriceLarge", null, 54, TextAlignmentOptions.Center); B.Stretch(price.rectTransform, 90, 8, 24, 6);
            var balance = Label(panel, "PF_Body", null, 36, TextAlignmentOptions.Center); B.Place(balance.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -836), new Vector2(720, 60));
            var message = Label(panel, "PF_Hint", null, 32, TextAlignmentOptions.Center); B.Place(message.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -890), new Vector2(720, 56));
            var cancel = PillButton(panel, "CancelButton", A.PfBtnPurple, "profile_cancel", new Vector2(0.5f, 0f), new Vector2(-196, 110), new Vector2(340, 136), out _, out _);
            var buy = PillButton(panel, "BuyButton", A.PfBtnGreen, "profile_buy", new Vector2(0.5f, 0f), new Vector2(196, 110), new Vector2(340, 136), out _, out var buyLabel);
            var getCoins = PillButton(panel, "GetCoinsButton", A.PfBtnGold, "profile_get_coins", new Vector2(0.5f, 0f), new Vector2(196, 110), new Vector2(340, 136), out _, out _);
            getCoins.gameObject.SetActive(false);
            var popup = root.gameObject.AddComponent<CosmeticPurchasePopup>();
            var so = new SerializedObject(popup);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("popup", root.GetComponent<UIPopup>()); R("preview", preview); R("itemName", name); R("rarityPill", rarityImg); R("rarityLabel", rarityLabel);
            R("price", price); R("balance", balance); R("message", message); R("buyButton", buy); R("buyLabel", buyLabel);
            R("getCoinsButton", getCoins); R("cancelButton", cancel);
            so.ApplyModifiedPropertiesWithoutUndo();
            return popup;
        }

        // ==================================================================== name popup
        static ProfileNameEditPopup BuildNamePopup(RectTransform layer)
        {
            var root = Shell(layer, NameName, new Vector2(860, 700), "profile_edit_name", out var panel, out _, false);
            var fieldRt = B.Child("NameInput", panel); B.Place(fieldRt, new Vector2(0.5f, 1f), new Vector2(0, -250), new Vector2(700, 124));
            var fieldBg = Sliced(fieldRt, A.PfInput, Color.white, true);
            var area = B.Child("Text Area", fieldRt); B.Stretch(area, 36, 14, 36, 14);
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = B.Text(B.Child("Placeholder", area), Loc.T("profile_name_hint"), T.bodyFont, null, 42, new Color(0.77f, 0.64f, 0.95f, 0.6f), FontStyles.Normal, TextAlignmentOptions.MidlineLeft); // real weights only (no faux styles)
            B.Stretch(placeholder.rectTransform);
            var text = B.Text(B.Child("Text", area), "", T.bodyFont, null, 44, Cream, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            B.Stretch(text.rectTransform); text.richText = false;
            foreach (var t in new TMP_Text[] { placeholder, text }) // the input owns its font size (no auto-size inside an input field)
            {
                var tag = t.gameObject.AddComponent<UITypography>();
                var tso = new SerializedObject(tag); tso.FindProperty("manualOverride").boolValue = true; tso.ApplyModifiedPropertiesWithoutUndo();
            }
            var field = fieldRt.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area; field.textComponent = text; field.placeholder = placeholder; field.targetGraphic = fieldBg;
            field.fontAsset = T.bodyFont; field.pointSize = 44; field.richText = false;
            field.lineType = TMP_InputField.LineType.SingleLine; field.characterLimit = ProfileRules.MaxNameLength + 8;
            field.caretColor = Cream; field.customCaretColor = true; field.caretWidth = 4;
            field.selectionColor = new Color(0.77f, 0.64f, 0.95f, 0.45f);
            var validation = Label(panel, "PF_Hint", null, 32, TextAlignmentOptions.Center); B.Place(validation.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -356), new Vector2(720, 60));
            var cancel = PillButton(panel, "CancelButton", A.PfBtnPurple, "profile_cancel", new Vector2(0.5f, 0f), new Vector2(-190, 104), new Vector2(330, 130), out _, out _);
            var save = PillButton(panel, "SaveButton", A.PfBtnGreen, "profile_save", new Vector2(0.5f, 0f), new Vector2(190, 104), new Vector2(330, 130), out _, out _);
            var popup = root.gameObject.AddComponent<ProfileNameEditPopup>();
            var so = new SerializedObject(popup);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("popup", root.GetComponent<UIPopup>()); R("input", field); R("validation", validation); R("saveButton", save); R("cancelButton", cancel);
            so.ApplyModifiedPropertiesWithoutUndo();
            return popup;
        }
    }
}

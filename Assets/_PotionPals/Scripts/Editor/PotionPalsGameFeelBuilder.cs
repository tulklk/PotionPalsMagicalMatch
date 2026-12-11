using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.VFX;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Game-feel assets (idempotent, deterministic):
    /// Voronoi tile fracture templates (Low 4 / Medium 6 / High 8 cells; the combo tier adds small chips up to its piece count) + matching crack texture, PF_TileShatter,
    /// the Crack layer on PF_Tile, Magic Combo profile + per-tier Baloo 2 ExtraBold outline presets, and the small FTUE teaching
    /// boards (LD_Tutorial01 = 3 tiles, LD_Tutorial02 = 9 tiles). Campaign boards are never overwritten here.
    /// </summary>
    public static class PotionPalsGameFeelBuilder
    {
        public const string DataFolder = PotionPalsPaths.Root + "/Data/VFX";
        public const string ShatterPath = DataFolder + "/SP_TileShatter.asset";
        public const string ComboPath = DataFolder + "/CP_MagicCombo.asset";
        public const string CrackPath = PotionPalsPaths.Root + "/VFX/Textures/T_TileCracks.png";
        public const string ShatterPrefab = PotionPalsPaths.Root + "/Prefabs/VFX/PF_TileShatter.prefab";
        public const string Tutorial01 = PotionPalsPaths.Root + "/Data/Levels/LD_Tutorial01.asset";
        public const string Tutorial02 = PotionPalsPaths.Root + "/Data/Levels/LD_Tutorial02.asset";
        public const int MaxShards = 48; // 25 cells (High) + chips, growing with the combo power
        public const string TrayFramePath = PotionPalsPaths.Root + "/Art/UI/Frames/T_TrayFrame.png";
        public const string TraySlotPath = PotionPalsPaths.Root + "/Art/UI/Frames/T_TraySlot.png";
        /// <summary>Chunky tile base (Tools/TileArt/make_thick_tile.js, derived from Tile_Base): same canvas and opaque bounds, a
        /// much thicker solid side. Falls back to Tile_Base when missing.</summary>
        public const string TileBaseThickPath = PotionPalsPaths.Root + "/Art/Tiles/T_TileBase_Thick.png";
        /// <summary>The ingredient icon on the thick tile: centred on its (slightly lower) face.</summary>
        public static readonly Vector2 TileIconPos = new Vector2(0f, 10f);
        public const float TileIconScale = 0.8f;

        internal static Sprite TileBaseSprite() => AssetDatabase.LoadAssetAtPath<Sprite>(TileBaseThickPath) ?? B.Sp(PA.TileBase);

        [MenuItem("Tools/Potion Pals/Game Feel/Apply Thick Tiles (import, atlas, PF_Tile)", priority = 10)]
        public static void ApplyThickTilesMenu() => Debug.Log("[PotionPals] Thick tiles:\n" + string.Join("\n", ApplyThickTiles()));

        public static List<string> ApplyThickTiles()
        {
            var log = new List<string>();
            PotionPalsProductionArt.Configure(TileBaseThickPath, PotionPalsProductionArt.Kind.Atlased, 0);
            PotionPalsProductionArt.SetAtlases(); // SA_Tiles also packs the thick base (same atlas as the icons: one batch)
            PatchTilePrefab(log);
            AssetDatabase.SaveAssets();
            log.Add("PF_Tile: base " + (TileBaseSprite() != null ? TileBaseSprite().name : "missing"));
            return log;
        }

        [MenuItem("Tools/Potion Pals/Game Feel/Build Shatter, Combo & Tutorial Boards", priority = 9)]
        public static void BuildMenu() => Debug.Log("[PotionPals] Game feel:\n" + string.Join("\n", BuildAssets()));

        public static List<string> BuildAssets()
        {
            var log = new List<string>();
            PotionPalsArtPipeline.EnsureFolder(DataFolder);
            PotionPalsProductionArt.Configure(TileBaseThickPath, PotionPalsProductionArt.Kind.Atlased, 0);
            var profile = EnsureShatterProfile(log);
            EnsureCrackTexture(profile, log);
            EnsureTrayArt(log);
            PatchTilePrefab(log);
            EnsureShatterPrefab(log);
            EnsureComboProfile(log);
            EnsureTutorialBoards(log);
            AssetDatabase.SaveAssets();
            return log;
        }

        // ================================================================== tray art (procedural, replaces Tray_Frame / Tray_Slot)
        /// <summary>
        /// Draws the tray frame (deep-purple well, medium gold rim with a lighter top edge) and the slot (dark well,
        /// soft lavender rim) as anti-aliased rounded rects, imported as 9-slice sprites. Deterministic → idempotent.
        /// </summary>
        private static void EnsureTrayArt(List<string> log)
        {
            Color H(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }
            // frame: 240×160 px, corner radius 46, gold rim 11 px (darker outer line 2 px), purple fill with a gentle vertical gradient
            WriteRoundRect(TrayFramePath, 240, 160, 46f, 11f, 2.5f,
                rimOuter: H("#9A5E1E"), rimTop: H("#FFE08A"), rimBottom: H("#E8A93E"),
                fillTop: H("#3A2160"), fillBottom: H("#26143F"), innerShade: 0.28f, border: 64, log: log);
            // slot: 128×128 px, radius 22, lavender rim 4 px, near-black purple well (tiles pop against it)
            WriteRoundRect(TraySlotPath, 128, 128, 22f, 4f, 0f,
                rimOuter: H("#A889DA"), rimTop: H("#B99BE8"), rimBottom: H("#7E5DB3"),
                fillTop: H("#2A1645"), fillBottom: H("#1E0F33"), innerShade: 0.18f, border: 30, log: log);
        }

        private static void WriteRoundRect(string path, int w, int h, float radius, float rim, float outerLine,
            Color rimOuter, Color rimTop, Color rimBottom, Color fillTop, Color fillBottom, float innerShade, int border, List<string> log)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            var half = new Vector2(w * 0.5f - 1f, h * 0.5f - 1f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f);
                    // signed distance to a rounded rect (negative inside)
                    var q = new Vector2(Mathf.Abs(p.x) - (half.x - radius), Mathf.Abs(p.y) - (half.y - radius));
                    float d = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
                    float a = Mathf.Clamp01(0.5f - d);
                    if (a <= 0f) { px[y * w + x] = new Color(0, 0, 0, 0); continue; }
                    float inside = -d;                       // px from the outer edge
                    float v = (float)y / (h - 1);            // 0 bottom → 1 top
                    Color c;
                    if (inside < outerLine) c = rimOuter;
                    else if (inside < rim)
                    {
                        c = Color.Lerp(rimBottom, rimTop, v);
                        float bevel = Mathf.Sin(Mathf.Clamp01((inside - outerLine) / Mathf.Max(1f, rim - outerLine)) * Mathf.PI); // rounded rim highlight
                        c = Color.Lerp(c * 0.85f, c, bevel); c.a = 1f;
                    }
                    else
                    {
                        c = Color.Lerp(fillBottom, fillTop, v);
                        float shade = Mathf.Clamp01(1f - (inside - rim) / 14f) * innerShade; // soft inner shadow under the rim
                        c = Color.Lerp(c, Color.black, shade); c.a = 1f;
                        if (inside - rim < 1.2f) c = Color.Lerp(c, Color.Lerp(rimBottom, rimTop, v) * 0.6f, 0.5f); // anti-aliased seam
                    }
                    c.a *= a;
                    px[y * w + x] = c;
                }
            tex.SetPixels(px); tex.Apply();
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            var bytes = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            bool changed = !File.Exists(full) || !File.ReadAllBytes(full).SequenceEqual(bytes);
            if (changed) { File.WriteAllBytes(full, bytes); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); log.Add("Tray art written: " + path); }
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) return;
            bool dirty = imp.textureType != TextureImporterType.Sprite || imp.spriteBorder != new Vector4(border, border, border, border) || imp.mipmapEnabled;
            if (!dirty && !changed) return;
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = new Vector4(border, border, border, border);
            imp.mipmapEnabled = false; imp.alphaIsTransparency = true; imp.wrapMode = TextureWrapMode.Clamp; imp.filterMode = FilterMode.Bilinear;
            imp.textureCompression = TextureImporterCompression.Uncompressed; // tiny, crisp gradients (no block artefacts on the rim)
            imp.SaveAndReimport();
        }

        // ================================================================== fracture templates
        /// <summary>Re-applies only the shatter + combo data (profiles), nothing else of the game-feel build.</summary>
        public static List<string> ApplyShatterAndComboData()
        {
            var log = new List<string>();
            EnsureShatterProfile(log);
            EnsureComboProfile(log);
            AssetDatabase.SaveAssets();
            log.Add("Shatter + combo profiles applied");
            return log;
        }

        private static ShatterProfile EnsureShatterProfile(List<string> log)
        {
            var p = AssetDatabase.LoadAssetAtPath<ShatterProfile>(ShatterPath);
            bool created = p == null;
            if (created) { p = ScriptableObject.CreateInstance<ShatterProfile>(); AssetDatabase.CreateAsset(p, ShatterPath); }
            p.low = Fracture(2, 2, 11, p.iconRect);     // 4 cells
            p.medium = Fracture(3, 2, 23, p.iconRect);  // 6 cells = a plain match
            p.high = Fracture(4, 2, 37, p.iconRect);    // 8 cells
            // the combo tier asks for 6 / 8 / 10 / 12 / 15 pieces: cells first, then small chips (35–55 % of a cell)
            p.lowPieces = 0.7f; p.highPieces = 1.25f; p.chipScale = new Vector2(0.35f, 0.55f); p.chipSpeedBoost = 1.2f;
            p.iconOnShards = false; // plain ceramic debris; the ingredient bursts into its own particles (VFX_IngredientBurst)
            // a short pop and a short fall: gone in 0.5–0.8 s, fading from half-way, so the debris never lingers over the board
            p.speed = new Vector2(90f, 200f); p.upwardBias = 50f; p.gravity = 1800f; p.spin = 520f;
            p.lifetime = new Vector2(0.5f, 0.8f); p.endScale = new Vector2(0.5f, 0.75f);
            p.shardScale = 0.8f; p.fadeStart = 0.5f;
            EditorUtility.SetDirty(p);
            if (created) log.Add($"Shatter profile {ShatterPath}: {p.low.fragments.Length}/{p.medium.fragments.Length}/{p.high.fragments.Length} shards (Low/Medium/High)");
            return p;
        }

        /// <summary>Jittered-grid Voronoi of the unit tile: convex, irregular, deterministic cells (+ their icon overlap).</summary>
        public static ShatterProfile.FragmentSet Fracture(int cols, int rows, int seed, Rect icon)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var seeds = new List<Vector2>();
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                    seeds.Add(new Vector2((x + 0.5f + R(-0.38f, 0.38f)) / cols, (y + 0.5f + R(-0.38f, 0.38f)) / rows));
            var set = new ShatterProfile.FragmentSet { seeds = seeds.ToArray() };
            var frags = new List<ShatterProfile.Fragment>();
            var square = new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            for (int i = 0; i < seeds.Count; i++)
            {
                var cell = new List<Vector2>(square);
                for (int j = 0; j < seeds.Count && cell.Count >= 3; j++)
                {
                    if (i == j) continue;
                    var mid = (seeds[i] + seeds[j]) * 0.5f;
                    var n = (seeds[i] - seeds[j]).normalized; // keep the side of seed i
                    cell = ClipHalfPlane(cell, mid, n);
                }
                if (cell.Count < 3) continue;
                var iconPoly = ClipRect(cell, icon);
                var c = Vector2.zero; foreach (var v in cell) c += v; c /= cell.Count;
                frags.Add(new ShatterProfile.Fragment { poly = cell.ToArray(), iconPoly = iconPoly.Count >= 3 ? iconPoly.ToArray() : new Vector2[0], centroid = c });
            }
            set.fragments = frags.ToArray();
            return set;
        }

        private static List<Vector2> ClipHalfPlane(List<Vector2> poly, Vector2 point, Vector2 normal)
        {
            var o = new List<Vector2>();
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                float da = Vector2.Dot(a - point, normal), db = Vector2.Dot(b - point, normal);
                if (da >= 0) o.Add(a);
                if ((da >= 0) != (db >= 0)) o.Add(a + (b - a) * (da / (da - db)));
            }
            return o;
        }

        private static List<Vector2> ClipRect(List<Vector2> poly, Rect r)
        {
            var p = ClipHalfPlane(poly, new Vector2(r.xMin, 0), Vector2.right);
            p = ClipHalfPlane(p, new Vector2(r.xMax, 0), Vector2.left);
            p = ClipHalfPlane(p, new Vector2(0, r.yMin), Vector2.up);
            return ClipHalfPlane(p, new Vector2(0, r.yMax), Vector2.down);
        }

        // ================================================================== crack texture (= the medium fracture lines)
        private static void EnsureCrackTexture(ShatterProfile p, List<string> log)
        {
            if (File.Exists(Path.GetFullPath(CrackPath)) && AssetDatabase.LoadAssetAtPath<Sprite>(CrackPath) != null) return;
            PotionPalsArtPipeline.EnsureFolder(Path.GetDirectoryName(CrackPath).Replace('\\', '/'));
            const int S = 256;
            var seeds = p.medium.seeds;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    var q = new Vector2((x + 0.5f) / S, (y + 0.5f) / S);
                    float d1 = float.MaxValue, d2 = float.MaxValue;
                    foreach (var s in seeds) { float d = Vector2.Distance(q, s); if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d; }
                    float edge = (d2 - d1) * 0.5f * S;                         // px distance to the cell border
                    float line = 1f - Mathf.SmoothStep(0.6f, 2.4f, edge);
                    // only on the tile face (rounded inset), fading towards the rim so the outline stays intact
                    float inset = Mathf.Min(Mathf.Min(q.x, 1 - q.x), Mathf.Min(q.y, 1 - q.y));
                    float face = Mathf.SmoothStep(0.06f, 0.14f, inset);
                    float a = Mathf.Clamp01(line * face);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            File.WriteAllBytes(Path.GetFullPath(CrackPath), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(CrackPath);
            PotionPalsProductionArt.Configure(CrackPath, PotionPalsProductionArt.Kind.Standalone, 256, TextureImporterFormat.ASTC_6x6);
            log.Add("Crack texture " + CrackPath + " (lines follow the medium fracture template)");
        }

        // ================================================================== PF_Tile crack layer
        private static void PatchTilePrefab(List<string> log)
        {
            var root = PrefabUtility.LoadPrefabContents(B.Tile);
            try
            {
                var body = root.transform.Find("VisualRoot") as RectTransform;
                var view = root.GetComponent<TileView>();
                var existing = body.Find("Crack");
                Image crack = existing != null ? existing.GetComponent<Image>() : null;
                if (crack == null)
                {
                    crack = B.Img(B.Child("Crack", body), AssetDatabase.LoadAssetAtPath<Sprite>(CrackPath), new Color(1f, 0.86f, 0.5f, 0f));
                    B.Stretch(crack.rectTransform);
                    crack.transform.SetSiblingIndex(body.Find("Highlight") != null ? body.Find("Highlight").GetSiblingIndex() : body.childCount - 1);
                    log.Add("PF_Tile: Crack layer added");
                }
                crack.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(CrackPath);
                crack.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlowHDR); // glowing magical fissures
                crack.raycastTarget = false;
                crack.enabled = false;
                // depth: a crisp dark silhouette of Tile_Base just below the tile (behind it). On the board each tile is
                // drawn after the layers beneath it, so the silhouette lands on the lower tiles and reads as height.
                var depthT = body.Find("Depth");
                var depth = depthT != null ? depthT.GetComponent<Image>() : B.Img(B.Child("Depth", body), TileBaseSprite(), Color.white);
                depth.sprite = TileBaseSprite();
                // thick tiles: the chunky base and the icon centred on its face
                var baseT = body.Find("Base");
                if (baseT != null) baseT.GetComponent<Image>().sprite = TileBaseSprite();
                var iconT = body.Find("IngredientIcon") as RectTransform;
                if (iconT != null) { iconT.anchoredPosition = TileIconPos; iconT.sizeDelta = Vector2.one * (184f * TileIconScale); }
                depth.color = new Color(0.17f, 0.08f, 0.24f, 0.66f); // firmer contact shadow between layers (polish V5)
                depth.raycastTarget = false;
                depth.enabled = false; // the thick tile carries its own layered side: no dark smear under it
                B.Stretch(depth.rectTransform, 4, -13, 4, 13); // shifted ~7 % down, a hair narrower than the face
                depth.transform.SetSiblingIndex(0);
                if (depthT == null) log.Add("PF_Tile: Depth layer added");
                var so = new SerializedObject(view);
                so.FindProperty("crack").objectReferenceValue = crack;
                // blocked look: opaque Tile_Base with a muted grey-purple tint (alpha 100 %), icon still readable
                so.FindProperty("blockedBaseTint").colorValue = new Color(0.62f, 0.6f, 0.78f, 1f);
                so.FindProperty("blockedIconTint").colorValue = new Color(0.7f, 0.68f, 0.8f, 1f);
                so.FindProperty("useBlockedArt").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, B.Tile);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ================================================================== PF_TileShatter
        private static void EnsureShatterPrefab(List<string> log)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ShatterPrefab) != null) { GrowShatterPrefab(log); return; }
            var root = B.NewRect("PF_TileShatter", null);
            root.sizeDelta = Vector2.zero;
            var fx = root.gameObject.AddComponent<TileShatterEffect>();
            var shards = new RectTransform[MaxShards];
            var bases = new TileFragmentGraphic[MaxShards];
            var icons = new TileFragmentGraphic[MaxShards];
            for (int i = 0; i < MaxShards; i++)
            {
                var s = B.Child("Shard_" + i.ToString("00"), root);
                s.sizeDelta = Vector2.zero;
                bases[i] = s.gameObject.AddComponent<TileFragmentGraphic>();
                bases[i].raycastTarget = false;
                var ic = B.Child("Icon", s); ic.sizeDelta = Vector2.zero;
                icons[i] = ic.gameObject.AddComponent<TileFragmentGraphic>();
                icons[i].raycastTarget = false;
                ic.gameObject.SetActive(false);
                s.gameObject.SetActive(false);
                shards[i] = s;
            }
            var so = new SerializedObject(fx);
            void Arr<T>(string f, T[] v) where T : Object { var p = so.FindProperty(f); p.arraySize = v.Length; for (int i = 0; i < v.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = v[i]; }
            Arr("shards", shards); Arr("baseGraphics", bases); Arr("iconGraphics", icons);
            so.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(ShatterPrefab) != null;
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, ShatterPrefab);
            Object.DestroyImmediate(root.gameObject);
            if (!existed) log.Add("Prefab " + ShatterPrefab + " (" + MaxShards + " pooled shards)");
        }

        /// <summary>
        /// Screen_Gameplay/ComboVfxArea (+ ComboAnchor): the gameplay VFX area from just under the tray to just above the booster bar,
        /// stretched with fixed offsets (the tray is pinned to the top, the booster bar to the bottom, so the area follows every aspect
        /// ratio). The anchor sits under the combo text, pinned to the area's top. Idempotent.
        /// </summary>
        public static ComboPresentationArea EnsureComboArea(RectTransform screen, RectTransform tray, RectTransform boosterBar, RectTransform comboText, List<string> log)
        {
            const float margin = 8f, anchorBelowTop = 150f;
            var t = screen.Find("ComboVfxArea") as RectTransform;
            if (t == null) { t = B.Child("ComboVfxArea", screen); log.Add("ComboVfxArea created"); }
            t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.pivot = new Vector2(0.5f, 0.5f);
            var w = new Vector3[4];
            float LocalY(RectTransform r, int corner) { r.GetWorldCorners(w); return screen.InverseTransformPoint(w[corner]).y; }
            var sr = screen.rect;
            float top = LocalY(tray, 0) - margin, bottom = LocalY(boosterBar, 1) + margin;
            t.offsetMin = new Vector2(0f, bottom - sr.yMin);
            t.offsetMax = new Vector2(0f, top - sr.yMax);
            t.SetSiblingIndex(0); // drawing nothing itself; keeps it out of the way of the UI order
            var area = t.GetComponent<ComboPresentationArea>();
            if (area == null) area = t.gameObject.AddComponent<ComboPresentationArea>();
            var a = t.Find("ComboAnchor") as RectTransform;
            if (a == null) a = B.Child("ComboAnchor", t);
            a.anchorMin = a.anchorMax = new Vector2(0.5f, 1f); a.pivot = new Vector2(0.5f, 0.5f); a.sizeDelta = Vector2.zero;
            // centred in the gap between the tray and the board (the combo text sits over its upper half)
            a.anchoredPosition = new Vector2(0f, -anchorBelowTop);
            var so = new SerializedObject(area);
            so.FindProperty("anchor").objectReferenceValue = a;
            so.FindProperty("feather").floatValue = 70f;
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add($"ComboVfxArea y {bottom:0}..{top:0}, anchor {anchorBelowTop:0} below its top (screen-local)");
            return area;
        }

        /// <summary>Adds pooled shards to the existing PF_TileShatter in place (keeps its GUID and every serialized reference).</summary>
        public static void GrowShatterPrefab(List<string> log)
        {
            var root = PrefabUtility.LoadPrefabContents(ShatterPrefab);
            try
            {
                var fx = root.GetComponent<TileShatterEffect>();
                var so = new SerializedObject(fx);
                var sp = so.FindProperty("shards"); var bp = so.FindProperty("baseGraphics"); var ip = so.FindProperty("iconGraphics");
                int have = sp.arraySize;
                if (have >= MaxShards) return;
                for (int i = have; i < MaxShards; i++)
                {
                    var s = B.Child("Shard_" + i.ToString("00"), root.transform);
                    s.sizeDelta = Vector2.zero;
                    var b = s.gameObject.AddComponent<TileFragmentGraphic>(); b.raycastTarget = false;
                    var ic = B.Child("Icon", s); ic.sizeDelta = Vector2.zero;
                    var g = ic.gameObject.AddComponent<TileFragmentGraphic>(); g.raycastTarget = false;
                    ic.gameObject.SetActive(false); s.gameObject.SetActive(false);
                    sp.arraySize = bp.arraySize = ip.arraySize = i + 1;
                    sp.GetArrayElementAtIndex(i).objectReferenceValue = s;
                    bp.GetArrayElementAtIndex(i).objectReferenceValue = b;
                    ip.GetArrayElementAtIndex(i).objectReferenceValue = g;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, ShatterPrefab);
                log.Add("PF_TileShatter: " + have + " → " + MaxShards + " pooled shards");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ================================================================== Magic Combo profile
        private static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        private static Material ComboMaterial(string tier, Color outline)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>(PotionPalsTypography.MaterialPath("Baloo2_ExtraBold_Combo"));
            if (src == null) return null;
            var path = PotionPalsTypography.MaterialPath("Baloo2_ExtraBold_Combo" + tier);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src) { name = Path.GetFileNameWithoutExtension(path) }; AssetDatabase.CreateAsset(m, path); }
            else m.CopyPropertiesFromMaterial(src);
            m.SetColor(ShaderUtilities.ID_OutlineColor, outline);
            m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.28f);
            var u = outline * 0.6f; u.a = 0.75f;
            m.SetColor("_UnderlayColor", u);
            ShaderUtilities.UpdateShaderRatios(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static void EnsureComboProfile(List<string> log)
        {
            var p = AssetDatabase.LoadAssetAtPath<ComboProfile>(ComboPath);
            bool created = p == null;
            if (created) { p = ScriptableObject.CreateInstance<ComboProfile>(); AssetDatabase.CreateAsset(p, ComboPath); }
            const ComboLayers Nice = ComboLayers.Glow | ComboLayers.Sparkles | ComboLayers.InnerRune | ComboLayers.RisingSparks | ComboLayers.Shockwave;
            const ComboLayers Great = Nice | ComboLayers.OuterRune;
            const ComboLayers Amazing = Great | ComboLayers.Shockwave2 | ComboLayers.Orb | ComboLayers.StarBurst | ComboLayers.Rays;
            const ComboLayers Magical = Amazing | ComboLayers.Symbols | ComboLayers.OrbitStars | ComboLayers.Swirl | ComboLayers.Dust;
            p.tiers = new[]
            {
                // plain match: light shatter + a small sparkle burst in the tray (no circle), 0.25 s
                new ComboProfile.Tier { label = "", face = Color.white, outline = Hex("#321C49"), vfxColor = Hex("#FFD56E"), shatterPower = 1f, shatterPieces = 6,
                                        burstScale = 1f, sparkles = 5, spellScale = 0f, layers = ComboLayers.Glow | ComboLayers.Sparkles, duration = 0.25f, glowAlpha = 0.16f,
                                        sfx = Sfx.MatchSparkle, playSfx = false, textPunch = 1.1f },
                // NICE!: small inner circle, a light shockwave, sparks drifting up, 0.4 s
                new ComboProfile.Tier { label = "NICE!", face = Hex("#91EF9D"), outline = Hex("#286C43"), textMaterial = ComboMaterial("Nice", Hex("#286C43")),
                                        vfxColor = Hex("#91EF9D"), shatterPower = 1.08f, shatterPieces = 8, burstScale = 1f, sparkles = 8, shockwave = true,
                                        spellScale = 0.7f, layers = Nice, duration = 0.4f, glowAlpha = 0.2f, sfx = Sfx.ComboNice, pitch = 0.04f, textPunch = 1.12f },
                // GREAT!: dual rune circles turning against each other + shockwave, blue accents on the purple theme, 0.5 s
                new ComboProfile.Tier { label = "GREAT!", face = Hex("#8FE7FF"), outline = Hex("#245993"), textMaterial = ComboMaterial("Great", Hex("#245993")),
                                        vfxColor = Hex("#8FE7FF"), shatterPower = 1.16f, shatterPieces = 10, burstScale = 1.1f, sparkles = 12, shockwave = true,
                                        spellScale = 0.9f, layers = Great, duration = 0.5f, glowAlpha = 0.24f, sfx = Sfx.ComboGreat, pitch = 0.08f, textPunch = 1.15f },
                // AMAZING!: + energy orb, star burst, soft rays, double shockwave, 0.65 s
                new ComboProfile.Tier { label = "AMAZING!", face = Hex("#DEA8FF"), outline = Hex("#7132A3"), textMaterial = ComboMaterial("Amazing", Hex("#7132A3")),
                                        vfxColor = Hex("#DEA8FF"), shatterPower = 1.25f, shatterPieces = 12, burstScale = 1.3f, sparkles = 18, shockwave = true, extraTrails = true,
                                        mascotExcited = true, spellScale = 1.1f, layers = Amazing, duration = 0.65f, glowAlpha = 0.28f,
                                        sfx = Sfx.ComboAmazing, pitch = 0.12f, textPunch = 1.18f },
                // MAGICAL!: premium seal — symbols, orbiting stars, purple swirl, magic dust + a soft golden light pillar, 0.85 s
                new ComboProfile.Tier { label = "MAGICAL!", face = Hex("#FFE078"), outline = Hex("#A45D2C"), textMaterial = ComboMaterial("Magical", Hex("#A45D2C")),
                                        vfxColor = Hex("#FFE078"), shatterPower = 1.35f, shatterPieces = 15, burstScale = 1.5f, sparkles = 25, shockwave = true, extraTrails = true,
                                        confetti = false, mascotExcited = true, spellScale = 1.3f, layers = Magical, duration = 0.85f, glowAlpha = 0.3f, lightPillar = true,
                                        sfx = Sfx.ComboMagical, pitch = 0.16f, textPunch = 1.22f },
            };
            // one shared spell, recoloured per chapter. Phases 2–5 are not released yet (fromLevel 0): set their first level to enable.
            p.themes = new[]
            {
                new ComboProfile.PhaseTheme { name = "Phase 1 – Magical Workshop", fromLevel = 1, primary = Hex("#B87BFF"), secondary = Hex("#FFD673"), highlight = Hex("#FFF4DC") },
                new ComboProfile.PhaseTheme { name = "Phase 2 – Enchanted Forest", fromLevel = 0, primary = Hex("#74E08A"), secondary = Hex("#FFD673"), highlight = Hex("#F1FFE6") },
                new ComboProfile.PhaseTheme { name = "Phase 3 – Frozen Kingdom", fromLevel = 0, primary = Hex("#8FD8FF"), secondary = Hex("#DCE6F2"), highlight = Hex("#F2FAFF") },
                new ComboProfile.PhaseTheme { name = "Phase 4 – Ember Valley", fromLevel = 0, primary = Hex("#FF7A45"), secondary = Hex("#FFC94D"), highlight = Hex("#FFF0D6") },
                new ComboProfile.PhaseTheme { name = "Phase 5 – Celestial Realm", fromLevel = 0, primary = Hex("#B07BFF"), secondary = Hex("#FFE08A"), highlight = Hex("#FFD3EC") },
            };
            EditorUtility.SetDirty(p);
            if (created) log.Add("Combo profile " + ComboPath + " (x1 basic, NICE!, GREAT!, AMAZING!, MAGICAL!)");
        }

        // ================================================================== FTUE teaching boards
        private static void EnsureTutorialBoards(List<string> log)
        {
            var types = PotionPalsArtPipeline.LoadTileDefinitions();
            if (types.Length != 8) { log.Add("Expected 8 TileDefinitions"); return; }
            int Type(string id) => System.Array.FindIndex(types, t => t.id == id);
            int mushroom = Type("magic_mushroom"), leaf = Type("magic_leaf"), crystal = Type("frost_crystal");

            // Tutorial 1 – exactly three identical ingredients, big, far apart (≈ 15 % / 50 % / 85 % of the board width)
            var t1 = new[]
            {
                new LevelDefinition.Placement { type = mushroom, position = new Vector2(0f, 0f), layer = 0 },
                new LevelDefinition.Placement { type = mushroom, position = new Vector2(1.9f, 0f), layer = 0 },
                new LevelDefinition.Placement { type = mushroom, position = new Vector2(3.8f, 0f), layer = 0 },
            };
            // Tutorial 2 – three tight stacked clusters: two lower tiles (leaf upper-left, crystal lower-right) under one mushroom.
            // Offsets (±0.35, ±0.5): the leaf and the crystal just touch (no same-layer overlap), so the leaf shows whole once the
            // mushroom is gone, while the mushroom covers both; clusters 1.75 apart never touch each other (|dx| = 1.05
            // between neighbours), so the row fits at ~205 px with ≈ 40 px side margins.
            var t2 = new List<LevelDefinition.Placement>();
            for (int k = 0; k < 3; k++)
            {
                float c = k * 1.75f;
                t2.Add(new LevelDefinition.Placement { type = leaf, position = new Vector2(c - 0.35f, 0.5f), layer = 0 });
                t2.Add(new LevelDefinition.Placement { type = crystal, position = new Vector2(c + 0.35f, -0.5f), layer = 0 });
            }
            for (int k = 0; k < 3; k++) t2.Add(new LevelDefinition.Placement { type = mushroom, position = new Vector2(k * 1.75f, 0f), layer = 1 });
            Board(Tutorial01, 1, types, t1, 220f, log);
            Board(Tutorial02, 2, types, t2.ToArray(), 205f, log);
        }

        private static void Board(string path, int number, TileDefinition[] types, LevelDefinition.Placement[] placements, float maxTile, List<string> log)
        {
            var l = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
            bool created = l == null;
            if (created) { l = ScriptableObject.CreateInstance<LevelDefinition>(); AssetDatabase.CreateAsset(l, path); }
            l.levelNumber = number; l.seed = 0; l.tileTypes = types; l.placements = placements; l.trayCapacity = 7; l.matchSize = 3; l.maxTileSize = maxTile;
            EditorUtility.SetDirty(l);
            var res = BoardSolver.Solve(l.ToLayout());
            if (created) log.Add($"Tutorial board {path}: {placements.Length} tiles, {placements.Select(p => p.layer).Distinct().Count()} layer(s), solver {res}");
        }
    }
}

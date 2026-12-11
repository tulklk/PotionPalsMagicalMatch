using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.Tutorial;
using PotionPals.UI;
using PotionPals.VFX;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Expansion Phase 2 assembly (idempotent): Additional-Asset imports + SA_FTUE atlas, tutorial-friendly Level 1 +
    /// campaign levels 2–5, TutorialDefinitions, PF_BoosterButton / PF_TutorialOverlay / PF_RewardProgress, gameplay
    /// layout (tray up, booster bar, combo text, slot warnings), Victory + Apprentice Chest screens and the FTUE / Tutorial
    /// controllers. Every run rebuilds only the objects it owns.
    /// </summary>
    public static class PotionPalsFtueBuilder
    {
        public const string AA = "Assets/ThirdParty/PotionPals_Additional_Assets/PotionPals_Additional_Assets/";
        public const string IconUndo = AA + "Booster/Icon_Undo.png", IconShuffle = AA + "Booster/Icon_Shuffle.png", IconMagic = AA + "Booster/Icon_MagicMatch.png";
        public const string BoosterBase = AA + "Booster/Booster_Button_Base.png", IconLock = AA + "Booster/Icon_Lock.png";
        public const string BadgeCount = AA + "Booster/Badge_Count.png", UnlockTag = AA + "Booster/Unlock_Level_Tag.png";
        public const string Hand = AA + "Tutorial/Tutorial_Hand.png", Bubble = AA + "Tutorial/Tutorial_SpeechBubble.png";
        public const string Spotlight = AA + "Tutorial/Tutorial_Spotlight.png", CatPointing = AA + "Tutorial/Wizard_Cat_Pointing.png";
        public const string Ribbon = AA + "Victory_Rewards/Victory_Ribbon.png", CatCelebration = AA + "Victory_Rewards/Wizard_Cat_Celebration.png";
        public const string Branch = AA + "Victory_Rewards/Golden_Magic_Branch.png", ChestClosed = AA + "Victory_Rewards/Chest_Closed.png";
        public const string ChestOpen = AA + "Victory_Rewards/Chest_Open.png", SlotEmpty = AA + "Victory_Rewards/Reward_Progress_Slot_Empty.png";
        public const string SlotFill = AA + "Victory_Rewards/Reward_Progress_Slot_Fill.png", Badge = AA + "Victory_Rewards/Apprentice_Badge.png";

        /// <summary>Booster_Button_Base is intentionally not packed: the three booster icons already contain the round frame.</summary>
        public static readonly string[] Used =
        {
            IconUndo, IconShuffle, IconMagic, IconLock, BadgeCount, UnlockTag, Hand, Bubble, Spotlight, CatPointing,
            Ribbon, CatCelebration, Branch, ChestClosed, ChestOpen, SlotEmpty, SlotFill, Badge,
        };

        public const string AtlasPath = PotionPalsArtPipeline.AtlasFolder + "/SA_FTUE.spriteatlasv2";
        public const string TutorialFolder = PotionPalsPaths.Root + "/Data/Tutorials";
        public static string TutorialPath(int n) => TutorialFolder + "/TUT_Level" + n.ToString("00") + ".asset";
        public const string PFBooster = B.UIPrefabs + "/PF_BoosterButton.prefab";
        public const string PFOverlay = B.UIPrefabs + "/PF_TutorialOverlay.prefab";
        public const string PFReward = B.UIPrefabs + "/PF_RewardProgress.prefab";
        public const string PotionReward = PA.Tile + "Tile_Icon_ManaPotion.png";

        private static UITheme T;
        private static Material s_Glow, s_GlowHdr;

        [MenuItem("Tools/Potion Pals/FTUE/Build FTUE (imports, levels, tutorials, prefabs, scene)", priority = 6)]
        public static void BuildMenu() => Debug.Log("[PotionPals] FTUE: " + string.Join("\n", BuildAll()));

        [MenuItem("Tools/Potion Pals/FTUE/Rebuild Tutorial Definitions (overwrite)", priority = 7)]
        public static void RebuildTutorialsMenu() { var log = new List<string>(); EnsureTutorials(log, true); AssetDatabase.SaveAssets(); Debug.Log("[PotionPals] " + string.Join("\n", log)); }

        public static List<string> BuildAll()
        {
            var log = new List<string>();
            var active = EditorSceneManager.GetActiveScene();
            if (active.path != PotionPalsPaths.MainScene)
            {
                if (active.isDirty) { log.Add("Save the open scene first."); return log; }
                EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            }
            T = PotionPalsArtPipeline.CreateTheme();
            s_Glow = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            s_GlowHdr = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlowHDR);

            ConfigureImports(log);
            EnsureAtlas(log);
            var l1 = AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsLevelTool.LevelPath);
            if (!PotionPalsLevelTool.IsTutorialFriendly(l1)) log.Add(PotionPalsLevelTool.EnsureLevel(true));
            log.AddRange(PotionPalsCampaignLevels.EnsureAll(false));
            log.AddRange(PotionPalsGameFeelBuilder.BuildAssets()); // shatter / combo / teaching boards before the tutorials reference them
            EnsureTutorials(log, false);
            BuildBoosterPrefab(log);
            BuildOverlayPrefab(log);
            BuildRewardPrefab(log);
            BuildScene(log);
            AssetDatabase.SaveAssets();
            // redesigned Settings + Home polish (replaces the legacy popup; also re-applies the typography styles at its end)
            log.AddRange(PotionPalsSettingsBuilder.BuildAll());
            return log;
        }

        // ================================================================== imports + atlas
        private static void ConfigureImports(List<string> log)
        {
            PotionPalsProductionArt.s_Log.Clear();
            foreach (var p in Used)
            {
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) { log.Add("Missing " + p); continue; }
                imp.GetSourceTextureWidthAndHeight(out int w, out int h);
                PotionPalsProductionArt.Configure(p, PotionPalsProductionArt.Kind.Atlased, Mathf.NextPowerOfTwo(Mathf.Max(w, h)));
            }
            log.AddRange(PotionPalsProductionArt.s_Log);
        }

        private static void EnsureAtlas(List<string> log)
        {
            var sprites = Used.Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).Cast<Object>().ToArray();
            if (!File.Exists(Path.GetFullPath(AtlasPath)))
            {
                var asset = new SpriteAtlasAsset();
                asset.Add(sprites);
                SpriteAtlasAsset.Save(asset, AtlasPath);
                AssetDatabase.ImportAsset(AtlasPath);
                var imp = (SpriteAtlasImporter)AssetImporter.GetAtPath(AtlasPath);
                imp.includeInBuild = true;
                imp.packingSettings = new SpriteAtlasPackingSettings { blockOffset = 1, padding = 4, enableRotation = false, enableTightPacking = false, enableAlphaDilation = true };
                imp.textureSettings = new SpriteAtlasTextureSettings { filterMode = FilterMode.Bilinear, generateMipMaps = false, readable = false, sRGB = true, anisoLevel = 1 };
                var ps = imp.GetPlatformSettings("Android");
                ps.overridden = true; ps.format = TextureImporterFormat.ASTC_5x5; ps.maxTextureSize = 2048;
                ps.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SetPlatformSettings(ps);
                imp.SaveAndReimport();
                log.Add("Atlas SA_FTUE created (" + sprites.Length + " sprites, Android ASTC 5×5)");
                return;
            }
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AtlasPath);
            var have = atlas.GetPackables().ToList();
            var add = sprites.Where(s => !have.Contains(s)).ToArray();
            if (add.Length == 0) return;
            var a = SpriteAtlasAsset.Load(AtlasPath);
            a.Add(add);
            SpriteAtlasAsset.Save(a, AtlasPath);
            AssetDatabase.ImportAsset(AtlasPath);
            log.Add("Atlas SA_FTUE: +" + add.Length);
        }

        // ================================================================== tutorial data
        private static TutorialStepDefinition Step(string id, string text, TutorialTargetKind kind = TutorialTargetKind.None, int[] tiles = null,
            BoosterType booster = BoosterType.None, TutorialAction allowed = TutorialAction.None, TutorialCompletion done = TutorialCompletion.TapToContinue,
            SpotlightMode spot = SpotlightMode.Spotlight, bool hand = true, TutorialExpression expr = TutorialExpression.Pointing, bool restrict = true,
            TutorialTrigger trigger = TutorialTrigger.Immediate, int triggerValue = 0, bool unlock = false, bool parallel = false, int doneValue = 0, bool anyPick = false)
            => new TutorialStepDefinition
            {
                stepId = id, dialogue = text, targetKind = kind, targetTileIds = tiles ?? new int[0], targetBooster = booster, allowedActions = allowed,
                completion = done, spotlight = spot, showHand = hand, expression = expr, restrictInput = restrict, trigger = trigger, triggerValue = triggerValue,
                unlockPresentation = unlock, parallel = parallel, completionValue = doneValue, completeOnAnyPick = anyPick,
            };

        public static void EnsureTutorials(List<string> log, bool overwrite)
        {
            PotionPalsArtPipeline.EnsureFolder(TutorialFolder);
            var defs = new (int n, string title, BoosterType unlock, string subtitle, TutorialStepDefinition[] steps)[]
            {
                (1, "Your First Spell", BoosterType.None, "Your first spell is complete!", new[]
                {
                    // LD_Tutorial01: exactly three identical ingredients; any of them may be tapped, the hand glides to the next one
                    Step("first_match", "Tap three matching ingredients!", TutorialTargetKind.Tiles, new[] { 0, 1, 2 },
                         allowed: TutorialAction.TargetTiles, done: TutorialCompletion.MatchResolved),
                }),
                (2, "Uncover the Magic", BoosterType.Undo, "You're becoming a wonderful wizard!", new[]
                {
                    // LD_Tutorial02: ids 6–8 are the three mushrooms on the top layer, each covering a leaf + a crystal
                    Step("uncover", "Match the top tiles to uncover hidden ingredients!", TutorialTargetKind.Tiles, new[] { 6, 7, 8 },
                         allowed: TutorialAction.TargetTiles, done: TutorialCompletion.MatchResolved),
                    Step("undo_unlocked", "Time Rewind unlocked! It sends your last ingredient back.", TutorialTargetKind.Booster, booster: BoosterType.Undo,
                         hand: false, expr: TutorialExpression.Happy, unlock: true, spot: SpotlightMode.DimAll), // not usable yet: stays dimmed
                    Step("pick_any", "Pick any ingredient – then we'll turn back time!", TutorialTargetKind.Board, hand: false,
                         allowed: TutorialAction.AnyTile, done: TutorialCompletion.TileArrivedInTray),
                    Step("guided_undo", "Made a mistake? Turn back time!", TutorialTargetKind.Booster, booster: BoosterType.Undo,
                         allowed: TutorialAction.Undo, done: TutorialCompletion.BoosterUsed),
                    Step("free_play", "Now uncover the rest on your own!", spot: SpotlightMode.None, hand: false,
                         expr: TutorialExpression.Happy, restrict: false, anyPick: true),
                }),
                (3, "Magic Shuffle", BoosterType.Shuffle, "Amazing work, potion apprentice!", new[]
                {
                    Step("tray_capacity", "Be careful! Your tray only holds seven ingredients.", TutorialTargetKind.Tray, hand: false, expr: TutorialExpression.Worried),
                    Step("guided_shuffle", "Need a little help? Try a magical shuffle!", TutorialTargetKind.Booster, booster: BoosterType.Shuffle,
                         allowed: TutorialAction.Shuffle, done: TutorialCompletion.BoosterUsed, unlock: true, trigger: TutorialTrigger.AfterPicks, triggerValue: 4),
                    // everything dims except the narrator, its bubble and "Tap to continue" (tap to carry on)
                    Step("free_play", "A fresh board! Keep the tray tidy and brew on.", spot: SpotlightMode.DimAll, hand: false, expr: TutorialExpression.Happy,
                         anyPick: true),
                    // contextual: tray 5/7 after resolution → tray spotlight (soft, non-blocking) + worried narrator next to the tray
                    Step("tray_warning", "Careful! Don't fill your tray!", TutorialTargetKind.Tray, hand: false, expr: TutorialExpression.Worried, restrict: false,
                         trigger: TutorialTrigger.TrayCountAtLeast, triggerValue: 5, parallel: true, done: TutorialCompletion.TrayCountBelow, doneValue: 5),
                }),
                (4, "Master the Magic", BoosterType.MagicMatch, "You're ready for a magical adventure!", new[]
                {
                    // introduction only: the wand stays dimmed with the rest of the screen until the guided step lights it up
                    Step("magic_unlocked", "Your magic wand can help you complete a match!", TutorialTargetKind.Booster, booster: BoosterType.MagicMatch,
                         hand: false, expr: TutorialExpression.Happy, unlock: true, spot: SpotlightMode.DimAll),
                    Step("guided_magic", "Tap the wand to brew a match instantly!", TutorialTargetKind.Booster, booster: BoosterType.MagicMatch,
                         allowed: TutorialAction.MagicMatch, done: TutorialCompletion.BoosterUsed),
                    Step("combo", "Match sets back to back for a Magic Combo!", spot: SpotlightMode.DimAll, // soft dim: only the narrator stays lit hand: false, expr: TutorialExpression.Celebrate,
                         restrict: false, anyPick: true),
                }),
            };
            foreach (var (n, title, unlock, subtitle, steps) in defs)
            {
                var path = TutorialPath(n);
                var def = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(path);
                if (def != null && !overwrite && def.version >= TutorialDefinition.CurrentVersion) continue; // older authoring versions are migrated
                if (def == null) { def = ScriptableObject.CreateInstance<TutorialDefinition>(); AssetDatabase.CreateAsset(def, path); }
                def.version = TutorialDefinition.CurrentVersion;
                def.level = n == 1 ? AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsGameFeelBuilder.Tutorial01)
                          : n == 2 ? AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsGameFeelBuilder.Tutorial02) : null;
                def.levelNumber = n; def.title = title; def.unlockBooster = unlock; def.victorySubtitle = subtitle; def.steps = steps;
                EditorUtility.SetDirty(def);
                log.Add("Tutorial definition " + path);
            }
        }

        /// <summary>Static checks used by the QA menu and EditMode tests. Empty list = valid.</summary>
        public static List<string> ValidateTutorials()
        {
            var errors = new List<string>();
            for (int n = 1; n <= 4; n++)
            {
                var def = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(TutorialPath(n));
                if (def == null) { errors.Add("Missing " + TutorialPath(n)); continue; }
                var level = def.level != null ? def.level : AssetDatabase.LoadAssetAtPath<LevelDefinition>(n == 1 ? PotionPalsLevelTool.LevelPath : PotionPalsCampaignLevels.LevelPath(n));
                if (level == null) { errors.Add("Missing level " + n); continue; }
                if (!BoardSolver.Solve(level.ToLayout()).IsSolved) errors.Add(def.name + ": board " + level.name + " not provably solvable");
                if (def.levelNumber != n) errors.Add(def.name + ": levelNumber " + def.levelNumber);
                var ids = new HashSet<string>();
                foreach (var s in def.steps)
                {
                    if (s == null) { errors.Add(def.name + ": null step"); continue; }
                    if (!ids.Add(s.stepId)) errors.Add(def.name + ": duplicate step id " + s.stepId);
                    if (!string.IsNullOrEmpty(s.nextStepId) && def.IndexOf(s.nextStepId) < 0) errors.Add(def.name + ": unknown next " + s.nextStepId);
                    if (s.targetKind == TutorialTargetKind.Tiles)
                    {
                        var session = new GameSession(level.ToLayout());
                        foreach (var id in s.targetTileIds) if (id < 0 || id >= level.placements.Length) errors.Add(def.name + "/" + s.stepId + ": tile " + id + " out of range");
                    }
                    if (s.targetKind == TutorialTargetKind.Booster && s.targetBooster == BoosterType.None) errors.Add(def.name + "/" + s.stepId + ": booster target missing");
                    if (s.restrictInput && s.completion != TutorialCompletion.TapToContinue && s.allowedActions == TutorialAction.None)
                        errors.Add(def.name + "/" + s.stepId + ": blocking step allows no action (softlock)");
                    if (s.completion == TutorialCompletion.BoosterUsed && (s.allowedActions & TutorialAction.AllBoosters) == 0 && s.restrictInput)
                        errors.Add(def.name + "/" + s.stepId + ": waits for a booster it does not allow");
                    if (string.IsNullOrWhiteSpace(s.dialogue)) errors.Add(def.name + "/" + s.stepId + ": empty dialogue");
                }
            }
            // Tutorial 1: exactly three identical, uncovered ingredients; Tutorial 2: 9 tiles, top layer = one selectable triple
            var t1 = AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsGameFeelBuilder.Tutorial01);
            if (t1 == null || t1.placements.Length != 3 || t1.placements.Select(p => p.type).Distinct().Count() != 1 || t1.placements.Any(p => p.layer != 0))
                errors.Add("Tutorial 1 board must be exactly three identical tiles");
            var t2 = AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsGameFeelBuilder.Tutorial02);
            if (t2 == null || t2.placements.Length != 9) errors.Add("Tutorial 2 board must have 9 tiles");
            else
            {
                var s2 = new GameSession(t2.ToLayout());
                if (s2.SelectableTiles().Count() != 3 || s2.SelectableTiles().Select(i => t2.placements[i].type).Distinct().Count() != 1)
                    errors.Add("Tutorial 2: the selectable top layer must be one ingredient triple");
            }
            var l4 = AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsCampaignLevels.LevelPath(4));
            if (l4 != null && BoosterLogic.PlanMagicMatch(new GameSession(l4.ToLayout())) == null) errors.Add("Level 4: no legal Magic Match at start");
            return errors;
        }

        // ================================================================== prefabs
        private static Image Deco(RectTransform parent, string name, string sprite, Vector2 anchor, Vector2 pos, Vector2 size, Color c, Material m = null, bool preserve = true)
        {
            var img = B.Img(B.Child(name, parent), B.Sp(sprite), c, preserve: preserve);
            B.Place(img.rectTransform, anchor, pos, size);
            if (m != null) img.material = m;
            return img;
        }

        private static void BuildBoosterPrefab(List<string> log)
        {
            var root = B.NewRect("PF_BoosterButton", null);
            root.sizeDelta = new Vector2(250, 250);
            var visual = B.Child("Visual", root); B.Stretch(visual);
            var highlight = Deco(visual, "Highlight", PA.Glow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 400), new Color(1f, 0.82f, 0.45f, 0f), s_GlowHdr, false);
            var icon = B.Img(B.Child("BoosterIcon", visual), B.Sp(IconUndo), Color.white, raycast: true, preserve: true); B.Stretch(icon.rectTransform);
            var disabled = B.Img(B.Child("DisabledOverlay", visual), B.Sp(IconUndo), new Color(0.12f, 0.06f, 0.2f, 0.45f), preserve: true); B.Stretch(disabled.rectTransform);
            disabled.enabled = false;
            var count = B.Child("CountBadge", visual); B.Place(count, new Vector2(0.86f, 0.86f), Vector2.zero, new Vector2(86, 86));
            B.Img(B.Child("Badge", count), B.Sp(BadgeCount), Color.white, preserve: true); B.Stretch((RectTransform)count.Find("Badge"));
            var countText = B.Text(B.Child("CountTMP", count), "2", T.titleFont, T.buttonLightMaterial, 38, T.creamIvory, FontStyles.Bold);
            B.Stretch(countText.rectTransform, 4, 6, 4, 4);
            // locked: small lock badge in the corner (where the count sits once unlocked); the function icon stays readable
            var lockBadge = B.Child("LockBadge", visual); B.Place(lockBadge, new Vector2(0.86f, 0.86f), Vector2.zero, new Vector2(80, 80));
            B.Img(B.Child("LockBg", lockBadge), B.Sp(BadgeCount), new Color(0.42f, 0.3f, 0.6f, 1f), preserve: true); B.Stretch((RectTransform)lockBadge.Find("LockBg"));
            B.Img(B.Child("LockIcon", lockBadge), B.Sp(IconLock), Color.white, preserve: true); B.Stretch((RectTransform)lockBadge.Find("LockIcon"), 15, 15, 15, 15);
            var tag = B.Child("UnlockLevelTag", visual); B.Place(tag, new Vector2(0.5f, 0f), new Vector2(0, -8), new Vector2(150, 50));
            // name under an unlocked booster ("Undo" / "Shuffle" / "Magic"), hidden while locked (the Lv. tag shows instead)
            var nameText = B.Text(B.Child("NameTMP", root), "Undo", T.titleFont, T.buttonLightMaterial, 40, T.creamIvory, FontStyles.Normal);
            B.Place(nameText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, -26), new Vector2(240, 60));
            nameText.raycastTarget = false;
            B.Img(B.Child("Tag", tag), B.Sp(UnlockTag), Color.white, preserve: true); B.Stretch((RectTransform)tag.Find("Tag"));
            var levelText = B.Text(B.Child("LevelTMP", tag), "Lv. 2", T.titleFont, T.buttonDarkMaterial, 28, T.darkText, FontStyles.Bold);
            B.Stretch(levelText.rectTransform, 8, 4, 8, 2);

            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = icon; button.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>();
            B.SetRef(fb, "body", visual);
            var view = root.gameObject.AddComponent<BoosterButtonView>();
            B.SetRef(view, "button", button); B.SetRef(view, "visual", visual); B.SetRef(view, "icon", icon); B.SetRef(view, "highlight", highlight);
            B.SetRef(view, "disabledOverlay", disabled); B.SetRef(view, "countBadge", count); B.SetRef(view, "countText", countText);
            B.SetRef(view, "lockBadge", lockBadge); B.SetRef(view, "unlockTag", tag); B.SetRef(view, "levelText", levelText);
            B.SetRef(view, "nameText", nameText);
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, PFBooster);
            Object.DestroyImmediate(root.gameObject);
            log.Add("Prefab " + PFBooster);
        }

        private static void BuildOverlayPrefab(List<string> log)
        {
            var root = B.NewRect("PF_TutorialOverlay", null);
            root.sizeDelta = new Vector2(1080, 1920);
            // the shield (dim + highlight) fades on its own: narrator tips and the hand stay visible without a dim
            var shield = B.Child("ShieldRoot", root); B.Stretch(shield);
            var group = shield.gameObject.AddComponent<CanvasGroup>();
            var dimRt = B.Child("DimOverlay", shield); B.Stretch(dimRt);
            var dim = dimRt.gameObject.AddComponent<SpotlightDimGraphic>();
            dim.color = new Color(0.05f, 0.02f, 0.11f, 0.82f); dim.raycastTarget = true;

            var hl = B.Child("TargetHighlightRoot", shield); B.Place(hl, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 200));
            var spot = Deco(hl, "Spotlight", Spotlight, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300, 300), new Color(1f, 0.86f, 0.55f, 0.6f), s_Glow, false);
            var ring = Deco(hl, "HighlightRing", PA.Ring, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(230, 230), new Color(1f, 0.85f, 0.45f, 0.8f), s_GlowHdr, false);
            ring.type = Image.Type.Simple;

            var handRoot = B.Child("TutorialHandRoot", root); B.Place(handRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
            var handGroup = handRoot.gameObject.AddComponent<CanvasGroup>(); handGroup.blocksRaycasts = false; handGroup.interactable = false;
            // guided targets are lifted to UIEffects 31–37 (just above the dim, which lives in the overlay canvas at 30): the hand
            // and the narrator get their own canvases above that so they always draw over the lifted button / tile
            B.SetCanvasSorting(handRoot.gameObject.AddComponent<Canvas>(), "UIEffects", 40);
            var ripple = Deco(handRoot, "TapRipple", PA.Ring, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(170, 170), new Color(1f, 0.95f, 0.8f, 0f), s_GlowHdr, false);
            var handImg = B.Img(B.Child("HandSprite", handRoot), B.Sp(Hand), Color.white, preserve: true);
            handImg.rectTransform.pivot = new Vector2(0.27f, 0.8f); // fingertip of Tutorial_Hand
            B.Place(handImg.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 200));
            var handAnim = handRoot.gameObject.AddComponent<TutorialHandAnimator>();
            B.SetRef(handAnim, "root", handRoot); B.SetRef(handAnim, "hand", handImg.rectTransform); B.SetRef(handAnim, "group", handGroup);
            B.SetRef(handAnim, "ripple", ripple.rectTransform); B.SetRef(handAnim, "rippleImage", ripple);
            // tile targets get an outline in the tile's exact shape (Tools/TileArt/make_tile_outline.js; falls back to Tile_Highlight)
            var tileOutline = AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsPaths.Root + "/Art/Tiles/T_TileOutline_Glow.png");
            B.SetRef(handAnim, "tileRippleSprite", tileOutline != null ? tileOutline : B.Sp(PA.TileHighlight));

            var dlg = B.Child("DialogueRoot", root); B.Place(dlg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1040, 360));
            var dlgGroup = dlg.gameObject.AddComponent<CanvasGroup>();
            B.SetCanvasSorting(dlg.gameObject.AddComponent<Canvas>(), "UIEffects", 39);
            dlg.gameObject.AddComponent<GraphicRaycaster>(); // bubble tap-to-continue
            var mascot = Deco(dlg, "Mascot", CatPointing, new Vector2(0.5f, 0.5f), new Vector2(-268, -30), new Vector2(414, 276), Color.white); // +15 %
            var bubbleImg = B.Img(B.Child("SpeechBubble", dlg), B.Sp(Bubble), Color.white, raycast: true, preserve: true);
            B.Place(bubbleImg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(185, 0), new Vector2(680, 330)); // wider bubble
            var bubbleBtn = bubbleImg.gameObject.AddComponent<Button>(); bubbleBtn.transition = Selectable.Transition.None;
            var text = B.Text(B.Child("DialogueTMP", bubbleImg.rectTransform), "Tap an ingredient to collect it!", T.bodyFont, null, 42, T.darkText, FontStyles.Bold);
            B.Stretch(text.rectTransform, 116, 86, 116, 50); // inside the cream area (rounded rim + tail excluded)
            text.textWrappingMode = TextWrappingModes.Normal; text.enableAutoSizing = true; text.fontSizeMin = 26; text.fontSizeMax = 40;
            // "Tap to continue": cream Baloo text under the bubble, breathing once revealed (the pill only carries its position and
            // breathing; its plate is not drawn: TutorialDialogueView.showContinuePlate = false)
            var pill = B.Img(B.Child("ContinuePill", bubbleImg.rectTransform), AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TraySlotPath), Color.white);
            pill.type = Image.Type.Sliced; pill.pixelsPerUnitMultiplier = 1.6f; pill.raycastTarget = false;
            B.Place(pill.rectTransform, new Vector2(0.62f, 0f), new Vector2(0, -18), new Vector2(330, 62));
            var hint = B.Text(B.Child("ContinueHint", pill.rectTransform), "Tap to continue", T.titleFont, null, 34, T.creamIvory, FontStyles.Normal);
            B.Stretch(hint.rectTransform, 18, 6, 18, 6);
            var dialogue = dlg.gameObject.AddComponent<TutorialDialogueView>();
            B.SetRef(dialogue, "group", dlgGroup); B.SetRef(dialogue, "root", dlg); B.SetRef(dialogue, "mascot", mascot);
            B.SetRef(dialogue, "pointing", B.Sp(CatPointing)); B.SetRef(dialogue, "happy", B.Sp(PA.CatHappy));
            B.SetRef(dialogue, "worried", B.Sp(PA.CatWorried)); B.SetRef(dialogue, "celebrate", B.Sp(CatCelebration));
            B.SetRef(dialogue, "bubble", bubbleImg.rectTransform); B.SetRef(dialogue, "text", text); B.SetRef(dialogue, "continueHint", hint);
            B.SetRef(dialogue, "continuePill", pill);
            B.SetRef(dialogue, "bubbleButton", bubbleBtn);

            var view = root.gameObject.AddComponent<TutorialOverlayView>();
            B.SetRef(view, "group", group); B.SetRef(view, "dim", dim); B.SetRef(view, "highlightRoot", hl);
            B.SetRef(view, "spotlight", spot); B.SetRef(view, "ring", ring);
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, PFOverlay);
            Object.DestroyImmediate(root.gameObject);
            log.Add("Prefab " + PFOverlay);
        }

        private static void BuildRewardPrefab(List<string> log)
        {
            var root = B.NewRect("PF_RewardProgress", null);
            root.sizeDelta = new Vector2(920, 230);
            var desc = B.Text(B.Child("ProgressDescriptionTMP", root), "3 more levels to your reward!", T.bodyFont, null, 50, T.creamIvory, FontStyles.Bold);
            // centred between the card's top edge (+115) and the segments' top (+4); 50 pt (manual override of BodyCream's 42).
            // Kept left of the chest (x 280..440): a long line ("Your Apprentice Chest is ready!") auto-sizes down instead of
            // running over it
            B.Place(desc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-70, 60), new Vector2(700, 72));
            desc.enableAutoSizing = true; desc.fontSizeMin = 32; desc.fontSizeMax = 50;
            var fills = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var seg = B.Img(B.Child("Segment_0" + (i + 1), root), B.Sp(SlotEmpty), Color.white, preserve: true);
                B.Place(seg.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-345 + i * 168, -40), new Vector2(176, 88));
                var fill = B.Img(B.Child("Fill", seg.rectTransform), B.Sp(SlotFill), Color.white, preserve: true);
                B.Stretch(fill.rectTransform);
                fill.rectTransform.pivot = new Vector2(0f, 0.5f);
                fill.rectTransform.anchoredPosition = Vector2.zero;
                fill.rectTransform.offsetMin = Vector2.zero; fill.rectTransform.offsetMax = Vector2.zero;
                fills[i] = fill;
            }
            var chestGlow = Deco(root, "ChestGlow", PA.Glow, new Vector2(0.5f, 0.5f), new Vector2(360, -30), new Vector2(260, 260), new Color(1f, 0.8f, 0.4f, 0.25f), s_Glow, false);
            var chest = Deco(root, "ChestIcon", ChestClosed, new Vector2(0.5f, 0.5f), new Vector2(360, -30), new Vector2(160, 160), Color.white);
            var view = root.gameObject.AddComponent<RewardProgressView>();
            var so = new SerializedObject(view);
            var fp = so.FindProperty("fills"); fp.arraySize = 4;
            for (int i = 0; i < 4; i++) fp.GetArrayElementAtIndex(i).objectReferenceValue = fills[i];
            so.FindProperty("chest").objectReferenceValue = chest.rectTransform;
            so.FindProperty("chestGlow").objectReferenceValue = chestGlow;
            so.FindProperty("description").objectReferenceValue = desc;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, PFReward);
            Object.DestroyImmediate(root.gameObject);
            log.Add("Prefab " + PFReward);
        }

        // ================================================================== scene
        private static void Kill(Transform parent, string name)
        {
            if (parent == null) return;
            var t = parent.Find(name);
            while (t != null) { Object.DestroyImmediate(t.gameObject); t = parent.Find(name); }
        }

        private static RectTransform FullScreenBackdrop(RectTransform parent, string sprite, float dimAlpha, bool raycast)
        {
            var bgRoot = B.Child("Background", parent); B.Stretch(bgRoot);
            var bg = B.Img(B.Child("Image", bgRoot), B.Sp(sprite), Color.white, raycast: raycast);
            bg.rectTransform.anchorMin = bg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = bg.sprite.rect.width / bg.sprite.rect.height;
            var dim = B.Img(B.Child("DimOverlay", parent), null, new Color(0.08f, 0.03f, 0.15f, dimAlpha)); B.Stretch(dim.rectTransform);
            return bgRoot;
        }

        private static void BuildScene(List<string> log)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var uiRoot = roots.First(g => g.name == "UIRoot").transform as RectTransform;
            var safe = uiRoot.Find("SafeArea") as RectTransform;
            var gameplay = safe.Find("Screen_Gameplay") as RectTransform;
            var popupLayer = uiRoot.Find("PopupLayer") as RectTransform;
            var systems = roots.First(g => g.name == "Systems");
            var audio = roots.First(g => g.name == "AudioRoot").GetComponent<AudioManager>();
            var flow = systems.GetComponent<GameFlowController>();
            var feedback = systems.GetComponent<GameFeedbackController>();
            var pool = systems.GetComponent<VfxPool>();
            GameObject Pf(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath(n));

            // ---------------- gameplay layout (game-feel phase): HUD 4–12 % → tray 13–21 % → large board → boosters 82–90 %
            Kill(gameplay, "Hint");
            T = PotionPalsArtPipeline.CreateTheme();
            var plate = gameplay.Find("LevelPlate") as RectTransform;
            B.Place(plate, new Vector2(0.5f, 1f), new Vector2(0, -84), new Vector2(430, 124)); // +20 %
            var settingsBtn = gameplay.Find("SettingsButton") as RectTransform;
            B.Place(settingsBtn, new Vector2(1f, 1f), new Vector2(-86, -84), new Vector2(132, 132)); // +10 %
            var progressBar = gameplay.Find("ProgressBar") as RectTransform;
            B.Place(progressBar, new Vector2(0.5f, 1f), new Vector2(80, -196), new Vector2(600, 62)); // +30 % thicker
            var progressLabel = gameplay.Find("ProgressLabel") as RectTransform;
            B.Place(progressLabel, new Vector2(0.5f, 1f), new Vector2(80, -196), new Vector2(600, 62));
            progressLabel.SetSiblingIndex(progressBar.GetSiblingIndex() + 1); // the counter reads on top of the bar
            // cauldron: compact HUD badge (receives the match energy), never in the board area
            var stage = gameplay.Find("CauldronArea") as RectTransform;
            B.Place(stage, new Vector2(0.5f, 1f), new Vector2(0, -140), new Vector2(1000, 180));
            var cauldronRt = stage.Find("Cauldron") as RectTransform;
            cauldronRt.anchorMin = cauldronRt.anchorMax = new Vector2(0.5f, 0.5f);
            cauldronRt.anchoredPosition = new Vector2(-428, 4); cauldronRt.localScale = Vector3.one * 0.7f; // the HUD badge: bigger, alone (polish V5)
            // gameplay mascot: docked in the HUD beside the cauldron (cat + brew), away from the booster bar
            var mascot = stage.Find("Mascot");
            if (mascot == null) mascot = gameplay.Find("Mascot");
            mascot.SetParent(gameplay, false);
            var mascotRt = (RectTransform)mascot;
            mascotRt.pivot = new Vector2(0.5f, 0.1f);
            B.Place(mascotRt, new Vector2(0.5f, 1f), new Vector2(-296, -214), new Vector2(136, 136)); // right of the cauldron, left of the plate / bar: no overlap
            var mascotGroup = mascot.GetComponent<CanvasGroup>();
            if (mascotGroup == null) mascotGroup = mascot.gameObject.AddComponent<CanvasGroup>();
            mascotGroup.blocksRaycasts = false; // fades out while the narrator speaks
            // polish V5: no permanent mini-cat in the HUD (too small, cluttered the cauldron). The single MascotView stays in the
            // scene for its mood logic; the Wizard Cat is shown by the tutorial narrator and the Victory / Defeat screens.
            mascot.gameObject.SetActive(false);

            // tray above the board: redrawn procedurally (T_TrayFrame / T_TraySlot, 9-slice) – deep-purple well, medium gold
            // rim, 7 large evenly spaced slots that the tray tiles fill snugly. Tray_Frame / Tray_Slot sprites are no longer used.
            var tray = gameplay.Find("Tray") as RectTransform;
            B.Place(tray, new Vector2(0.5f, 1f), new Vector2(0, -350), new Vector2(1048, 164)); // slim: slots centred with equal padding, tiles reach the top rim
            var frameSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TrayFramePath);
            var slotSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TraySlotPath);
            var panelImg = tray.Find("Panel").GetComponent<Image>();
            panelImg.sprite = frameSprite; panelImg.type = Image.Type.Sliced; panelImg.pixelsPerUnitMultiplier = 1f; panelImg.preserveAspect = false;
            panelImg.color = Color.white; B.Stretch(panelImg.rectTransform);
            for (int i = 0; i < 7; i++)
            {
                var slotRt = (RectTransform)tray.Find("Slot" + i);
                B.Place(slotRt, new Vector2(0.5f, 0.5f), new Vector2((i - 3) * 144, 0), new Vector2(136, 124)); // centred in the tray (TrayController re-applies the band)
                PrefabUtility.RecordPrefabInstancePropertyModifications(slotRt);
                Kill(slotRt, "InnerTint");
                var slotImg = slotRt.Find("Frame") != null ? slotRt.Find("Frame").GetComponent<Image>() : slotRt.GetComponentInChildren<Image>(true);
                if (slotImg != null)
                {
                    slotImg.sprite = slotSprite; slotImg.type = Image.Type.Sliced; slotImg.pixelsPerUnitMultiplier = 1f; slotImg.preserveAspect = false;
                    slotImg.color = Color.white; B.Stretch(slotImg.rectTransform);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(slotImg); // slots are PF_TraySlot instances
                    PrefabUtility.RecordPrefabInstancePropertyModifications(slotImg.rectTransform);
                }
                var slotView = slotRt.GetComponent<TraySlotView>();
                if (slotView != null)
                {
                    var svo = new SerializedObject(slotView); // SetFilled swaps sprites: both states use the new slot art
                    svo.FindProperty("emptySprite").objectReferenceValue = slotSprite;
                    svo.FindProperty("filledSprite").objectReferenceValue = slotSprite;
                    svo.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            var trayCtrl = tray.GetComponent<TrayController>();
            // raised tray pieces: slots centred in the 164 px tray (136×124, 9 px padding above / below). The tile face (0.855 × 0.852 of 166 px =
            // 142 × 141) covers its slot completely at the bottom and overlaps the tray's top rim by ~6 px (2 px between faces)
            var tcs = new SerializedObject(trayCtrl); tcs.FindProperty("trayTileSize").floatValue = 166f;
            tcs.FindProperty("slotCenterY").floatValue = 0f; tcs.FindProperty("slotHeight").floatValue = 124f;
            tcs.FindProperty("trayTileOffset").vector2Value = new Vector2(0f, 6f); tcs.ApplyModifiedPropertiesWithoutUndo();
            var warnGlow = tray.Find("WarningGlow") as RectTransform;
            if (warnGlow != null) warnGlow.sizeDelta = new Vector2(1400, 480);

            // board: stretches between the tray and the booster bar, so tall phones get a bigger board (tile size is rect-fitted)
            var board = gameplay.Find("Board") as RectTransform;
            board.anchorMin = new Vector2(0.5f, 0f); board.anchorMax = new Vector2(0.5f, 1f); board.pivot = new Vector2(0.5f, 0.5f);
            board.sizeDelta = new Vector2(1040, 0); board.offsetMin = new Vector2(-520, 384); board.offsetMax = new Vector2(520, -458);
            var shade = gameplay.Find("BoardShade") as RectTransform;
            shade.anchorMin = new Vector2(0.5f, 0f); shade.anchorMax = new Vector2(0.5f, 1f); shade.pivot = new Vector2(0.5f, 0.5f);
            shade.offsetMin = new Vector2(-780, 300); shade.offsetMax = new Vector2(780, -400);
            shade.GetComponent<Image>().color = new Color(0.07f, 0.03f, 0.13f, 0.72f); // calmer backdrop behind the board (tiles read first)
            // whole-screen tint so the gameplay background sits a little darker than Home (behind every gameplay element,
            // extended past the safe area so a notch band is tinted too; fades with the gameplay screen)
            Kill(gameplay, "BackgroundDim");
            var bgDim = B.Img(B.Child("BackgroundDim", gameplay), null, new Color(0.04f, 0.02f, 0.09f, 0.42f));
            bgDim.raycastTarget = false; B.Stretch(bgDim.rectTransform, -200, -400, -200, -400);
            bgDim.rectTransform.SetAsFirstSibling();

            // tray slot warning outlines (empty slots glow amber at 5/7, red at 6/7)
            var outlines = new List<Image>();
            for (int i = 0; i < 7; i++)
            {
                var slot = tray.Find("Slot" + i);
                Kill(slot, "WarningOutline");
                var o = B.Img(B.Child("WarningOutline", slot), B.Sp(PA.TileHighlight), new Color(1f, 0.72f, 0.3f, 0f));
                B.Place(o.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(164, 164));
                o.material = s_Glow; o.enabled = false;
                outlines.Add(o);
            }
            var warn = tray.GetComponent<TrayWarningView>();
            var wso = new SerializedObject(warn);
            wso.FindProperty("softColor").colorValue = new Color(1f, 0.55f, 0.5f, 1f);   // 5/7: soft red outline on the two free slots
            wso.FindProperty("strongColor").colorValue = new Color(1f, 0.28f, 0.25f, 1f); // 6/7: strong red pulse
            var op = wso.FindProperty("slotOutlines"); op.arraySize = outlines.Count;
            for (int i = 0; i < outlines.Count; i++) op.GetArrayElementAtIndex(i).objectReferenceValue = outlines[i];
            wso.ApplyModifiedPropertiesWithoutUndo();

            // booster bar
            Kill(gameplay, "BoosterBar");
            var bar = B.Child("BoosterBar", gameplay);
            B.Place(bar, new Vector2(0.5f, 0f), new Vector2(0, 230), new Vector2(1000, 300));
            // soft dark pool under the booster bar so the buttons read against the busy rug (never over the board)
            Kill(gameplay, "BoosterBackdrop");
            var bdrop = B.Img(B.Child("BoosterBackdrop", gameplay), B.Sp(PA.Glow), new Color(0.06f, 0.02f, 0.12f, 0.42f));
            bdrop.preserveAspect = false; bdrop.raycastTarget = false;
            B.Place(bdrop.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 186), new Vector2(1300, 380)); // stays below the board rect (y < 384)
            bdrop.rectTransform.SetSiblingIndex(bar.GetSiblingIndex());
            var buttons = new List<BoosterButtonView>();
            foreach (var (type, icon, x) in new[] { (BoosterType.Undo, IconUndo, -304f), (BoosterType.Shuffle, IconShuffle, 0f), (BoosterType.MagicMatch, IconMagic, 304f) })
            {
                var b = B.Instantiate(PFBooster, bar, "Booster_" + type);
                B.Place(b, new Vector2(0.5f, 0.5f), new Vector2(x, 20), new Vector2(250, 250)); // +20 % (208 → 250)
                var view = b.GetComponent<BoosterButtonView>();
                var so = new SerializedObject(view);
                so.FindProperty("type").enumValueIndex = (int)type + 1; // enum includes None = -1 at index 0
                so.ApplyModifiedPropertiesWithoutUndo();
                var sp = B.Sp(icon);
                b.Find("Visual/BoosterIcon").GetComponent<Image>().sprite = sp;
                b.Find("Visual/DisabledOverlay").GetComponent<Image>().sprite = sp;
                b.Find("Visual/UnlockLevelTag/LevelTMP").GetComponent<TextMeshProUGUI>().text = "Lv. " + BoosterLogic.UnlockLevel(type);
                var nameT = b.Find("NameTMP");
                if (nameT != null) nameT.GetComponent<TextMeshProUGUI>().text = type == BoosterType.Undo ? "Undo" : type == BoosterType.Shuffle ? "Shuffle" : "Magic";
                buttons.Add(view);
            }
            var barCtrl = bar.gameObject.AddComponent<BoosterBarController>();
            var bso = new SerializedObject(barCtrl);
            bso.FindProperty("flow").objectReferenceValue = flow;
            var bp = bso.FindProperty("buttons"); bp.arraySize = buttons.Count;
            for (int i = 0; i < buttons.Count; i++) bp.GetArrayElementAtIndex(i).objectReferenceValue = buttons[i];
            bso.FindProperty("audioManager").objectReferenceValue = audio;
            bso.FindProperty("pool").objectReferenceValue = pool;
            bso.FindProperty("unlockBurst").objectReferenceValue = Pf("VFX_MatchBurst").GetComponent<VfxEffect>();
            bso.ApplyModifiedPropertiesWithoutUndo();

            // PF_ComboFeedback: just below the tray (over the board edge for < 1 s, never over boosters / settings / narrator)
            Kill(stage, "ComboText");
            Kill(gameplay, "ComboText");
            var combo = B.Child("ComboText", gameplay);
            B.Place(combo, new Vector2(0.5f, 1f), new Vector2(0, -530), new Vector2(760, 150));
            combo.SetAsLastSibling();
            var comboGroup = combo.gameObject.AddComponent<CanvasGroup>(); comboGroup.alpha = 0f; comboGroup.blocksRaycasts = false; comboGroup.interactable = false;
            PotionPalsShopBuilder.LayoutGameplayHeader(gameplay); // header: Settings left, coin bar + Shop right; tray / board / combo moved up
            var comboCanvas = combo.gameObject.AddComponent<Canvas>(); // text above the combo burst VFX (UIEffects 39-43) so the tier word always reads
            B.SetCanvasSorting(comboCanvas, "UIEffects", 45);
            // the tray tile layer had the same silent reset (built under the inactive gameplay screen): restore its intended UIEffects 10
            var trayTiles = gameplay.Find("TrayTiles");
            B.SetCanvasSorting(trayTiles != null ? trayTiles.GetComponent<Canvas>() : null, "UIEffects", 10);
            var comboLabel = B.Text(B.Child("Label", combo), "GREAT!", T.titleFont, T.buttonLightMaterial, 92, T.goldenGlow, FontStyles.Normal);
            B.Place(comboLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -50), new Vector2(760, 100));
            var comboCount = B.Text(B.Child("ComboCount", combo), "COMBO ×3", T.titleFont, T.buttonLightMaterial, 36, T.creamIvory, FontStyles.Normal);
            B.Place(comboCount.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 24), new Vector2(500, 44));
            var comboView = combo.gameObject.AddComponent<ComboTextView>();
            B.SetRef(comboView, "label", comboLabel); B.SetRef(comboView, "countLabel", comboCount); B.SetRef(comboView, "group", comboGroup);
            B.SetRef(feedback, "comboText", comboView);

            // shatter: pooled tile fragments in the VFX layer (above board + tray, below popups)
            foreach (var c in systems.GetComponents<TileFragmentPool>()) Object.DestroyImmediate(c);
            var fragPool = systems.AddComponent<TileFragmentPool>();
            B.SetRef(fragPool, "prefab", AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsGameFeelBuilder.ShatterPrefab).GetComponent<TileShatterEffect>());
            B.SetRef(fragPool, "profile", AssetDatabase.LoadAssetAtPath<ShatterProfile>(PotionPalsGameFeelBuilder.ShatterPath));
            B.SetRef(fragPool, "container", uiRoot.Find("VFXLayer"));
            B.SetRef(feedback, "fragments", fragPool);
            B.SetRef(feedback, "comboProfile", AssetDatabase.LoadAssetAtPath<ComboProfile>(PotionPalsGameFeelBuilder.ComboPath));
            B.SetRef(feedback, "confetti", Pf("VFX_ResultConfetti").GetComponent<VfxEffect>());

            // ---------------- tutorial overlay (above gameplay + tray tiles, below popups / transition)
            Kill(uiRoot, "TutorialOverlay");
            var overlayRt = B.Instantiate(PFOverlay, uiRoot, "TutorialOverlay"); B.Stretch(overlayRt);
            overlayRt.SetSiblingIndex(popupLayer.GetSiblingIndex());
            var oc = overlayRt.gameObject.AddComponent<Canvas>();
            B.SetCanvasSorting(oc, "UIEffects", 30);
            overlayRt.gameObject.AddComponent<GraphicRaycaster>();
            // full-screen dim: everything except the guided target is darkened; the narrator (cat + bubble) draws above it
            B.SetRef(overlayRt.GetComponent<TutorialOverlayView>(), "dimArea", null);
            var dialogue = overlayRt.GetComponentInChildren<TutorialDialogueView>(true);
            B.SetRef(dialogue, "anchor", null); // the tutorial places the narrator per level (free area, never over targets)

            // ---------------- victory + apprentice chest screens
            Kill(popupLayer, "Screen_Victory");
            Kill(popupLayer, "Screen_ApprenticeChest");
            var victory = BuildVictory(popupLayer, audio, Pf);
            log.Add(PotionPalsVictoryCatBuilder.Integrate((RectTransform)victory.transform, audio)); // the rigged victory cat (when its prefab is built)
            var chest = BuildChest(popupLayer, audio, Pf);

            // ---------------- controllers
            foreach (var c in systems.GetComponents<TutorialController>()) Object.DestroyImmediate(c);
            foreach (var c in systems.GetComponents<FTUEController>()) Object.DestroyImmediate(c);
            var tutorial = systems.AddComponent<TutorialController>();
            var tso = new SerializedObject(tutorial);
            tso.FindProperty("flow").objectReferenceValue = flow;
            tso.FindProperty("overlay").objectReferenceValue = overlayRt.GetComponent<TutorialOverlayView>();
            tso.FindProperty("hand").objectReferenceValue = overlayRt.GetComponentInChildren<TutorialHandAnimator>(true);
            tso.FindProperty("dialogue").objectReferenceValue = dialogue;
            tso.FindProperty("boosters").objectReferenceValue = barCtrl;
            tso.FindProperty("audioManager").objectReferenceValue = audio;
            tso.FindProperty("gameplayMascot").objectReferenceValue = mascotGroup;
            tso.ApplyModifiedPropertiesWithoutUndo();

            var ftue = systems.AddComponent<FTUEController>();
            var fso = new SerializedObject(ftue);
            fso.FindProperty("flow").objectReferenceValue = flow;
            fso.FindProperty("tutorial").objectReferenceValue = tutorial;
            fso.FindProperty("boosters").objectReferenceValue = barCtrl;
            fso.FindProperty("victory").objectReferenceValue = victory;
            fso.FindProperty("chest").objectReferenceValue = chest;
            var lp = fso.FindProperty("levels"); lp.arraySize = 5;
            for (int n = 1; n <= 5; n++)
                lp.GetArrayElementAtIndex(n - 1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<LevelDefinition>(n == 1 ? PotionPalsLevelTool.LevelPath : PotionPalsCampaignLevels.LevelPath(n));
            var tp = fso.FindProperty("tutorials"); tp.arraySize = 4;
            for (int n = 1; n <= 4; n++) tp.GetArrayElementAtIndex(n - 1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(TutorialPath(n));
            fso.ApplyModifiedPropertiesWithoutUndo();

            var flowSo = new SerializedObject(flow);
            flowSo.FindProperty("startupRouteHandler").objectReferenceValue = ftue;
            flowSo.ApplyModifiedPropertiesWithoutUndo();

            PotionPalsAudioSetup.Configure(audio, log); // registers the Phase 2 cues (booster, chest, combo, dialogue)

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Add("FTUE scene wiring done (booster bar, overlay, victory, chest, controllers)");
        }

        private static VictoryScreenController BuildVictory(RectTransform popupLayer, AudioManager audio, System.Func<string, GameObject> pf)
        {
            var root = B.Child("Screen_Victory", popupLayer); B.Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            FullScreenBackdrop(root, PA.WinBG, 0.6f, true); // as dark as the main menu: the bright rays art reads calmer
            var dim = root.Find("DimOverlay").GetComponent<Image>();
            dim.color = new Color(0.06f, 0.02f, 0.12f, 0.6f);
            var catcher = B.Img(B.Child("SkipCatcher", root), null, new Color(0, 0, 0, 0), raycast: true); B.Stretch(catcher.rectTransform);
            var skip = catcher.gameObject.AddComponent<Button>(); skip.transition = Selectable.Transition.None;

            var safe = B.Child("SafeArea", root); B.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            // cat, branches and ribbon move as one group: the ribbon band always hides the sprite's cropped lower edge
            var celeb = B.Child("CelebrationRoot", safe); B.Place(celeb, new Vector2(0.5f, 0.765f), Vector2.zero, new Vector2(900, 700)); // tidy column, centred (balanced top / bottom margins): celebration → subtitle + potion → reward card → CTA → Replay / Home
            var rays = Deco(celeb, "Rays", V.RaysTex, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(980, 980), new Color(1f, 0.82f, 0.5f, 0.55f), s_GlowHdr, false);
            B.Idle(rays.gameObject, UIIdleMotion.Motion.Spin, 0f, 18f);
            var branches = Deco(celeb, "MagicBranches", Branch, new Vector2(0.5f, 0.5f), new Vector2(0, 60), new Vector2(760, 760), Color.white);
            var cat = Deco(celeb, "WizardCatCelebration", CatCelebration, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 520), Color.white);
            cat.rectTransform.pivot = new Vector2(0.5f, 0.15f);
            cat.rectTransform.anchoredPosition = new Vector2(0, -170);
            var ribbon = Deco(celeb, "VictoryRibbon", Ribbon, new Vector2(0.5f, 0.5f), new Vector2(0, -300), new Vector2(900, 450), Color.white);
            var title = B.Text(B.Child("VictoryTitleTMP", ribbon.rectTransform), "MAGICAL!", T.titleFont, T.buttonLightMaterial, 96, T.creamIvory, FontStyles.Bold);
            B.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 70), new Vector2(640, 140));
            title.characterSpacing = 4;

            var info = B.Child("ResultInfo", safe); B.Place(info, new Vector2(0.5f, 0.485f), Vector2.zero, new Vector2(960, 220)); // right under the ribbon
            var subtitle = B.Text(B.Child("SubtitleTMP", info), "Your first spell is complete!", T.titleFont, T.buttonLightMaterial, 58, T.creamIvory, FontStyles.Normal);
            B.Place(subtitle.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960, 96)); // centred between the ribbon and the reward card
            subtitle.enableAutoSizing = true; subtitle.fontSizeMin = 40; subtitle.fontSizeMax = 58;
            var potion = B.Child("PotionReward", info); B.Place(potion, new Vector2(0.5f, 0.5f), new Vector2(0, -45), new Vector2(130, 130));
            Deco(potion, "Glow", PA.Glow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(280, 280), new Color(0.75f, 0.55f, 1f, 0.7f), s_Glow, false);
            Deco(potion, "Potion", PotionReward, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(130, 130), Color.white);
            potion.gameObject.SetActive(false); // the blue potion is no longer shown (kept, wired, inactive)

            var rewardRt = B.Instantiate(PFReward, safe, "RewardProgressRoot");
            B.Place(rewardRt, new Vector2(0.5f, 0.36f), Vector2.zero, new Vector2(920, 230));
            // tidy bottom block: the reward track sits on its own card (same gold-rim / deep-purple art as the tray), then the
            // big CTA, then Replay / Home side by side — evenly spaced inside the safe area
            var card = B.Img(B.Child("RewardCard", rewardRt), AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TrayFramePath), new Color(1f, 1f, 1f, 0.94f));
            card.type = Image.Type.Sliced; card.raycastTarget = false; B.Stretch(card.rectTransform, -34, -10, -34, -10);
            card.rectTransform.SetAsFirstSibling();
            var rewardGroup = rewardRt.gameObject.AddComponent<CanvasGroup>();

            var cta = B.Instantiate(B.BtnPrimary, safe, "PrimaryCTA");
            B.Place(cta, new Vector2(0.5f, 0.24f), Vector2.zero, new Vector2(620, 168));
            var ctaLabel = cta.GetComponentInChildren<TextMeshProUGUI>(); ctaLabel.text = "LEVEL 2";
            var secondary = B.Child("SecondaryActions", safe); B.Place(secondary, new Vector2(0.5f, 0.155f), Vector2.zero, new Vector2(520, 132));
            var replay = B.Instantiate(B.BtnIcon, secondary, "ReplayButton"); B.Place(replay, new Vector2(0.5f, 0.5f), new Vector2(-130, 0), new Vector2(126, 126)); B.SetIcon(replay, PA.IconReplay);
            var home = B.Instantiate(B.BtnIcon, secondary, "HomeButton"); B.Place(home, new Vector2(0.5f, 0.5f), new Vector2(130, 0), new Vector2(126, 126)); B.SetIcon(home, PA.IconHome);

            var confetti = (GameObject)PrefabUtility.InstantiatePrefab(pf("VFX_ResultConfetti"), root);
            confetti.transform.localPosition = new Vector3(0f, 1050f, 0f);

            var ctrl = root.gameObject.AddComponent<VictoryScreenController>();
            var so = new SerializedObject(ctrl);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("group", group); R("dim", dim); R("branches", branches.rectTransform); R("cat", cat.rectTransform); R("rays", rays.rectTransform);
            R("ribbon", ribbon.rectTransform); R("title", title); R("subtitle", subtitle); R("potion", potion);
            R("rewardProgress", rewardRt.GetComponent<RewardProgressView>()); R("rewardGroup", rewardGroup);
            R("ctaRoot", cta); R("ctaButton", cta.GetComponent<Button>()); R("ctaLabel", ctaLabel);
            R("secondaryRoot", secondary); R("replayButton", replay.GetComponent<Button>()); R("homeButton", home.GetComponent<Button>());
            R("skipCatcher", skip); R("confetti", confetti.GetComponent<ParticleSystem>()); R("audioManager", audio);
            so.ApplyModifiedPropertiesWithoutUndo();
            PotionPalsPhaseRewardBuilder.Upgrade(root, audio); // premium phase reward layout, reward flight, cards
            UpgradeVictoryScreen(ctrl, new List<string>());
            root.gameObject.SetActive(false);
            return ctrl;
        }

        /// <summary>
        /// Screen_Victory additions (idempotent): a big HOME button in the CTA style (shown next to REPLAY on Level 5+ wins) and a
        /// living backdrop over the dimmed art — breathing zoom, a pulsing glow on the floor's magic circle, twinkling sparkles and
        /// rising motes (BackdropMotion).
        /// </summary>
        public static void UpgradeVictoryScreen(VictoryScreenController ctrl, List<string> log)
        {
            var root = (RectTransform)ctrl.transform;
            var safe = root.Find("SafeArea") as RectTransform;
            var cta = safe.Find("PrimaryCTA") as RectTransform;
            var home = safe.Find("HomeCTA") as RectTransform;
            if (home == null) { home = B.Instantiate(B.BtnPrimary, safe, "HomeCTA"); log.Add("Screen_Victory: HomeCTA added"); }
            home.anchorMin = cta.anchorMin; home.anchorMax = cta.anchorMax; home.pivot = cta.pivot;
            home.sizeDelta = cta.sizeDelta; home.anchoredPosition = cta.anchoredPosition;
            home.SetSiblingIndex(cta.GetSiblingIndex() + 1);
            var label = home.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.text = "HOME";
            home.gameObject.SetActive(false);

            var glowMat = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var bg = root.Find("Background") as RectTransform;
            var dim = root.Find("DimOverlay");
            var fx = root.Find("BackdropFx") as RectTransform;
            if (fx == null) { fx = B.Child("BackdropFx", root); log.Add("Screen_Victory: BackdropFx added"); }
            B.Stretch(fx);
            fx.SetSiblingIndex(dim != null ? dim.GetSiblingIndex() + 1 : 1); // over the dim, under the content
            var glowT = fx.Find("FloorGlow");
            var glow = glowT != null ? glowT.GetComponent<Image>() : B.Img(B.Child("FloorGlow", fx), B.Sp(PA.Glow), Color.white, preserve: false);
            glow.sprite = B.Sp(PA.Glow); glow.raycastTarget = false; glow.material = glowMat;
            glow.color = new Color(1f, 0.78f, 0.45f, 0.3f);
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.17f), Vector2.zero, new Vector2(1150f, 520f));
            var motion = bg.GetComponent<BackdropMotion>();
            if (motion == null) motion = bg.gameObject.AddComponent<BackdropMotion>();
            var so = new SerializedObject(motion);
            so.FindProperty("art").objectReferenceValue = bg.Find("Image");
            so.FindProperty("floorGlow").objectReferenceValue = glow;
            so.FindProperty("fxRoot").objectReferenceValue = fx;
            so.FindProperty("sparkleSprite").objectReferenceValue = B.Sp(PA.Star);
            so.FindProperty("moteSprite").objectReferenceValue = B.Sp(PA.Glow);
            so.FindProperty("glowMaterial").objectReferenceValue = glowMat;
            so.FindProperty("breathe").floatValue = 0f;  // the background stays still
            so.FindProperty("moteCount").intValue = 0;   // no coloured dots
            so.ApplyModifiedPropertiesWithoutUndo();
            var art = bg.Find("Image"); if (art != null) art.localScale = Vector3.one;

            var cso = new SerializedObject(ctrl);
            cso.FindProperty("homeCtaRoot").objectReferenceValue = home;
            cso.FindProperty("homeCtaButton").objectReferenceValue = home.GetComponent<Button>();
            cso.FindProperty("homeCtaLabel").objectReferenceValue = label;
            cso.ApplyModifiedPropertiesWithoutUndo();
            log.Add("Screen_Victory: HOME CTA + living backdrop wired");
        }

        private static ApprenticeChestController BuildChest(RectTransform popupLayer, AudioManager audio, System.Func<string, GameObject> pf)
        {
            var root = B.Child("Screen_ApprenticeChest", popupLayer); B.Stretch(root);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            FullScreenBackdrop(root, PA.WinBG, 0.6f, true); // as dark as the main menu (same as the victory screen)
            root.Find("DimOverlay").GetComponent<Image>().color = new Color(0.06f, 0.02f, 0.12f, 0.6f);
            var safe = B.Child("SafeArea", root); B.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            var titleRoot = B.Child("TitleRoot", safe); B.Place(titleRoot, new Vector2(0.5f, 0.875f), Vector2.zero, new Vector2(860, 220));
            var header = B.Img(B.Child("Header", titleRoot), B.Sp(PA.PopupHeader), Color.white, preserve: true); B.Stretch(header.rectTransform);
            var title = B.Text(B.Child("TitleTMP", titleRoot), "APPRENTICE CHEST", T.titleFont, T.buttonLightMaterial, 60, T.creamIvory, FontStyles.Bold);
            B.Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(540, 80));
            title.enableAutoSizing = true; title.fontSizeMin = 36; title.fontSizeMax = 52;
            titleRoot.gameObject.SetActive(false); // no header banner / "APPRENTICE CHEST" title (kept, wired, inactive)

            var glow = Deco(safe, "ChestGlow", PA.Glow, new Vector2(0.5f, 0.6f), Vector2.zero, new Vector2(820, 820), new Color(1f, 0.78f, 0.38f, 0.45f), s_Glow, false);
            var chest = B.Img(B.Child("Chest", safe), B.Sp(ChestClosed), Color.white, raycast: true, preserve: true);
            B.Place(chest.rectTransform, new Vector2(0.5f, 0.6f), Vector2.zero, new Vector2(480, 480));
            var chestBtn = chest.gameObject.AddComponent<Button>(); chestBtn.transition = Selectable.Transition.None;
            var prompt = B.Text(B.Child("PromptTMP", safe), "Tap the chest to open it!", T.titleFont, T.buttonLightMaterial, 58, T.creamIvory, FontStyles.Normal);
            B.Place(prompt.rectTransform, new Vector2(0.5f, 0.43f), Vector2.zero, new Vector2(900, 90)); // outlined Baloo: readable over the rays

            var badge = B.Child("Badge", safe); B.Place(badge, new Vector2(0.5f, 0.445f), Vector2.zero, new Vector2(230, 230));
            Deco(badge, "Glow", PA.Glow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 420), new Color(1f, 0.85f, 0.5f, 0.55f), s_Glow, false);
            Deco(badge, "Icon", Badge, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(230, 230), Color.white);
            var badgeLabel = B.Text(B.Child("LabelTMP", badge), "Apprentice Wizard", T.titleFont, T.buttonLightMaterial, 40, T.goldenGlow, FontStyles.Bold);
            B.Place(badgeLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, -30), new Vector2(600, 60));

            var rewards = B.Child("Rewards", safe); B.Place(rewards, new Vector2(0.5f, 0.245f), Vector2.zero, new Vector2(920, 330));
            var rewardsGroup = rewards.gameObject.AddComponent<CanvasGroup>();
            var panel = B.Img(B.Child("Panel", rewards), B.Sp(PA.PopupPanel), Color.white); B.Stretch(panel.rectTransform);
            panel.pixelsPerUnitMultiplier = 1.4f;
            var items = new List<RectTransform>();
            foreach (var (n, icon, x) in new[] { ("Undo", IconUndo, -270f), ("Shuffle", IconShuffle, 0f), ("MagicMatch", IconMagic, 270f) })
            {
                var item = B.Child("Item_" + n, rewards); B.Place(item, new Vector2(0.5f, 0.5f), new Vector2(x, 36), new Vector2(150, 150));
                Deco(item, "Icon", icon, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(146, 146), Color.white);
                var amount = B.Text(B.Child("AmountTMP", item), "×" + ProgressRules.ApprenticeRewardCharges, T.titleFont, T.buttonDarkMaterial, 46, T.darkText, FontStyles.Bold);
                B.Place(amount.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, -22), new Vector2(200, 56));
                items.Add(item);
            }

            var cont = B.Instantiate(B.BtnPrimary, safe, "ContinueButton");
            B.Place(cont, new Vector2(0.5f, 0.085f), Vector2.zero, new Vector2(600, 172));
            cont.GetComponentInChildren<TextMeshProUGUI>().text = "CONTINUE";

            var flash = B.Img(B.Child("GoldenFlash", root), null, new Color(1f, 0.92f, 0.7f, 0f)); B.Stretch(flash.rectTransform);
            var confetti = (GameObject)PrefabUtility.InstantiatePrefab(pf("VFX_ResultConfetti"), root);
            confetti.transform.localPosition = new Vector3(0f, 1050f, 0f);

            var ctrl = root.gameObject.AddComponent<ApprenticeChestController>();
            var so = new SerializedObject(ctrl);
            void R(string f, Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("group", group); R("titleRoot", titleRoot); R("chest", chest.rectTransform); R("chestImage", chest);
            R("closedSprite", B.Sp(ChestClosed)); R("openSprite", B.Sp(ChestOpen)); R("chestGlow", glow); R("flash", flash);
            R("chestButton", chestBtn); R("prompt", prompt); R("rewardsGroup", rewardsGroup); R("badge", badge);
            R("continueRoot", cont); R("continueButton", cont.GetComponent<Button>());
            R("confetti", confetti.GetComponent<ParticleSystem>()); R("audioManager", audio);
            var ip = so.FindProperty("rewardItems"); ip.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) ip.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            root.gameObject.SetActive(false);
            return ctrl;
        }
    }
}

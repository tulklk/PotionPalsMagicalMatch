using System.Collections.Generic;
using System.IO;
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
using UnityEngine.UI;
using A = PotionPals.EditorTools.PotionPalsSettingsArt;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using S = PotionPals.EditorTools.PotionPalsSettingsBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;
using F = PotionPals.EditorTools.PotionPalsFtueBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Daily Magic Streak setup (idempotent, SCN_Main): generates its art, creates the config asset once (designer edits are kept,
    /// only missing chest sprites are filled in), saves the reusable prefabs (day slot, chest, tooltip — nested in the popup — plus
    /// the popup and the Home button), places them in the scene, wires every reference, adds the victory tracker to Systems and
    /// lets Daily Magic Rewards treat the new popup as a modal. Running it again replaces only these objects; no other scene changes.
    /// </summary>
    public static class PotionPalsDailyStreakBuilder
    {
        public const string ConfigPath = PotionPalsPaths.Root + "/Data/DailyStreak/DSC_DailyMagicStreak.asset";
        public const string PrefabFolder = PotionPalsPaths.Root + "/Prefabs/UI/DailyStreak";
        public const string SlotPrefab = PrefabFolder + "/PF_DailyStreak_DaySlot.prefab", ChestPrefab = PrefabFolder + "/PF_DailyStreak_Chest.prefab";
        public const string TooltipPrefab = PrefabFolder + "/PF_DailyStreak_Tooltip.prefab", PopupPrefab = PrefabFolder + "/PF_DailyStreak_Popup.prefab";
        public const string ButtonPrefab = PrefabFolder + "/PF_DailyStreak_HomeButton.prefab";
        public const string PopupName = "Popup_DailyStreak", ButtonName = "DailyStreakButton";

        // existing production / pack art (referenced in place, nothing copied)
        const string MS = "Assets/ThirdParty/Magic_Shop_Sprites/05_Packages/";
        public const string ChestSilver = MS + "Chest_Silver.png", ChestGold = MS + "Chest_Gold.png", ChestLegendary = MS + "Chest_Legendary.png";
        public const string Potion = PA.Tile + "Tile_Icon_ManaPotion.png";
        static readonly string[] UsedPackArt = { ChestSilver, ChestGold, ChestLegendary, Potion, PA.DecoBooks, PA.DecoLantern, PA.DecoMushroom, F.CatCelebration };

        static readonly Color Cream = new Color(1f, 0.94f, 0.84f, 1f);
        static readonly Color Brown = new Color(0.42f, 0.22f, 0.08f, 1f);

        [MenuItem("Tools/Potion Pals/Daily Streak/Build Daily Magic Streak (Popup, Home Button, Tracker)", priority = 151)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static DailyStreakConfig LoadConfig() => AssetDatabase.LoadAssetAtPath<DailyStreakConfig>(ConfigPath);

        // ==================================================================== debug (testing the streak again)
        [MenuItem("Tools/Potion Pals/Daily Streak/Debug: Reset Streak (this device, outside Play mode)", priority = 171)]
        public static void ResetStreakMenu()
        {
            // only the streak record: coins, levels, boosters and every other save field stay as they are
            var p = PlayerProgressService.Load();
            p.streak = new DailyStreakSaveData { unlocked = p.streak != null && p.streak.unlocked };
            Debug.Log("[PotionPals] Streak reset: " + (PlayerProgressService.TrySave(p) ? "saved (day 0, nothing claimed)" : "save failed"));
        }

        // ==================================================================== debug (testing the claim again)
        [MenuItem("Tools/Potion Pals/Daily Streak/Debug: Re-open Last Claimed Chest (test, outside Play mode)", priority = 170)]
        public static void ReopenLastChestMenu() => Debug.Log("[PotionPals] " + ReopenLastClaimedChest());

        /// <summary>
        /// Test helper: the last claimed chest becomes claimable again (back in the pending list, its transaction forgotten) and
        /// exactly what that claim granted is taken back, so testing never inflates the save. Progress / streak days are untouched.
        /// </summary>
        public static string ReopenLastClaimedChest()
        {
            if (Application.isPlaying) return "Stop Play mode first (the running game keeps its own copy of the save).";
            var p = PlayerProgressService.Load();
            var d = p.streak;
            var last = d.lastClaim;
            if (last == null || !last.IsValid) return "No claimed chest to re-open.";
            if (DailyStreakRules.IsPending(d, last.transactionId)) return "Already claimable: " + last.transactionId;
            foreach (var it in last.reward.items)
            {
                if (it == null) continue;
                switch (it.kind)
                {
                    case RewardKind.Coins: p.coins = Mathf.Max(0, p.coins - it.amount); break;
                    case RewardKind.Undo: p.SetCharges(PotionPals.Gameplay.BoosterType.Undo, Mathf.Max(0, p.Charges(PotionPals.Gameplay.BoosterType.Undo) - it.amount)); break;
                    case RewardKind.Shuffle: p.SetCharges(PotionPals.Gameplay.BoosterType.Shuffle, Mathf.Max(0, p.Charges(PotionPals.Gameplay.BoosterType.Shuffle) - it.amount)); break;
                    case RewardKind.MagicMatch: p.SetCharges(PotionPals.Gameplay.BoosterType.MagicMatch, Mathf.Max(0, p.Charges(PotionPals.Gameplay.BoosterType.MagicMatch) - it.amount)); break;
                }
            }
            var again = last.Clone();
            var def = LoadConfig() != null ? LoadConfig().Day(last.cycleDay) : null;
            if (def != null && def.reward != null && def.reward.IsValid) again.reward = def.reward.Clone(); // configured kinds (boosters roll again)
            if (d.claimedTransactions != null) d.claimedTransactions.Remove(last.transactionId);
            d.totalClaims = Mathf.Max(0, d.totalClaims - 1);
            d.pending.Insert(0, again);
            d.lastClaim = new StreakPendingReward();
            d.pendingReveal = false;
            if (!PlayerProgressService.TrySave(p)) return "Save failed: nothing changed.";
            return "Chest re-opened for testing: " + again.transactionId + " (Day " + again.cycleDay + ", " + again.chest + "), granted items taken back. Press Play and open the Daily Magic Streak.";
        }

        public static List<string> BuildAll()
        {
            var log = A.GenerateStreak();
            log.AddRange(PotionPalsShopSkin.Configure());
            log.AddRange(EnsureSprites(UsedPackArt));
            var cfg = EnsureConfig(log);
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
            var feedback = systems.GetComponent<GameFeedbackController>();
            var pool = new SerializedObject(feedback).FindProperty("pool").objectReferenceValue as VfxPool;
            var home = uiRoot.GetComponentsInChildren<HomeScreenController>(true).First();
            var homeRt = (RectTransform)home.transform;
            var homeGroup = new SerializedObject(home).FindProperty("screenGroup").objectReferenceValue as CanvasGroup;
            var hud = homeRt.GetComponentInChildren<CoinHudView>(true);
            var shopButton = homeRt.Find(PotionPalsShopBuilder.HomeButtonName) as RectTransform;
            var T = PotionPalsArtPipeline.CreateTheme();
            PotionPalsArtPipeline.EnsureFolder(PrefabFolder);

            // ------------------------------------------------------------------ reusable prefabs (nested in the popup)
            S.Kill(popupLayer, PopupName);
            S.Kill(homeRt, ButtonName);
            SavePrefab(BuildSlot(popupLayer, T), SlotPrefab);
            SavePrefab(BuildChest(popupLayer), ChestPrefab);
            SavePrefab(BuildTooltip(popupLayer, T), TooltipPrefab);

            // ------------------------------------------------------------------ popup (popup layer, right after Daily Magic Rewards)
            var panelRoot = BuildPopup(popupLayer, T, cfg, out var ctrl);
            var daily = popupLayer.Find(PotionPalsDailyRewardBuilder.PanelName);
            panelRoot.SetSiblingIndex(daily != null ? daily.GetSiblingIndex() + 1 : popupLayer.childCount - 1);
            panelRoot = Connect(panelRoot, PopupPrefab);
            ctrl = panelRoot.GetComponent<DailyStreakPopupController>();

            // ------------------------------------------------------------------ Home button (right, mirroring the daily gift on the left)
            var buttonRoot = BuildHomeButton(homeRt, T, cfg);
            buttonRoot = Connect(buttonRoot, ButtonPrefab);

            // ------------------------------------------------------------------ victory tracker (one per scene)
            var tracker = systems.GetComponent<DailyStreakTracker>();
            if (tracker == null) tracker = systems.AddComponent<DailyStreakTracker>();
            B.SetRef(tracker, "config", cfg);
            B.SetRef(tracker, "flow", flow);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AddRange(PotionPalsTypography.BuildAll());
            log.Add(WireScene());   // last: scene references are instance overrides, written after every prefab save
            return log;
        }

        /// <summary>
        /// Scene references of the two prefab instances (flow, audio, HUD, Home group, blockers, modals) are recorded as instance
        /// overrides once all prefab assets are final, then the scene is saved (prefab assets never hold scene references).
        /// </summary>
        public static string WireScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene) scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var uiRoot = roots.First(g => g.name == "UIRoot").transform as RectTransform;
            var popupLayer = uiRoot.Find("PopupLayer") as RectTransform;
            var systems = roots.First(g => g.name == "Systems");
            var audio = roots.First(g => g.name == "AudioRoot").GetComponent<AudioManager>();
            var flow = systems.GetComponent<GameFlowController>();
            var pool = new SerializedObject(systems.GetComponent<GameFeedbackController>()).FindProperty("pool").objectReferenceValue as VfxPool;
            var home = uiRoot.GetComponentsInChildren<HomeScreenController>(true).First();
            var homeRt = (RectTransform)home.transform;
            var homeGroup = new SerializedObject(home).FindProperty("screenGroup").objectReferenceValue as CanvasGroup;
            var hud = homeRt.GetComponentInChildren<CoinHudView>(true);
            var shopButton = homeRt.Find(PotionPalsShopBuilder.HomeButtonName) as RectTransform;
            var ctrl = popupLayer.Find(PopupName).GetComponent<DailyStreakPopupController>();
            var button = homeRt.Find(ButtonName).GetComponent<DailyStreakHomeButton>();

            B.SetRef(ctrl, "audioManager", audio);
            B.SetRef(ctrl, "pool", pool);
            B.SetRef(ctrl, "coinHud", hud);
            // boosters from a chest fly to the Home play (LEVEL) button (the Shop button when it is missing)
            var playRoot = new SerializedObject(home).FindProperty("playButtonRoot").objectReferenceValue as RectTransform;
            B.SetRef(ctrl, "boosterTarget", playRoot != null ? playRoot : shopButton);
            B.SetRef(ctrl, "flow", flow);
            B.SetRef(button, "popup", ctrl);
            B.SetRef(button, "flow", flow);
            B.SetRef(button, "homeScreen", homeGroup);
            var blockers = new[] { "Screen_Victory", "Screen_ApprenticeChest" }.Select(n => popupLayer.Find(n)).Where(t => t != null).Select(t => t.gameObject).ToArray();
            SetArray(button, "blockers", blockers);
            var modals = popupLayer.GetComponentsInChildren<UIPopup>(true).Where(p => p.name != PopupName).ToArray();
            SetArray(button, "modals", modals);
            // ------------------------------------------------------------------ Daily Magic Rewards waits while the streak popup is open
            var dailyButton = homeRt.GetComponentInChildren<DailyRewardHomeButton>(true);
            if (dailyButton != null)
            {
                var so = new SerializedObject(dailyButton);
                var list = so.FindProperty("modals");
                var streakPopup = ctrl.GetComponent<UIPopup>();
                bool has = false;
                for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == streakPopup) has = true;
                for (int i = list.arraySize - 1; i >= 0; i--) if (list.GetArrayElementAtIndex(i).objectReferenceValue == null) list.DeleteArrayElementAtIndex(i);
                if (!has) { list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = streakPopup; }
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(ctrl);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return $"Daily Magic Streak wired in {scene.path}: popup + Home button prefab instances, tracker on Systems ({blockers.Length} blockers, {modals.Length} modals)";
        }

        // ==================================================================== assets
        static List<string> EnsureSprites(IEnumerable<string> paths)
        {
            var log = new List<string>();
            foreach (var path in paths)
            {
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) { log.Add("Missing art: " + path); continue; }
                if (imp.textureType == TextureImporterType.Sprite && imp.spriteImportMode == SpriteImportMode.Single) continue;
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();
                log.Add("Sprite import: " + Path.GetFileName(path));
            }
            return log;
        }

        static DailyStreakConfig EnsureConfig(List<string> log)
        {
            var cfg = LoadConfig();
            bool created = cfg == null;
            if (created)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ConfigPath)));
                cfg = ScriptableObject.CreateInstance<DailyStreakConfig>();
                cfg.ApplyDefaults();
                AssetDatabase.CreateAsset(cfg, ConfigPath);
            }
            // chest art: filled in when missing, never replaced (designers may swap it)
            var art = new Dictionary<StreakChestTier, string>
            {
                { StreakChestTier.Bronze, ChestSilver }, { StreakChestTier.Silver, ChestSilver }, { StreakChestTier.Golden, ChestGold }, { StreakChestTier.Legendary, ChestLegendary },
            };
            bool dirty = created;
            foreach (var d in cfg.days)
                if (d != null && d.chest != StreakChestTier.None && d.chestSprite == null && art.TryGetValue(d.chest, out var path)) { d.chestSprite = B.Sp(path); dirty = true; }
            if (dirty) { EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets(); }
            if (created) log.Add("Created " + ConfigPath + " (Day 1 Bronze 10, Day 3 Silver 30, Day 5 Golden 50 + Undo, Day 7 Legendary 100 + Shuffle + Magic)");
            return cfg;
        }

        static void SavePrefab(RectTransform temp, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(temp.gameObject, path);
            Object.DestroyImmediate(temp.gameObject);
        }

        static RectTransform Connect(RectTransform built, string path)
        {
            var go = PrefabUtility.SaveAsPrefabAssetAndConnect(built.gameObject, path, InteractionMode.AutomatedAction);
            return (RectTransform)go.transform;
        }

        static RectTransform Nested(string prefabPath, Transform parent, string name)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath), parent);
            go.name = name;
            return (RectTransform)go.transform;
        }

        // ==================================================================== day slot
        static RectTransform BuildSlot(RectTransform parent, UITheme T)
        {
            var root = B.Child("DaySlot", parent); root.sizeDelta = new Vector2(124, 176);
            var hit = B.Img(root, null, new Color(1f, 1f, 1f, 0f), raycast: true);           // generous touch target
            var visual = B.Child("Visual", root); B.Stretch(visual);
            var glow = B.Img(B.Child("Glow", visual), B.Sp(PA.Glow), new Color(1f, 0.86f, 0.45f, 0.55f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 26), new Vector2(200, 200));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var node = B.Img(B.Child("Node", visual), B.Sp(A.StreakNodeLocked), Color.white, preserve: true);
            B.Place(node.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 26), new Vector2(110, 110));
            var rune = B.Img(B.Child("Rune", visual), B.Sp(A.StreakRune), Color.white, preserve: true);
            B.Place(rune.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 26), new Vector2(58, 58));
            var chest = B.Img(B.Child("Chest", visual), B.Sp(ChestSilver), Color.white, preserve: true);
            B.Place(chest.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 30), new Vector2(104, 88));
            var check = B.Img(B.Child("Check", visual), B.Sp(A.BadgeOn), Color.white, preserve: true);
            B.Place(check.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(38, -12), new Vector2(46, 46));
            var today = B.Img(B.Child("TodayIndicator", visual), B.Sp(A.StreakToday), Color.white, preserve: true);
            B.Place(today.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 100), new Vector2(46, 46));
            today.gameObject.SetActive(false);
            var label = B.Text(B.Child("DS_Day", visual), "Day 1", T.titleFont, null, 34, Cream, FontStyles.Normal);
            B.Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 24), new Vector2(116, 44)); // "Ngày 6" must not touch "Ngày 7"
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = hit; btn.transition = Selectable.Transition.None;
            var view = root.gameObject.AddComponent<DailyStreakDaySlot>();
            B.SetRef(view, "button", btn); B.SetRef(view, "visual", visual); B.SetRef(view, "node", node); B.SetRef(view, "glow", glow);
            B.SetRef(view, "rune", rune); B.SetRef(view, "chest", chest); B.SetRef(view, "check", check); B.SetRef(view, "todayIndicator", today.rectTransform);
            B.SetRef(view, "label", label);
            B.SetRef(view, "nodeLocked", B.Sp(A.StreakNodeLocked)); B.SetRef(view, "nodeCurrent", B.Sp(A.StreakNodeCurrent));
            B.SetRef(view, "nodeCompleted", B.Sp(A.StreakNodeCompleted)); B.SetRef(view, "nodeLegendary", B.Sp(A.StreakNodeLegendary));
            return root;
        }

        // ==================================================================== chest (diorama)
        static RectTransform BuildChest(RectTransform parent)
        {
            var root = B.Child("Chest", parent); root.sizeDelta = new Vector2(190, 160);
            var rays = B.Img(B.Child("Rays", root), B.Sp(A.StreakRays), new Color(1f, 0.85f, 0.45f, 0.55f), preserve: true);
            B.Place(rays.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(420, 420));
            rays.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            rays.gameObject.SetActive(false);
            var glow = B.Img(B.Child("Glow", root), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.4f, 0.55f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(300, 300));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var img = B.Img(B.Child("ChestArt", root), B.Sp(ChestGold), Color.white, preserve: true); B.Stretch(img.rectTransform);
            return root;
        }

        // ==================================================================== tooltip
        static RectTransform BuildTooltip(RectTransform parent, UITheme T)
        {
            var root = B.Child("RewardTooltip", parent); B.Stretch(root);
            var catcherImg = B.Img(B.Child("Catcher", root), null, new Color(0f, 0f, 0f, 0f), raycast: true); B.Stretch(catcherImg.rectTransform, -400, -600, -400, -600);
            var catcher = catcherImg.gameObject.AddComponent<Button>(); catcher.targetGraphic = catcherImg; catcher.transition = Selectable.Transition.None;
            var bubble = B.Img(B.Child("Bubble", root), B.Sp(A.StreakTooltip), Color.white, raycast: true);
            B.Place(bubble.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 378));
            bubble.type = Image.Type.Sliced; bubble.pixelsPerUnitMultiplier = 1.6f;
            var tail = B.Img(B.Child("Tail", bubble.rectTransform), B.Sp(A.StreakTooltipTail), Color.white, preserve: true);
            B.Place(tail.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, -22), new Vector2(60, 60));
            var title = B.Text(B.Child("DS_TipTitle", bubble.rectTransform), "Legendary Magic Chest", T.titleFont, null, 48, Cream, FontStyles.Normal);
            B.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -48), new Vector2(576, 64));
            var day = B.Text(B.Child("DS_TipDay", bubble.rectTransform), "Day 7", T.bodyFont, null, 30, Cream, FontStyles.Normal);
            B.Place(day.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -96), new Vector2(576, 40));
            var icons = new Image[3]; var amounts = new TextMeshProUGUI[3];
            for (int i = 0; i < 3; i++)
            {
                var row = B.Child("Row" + i, bubble.rectTransform); B.Place(row, new Vector2(0.5f, 1f), new Vector2(0, -160 - i * 76), new Vector2(520, 70));
                icons[i] = B.Img(B.Child("Icon", row), B.Sp(A.Coin), Color.white, preserve: true);
                B.Place(icons[i].rectTransform, new Vector2(0f, 0.5f), new Vector2(36, 0), new Vector2(66, 66));
                amounts[i] = B.Text(B.Child("DS_TipAmount", row), "×100  Coins", T.bodyFont, null, 42, Cream, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
                B.Stretch(amounts[i].rectTransform, 86, 4, 6, 4);
            }
            var view = root.gameObject.AddComponent<DailyStreakRewardTooltip>();
            B.SetRef(view, "bubble", bubble.rectTransform); B.SetRef(view, "tail", tail.rectTransform); B.SetRef(view, "catcher", catcher);
            B.SetRef(view, "title", title); B.SetRef(view, "dayLabel", day);
            SetArray(view, "icons", icons); SetArray(view, "amounts", amounts);
            root.gameObject.SetActive(false);
            return root;
        }

        // ==================================================================== popup
        static RectTransform BuildPopup(RectTransform layer, UITheme T, DailyStreakConfig cfg, out DailyStreakPopupController ctrl)
        {
            var root = S.PopupShell(layer, PopupName, new Vector2(980, 1640), "streak_title", T, out var panel, out var header, out var content, out var close);
            panel.anchoredPosition = new Vector2(0, -40);
            header.sizeDelta = new Vector2(820, header.sizeDelta.y);                     // the Vietnamese title is long
            var headerStar = header.Find("Star"); if (headerStar != null) headerStar.gameObject.SetActive(false); // no big star over the title
            B.SetRef(root.GetComponent<UIPopup>(), "content", null);                    // the popup stages its own animations
            ctrl = root.gameObject.AddComponent<DailyStreakPopupController>();
            B.SetRef(ctrl, "config", cfg);
            B.SetRef(ctrl, "popup", root.GetComponent<UIPopup>());

            // ---------------- Wizard Cat speech bubble (tail points down-left, to the cat)
            var bubble = B.Img(B.Child("SpeechBubble", content), B.Sp(A.StreakSpeech), Color.white);
            B.Place(bubble.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -152), new Vector2(860, 128));
            bubble.type = Image.Type.Sliced; bubble.pixelsPerUnitMultiplier = 1.6f;
            var tail = B.Img(B.Child("Tail", bubble.rectTransform), B.Sp(A.StreakSpeechTail), Color.white, preserve: true);
            B.Place(tail.rectTransform, new Vector2(0.5f, 0f), new Vector2(-210, -20), new Vector2(56, 56));
            var speech = B.Text(B.Child("DS_Speech", bubble.rectTransform), Loc.T("streak_dialog_start"), T.titleFont, null, 44, new Color(0.24f, 0.12f, 0.36f), FontStyles.Normal);
            B.Stretch(speech.rectTransform, 40, 18, 40, 16);
            speech.textWrappingMode = TextWrappingModes.Normal;
            B.SetRef(ctrl, "speechBubble", bubble.rectTransform); B.SetRef(ctrl, "speech", speech);

            // ---------------- alchemy diorama: the rigged Wizard Cat brewing on its floating island (PF_WizardCatBrewingDiorama)
            var dio = B.Child("Diorama", content); B.Place(dio, new Vector2(0.5f, 1f), new Vector2(0, -505), new Vector2(940, 440));
            var back = B.Img(B.Child("BackGlow", dio), B.Sp(PA.Glow), new Color(0.62f, 0.38f, 0.95f, 0.45f));
            B.Place(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(900, 480)); back.preserveAspect = false;
            foreach (var (pos, size, dur) in new[] { (new Vector2(-380, 170), 40f, 2.3f), (new Vector2(390, 150), 34f, 2.9f), (new Vector2(-290, -30), 24f, 3.8f), (new Vector2(320, -60), 26f, 3.1f) })
                B.Sparkle(dio, PA.Star, pos, size, new Color(1f, 0.88f, 0.55f, 0.95f), dur);
            var wiz = Nested(PotionPalsWizardCatBuilder.DioramaPrefab, dio, "WizardCatBrewingDiorama");
            B.Place(wiz, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940, 440));
            var chestRoot = Nested(ChestPrefab, wiz.Find("Stage/ChestAnchor"), "MilestoneChest");     // summoned onto the island
            B.Place(chestRoot, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 126));
            chestRoot.gameObject.SetActive(false);
            var anim = dio.gameObject.AddComponent<DailyStreakAnimationController>();
            B.SetRef(anim, "wizardCat", wiz.GetComponent<PotionPals.WizardCat.WizardCatAnimator>());
            B.SetRef(anim, "chestRoot", chestRoot); B.SetRef(anim, "chest", chestRoot.Find("ChestArt").GetComponent<Image>());
            B.SetRef(anim, "chestGlow", chestRoot.Find("Glow").GetComponent<Image>()); B.SetRef(anim, "chestRays", chestRoot.Find("Rays") as RectTransform);
            B.SetRef(ctrl, "diorama", anim);

            // ---------------- reward cards (claim), over the diorama
            var rewardRow = B.Child("RewardRow", content); B.Place(rewardRow, new Vector2(0.5f, 1f), new Vector2(0, -500), new Vector2(820, 290));
            var rg = rewardRow.gameObject.AddComponent<CanvasGroup>(); rg.blocksRaycasts = false;
            var plate = B.Img(B.Child("Plate", rewardRow), B.Sp(A.SectionBG), new Color(1f, 1f, 1f, 0.94f));     // readable over the diorama
            plate.type = Image.Type.Sliced; plate.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; B.Stretch(plate.rectTransform, 60, -6, 60, -6);
            var rl = rewardRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            rl.spacing = 24; rl.childAlignment = TextAnchor.MiddleCenter; rl.childControlWidth = rl.childControlHeight = false; rl.childForceExpandWidth = rl.childForceExpandHeight = false;
            var cards = new DailyRewardCardView[3];
            for (int i = 0; i < cards.Length; i++) cards[i] = Card(rewardRow, i, T);
            rewardRow.gameObject.SetActive(false);
            B.SetRef(ctrl, "rewardRow", rg); SetArray(ctrl, "cards", cards);

            // ---------------- streak counter medallion
            var counterRoot = B.Child("StreakCounter", content); B.Place(counterRoot, new Vector2(0.5f, 1f), new Vector2(0, -818), new Vector2(190, 190));
            var medal = B.Img(B.Child("Medal", counterRoot), B.Sp(A.StreakMedal), Color.white, preserve: true); B.Stretch(medal.rectTransform);
            var flame = B.Img(B.Child("Flame", counterRoot), B.Sp(A.StreakFlame), Color.white, preserve: true);
            B.Place(flame.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(76, 76));
            B.Idle(flame.gameObject, UIIdleMotion.Motion.Pulse, 0.08f, 1.2f);
            var counter = B.Text(B.Child("DS_Counter", counterRoot), "0", T.titleFont, null, 112, Color.white, FontStyles.Normal);
            B.Place(counter.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(170, 130));
            var caption = B.Text(B.Child("DS_Caption", content), Loc.T("streak_days"), T.bodyFont, null, 42, Cream, FontStyles.Normal);
            B.Place(caption.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -940), new Vector2(600, 56));
            var longest = B.Text(B.Child("DS_Longest", content), Loc.T("streak_longest", 0), T.bodyFont, null, 30, Cream, FontStyles.Normal);
            B.Place(longest.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -986), new Vector2(600, 44));
            B.SetRef(ctrl, "counterRoot", counterRoot); B.SetRef(ctrl, "counter", counter); B.SetRef(ctrl, "counterCaption", caption); B.SetRef(ctrl, "longest", longest);
            B.SetRef(wiz.GetComponentInChildren<PotionPals.WizardCat.WizardCatVfx>(true), "streakTarget", counterRoot);

            // ---------------- 7-day track (nested day-slot prefabs on a rail)
            var track = B.Child("Track", content); B.Place(track, new Vector2(0.5f, 1f), new Vector2(0, -1118), new Vector2(920, 190));
            var rail = B.Img(B.Child("Rail", track), B.Sp(A.StreakTrack), Color.white);
            B.Place(rail.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 32), new Vector2(800, 30));
            rail.type = Image.Type.Sliced;
            var fill = B.Img(B.Child("Fill", rail.rectTransform), B.Sp(A.StreakTrackFill), Color.white); B.Stretch(fill.rectTransform, 4, 3, 4, 3);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillOrigin = 0; fill.fillAmount = 0f;
            var slots = new DailyStreakDaySlot[7];
            for (int i = 0; i < 7; i++)
            {
                var s = Nested(SlotPrefab, track, "Day" + (i + 1));
                B.Place(s, new Vector2(0.5f, 0.5f), new Vector2(-396 + i * 132, 0), new Vector2(124, 176));
                if (i == 6) s.localScale = Vector3.one * 1.16f;                         // the legendary day reads bigger
                slots[i] = s.GetComponent<DailyStreakDaySlot>();
                slots[i].Setup(i + 1, cfg.Day(i + 1), i == 6);
                slots[i].SetState(StreakSlotState.Locked, i == 0);
            }
            SetArray(ctrl, "slots", slots);
            B.SetRef(ctrl, "trackFill", fill);

            // ---------------- next reward, countdown, message
            var nextLabel = B.Text(B.Child("DS_NextLabel", content), Loc.T("streak_next_reward"), T.bodyFont, null, 30, Cream, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            B.Place(nextLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(62, -1244), new Vector2(700, 42));
            var next = B.Text(B.Child("DS_Next", content), Loc.T("streak_chest_bronze") + " · " + Loc.T("streak_day", 1), T.bodyFont, null, 42, Cream, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            B.Place(next.rectTransform, new Vector2(0.5f, 1f), new Vector2(62, -1290), new Vector2(700, 56));
            var nextIcon = B.Img(B.Child("NextIcon", content), B.Sp(ChestSilver), Color.white, preserve: true);
            B.Place(nextIcon.rectTransform, new Vector2(0.5f, 1f), new Vector2(-354, -1268), new Vector2(104, 90));
            var cd = B.Text(B.Child("DS_Timer", content), Loc.T("streak_next_day_in") + " 00:00:00", T.titleFont, null, 42, Cream, FontStyles.Normal);
            B.Place(cd.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -1360), new Vector2(820, 56));
            var msg = B.Text(B.Child("DS_Message", content), "", T.bodyFont, null, 30, Cream, FontStyles.Normal);
            B.Place(msg.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -1408), new Vector2(860, 44));
            msg.gameObject.SetActive(false);
            B.SetRef(ctrl, "nextRewardLabel", nextLabel); B.SetRef(ctrl, "nextReward", next); B.SetRef(ctrl, "nextIcon", nextIcon);
            B.SetRef(ctrl, "countdown", cd); B.SetRef(ctrl, "message", msg);

            // ---------------- action button
            var action = S.ButtonShell(panel, "ActionButton", A.BtnPrimary, new Vector2(540, 146));
            B.Place(action, new Vector2(0.5f, 0f), new Vector2(0, 104), new Vector2(540, 146));
            var al = B.Text(B.Child("DS_Button", action.Find("Body") as RectTransform), Loc.T("streak_continue"), T.titleFont, null, 64, Brown, FontStyles.Normal);
            B.Stretch(al.rectTransform, 44, 24, 44, 12);
            B.SetRef(ctrl, "actionButton", action.GetComponent<Button>()); B.SetRef(ctrl, "actionLabel", al);

            // ---------------- tooltip (nested prefab, above everything in the panel)
            var tip = Nested(TooltipPrefab, panel, "RewardTooltip");
            B.Stretch(tip);
            B.SetRef(ctrl, "tooltip", tip.GetComponent<DailyStreakRewardTooltip>());

            // ---------------- flights (pooled, above the panel)
            var fly = B.Child("FlyLayer", root); B.Stretch(fly);
            var coins = new Image[10];
            for (int i = 0; i < coins.Length; i++)
            {
                coins[i] = B.Img(B.Child("FlyCoin", fly), B.Sp(A.Coin), Color.white, preserve: true);
                B.Place(coins[i].rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80, 80));
                coins[i].gameObject.SetActive(false);
            }
            var boosters = new Image[3];
            for (int i = 0; i < boosters.Length; i++)
            {
                boosters[i] = B.Img(B.Child("FlyBooster", fly), B.Sp(F.IconUndo), Color.white, preserve: true);
                B.Place(boosters[i].rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110));
                boosters[i].gameObject.SetActive(false);
            }
            SetArray(ctrl, "flyCoins", coins); SetArray(ctrl, "flyBoosters", boosters);

            // ---------------- sprites
            B.SetRef(ctrl, "coinIcon", B.Sp(A.Coin));
            B.SetRef(ctrl, "undoIcon", B.Sp(F.IconUndo)); B.SetRef(ctrl, "shuffleIcon", B.Sp(F.IconShuffle)); B.SetRef(ctrl, "magicIcon", B.Sp(F.IconMagic));
            B.SetRef(ctrl, "burstFx", Fx("VFX_MatchBurst")); B.SetRef(ctrl, "sparkleFx", Fx("VFX_TileUnlock")); B.SetRef(ctrl, "confettiFx", Fx("VFX_ResultConfetti"));
            return root;
        }

        static DailyRewardCardView Card(RectTransform row, int i, UITheme T)
        {
            var root = B.Child("RewardCard" + i, row); root.sizeDelta = new Vector2(170, 250);
            var glow = B.Img(B.Child("Glow", root), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.4f, 0.6f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 34), new Vector2(250, 250));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var icon = B.Img(B.Child("Icon", root), B.Sp(A.Coin), Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 34), new Vector2(136, 136));
            var amount = B.Text(B.Child("DS_Amount", root), "×100", T.titleFont, null, 56, Cream, FontStyles.Normal);
            B.Place(amount.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -84), new Vector2(170, 76));
            var view = root.gameObject.AddComponent<DailyRewardCardView>();
            B.SetRef(view, "icon", icon); B.SetRef(view, "glow", glow); B.SetRef(view, "amount", amount);
            return view;
        }

        static VfxEffect Fx(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath(name))?.GetComponent<VfxEffect>();

        // ==================================================================== Home button
        static RectTransform BuildHomeButton(RectTransform home, UITheme T, DailyStreakConfig cfg)
        {
            var root = B.Child(ButtonName, home);
            B.Place(root, new Vector2(1f, 0.84f), new Vector2(-140, -430), new Vector2(230, 260)); // mirrors the daily gift (left side)
            var hit = B.Img(root, null, new Color(1f, 1f, 1f, 0f), raycast: true);
            var visual = B.Child("Visual", root); B.Stretch(visual);
            var vg = visual.gameObject.AddComponent<CanvasGroup>();
            var glow = B.Img(B.Child("Glow", visual), B.Sp(PA.Glow), new Color(0.85f, 0.6f, 1f, 0.3f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 24), new Vector2(300, 300));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var pedestal = B.Img(B.Child("Pedestal", visual), B.Sp(A.HomePedestal), Color.white, preserve: true);
            B.Place(pedestal.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 14), new Vector2(214, 214));
            var icon = B.Child("Icon", visual); B.Place(icon, new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(160, 160));
            var flameIcon = B.Img(B.Child("Flame", icon), B.Sp(A.StreakFlame), Color.white, preserve: true); B.Stretch(flameIcon.rectTransform);
            foreach (var (pos, size, dur) in new[] { (new Vector2(-86, 92), 30f, 2.6f), (new Vector2(88, -8), 24f, 3.2f), (new Vector2(-70, -40), 20f, 2.1f) })
                B.Sparkle(visual, PA.Star, pos, size, new Color(1f, 0.88f, 0.55f, 0.9f), dur);
            // the current streak sits on the flame's bulb
            var tag = B.Child("CounterTag", visual); B.Place(tag, new Vector2(0.5f, 0.5f), new Vector2(0, 18), new Vector2(130, 76));
            var count = B.Text(B.Child("DS_HomeCount", tag), "0", T.titleFont, null, 40, Cream, FontStyles.Normal);
            B.Stretch(count.rectTransform);
            var badge = B.Img(B.Child("Badge", visual), B.Sp(A.Notification), Color.white, preserve: true);
            B.Place(badge.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(78, 96), new Vector2(66, 66));
            B.Idle(badge.gameObject, UIIdleMotion.Motion.Pulse, 0.06f, 1.4f);
            var timer = B.Img(B.Child("TimerTag", visual), B.Sp(A.BtnSecondary), Color.white);
            B.Place(timer.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -100), new Vector2(214, 66));
            timer.type = Image.Type.Sliced; timer.pixelsPerUnitMultiplier = 2.6f;
            var timerLabel = B.Text(B.Child("DS_HomeTimer", timer.rectTransform), "00:00:00", T.titleFont, null, 34, Cream, FontStyles.Normal);
            B.Stretch(timerLabel.rectTransform, 18, 8, 18, 6);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = hit; btn.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", visual);
            var view = root.gameObject.AddComponent<DailyStreakHomeButton>();
            B.SetRef(view, "config", cfg);
            B.SetRef(view, "button", btn); B.SetRef(view, "visual", vg); B.SetRef(view, "icon", icon); B.SetRef(view, "glow", glow);
            B.SetRef(view, "badge", badge.gameObject); B.SetRef(view, "counter", count);
            B.SetRef(view, "timerTag", timer.gameObject); B.SetRef(view, "timerLabel", timerLabel);
            UpgradeHomeFlame(root, T);
            return root;
        }

        // ================================================================== animated flame (Home button)
        static string FlameArt(string name) => A.StreakRoot + "/" + name + ".png";

        [MenuItem("Tools/Potion Pals/Daily Streak/Upgrade Home Flame (animated fire, count plate) in SCN_Main", priority = 152)]
        public static void UpgradeHomeFlameMenu() => Debug.Log("[PotionPals] " + UpgradeHomeFlameInMainScene());

        public static string UpgradeHomeFlameInMainScene()
        {
            var active = EditorSceneManager.GetActiveScene();
            string previous = active.path;
            if (previous != PotionPalsPaths.MainScene)
            {
                if (active.isDirty) return "Not upgraded: save " + previous + " first (it has unsaved changes).";
                EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            }
            var scene = EditorSceneManager.GetActiveScene();
            var view = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DailyStreakHomeButton>(true)).FirstOrDefault();
            if (view == null) return "DailyStreakButton not found";
            string log = UpgradeHomeFlame((RectTransform)view.transform, PotionPalsArtPipeline.CreateTheme());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (previous != PotionPalsPaths.MainScene && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            return log;
        }

        /// <summary>
        /// Replaces the static flame of the Home button with a living fire (Tools/ShopArt/draw_streak_flame.ps1 layers driven by
        /// FlameFlicker: outer body, middle tongue, white-hot core, heat glow, rising embers) and puts the streak number on a
        /// deep-purple, gold-rimmed plate at the flame's base so it reads at a glance. The old flame is kept, inactive.
        /// </summary>
        public static string UpgradeHomeFlame(RectTransform buttonRoot, UITheme T)
        {
            var names = new[] { "Streak_Flame_Outer", "Streak_Flame_Mid", "Streak_Flame_Core", "Streak_Count_Plate", "Streak_Ember" };
            var reference = AssetImporter.GetAtPath(A.StreakFlame) as TextureImporter;
            foreach (var n in names)
            {
                var imp = AssetImporter.GetAtPath(FlameArt(n)) as TextureImporter;
                if (imp == null) return "missing " + FlameArt(n) + " (run Tools/ShopArt/draw_streak_flame.ps1)";
                if (imp.textureType == TextureImporterType.Sprite && imp.spriteImportMode == SpriteImportMode.Single) continue;
                if (reference != null) { var ts = new TextureImporterSettings(); reference.ReadTextureSettings(ts); imp.SetTextureSettings(ts); }
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
                imp.mipmapEnabled = false; imp.alphaIsTransparency = true;
                imp.SaveAndReimport();
            }
            var visual = buttonRoot.Find("Visual") as RectTransform;
            var icon = visual != null ? visual.Find("Icon") as RectTransform : null;
            if (icon == null) return "Icon not found under " + buttonRoot.name;
            var oldFlame = icon.Find("Flame"); if (oldFlame != null) oldFlame.gameObject.SetActive(false);
            var old = icon.Find("FireFx"); if (old != null) Object.DestroyImmediate(old.gameObject);

            var fx = B.Child("FireFx", icon); B.Stretch(fx);
            var glowMat = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var glow = B.Img(B.Child("HeatGlow", fx), B.Sp(PA.Glow), new Color(1f, 0.55f, 0.2f, 0.55f), preserve: true);
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -2), new Vector2(236, 236)); glow.material = glowMat; glow.raycastTarget = false;
            var layers = new List<RectTransform>();
            foreach (var n in new[] { "Streak_Flame_Outer", "Streak_Flame_Mid", "Streak_Flame_Core" })
            {
                var img = B.Img(B.Child(n.Replace("Streak_", ""), fx), B.Sp(FlameArt(n)), Color.white, preserve: true);
                var rt = img.rectTransform; img.raycastTarget = false;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f); rt.pivot = new Vector2(0.5f, 0.12f); // sways and stretches from its base
                rt.sizeDelta = new Vector2(170, 170); rt.anchoredPosition = new Vector2(0, 170 * 0.12f); // tall enough to rise above the count plate
                layers.Add(rt);
            }
            var embers = B.Child("Embers", fx); B.Stretch(embers);
            var flicker = fx.gameObject.AddComponent<FlameFlicker>();
            var so = new SerializedObject(flicker);
            var lp = so.FindProperty("layers"); lp.arraySize = layers.Count;
            for (int i = 0; i < layers.Count; i++) lp.GetArrayElementAtIndex(i).objectReferenceValue = layers[i];
            so.FindProperty("glow").objectReferenceValue = glow;
            so.FindProperty("emberRoot").objectReferenceValue = embers;
            so.FindProperty("emberSprite").objectReferenceValue = B.Sp(FlameArt("Streak_Ember"));
            so.FindProperty("emberMaterial").objectReferenceValue = glowMat;
            so.FindProperty("emberOrigin").vector2Value = new Vector2(4f, 62f); // around the tip
            so.ApplyModifiedPropertiesWithoutUndo();

            // the streak number on a deep purple plate at the flame's base (readable over the bright fire)
            var tag = visual.Find("CounterTag") as RectTransform;
            if (tag != null)
            {
                B.Place(tag, new Vector2(0.5f, 0.5f), new Vector2(0, -12), new Vector2(80, 80));
                tag.SetAsLastSibling();
                var badge = visual.Find("Badge"); if (badge != null) badge.SetAsLastSibling(); // the red dot stays on top
                var plate = tag.Find("Plate");
                if (plate == null)
                {
                    var p = B.Img(B.Child("Plate", tag), B.Sp(FlameArt("Streak_Count_Plate")), Color.white, preserve: true);
                    B.Stretch(p.rectTransform); p.raycastTarget = false; p.transform.SetAsFirstSibling();
                }
                var count = tag.GetComponentInChildren<TextMeshProUGUI>(true);
                if (count != null)
                {
                    B.Stretch(count.rectTransform, 10, 12, 10, 8);
                    var typo = count.GetComponent<UITypography>();
                    if (typo != null) { var tso = new SerializedObject(typo); tso.FindProperty("manualOverride").boolValue = true; tso.ApplyModifiedPropertiesWithoutUndo(); }
                    count.enableAutoSizing = true; count.fontSizeMax = 50; count.fontSizeMin = 28; count.fontSize = 50;
                    count.color = Color.white; count.alignment = TextAlignmentOptions.Center;
                }
            }
            return "Home flame upgraded: animated fire + count plate";
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

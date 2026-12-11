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
    /// Daily Magic Rewards setup (idempotent, SCN_Main): generates the art, creates the config asset once (designer edits are kept),
    /// rebuilds Popup_DailyRewards, the Home gift button and the Home coin HUD, wires every reference, then re-applies typography.
    /// Running it again replaces only these three objects — no duplicates, no other scene changes.
    /// </summary>
    public static class PotionPalsDailyRewardBuilder
    {
        public const string ConfigPath = PotionPalsPaths.Root + "/Data/DailyRewards/DRC_DailyMagicRewards.asset";
        public const string PanelName = "Popup_DailyRewards", ButtonName = "DailyRewardButton", HudName = "CoinHud";
        static readonly Color Cream = new Color(1f, 0.94f, 0.84f, 1f);

        [MenuItem("Tools/Potion Pals/Daily Rewards/Build Daily Rewards (Panel, Home Button, Coin HUD)", priority = 141)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static DailyRewardConfig LoadConfig() => AssetDatabase.LoadAssetAtPath<DailyRewardConfig>(ConfigPath);

        public static List<string> BuildAll()
        {
            var log = A.GenerateDaily();
            log.AddRange(PotionPalsShopSkin.Configure()); // the Home reward bag comes from the sprite pack: it must import as a Single sprite first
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
            var T = PotionPalsArtPipeline.CreateTheme();

            // ------------------------------------------------------------------ coin HUD (Home, top right, tucked under the Shop circle)
            S.Kill(homeRt, HudName);
            var hud = BuildCoinHud(homeRt, T);
            var headerShop = homeRt.Find(PotionPalsShopBuilder.HomeButtonName); // a rebuilt bar must stay drawn below the Shop circle
            if (headerShop != null) hud.transform.SetSiblingIndex(headerShop.GetSiblingIndex());

            // ------------------------------------------------------------------ panel (popup layer, after the Settings family)
            var confirm = popupLayer.Find("Popup_ConfirmLeave");
            S.Kill(popupLayer, PanelName);
            var panelRoot = BuildPanel(popupLayer, T, out var panel);
            panelRoot.SetSiblingIndex(confirm != null ? confirm.GetSiblingIndex() + 1 : popupLayer.childCount - 1);
            B.SetRef(panel, "config", cfg);
            B.SetRef(panel, "audioManager", audio);
            B.SetRef(panel, "pool", pool);
            B.SetRef(panel, "burstFx", Fx("VFX_MatchBurst"));
            B.SetRef(panel, "sparkleFx", Fx("VFX_TileUnlock"));
            B.SetRef(panel, "confettiFx", Fx("VFX_ResultConfetti"));
            B.SetRef(panel, "coinHud", hud);
            B.SetRef(panel, "flow", flow);

            // ------------------------------------------------------------------ Home gift button (left, under the logo, beside the cat)
            S.Kill(homeRt, ButtonName);
            var button = BuildHomeButton(homeRt, T);
            B.SetRef(button, "config", cfg);
            B.SetRef(button, "panel", panel);
            B.SetRef(button, "flow", flow);
            B.SetRef(button, "homeScreen", homeGroup);
            var blockers = new[] { "Screen_Victory", "Screen_ApprenticeChest" }.Select(n => popupLayer.Find(n)).Where(t => t != null).Select(t => t.gameObject).ToArray();
            SetArray(button, "blockers", blockers);
            var modals = popupLayer.GetComponentsInChildren<UIPopup>(true).Where(p => p.name != PanelName).ToArray();
            SetArray(button, "modals", modals);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AddRange(PotionPalsTypography.BuildAll());
            log.Add($"Daily Magic Rewards built in {scene.path}: panel, Home button, coin HUD ({blockers.Length} blockers, {modals.Length} modals)");
            return log;
        }

        static VfxEffect Fx(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(V.PrefabPath(name))?.GetComponent<VfxEffect>();

        static DailyRewardConfig EnsureConfig(List<string> log)
        {
            var cfg = LoadConfig();
            if (cfg != null) return cfg; // tuned values are the designer's: never overwritten
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ConfigPath)));
            cfg = ScriptableObject.CreateInstance<DailyRewardConfig>();
            cfg.ApplyDefaults();
            AssetDatabase.CreateAsset(cfg, ConfigPath);
            AssetDatabase.SaveAssets();
            log.Add("Created " + ConfigPath + " (7-day cycle, UTC+7 reset, weighted tables, Grand Magic Chest)");
            return cfg;
        }

        // ==================================================================== coin HUD
        internal static CoinHudView BuildCoinHud(RectTransform home, UITheme T)
        {
            var root = B.Child(HudName, home);
            B.Place(root, new Vector2(1f, 1f), new Vector2(-256, -96), new Vector2(330, 100)); // its right end tucks under the header Shop circle (drawn on top)
            var canvas = root.gameObject.AddComponent<Canvas>(); // raised above the popup layer while coins fly in
            var body = B.Child("Body", root); B.Stretch(body);
            // tidy squared plate: the tray's rounded-rectangle frame (gold rim, deep purple), small corners
            var bg = B.Img(B.Child("Background", body), AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TrayFramePath), Color.white);
            B.Stretch(bg.rectTransform, 30, -6, 0, -6); bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 2.4f;
            var icon = B.Img(B.Child("Icon", body), B.Sp(A.Coin), Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(40, 2), new Vector2(136, 136)); // a big coin over the plate's left end
            var amount = B.Text(B.Child("DR_Coins", body), "0", T.titleFont, null, 44, Cream, FontStyles.Normal, TextAlignmentOptions.Center);
            B.Stretch(amount.rectTransform, 118, 10, 86, 8); // clears the big coin; right inset clears the overlapping Shop circle
            var view = root.gameObject.AddComponent<CoinHudView>();
            B.SetRef(view, "amountText", amount); B.SetRef(view, "icon", icon.rectTransform); B.SetRef(view, "body", body); B.SetRef(view, "raiseCanvas", canvas);
            return view;
        }

        // ==================================================================== Home gift button
        static DailyRewardHomeButton BuildHomeButton(RectTransform home, UITheme T)
        {
            var root = B.Child(ButtonName, home);
            B.Place(root, new Vector2(0f, 0.84f), new Vector2(140, -430), new Vector2(230, 260));
            var hit = B.Img(root, null, new Color(1f, 1f, 1f, 0f), raycast: true); // large touch area
            var visual = B.Child("Visual", root); B.Stretch(visual);
            var vg = visual.gameObject.AddComponent<CanvasGroup>();
            var glow = B.Img(B.Child("Glow", visual), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.45f, 0.35f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 24), new Vector2(300, 300));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            // round pedestal (purple face, gold ring, podium lip) with the reward bag sitting on it — the timer pill hangs below
            var pedestal = B.Img(B.Child("Pedestal", visual), B.Sp(A.HomePedestal), Color.white, preserve: true);
            B.Place(pedestal.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 14), new Vector2(214, 214));
            var gift = B.Child("Gift", visual); B.Place(gift, new Vector2(0.5f, 0.5f), new Vector2(0, 30), new Vector2(160, 160));
            var bag = B.Img(B.Child("Bag", gift), B.Sp(PotionPalsShopSkin.DailyRewardIcon), Color.white, preserve: true);
            B.Stretch(bag.rectTransform);
            foreach (var (pos, size, dur) in new[] { (new Vector2(-88, 96), 34f, 2.4f), (new Vector2(86, -6), 26f, 3.1f) })
                B.Sparkle(visual, PA.Star, pos, size, new Color(1f, 0.88f, 0.55f, 0.9f), dur);
            var badge = B.Img(B.Child("Badge", visual), B.Sp(A.Notification), Color.white, preserve: true);
            B.Place(badge.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(78, 96), new Vector2(66, 66));
            B.Idle(badge.gameObject, UIIdleMotion.Motion.Pulse, 0.06f, 1.4f);
            var free = Tag(visual, "FreeTag", A.BtnPrimary, "DR_Free", "FREE", T, new Vector2(184, 66), new Color(0.42f, 0.22f, 0.08f), out var freeLabel);
            var timer = Tag(visual, "TimerTag", A.BtnSecondary, "DR_HomeTimer", "00:00:00", T, new Vector2(214, 66), Cream, out var timerLabel);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = hit; btn.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", visual);
            var view = root.gameObject.AddComponent<DailyRewardHomeButton>();
            B.SetRef(view, "button", btn); B.SetRef(view, "visual", vg); B.SetRef(view, "giftIcon", gift); B.SetRef(view, "glow", glow);
            B.SetRef(view, "badge", badge.gameObject); B.SetRef(view, "freeTag", free.gameObject); B.SetRef(view, "freeLabel", freeLabel);
            B.SetRef(view, "timerTag", timer.gameObject); B.SetRef(view, "timerLabel", timerLabel);
            return view;
        }

        static RectTransform Tag(RectTransform parent, string name, string sprite, string textName, string text, UITheme T, Vector2 size, Color color, out TextMeshProUGUI label)
        {
            var root = B.Child(name, parent); B.Place(root, new Vector2(0.5f, 0.5f), new Vector2(0, -100), size); // hangs on the pedestal rim
            var bg = B.Img(root, B.Sp(sprite), Color.white); bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 2.6f;
            label = B.Text(B.Child(textName, root), text, T.titleFont, null, 34, color, FontStyles.Normal);
            B.Stretch(label.rectTransform, 18, 8, 18, 6);
            return root;
        }

        // ==================================================================== panel
        static RectTransform BuildPanel(RectTransform layer, UITheme T, out DailyRewardPanel ctrl)
        {
            var root = S.PopupShell(layer, PanelName, new Vector2(940, 1240), "daily_title", T, out var panel, out var header, out var content, out var close);
            panel.anchoredPosition = new Vector2(0, -80);
            var titleTmp = header.Find("ST_Title").GetComponent<TextMeshProUGUI>();
            Object.DestroyImmediate(titleTmp.GetComponent<LocalizedText>()); // the panel sets it per state (daily / grand)
            titleTmp.text = Loc.T("daily_title");
            B.SetRef(root.GetComponent<UIPopup>(), "content", null);           // the panel stages its own areas
            ctrl = root.gameObject.AddComponent<DailyRewardPanel>();
            B.SetRef(ctrl, "popup", root.GetComponent<UIPopup>());
            B.SetRef(ctrl, "title", titleTmp);

            // ---------------- header decoration: Wizard Cat (celebration art) between two magic lanterns, peeking over the panel
            var deco = B.Child("HeaderDecoration", panel); B.Place(deco, new Vector2(0.5f, 1f), new Vector2(0, 150), new Vector2(800, 320));
            deco.SetSiblingIndex(header.GetSiblingIndex());
            foreach (var x in new[] { -300f, 300f })
            {
                var lantern = B.Img(B.Child("Lantern", deco), B.Sp(A.Lantern), Color.white, preserve: true);
                B.Place(lantern.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 10), new Vector2(118, 196));
                B.Idle(lantern.gameObject, UIIdleMotion.Motion.Sway, 4f, 3.2f + (x > 0 ? 0.4f : 0f));
            }
            var cat = B.Img(B.Child("WizardCat", deco), B.Sp(F.CatCelebration), Color.white, preserve: true);
            B.Place(cat.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(330, 330));
            B.Idle(cat.gameObject, UIIdleMotion.Motion.Bob, 7f, 2.8f);
            B.SetRef(ctrl, "cat", cat.rectTransform);
            foreach (var (pos, size, dur) in new[] { (new Vector2(-190, 120), 36f, 2.2f), (new Vector2(200, 90), 30f, 2.9f), (new Vector2(150, 160), 22f, 3.5f) })
                B.Sparkle(deco, PA.Star, pos, size, new Color(1f, 0.88f, 0.55f, 0.95f), dur);

            // ---------------- 7-day track
            var track = B.Child("DailyProgressTrack", content); B.Place(track, new Vector2(0.5f, 1f), new Vector2(0, -258), new Vector2(860, 136));
            var hl = track.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 10; hl.childAlignment = TextAnchor.MiddleCenter; hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
            var dayViews = new DailyRewardDayView[7];
            for (int i = 0; i < 7; i++) dayViews[i] = DayView(track, i + 1, T);
            SetArray(ctrl, "days", dayViews);

            // ---------------- content recess
            var recess = B.Img(B.Child("ContentArea", content), B.Sp(A.SectionBG), Color.white);
            B.Place(recess.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -700), new Vector2(860, 680));
            recess.type = Image.Type.Sliced;
            var area = recess.rectTransform;

            // gifts
            var giftArea = Area(area, "GiftSelectionArea");
            var instruction = Label(giftArea, "DR_Heading", "daily_choose", T.titleFont, 56, new Vector2(0, -64), new Vector2(800, 84));
            var sub = Label(giftArea, "DR_Sub", "daily_choose_sub", T.bodyFont, 38, new Vector2(0, -128), new Vector2(800, 56));
            var gifts = new DailyGiftButtonView[3];
            var giftPos = new[] { new Vector2(-262, -460), new Vector2(0, -400), new Vector2(262, -460) }; // centre a little higher
            for (int i = 0; i < 3; i++) gifts[i] = Gift(giftArea, i, giftPos[i]);
            var openPoint = B.Child("OpenPoint", giftArea); B.Place(openPoint, new Vector2(0.5f, 1f), new Vector2(0, -340), new Vector2(10, 10)); // centre of the purple frame (680 high)
            B.SetRef(ctrl, "giftArea", giftArea.GetComponent<CanvasGroup>());
            B.SetRef(ctrl, "instruction", instruction); B.SetRef(ctrl, "subtext", sub);
            SetArray(ctrl, "gifts", gifts);
            B.SetRef(ctrl, "openPoint", openPoint);

            // reveal
            var reveal = Area(area, "RewardRevealArea");
            var rTitle = Label(reveal, "DR_Heading", "daily_your_reward", T.titleFont, 56, new Vector2(0, -64), new Vector2(800, 84));
            var rSub = Label(reveal, "DR_Sub", "daily_grand_sub", T.bodyFont, 38, new Vector2(0, -128), new Vector2(800, 56));
            var row = B.Child("RewardRow", reveal); B.Place(row, new Vector2(0.5f, 1f), new Vector2(0, -330), new Vector2(820, 300)); // icon + amount centred in the frame
            var rl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            rl.spacing = 6; rl.childAlignment = TextAnchor.MiddleCenter; rl.childControlWidth = rl.childControlHeight = false; rl.childForceExpandWidth = rl.childForceExpandHeight = false;
            var cards = new DailyRewardCardView[5];
            for (int i = 0; i < cards.Length; i++) cards[i] = Card(row, i, T);
            B.SetRef(ctrl, "revealArea", reveal.GetComponent<CanvasGroup>());
            B.SetRef(ctrl, "revealTitle", rTitle); B.SetRef(ctrl, "revealSub", rSub);
            SetArray(ctrl, "cards", cards);
            B.SetRef(ctrl, "cardRow", row);

            // claimed
            var claimed = Area(area, "ClaimedStateArea");
            var check = B.Img(B.Child("ClaimedIcon", claimed), B.Sp(A.BadgeOn), Color.white, preserve: true);
            B.Place(check.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -150), new Vector2(150, 150));
            var cLabel = Label(claimed, "DR_Heading", "daily_claimed", T.titleFont, 56, new Vector2(0, -290), new Vector2(800, 84));
            var cd = Label(claimed, "DR_Timer", "", T.titleFont, 44, new Vector2(0, -430), new Vector2(800, 150));
            cd.textWrappingMode = TextWrappingModes.Normal; cd.lineSpacing = -10;
            var tomorrow = Label(claimed, "DR_Sub", "daily_tomorrow", T.bodyFont, 38, new Vector2(0, -580), new Vector2(800, 56));
            B.SetRef(ctrl, "claimedArea", claimed.GetComponent<CanvasGroup>());
            B.SetRef(ctrl, "claimedLabel", cLabel); B.SetRef(ctrl, "countdown", cd); B.SetRef(ctrl, "tomorrowLabel", tomorrow);

            // ---------------- footer: message + Continue (outside the staggered content)
            var msg = B.Text(B.Child("DR_Message", panel), "", T.bodyFont, null, 30, Cream, FontStyles.Normal);
            B.Place(msg.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 214), new Vector2(860, 56));
            msg.textWrappingMode = TextWrappingModes.Normal;
            B.SetRef(ctrl, "message", msg);
            var cont = S.ButtonShell(panel, "ContinueButton", A.BtnPrimary, new Vector2(520, 150));
            B.Place(cont, new Vector2(0.5f, 0f), new Vector2(0, 112), new Vector2(520, 150));
            var cl = B.Text(B.Child("ST_Primary", cont.Find("Body") as RectTransform), Loc.T("daily_continue"), T.titleFont, null, 56, new Color(0.42f, 0.22f, 0.08f), FontStyles.Normal);
            B.Stretch(cl.rectTransform, 40, 24, 40, 12);
            var clLoc = cl.gameObject.AddComponent<LocalizedText>();
            var so = new SerializedObject(clLoc); so.FindProperty("key").stringValue = "daily_continue"; so.ApplyModifiedPropertiesWithoutUndo();
            B.SetRef(ctrl, "continueButton", cont.GetComponent<Button>());

            // ---------------- coin fly layer (pooled coins, above the panel)
            var fly = B.Child("CoinFlyLayer", root); B.Stretch(fly);
            var coins = new Image[12];
            for (int i = 0; i < coins.Length; i++)
            {
                coins[i] = B.Img(B.Child("FlyCoin", fly), B.Sp(A.Coin), Color.white, preserve: true);
                B.Place(coins[i].rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(84, 84));
                coins[i].gameObject.SetActive(false);
            }
            B.SetRef(ctrl, "flyLayer", fly);
            SetArray(ctrl, "flyCoins", coins);

            // ---------------- sprites
            B.SetRef(ctrl, "giftBody", B.Sp(PotionPalsShopSkin.DailyRewardIcon)); B.SetRef(ctrl, "giftLid", null); // reward bag, no lid
            B.SetRef(ctrl, "chestClosed", B.Sp(F.ChestClosed)); B.SetRef(ctrl, "chestOpen", B.Sp(F.ChestOpen));
            B.SetRef(ctrl, "coinIcon", B.Sp(A.Coin));
            B.SetRef(ctrl, "undoIcon", B.Sp(F.IconUndo)); B.SetRef(ctrl, "shuffleIcon", B.Sp(F.IconShuffle)); B.SetRef(ctrl, "magicIcon", B.Sp(F.IconMagic));
            return root;
        }

        static RectTransform Area(RectTransform parent, string name)
        {
            var a = B.Child(name, parent); B.Stretch(a);
            a.gameObject.AddComponent<CanvasGroup>();
            return a;
        }

        static TextMeshProUGUI Label(RectTransform parent, string name, string key, TMP_FontAsset font, float size, Vector2 pos, Vector2 box)
        {
            var t = B.Text(B.Child(name, parent), string.IsNullOrEmpty(key) ? "" : Loc.T(key), font, null, size, Cream, FontStyles.Normal);
            B.Place(t.rectTransform, new Vector2(0.5f, 1f), pos, box);
            return t;
        }

        static DailyRewardDayView DayView(RectTransform track, int day, UITheme T)
        {
            var root = B.Child("Day" + day, track); root.sizeDelta = new Vector2(112, 132);
            var visual = B.Child("Visual", root); B.Stretch(visual);
            var glow = B.Img(B.Child("Glow", visual), B.Sp(PA.Glow), new Color(1f, 0.85f, 0.45f, 0.45f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(190, 190));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var bg = B.Img(B.Child("Background", visual), B.Sp(A.DayFuture), Color.white); B.Stretch(bg.rectTransform);
            var label = B.Text(B.Child("DR_Day", visual), Loc.T("day_short", day), T.titleFont, null, 30, Cream, FontStyles.Normal);
            B.Stretch(label.rectTransform, 6, 14, 6, 10);
            label.textWrappingMode = TextWrappingModes.Normal; label.lineSpacing = -28;
            var chest = B.Img(B.Child("ChestIcon", visual), B.Sp(F.ChestClosed), Color.white, preserve: true);
            B.Place(chest.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(98, 98));
            var check = B.Img(B.Child("Check", visual), B.Sp(A.BadgeOn), Color.white, preserve: true);
            B.Place(check.rectTransform, new Vector2(0.84f, 0.14f), Vector2.zero, new Vector2(48, 48));
            var view = root.gameObject.AddComponent<DailyRewardDayView>();
            B.SetRef(view, "background", bg); B.SetRef(view, "label", label); B.SetRef(view, "check", check); B.SetRef(view, "chestIcon", chest);
            B.SetRef(view, "glow", glow); B.SetRef(view, "visual", visual);
            B.SetRef(view, "completedSprite", B.Sp(A.DayCompleted)); B.SetRef(view, "currentSprite", B.Sp(A.DayCurrent));
            B.SetRef(view, "futureSprite", B.Sp(A.DayFuture)); B.SetRef(view, "grandSprite", B.Sp(A.DayGrand));
            view.Set(day, DailyDayState.Future, day == 7, false);
            return view;
        }

        static DailyGiftButtonView Gift(RectTransform parent, int index, Vector2 pos)
        {
            var root = B.Child("MysteryGift" + (index == 0 ? "Left" : index == 1 ? "Center" : "Right"), parent);
            B.Place(root, new Vector2(0.5f, 1f), pos, new Vector2(250, 250));
            var hit = B.Img(root, null, new Color(1f, 1f, 1f, 0f), raycast: true);               // generous touch target
            var group = root.gameObject.AddComponent<CanvasGroup>();
            var shadow = B.Img(B.Child("Shadow", root), B.Sp(PA.Glow), new Color(0.05f, 0.02f, 0.1f, 0.45f));
            B.Place(shadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -104), new Vector2(230, 64)); shadow.preserveAspect = false;
            var glow = B.Img(B.Child("Glow", root), B.Sp(PA.Glow), new Color(1f, 0.8f, 0.45f, 0.22f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(330, 330));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var ring = B.Img(B.Child("HighlightRing", root), B.Sp(A.HighlightRing), new Color(1f, 0.86f, 0.5f, 0f), preserve: true);
            B.Place(ring.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(300, 300));
            ring.gameObject.SetActive(false);
            var visual = B.Child("Visual", root); B.Place(visual, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(250, 250));
            // the mystery gift is the purple reward bag (same art as the Home button); the Grand Chest swaps in on day 7
            var body = B.Img(B.Child("Body", visual), B.Sp(PotionPalsShopSkin.DailyRewardIcon), Color.white, preserve: true);
            B.Place(body.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(250, 250));
            var lid = B.Img(B.Child("Lid", visual), B.Sp(A.GiftLid), Color.white, preserve: true);   // unused by the bag (kept for an optional lid art)
            B.Place(lid.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 58), new Vector2(240, 147));
            lid.gameObject.SetActive(false);
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = hit; btn.transition = Selectable.Transition.None;
            var view = root.gameObject.AddComponent<DailyGiftButtonView>();
            B.SetRef(view, "button", btn); B.SetRef(view, "group", group); B.SetRef(view, "visual", visual); B.SetRef(view, "body", body);
            B.SetRef(view, "lid", lid.rectTransform); B.SetRef(view, "lidImage", lid); B.SetRef(view, "ring", ring); B.SetRef(view, "glow", glow);
            B.SetRef(view, "shadow", shadow);
            var so = new SerializedObject(view); so.FindProperty("index").intValue = index; so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        static DailyRewardCardView Card(RectTransform row, int i, UITheme T)
        {
            var root = B.Child("RewardCard" + i, row); root.sizeDelta = new Vector2(158, 250);
            var glow = B.Img(B.Child("Glow", root), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.4f, 0.6f));
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 34), new Vector2(240, 240));
            glow.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var icon = B.Img(B.Child("Icon", root), B.Sp(A.Coin), Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 34), new Vector2(132, 132));
            var amount = B.Text(B.Child("DR_Amount", root), "×100", T.titleFont, null, 52, Cream, FontStyles.Normal);
            B.Place(amount.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, -82), new Vector2(158, 76));
            var view = root.gameObject.AddComponent<DailyRewardCardView>();
            B.SetRef(view, "icon", icon); B.SetRef(view, "glow", glow); B.SetRef(view, "amount", amount);
            return view;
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

using System.Collections.Generic;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Phase completion reward screen (Screen_ApprenticeChest) – premium layout:
    /// <list type="bullet">
    /// <item>Header: PHASE COMPLETED / Magical Rewards! / Phase n.</item>
    /// <item>Chest staging in the middle (glow, inner light, PR_SpawnPoint inside the chest: every reward flies from there).</item>
    /// <item>Title section (badge + halo + ring, NEW TITLE UNLOCKED, name, description) and YOUR REWARDS cards
    /// (PF_PhaseRewardCard, laid out at runtime from the real reward list), "collected" line, CONTINUE.</item>
    /// <item>PR_FxLayer (pooled sparkles), PR_FlyLayer (pooled flying rewards, never masked), PR_SkipCatcher.</item>
    /// </list>
    /// Idempotent: the generated PR_* objects are rebuilt; the legacy banner / panel / badge are only deactivated.
    /// </summary>
    public static class PotionPalsPhaseRewardBuilder
    {
        public const string CardPrefab = B.UIPrefabs + "/PF_PhaseRewardCard.prefab";

        [MenuItem("Tools/Potion Pals/Phase Reward/Upgrade Phase Reward Screen (SCN_Main)", priority = 41)]
        public static void UpgradeMenu() => Debug.Log("[PotionPals] " + UpgradeInMainScene());

        /// <summary>Opens SCN_Main when needed (refuses to discard unsaved changes of another scene), upgrades and saves.</summary>
        public static string UpgradeInMainScene()
        {
            var active = EditorSceneManager.GetActiveScene();
            string previous = active.path;
            if (previous != PotionPalsPaths.MainScene)
            {
                if (active.isDirty) return "Not upgraded: save " + previous + " first (it has unsaved changes).";
                EditorSceneManager.OpenScene(PotionPalsPaths.MainScene, OpenSceneMode.Single);
            }
            var scene = EditorSceneManager.GetActiveScene();
            var ctrl = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ApprenticeChestController>(true)).FirstOrDefault();
            if (ctrl == null) return "Screen_ApprenticeChest not found in SCN_Main";
            var audio = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<AudioManager>(true)).FirstOrDefault();
            string log = Upgrade((RectTransform)ctrl.transform, audio);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            if (previous != PotionPalsPaths.MainScene && !string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            return log;
        }

        public static string Upgrade(RectTransform screen, AudioManager audio)
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(PotionPalsArtPipeline.ThemePath);
            var glowMat = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlow);
            var ctrl = screen.GetComponent<ApprenticeChestController>();
            var safe = (RectTransform)screen.Find("SafeArea");
            var chest = (RectTransform)safe.Find("Chest");
            var log = new List<string>();

            void Kill(Transform parent, string name) { var t = parent.Find(name); if (t != null) Object.DestroyImmediate(t.gameObject); }
            foreach (var n in new[] { "PR_Header", "PR_Title", "PR_RewardsLabel", "PR_Cards", "PR_Collected" }) Kill(safe, n);
            foreach (var n in new[] { "PR_SkipCatcher", "PR_FxLayer", "PR_FlyLayer" }) Kill(screen, n);
            foreach (var n in new[] { "PR_SpawnPoint", "PR_InnerGlow" }) Kill(chest, n);
            // legacy pieces replaced by the new layout: deactivated, never deleted (references stay valid)
            foreach (var n in new[] { "TitleRoot", "Badge", "Rewards" }) { var t = safe.Find(n); if (t != null) t.gameObject.SetActive(false); }

            TextMeshProUGUI Txt(RectTransform parent, string name, string text, string style, Vector2 anchor, Vector2 pos, Vector2 size, bool wrap = false)
            {
                var t = B.Text(B.Child(name, parent), text, theme.titleFont, null, 40, Color.white, FontStyles.Normal);
                B.Place(t.rectTransform, anchor, pos, size);
                t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                var tag = t.gameObject.AddComponent<UITypography>();
                tag.Set(theme, style); tag.Apply();
                t.alignment = TextAlignmentOptions.Center;
                return t;
            }
            Image Img(RectTransform parent, string name, Sprite s, Vector2 pos, Vector2 size, Color c, Material m = null, bool preserve = true)
            {
                var img = B.Img(B.Child(name, parent), s, c, preserve: preserve);
                B.Place(img.rectTransform, new Vector2(0.5f, 0.5f), pos, size);
                img.raycastTarget = false;
                if (m != null) img.material = m;
                return img;
            }
            var mid = new Vector2(0.5f, 0.5f);

            // ---------------- header
            var header = B.Child("PR_Header", safe); B.Place(header, new Vector2(0.5f, 0.885f), Vector2.zero, new Vector2(1000, 260));
            var phaseLabel = Txt(header, "PR_Phase", "PHASE COMPLETED", "LoadingPercent", mid, new Vector2(0, 84), new Vector2(900, 70));
            phaseLabel.characterSpacing = 6;
            var heading = Txt(header, "PR_Heading", "Magical Rewards!", "HeadingLarge", mid, new Vector2(0, 8), new Vector2(1000, 120));
            var phaseName = Txt(header, "PR_PhaseName", "Phase 1", "BodyCream", mid, new Vector2(0, -74), new Vector2(900, 60));

            // ---------------- chest staging: inner light + the spawn point inside the open chest
            chest.SetAsLastSibling();
            var inner = Img(chest, "PR_InnerGlow", B.Sp(PA.Glow), new Vector2(0, 46), new Vector2(340, 340), new Color(1f, 0.86f, 0.5f, 0f), glowMat);
            var spawn = B.Child("PR_SpawnPoint", chest); B.Place(spawn, mid, new Vector2(0, 40), new Vector2(20, 20));
            var prompt = safe.Find("PromptTMP");
            if (prompt != null) prompt.SetAsLastSibling();

            // ---------------- title section (badge, halo, ring, labels)
            var title = B.Child("PR_Title", safe); B.Place(title, new Vector2(0.5f, 0.62f), Vector2.zero, new Vector2(1000, 560));
            var badge = B.Child("TitleBadge", title); B.Place(badge, mid, new Vector2(0, 118), new Vector2(240, 240));
            var halo = Img(badge, "Halo", B.Sp(PA.Glow), Vector2.zero, new Vector2(500, 500), new Color(1f, 0.8f, 0.45f, 0f), glowMat);
            var ring = Img(badge, "Ring", B.Sp(PA.Ring), Vector2.zero, new Vector2(320, 320), new Color(1f, 0.86f, 0.55f, 0f), glowMat);
            var badgeIcon = Img(badge, "Icon", B.Sp(PotionPalsFtueBuilder.Badge), Vector2.zero, new Vector2(240, 240), Color.white);
            var newTitle = Txt(title, "PR_NewTitle", "NEW TITLE UNLOCKED", "LoadingPercent", mid, new Vector2(0, -36), new Vector2(940, 62));
            newTitle.characterSpacing = 4;
            var titleName = Txt(title, "PR_TitleName", "Apprentice Wizard", "FantasyTitle", mid, new Vector2(0, -112), new Vector2(940, 84));
            var titleDesc = Txt(title, "PR_TitleDesc", "Your magical journey has just begun!", "BodyCream", mid, new Vector2(0, -186), new Vector2(980, 60));

            // ---------------- rewards
            var rewardsLabel = Txt(safe, "PR_RewardsLabel", "YOUR REWARDS", "NumericCounter", new Vector2(0.5f, 0.462f), Vector2.zero, new Vector2(900, 60));
            rewardsLabel.characterSpacing = 6;
            var cards = B.Child("PR_Cards", safe); B.Place(cards, new Vector2(0.5f, 0.352f), Vector2.zero, new Vector2(1000, 310));
            var collected = Txt(safe, "PR_Collected", "Your rewards have been collected.", "BodyCream", new Vector2(0.5f, 0.245f), Vector2.zero, new Vector2(960, 60));
            var cardPrefab = BuildCardPrefab(theme, glowMat, log);

            // ---------------- continue: a little higher, clear of the bottom edge
            var cont = (RectTransform)safe.Find("ContinueButton");
            B.Place(cont, new Vector2(0.5f, 0.15f), Vector2.zero, new Vector2(600, 172));
            cont.SetAsLastSibling();
            var contLabel = cont.GetComponentInChildren<TextMeshProUGUI>(true);

            // ---------------- layers: skip catcher (under the chest / buttons), sparkles, flying rewards (top)
            var dim = screen.Find("DimOverlay");
            var skip = B.Img(B.Child("PR_SkipCatcher", screen), null, new Color(0, 0, 0, 0), raycast: true); B.Stretch(skip.rectTransform);
            skip.transform.SetSiblingIndex(dim != null ? dim.GetSiblingIndex() + 1 : 1);
            var skipBtn = skip.gameObject.AddComponent<Button>(); skipBtn.transition = Selectable.Transition.None;
            skip.gameObject.SetActive(false);
            var fx = B.Child("PR_FxLayer", screen); B.Stretch(fx);
            var fly = B.Child("PR_FlyLayer", screen); B.Stretch(fly);
            var flash = screen.Find("GoldenFlash"); if (flash != null) flash.SetAsLastSibling(); // the flash covers everything for 0.1 s

            // ---------------- background: same darkness as the main menu, slightly deeper behind the reward area
            var dimImg = dim != null ? dim.GetComponent<Image>() : null;
            if (dimImg != null) dimImg.color = new Color(0.06f, 0.02f, 0.12f, 0.66f); // calmer rays: the rewards stand out

            // ---------------- wiring
            var so = new SerializedObject(ctrl);
            void R(string f, Object v) { var p = so.FindProperty(f); if (p == null) { log.Add("missing field " + f); return; } p.objectReferenceValue = v; }
            R("phaseLabel", phaseLabel); R("heading", heading); R("phaseName", phaseName);
            R("rewardSpawnPoint", spawn); R("chestInnerGlow", inner);
            R("titleBadge", badge); R("titleBadgeIcon", badgeIcon); R("titleHalo", halo); R("titleRing", ring);
            R("newTitleLabel", newTitle); R("titleName", titleName); R("titleDescription", titleDesc);
            R("rewardsLabel", rewardsLabel); R("cardsRow", cards); R("cardPrefab", cardPrefab); R("collectedLabel", collected);
            R("continueLabel", contLabel);
            R("flyLayer", fly); R("fxLayer", fx); R("sparkleSprite", B.Sp(PA.Star)); R("sparkleMaterial", glowMat); R("skipButton", skipBtn);
            if (audio != null) R("audioManager", audio);
            var icons = so.FindProperty("boosterIcons"); icons.arraySize = 3;
            icons.GetArrayElementAtIndex(0).objectReferenceValue = B.Sp(PotionPalsFtueBuilder.IconUndo);
            icons.GetArrayElementAtIndex(1).objectReferenceValue = B.Sp(PotionPalsFtueBuilder.IconShuffle);
            icons.GetArrayElementAtIndex(2).objectReferenceValue = B.Sp(PotionPalsFtueBuilder.IconMagic);
            so.FindProperty("phaseNumber").intValue = Mathf.Max(1, ProgressRules.TutorialLevelCount / 4);
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add("Phase reward screen upgraded (" + screen.name + ")");
            return string.Join("\n", log);
        }

        /// <summary>PF_PhaseRewardCard: glow, gold-rimmed deep-purple card, icon, ×amount, localized name.</summary>
        private static RewardCardView BuildCardPrefab(UITheme theme, Material glowMat, List<string> log)
        {
            var root = B.NewRect("PF_PhaseRewardCard", null);
            root.sizeDelta = new Vector2(250, 300);
            var group = root.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;
            var glow = B.Img(B.Child("RewardGlow", root), B.Sp(PA.Glow), new Color(1f, 0.82f, 0.45f, 0.35f), preserve: true);
            B.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(380, 380)); glow.material = glowMat; glow.raycastTarget = false;
            var bg = B.Img(B.Child("CardBackground", root), AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.TraySlotPath), Color.white);
            B.Stretch(bg.rectTransform); bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 1.6f; bg.raycastTarget = false;
            var icon = B.Img(B.Child("RewardIcon", root), null, Color.white, preserve: true);
            B.Place(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 48), new Vector2(150, 150)); icon.raycastTarget = false;
            TextMeshProUGUI Txt(string name, string text, string style, Vector2 pos, Vector2 size)
            {
                var t = B.Text(B.Child(name, root), text, theme.titleFont, null, 40, Color.white, FontStyles.Normal);
                B.Place(t.rectTransform, new Vector2(0.5f, 0.5f), pos, size);
                var tag = t.gameObject.AddComponent<UITypography>(); tag.Set(theme, style); tag.Apply();
                t.alignment = TextAlignmentOptions.Center;
                return t;
            }
            var amount = Txt("PR_Amount", "×2", "BoosterCounter", new Vector2(0, -52), new Vector2(220, 60));
            var name = Txt("PR_ItemName", "Undo", "SettingsLabel", new Vector2(0, -104), new Vector2(226, 46));
            var view = root.gameObject.AddComponent<RewardCardView>();
            var so = new SerializedObject(view);
            so.FindProperty("group").objectReferenceValue = group; so.FindProperty("background").objectReferenceValue = bg;
            so.FindProperty("glow").objectReferenceValue = glow; so.FindProperty("icon").objectReferenceValue = icon;
            so.FindProperty("amount").objectReferenceValue = amount; so.FindProperty("rewardName").objectReferenceValue = name;
            so.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, CardPrefab);
            Object.DestroyImmediate(root.gameObject);
            log.Add("Prefab " + CardPrefab);
            return prefab.GetComponent<RewardCardView>();
        }
    }
}

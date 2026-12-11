using System.Collections.Generic;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Presentation;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using A = PotionPals.EditorTools.PotionPalsSettingsArt;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using V = PotionPals.EditorTools.PotionPalsVfxBuilder;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Premium Settings redesign + Home polish (idempotent, SCN_Main only):
    /// <list type="number">
    /// <item>Generates the 22 Settings sprites (<see cref="PotionPalsSettingsArt"/>).</item>
    /// <item>Replaces Popup_Settings with the new panel (round Music / Sound / Haptics / Alerts switches, Language row,
    /// Feedback + Home row, RESUME/DONE, version) and adds Popup_Language + Popup_ConfirmLeave — new sprites only.</item>
    /// <item>Rewires GameFlowController / HomeScreenController / GameFeedbackController to the new controller.</item>
    /// <item>Home: Wizard Cat tucked behind the cauldron rim (gentle float), sparkles, localized + larger tagline,
    /// periodic shine on the LEVEL button, version from Application.version.</item>
    /// <item>Localization keys on booster names / "Tap to continue"; typography re-applied.</item>
    /// </list>
    /// </summary>
    public static class PotionPalsSettingsBuilder
    {
        static readonly Color Cream = new Color(1f, 0.94f, 0.84f, 1f);

        [MenuItem("Tools/Potion Pals/Settings/Build Settings & Home Polish", priority = 121)]
        public static void BuildMenu() => Debug.Log("[PotionPals] " + string.Join("\n", BuildAll()));

        public static List<string> BuildAll()
        {
            var log = PotionPalsSettingsArt.Generate();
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
            var T = PotionPalsArtPipeline.CreateTheme();

            // ------------------------------------------------------------------ popups
            int insertAt = popupLayer.Find("Popup_Settings") != null ? popupLayer.Find("Popup_Settings").GetSiblingIndex() : popupLayer.childCount;
            foreach (var n in new[] { "Popup_Settings", "Popup_Language", "Popup_ConfirmLeave" }) Kill(popupLayer, n);
            var settings = BuildSettings(popupLayer, T, out var ctrl);
            settings.SetSiblingIndex(Mathf.Min(insertAt, popupLayer.childCount - 1));
            var language = BuildLanguage(popupLayer, T, out var en, out var vi, out var enCheck, out var viCheck);
            language.SetSiblingIndex(settings.GetSiblingIndex() + 1);
            var confirm = BuildConfirm(popupLayer, T, out var cancel, out var leave);
            confirm.SetSiblingIndex(language.GetSiblingIndex() + 1);
            B.SetRef(ctrl, "languagePopup", language.GetComponent<UIPopup>());
            B.SetRef(ctrl, "englishButton", en); B.SetRef(ctrl, "vietnameseButton", vi);
            B.SetRef(ctrl, "englishCheck", enCheck); B.SetRef(ctrl, "vietnameseCheck", viCheck);
            B.SetRef(ctrl, "confirmPopup", confirm.GetComponent<UIPopup>());
            B.SetRef(ctrl, "confirmCancelButton", cancel); B.SetRef(ctrl, "confirmLeaveButton", leave);
            B.SetRef(ctrl, "audioManager", audio);

            // ------------------------------------------------------------------ rewiring
            var popup = settings.GetComponent<UIPopup>();
            B.SetRef(systems.GetComponent<GameFlowController>(), "settings", ctrl);
            B.SetRef(systems.GetComponent<GameFeedbackController>(), "settingsPopup", popup);
            var home = uiRoot.GetComponentsInChildren<HomeScreenController>(true).First();
            B.SetRef(home, "settingsPopup", popup);
            B.SetRef(home, "settingsController", ctrl);

            // ------------------------------------------------------------------ home polish + localization hooks
            HomePolish(home.transform as RectTransform, log);
            Localize(uiRoot, log);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AddRange(PotionPalsTypography.BuildAll());
            log.Add("Settings redesign built in " + scene.path);
            return log;
        }

        // ==================================================================== settings panel
        static RectTransform BuildSettings(RectTransform layer, UITheme T, out SettingsController ctrl)
        {
            var root = PopupShell(layer, "Popup_Settings", new Vector2(940, 1040), "settings_title", T, out var panel, out var header, out var content, out var close);
            ctrl = root.gameObject.AddComponent<SettingsController>();
            B.SetRef(ctrl, "popup", root.GetComponent<UIPopup>());
            B.SetRef(ctrl, "header", header);

            // switches row (on a recessed section); Alerts is hidden at runtime → the layout recentres the other three
            var section = B.Img(B.Child("Section_Switches", content), B.Sp(A.SectionBG), Color.white);
            B.Place(section.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -256), new Vector2(840, 332));
            var row = B.Child("Switches", section.rectTransform); B.Stretch(row, 20, 10, 20, 10);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter; h.spacing = 40; h.childControlWidth = h.childControlHeight = false;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var music = Switch(row, "Music", A.IconMusic, "music", T);
            var sound = Switch(row, "Sound", A.IconSound, "sound", T);
            var haptics = Switch(row, "Haptics", A.IconHaptics, "haptics", T);
            var alerts = Switch(row, "Alerts", A.IconAlerts, "alerts", T);
            B.SetRef(ctrl, "musicToggle", music); B.SetRef(ctrl, "soundToggle", sound);
            B.SetRef(ctrl, "hapticsToggle", haptics); B.SetRef(ctrl, "alertsToggle", alerts);

            // Language row
            var lang = RowButton(content, "LanguageButton", A.BtnSecondary, A.IconLanguage, "language", T, new Vector2(840, 140));
            B.Place(lang, new Vector2(0.5f, 1f), new Vector2(0, -516), new Vector2(840, 140));
            Squarer(lang); // corners like the Home LEVEL button
            var value = B.Text(B.Child("ST_Value", lang), "English", T.titleFont, null, 40, Cream, FontStyles.Normal, TextAlignmentOptions.MidlineRight);
            B.Place(value.rectTransform, new Vector2(1f, 0.5f), new Vector2(-250, 6), new Vector2(330, 80));
            value.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var arrow = B.Img(B.Child("Arrow", lang), B.Sp(A.IconArrow), Color.white, preserve: true);
            B.Place(arrow.rectTransform, new Vector2(1f, 0.5f), new Vector2(-60, 6), new Vector2(56, 56));
            B.SetRef(ctrl, "languageButton", lang.GetComponent<Button>());
            B.SetRef(ctrl, "languageValue", value);

            // Feedback + Home row (Feedback hidden without a configured URL; Home only in-game)
            var secondary = B.Child("SecondaryRow", content);
            B.Place(secondary, new Vector2(0.5f, 1f), new Vector2(0, -676), new Vector2(840, 128));
            var hs = secondary.gameObject.AddComponent<HorizontalLayoutGroup>();
            hs.spacing = 24; hs.childControlWidth = hs.childControlHeight = true; hs.childForceExpandWidth = hs.childForceExpandHeight = true;
            var feedback = RowButton(secondary, "FeedbackButton", A.BtnSecondary, A.IconFeedback, "feedback", T, new Vector2(408, 128));
            var homeBtn = RowButton(secondary, "HomeButton", A.BtnSecondary, A.IconHome, "home", T, new Vector2(408, 128));
            B.SetRef(ctrl, "secondaryRow", secondary);
            B.SetRef(ctrl, "feedbackButton", feedback.GetComponent<Button>());
            B.SetRef(ctrl, "homeButton", homeBtn.GetComponent<Button>());

            // primary CTA (gold) + version
            var primary = ButtonShell(content, "PrimaryButton", A.BtnPrimary, new Vector2(600, 176));
            B.Place(primary, new Vector2(0.5f, 1f), new Vector2(0, -856), new Vector2(600, 176));
            var pl = B.Text(B.Child("ST_Primary", primary.Find("Body") as RectTransform), "RESUME", T.titleFont, null, 64, new Color(0.42f, 0.22f, 0.08f), FontStyles.Normal);
            B.Stretch(pl.rectTransform, 40, 26, 40, 14);
            var plLoc = pl.gameObject.AddComponent<LocalizedText>(); SetKey(plLoc, "resume");
            B.SetRef(ctrl, "primaryButton", primary.GetComponent<Button>());
            B.SetRef(ctrl, "primaryLabel", plLoc);
            var version = B.Text(B.Child("ST_Version", content), "Version 0.1.0", T.bodyFont, null, 28, new Color(0.85f, 0.78f, 0.95f, 0.85f), FontStyles.Normal);
            B.Place(version.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 44), new Vector2(600, 44));
            B.SetRef(ctrl, "versionText", version);
            return root;
        }

        static SettingsToggleButton Switch(RectTransform parent, string name, string icon, string key, UITheme T)
        {
            var root = B.Child("Switch_" + name, parent); root.sizeDelta = new Vector2(198, 278); // +12.5 % (polish V5)
            var visual = B.Child("Visual", root); B.Place(visual, new Vector2(0.5f, 1f), new Vector2(0, -99), new Vector2(198, 198));
            var baseImg = B.Img(B.Child("Base", visual), B.Sp(A.CircleBase), Color.white, raycast: true, preserve: true); B.Stretch(baseImg.rectTransform);
            var ic = B.Img(B.Child("Icon", visual), B.Sp(icon), Color.white, preserve: true);
            B.Place(ic.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 7), new Vector2(126, 126));
            var badge = B.Img(B.Child("Badge", visual), B.Sp(A.BadgeOn), Color.white, preserve: true);
            B.Place(badge.rectTransform, new Vector2(0.85f, 0.17f), Vector2.zero, new Vector2(72, 72)); // on the ring, bottom-right
            var label = B.Text(B.Child("ST_Label", root), name, T.bodyFont, null, 34, Cream, FontStyles.Normal);
            B.Place(label.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 32), new Vector2(230, 58));
            SetKey(label.gameObject.AddComponent<LocalizedText>(), key);
            var button = root.gameObject.AddComponent<Button>(); button.targetGraphic = baseImg; button.transition = Selectable.Transition.None;
            var view = root.gameObject.AddComponent<SettingsToggleButton>();
            B.SetRef(view, "button", button); B.SetRef(view, "visual", visual); B.SetRef(view, "icon", ic); B.SetRef(view, "badge", badge);
            B.SetRef(view, "badgeOn", B.Sp(A.BadgeOn)); B.SetRef(view, "badgeOff", B.Sp(A.BadgeOff));
            return view;
        }

        /// <summary>Button with a Body child (pressed by UIButtonFeedback) using one of the new 9-slice button sprites.</summary>
        internal static RectTransform ButtonShell(RectTransform parent, string name, string sprite, Vector2 size)
        {
            var root = B.Child(name, parent); root.sizeDelta = size;
            var body = B.Child("Body", root); B.Stretch(body);
            var img = B.Img(body, B.Sp(sprite), Color.white, raycast: true);
            img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.4f;
            var btn = root.gameObject.AddComponent<Button>(); btn.targetGraphic = img; btn.transition = Selectable.Transition.None;
            var fb = root.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", body);
            return root;
        }

        static RectTransform RowButton(RectTransform parent, string name, string sprite, string icon, string key, UITheme T, Vector2 size)
        {
            var root = ButtonShell(parent, name, sprite, size);
            var body = root.Find("Body") as RectTransform;
            var ic = B.Img(B.Child("Icon", body), B.Sp(icon), Color.white, preserve: true);
            B.Place(ic.rectTransform, new Vector2(0f, 0.5f), new Vector2(78, 6), new Vector2(70, 70));
            var label = B.Text(B.Child("ST_Button", body), key, T.titleFont, null, 44, Cream, FontStyles.Normal,
                               icon == A.IconLanguage ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
            if (icon == A.IconLanguage) B.Place(label.rectTransform, new Vector2(0f, 0.5f), new Vector2(330, 6), new Vector2(330, 80));
            else B.Stretch(label.rectTransform, 112, 22, 30, 12);
            SetKey(label.gameObject.AddComponent<LocalizedText>(), key);
            label.text = Loc.T(key);
            return root;
        }

        /// <summary>Dimmer + shadow + panel (Settings_Panel_BG) + floating header with a gold star + close button.</summary>
        internal static RectTransform PopupShell(RectTransform layer, string name, Vector2 size, string titleKey, UITheme T,
                                        out RectTransform panel, out RectTransform header, out RectTransform content, out Button close)
        {
            var root = B.Child(name, layer); B.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var dim = B.Img(B.Child("Dimmer", root), null, new Color(0.05f, 0.02f, 0.1f, 0.84f), raycast: true); B.Stretch(dim.rectTransform, -300, -500, -300, -500); // firmer dim: the panel stands out
            panel = B.Child("Panel", root); B.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0, -20), size);
            var shadow = B.Img(B.Child("Shadow", panel), B.Sp(PA.Glow), new Color(0.04f, 0.01f, 0.09f, 0.65f)); shadow.preserveAspect = false;
            B.Stretch(shadow.rectTransform, -90, -110, -90, -70);
            var bg = B.Img(B.Child("Background", panel), B.Sp(A.PanelBG), Color.white, raycast: true); B.Stretch(bg.rectTransform);
            bg.type = Image.Type.Sliced; bg.pixelsPerUnitMultiplier = 1f;
            content = B.Child("Content", panel); B.Stretch(content);
            header = B.Child("Header", panel); B.Place(header, new Vector2(0.5f, 1f), new Vector2(0, 8), new Vector2(Mathf.Min(720, size.x - 160), 180));
            var hImg = B.Img(B.Child("Plaque", header), B.Sp(A.Header), Color.white); B.Stretch(hImg.rectTransform);
            hImg.type = Image.Type.Sliced; hImg.pixelsPerUnitMultiplier = 1.4f;
            var star = B.Img(B.Child("Star", header), B.Sp(A.Star), Color.white, preserve: true);
            B.Place(star.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, 4), new Vector2(104, 104));
            B.Idle(star.gameObject, UIIdleMotion.Motion.Sway, 6f, 2.6f);
            if (titleKey == "settings_title" || titleKey == "language_title") star.gameObject.SetActive(false); // no big star over these headers
            var title = B.Text(B.Child("ST_Title", header), "SETTINGS", T.titleFont, null, 70, Cream, FontStyles.Normal);
            B.Stretch(title.rectTransform, 70, 30, 70, 24);
            SetKey(title.gameObject.AddComponent<LocalizedText>(), titleKey);
            title.text = Loc.T(titleKey);
            var closeRt = B.Child("CloseButton", panel); B.Place(closeRt, new Vector2(1f, 1f), new Vector2(-34, -20), new Vector2(118, 118));
            var cImg = B.Img(closeRt, B.Sp(A.Close), Color.white, raycast: true, preserve: true);
            close = closeRt.gameObject.AddComponent<Button>(); close.targetGraphic = cImg; close.transition = Selectable.Transition.None;
            var fb = closeRt.gameObject.AddComponent<UIButtonFeedback>(); B.SetRef(fb, "body", closeRt);
            var popup = root.gameObject.AddComponent<UIPopup>();
            B.SetRef(popup, "dimmer", dim); B.SetRef(popup, "panel", panel); B.SetRef(popup, "closeButton", close); B.SetRef(popup, "content", content);
            root.gameObject.SetActive(false);
            return root;
        }

        // ==================================================================== language picker
        static RectTransform BuildLanguage(RectTransform layer, UITheme T, out Button en, out Button vi, out Image enCheck, out Image viCheck)
        {
            var root = PopupShell(layer, "Popup_Language", new Vector2(780, 560), "language_title", T, out _, out _, out var content, out _);
            en = LanguageOption(content, "Option_English", Loc.NativeName(Loc.English), -250, T, out enCheck);
            vi = LanguageOption(content, "Option_Vietnamese", Loc.NativeName(Loc.Vietnamese), -410, T, out viCheck);
            Squarer((RectTransform)en.transform); Squarer((RectTransform)vi.transform);
            return root;
        }

        /// <summary>Less rounded secondary button (tighter 9-slice corners, close to the Home LEVEL button).</summary>
        static void Squarer(RectTransform button)
        {
            var body = button.Find("Body");
            var img = body != null ? body.GetComponent<Image>() : button.GetComponent<Image>();
            if (img == null) return;
            var square = AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsSettingsArt.BtnSecondarySquare);
            if (square != null) img.sprite = square; // own art: the pill art distorts when its corners are squeezed
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1.4f;
        }

        static Button LanguageOption(RectTransform parent, string name, string label, float y, UITheme T, out Image check)
        {
            var b = ButtonShell(parent, name, A.BtnSecondary, new Vector2(620, 136));
            B.Place(b, new Vector2(0.5f, 1f), new Vector2(0, y), new Vector2(620, 136));
            var body = b.Find("Body") as RectTransform;
            var t = B.Text(B.Child("ST_Button", body), label, T.titleFont, null, 44, Cream, FontStyles.Normal);
            B.Stretch(t.rectTransform, 40, 22, 110, 12);
            var badge = B.Img(B.Child("Check", body), B.Sp(A.BadgeOn), Color.white, preserve: true);
            B.Place(badge.rectTransform, new Vector2(1f, 0.5f), new Vector2(-70, 6), new Vector2(72, 72));
            check = badge;
            return b.GetComponent<Button>();
        }

        // ==================================================================== leave confirmation
        static RectTransform BuildConfirm(RectTransform layer, UITheme T, out Button cancel, out Button leave)
        {
            var root = PopupShell(layer, "Popup_ConfirmLeave", new Vector2(840, 680), "leave_title", T, out _, out _, out var content, out _);
            var body = B.Text(B.Child("ST_Body", content), Loc.T("leave_body"), T.bodyFont, null, 40, Cream, FontStyles.Normal);
            B.Place(body.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -290), new Vector2(680, 220));
            body.textWrappingMode = TextWrappingModes.Normal;
            SetKey(body.gameObject.AddComponent<LocalizedText>(), "leave_body");
            var row = B.Child("Buttons", content); B.Place(row, new Vector2(0.5f, 0f), new Vector2(0, 110), new Vector2(700, 140));
            var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 28; hl.childControlWidth = hl.childControlHeight = true; hl.childForceExpandWidth = hl.childForceExpandHeight = true;
            // safe default is the golden button: Cancel; leaving is the quieter purple one
            var c = ButtonShell(row, "CancelButton", A.BtnPrimary, new Vector2(336, 140));
            var ct = B.Text(B.Child("ST_Button", c.Find("Body") as RectTransform), Loc.T("cancel"), T.titleFont, null, 44, new Color(0.42f, 0.22f, 0.08f), FontStyles.Normal);
            B.Stretch(ct.rectTransform, 20, 22, 20, 10); SetKey(ct.gameObject.AddComponent<LocalizedText>(), "cancel");
            var l = ButtonShell(row, "LeaveButton", A.BtnSecondary, new Vector2(336, 140));
            var lt = B.Text(B.Child("ST_Button", l.Find("Body") as RectTransform), Loc.T("leave"), T.titleFont, null, 44, Cream, FontStyles.Normal);
            B.Stretch(lt.rectTransform, 20, 22, 20, 10); SetKey(lt.gameObject.AddComponent<LocalizedText>(), "leave");
            cancel = c.GetComponent<Button>(); leave = l.GetComponent<Button>();
            return root;
        }

        // ==================================================================== home polish
        static void HomePolish(RectTransform home, List<string> log)
        {
            // Wizard Cat sits right behind the cauldron rim (drawn before it), floating gently instead of hovering high above
            var stage = home.Find("Stage") as RectTransform;
            var mascot = stage != null ? stage.Find("Mascot") as RectTransform : null;
            var cauldron = stage != null ? stage.Find("Cauldron") as RectTransform : null;
            if (mascot != null && cauldron != null)
            {
                mascot.anchoredPosition = new Vector2(0, 196);
                if (mascot.GetSiblingIndex() > cauldron.GetSiblingIndex()) mascot.SetSiblingIndex(cauldron.GetSiblingIndex()); // drawn before = behind the cauldron
                if (mascot.GetComponent<UIIdleMotion>() == null) B.Idle(mascot.gameObject, UIIdleMotion.Motion.Bob, 9f, 2.8f);
                Kill(cauldron, "HomeSparkle");
                foreach (var (pos, size, dur) in new[] { (new Vector2(-250, 170), 54f, 2.3f), (new Vector2(240, 120), 44f, 2.9f), (new Vector2(180, 250), 34f, 3.4f) })
                {
                    var s = B.Img(B.Child("HomeSparkle", cauldron), B.Sp(PA.Star), new Color(1f, 0.88f, 0.55f, 0.9f));
                    B.Place(s.rectTransform, new Vector2(0.5f, 0.5f), pos, Vector2.one * size);
                    s.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlowHDR);
                    B.Idle(s.gameObject, UIIdleMotion.Motion.Twinkle, 0.5f, dur);
                }
                log.Add("Home: cat tucked behind the cauldron rim, float + sparkles");
            }

            // LEVEL button: masked shine sweep (played periodically by HomeScreenController)
            var play = home.Find("PlayButton");
            var body = play != null ? play.Find("Body") as RectTransform : null;
            if (body != null)
            {
                if (body.GetComponent<Mask>() == null) body.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                Kill(body, "Shine");
                var shine = B.Img(B.Child("Shine", body), B.Sp(PA.Glow), new Color(1f, 0.96f, 0.82f, 0.6f));
                shine.material = AssetDatabase.LoadAssetAtPath<Material>(V.MatGlowHDR); shine.preserveAspect = false;
                B.Place(shine.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-900, 0), new Vector2(130, 420));
                shine.rectTransform.localRotation = Quaternion.Euler(0, 0, 18f);
                shine.rectTransform.SetSiblingIndex(0);
                var label = body.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null) label.transform.SetAsLastSibling();
                B.SetRef(home.GetComponent<HomeScreenController>(), "playShine", shine.rectTransform);
            }

            // tagline: localized; size / outline come from the Tagline typography style (Nunito Bold, cream, outlined)
            var tagline = home.Find("Tagline/Text");
            if (tagline != null && tagline.GetComponent<LocalizedText>() == null) SetKey(tagline.gameObject.AddComponent<LocalizedText>(), "tagline");
            var version = home.Find("Version");
            if (version != null) B.SetRef(home.GetComponent<HomeScreenController>(), "versionText", version.GetComponent<TextMeshProUGUI>());
        }

        // ==================================================================== localization hooks on existing UI
        static void Localize(RectTransform uiRoot, List<string> log)
        {
            int n = 0;
            foreach (var view in uiRoot.GetComponentsInChildren<BoosterButtonView>(true))
            {
                var name = view.transform.Find("NameTMP");
                if (name == null) continue;
                string key = view.Type == Gameplay.BoosterType.Undo ? "booster_undo" : view.Type == Gameplay.BoosterType.Shuffle ? "booster_shuffle" : "booster_magic";
                var lt = name.GetComponent<LocalizedText>(); if (lt == null) lt = name.gameObject.AddComponent<LocalizedText>();
                SetKey(lt, key); n++;
            }
            foreach (var t in uiRoot.GetComponentsInChildren<TextMeshProUGUI>(true).Where(x => x.name == "ContinueHint"))
            {
                var lt = t.GetComponent<LocalizedText>(); if (lt == null) lt = t.gameObject.AddComponent<LocalizedText>();
                SetKey(lt, "tap_to_continue"); n++;
            }
            log.Add("Localized labels hooked: " + n);
        }

        static void SetKey(LocalizedText lt, string key)
        {
            var so = new SerializedObject(lt);
            so.FindProperty("key").stringValue = key;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void Kill(Transform parent, string name)
        {
            for (int guard = 0; guard < 16; guard++)
            {
                var t = parent.Find(name);
                if (t == null) return;
                Object.DestroyImmediate(t.gameObject);
            }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using PotionPals.Presentation;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Sel = PotionPals.EditorTools.PotionPalsArtSelection;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Builds the reusable UI prefabs and the Home Screen in SCN_Main in one batch.
    /// "Build" only creates what is missing; "Rebuild" overwrites tool-generated prefabs / home objects.
    /// </summary>
    public static class PotionPalsUIBuilder
    {
        public const string UIPrefabs = PotionPalsPaths.Root + "/Prefabs/UI";
        public const string GameplayPrefabs = PotionPalsPaths.Root + "/Prefabs/Gameplay";
        public const string BtnPrimary = UIPrefabs + "/PF_Button_Primary.prefab";
        public const string BtnSecondary = UIPrefabs + "/PF_Button_Secondary.prefab";
        public const string BtnIcon = UIPrefabs + "/PF_Button_Icon.prefab";
        public const string PopupBase = UIPrefabs + "/PF_Popup_Base.prefab";
        public const string ToggleP = UIPrefabs + "/PF_Toggle.prefab";
        public const string ProgressBar = UIPrefabs + "/PF_ProgressBar.prefab";
        public const string Tile = GameplayPrefabs + "/PF_Tile.prefab";
        public const string TraySlot = GameplayPrefabs + "/PF_TraySlot.prefab";

        private static readonly List<string> s_Log = new List<string>();
        private static UITheme T;

        [MenuItem("Tools/Potion Pals/UI/Build UI Prefabs (create missing)", priority = 50)]
        public static void BuildPrefabsMenu() => Report(BuildPrefabs(false));
        [MenuItem("Tools/Potion Pals/UI/Rebuild UI Prefabs (overwrite)", priority = 51)]
        public static void RebuildPrefabsMenu() => Report(BuildPrefabs(true));
        [MenuItem("Tools/Potion Pals/UI/Build Home Screen (create missing)", priority = 60)]
        public static void BuildHomeMenu() => Report(BuildHome(false));
        [MenuItem("Tools/Potion Pals/UI/Rebuild Home Screen (overwrite)", priority = 61)]
        public static void RebuildHomeMenu() => Report(BuildHome(true));

        private static void Report(List<string> log) => Debug.Log("[PotionPals] UI builder: " + log.Count + " change(s)\n" + string.Join("\n", log));

        // ================================================================== prefabs (Production Assets)
        public static List<string> BuildPrefabs(bool overwrite)
        {
            s_Log.Clear();
            T = PotionPalsArtPipeline.CreateTheme();
            PotionPalsArtPipeline.EnsureFolder(UIPrefabs);
            PotionPalsArtPipeline.EnsureFolder(GameplayPrefabs);

            Save(BtnPrimary, overwrite, () => BuildButton("PF_Button_Primary", new Vector2(560, 180), PA.BtnPrimary, "PLAY", 72));
            Save(BtnSecondary, overwrite, () => BuildButton("PF_Button_Secondary", new Vector2(480, 140), PA.BtnSecondary, "Close", 50));
            Save(BtnIcon, overwrite, BuildIconButton);
            Save(ToggleP, overwrite, BuildToggle);
            Save(ProgressBar, overwrite, BuildProgressBar);
            Save(PopupBase, overwrite, BuildPopup);
            Save(Tile, overwrite, BuildTile);
            Save(TraySlot, overwrite, BuildTraySlot);
            AssetDatabase.SaveAssets();
            return new List<string>(s_Log);
        }

        private static void Save(string path, bool overwrite, System.Func<GameObject> build)
        {
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var go = build();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            s_Log.Add("Prefab: " + path);
        }

        /// <summary>Gold (primary) / purple (secondary) 9-slice button, cream TMP label with dark-purple outline.</summary>
        private static GameObject BuildButton(string name, Vector2 size, string sprite, string label, float fontSize)
        {
            var normal = Sp(sprite);
            var root = NewRect(name, null); root.sizeDelta = size;
            var body = Child("Body", root); Stretch(body);
            var bodyImg = Img(body, normal, Color.white, raycast: true);
            bodyImg.pixelsPerUnitMultiplier = 256f / (size.y * 1.15f);          // caps scale with height
            var txt = Text(Child("Label", body), label, T.titleFont, T.buttonLightMaterial, fontSize, T.creamIvory, FontStyles.Bold);
            Stretch(txt.rectTransform, 56, 22, 56, 14);
            txt.characterSpacing = 3;
            txt.enableAutoSizing = true; txt.fontSizeMax = fontSize; txt.fontSizeMin = fontSize * 0.6f;

            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = bodyImg;
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState { highlightedSprite = normal, selectedSprite = normal, pressedSprite = normal, disabledSprite = Sp(PA.BtnDisabled) };
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            SetRef(root.gameObject.AddComponent<UIButtonFeedback>(), "body", body);
            return root.gameObject;
        }

        /// <summary>Adds a leading icon (already framed art) inside a text button and shifts the label.</summary>
        internal static void AddLeadingIcon(RectTransform button, string iconPath)
        {
            var body = button.Find("Body");
            if (body == null || body.Find("Icon") != null) return;
            float h = button.sizeDelta.y;
            var icon = Img(Child("Icon", body), Sp(iconPath), Color.white, preserve: true);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            icon.rectTransform.sizeDelta = Vector2.one * h * 0.62f;
            icon.rectTransform.anchoredPosition = new Vector2(h * 0.55f, 4f);
            var label = (RectTransform)body.Find("Label");
            label.offsetMin = new Vector2(h * 0.95f, label.offsetMin.y);
        }

        /// <summary>Production icons already carry their own button frame → the icon IS the button body (no nested frame).</summary>
        private static GameObject BuildIconButton()
        {
            var root = NewRect("PF_Button_Icon", null); root.sizeDelta = new Vector2(140, 140);
            var body = Child("Body", root); Stretch(body);
            var bodyImg = Img(body, Sp(PA.IconSettings), Color.white, raycast: true, preserve: true);
            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = bodyImg;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = new ColorBlock { normalColor = Color.white, highlightedColor = Color.white, selectedColor = Color.white,
                                          pressedColor = new Color(0.86f, 0.84f, 0.92f), disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.7f), colorMultiplier = 1f, fadeDuration = 0.05f };
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            SetRef(root.gameObject.AddComponent<UIButtonFeedback>(), "body", body);
            return root.gameObject;
        }

        internal static void SetIcon(RectTransform iconButton, string iconPath) =>
            iconButton.Find("Body").GetComponent<Image>().sprite = Sp(iconPath);

        private static GameObject BuildToggle()
        {
            var root = NewRect("PF_Toggle", null); root.sizeDelta = new Vector2(620, 116);
            var icon = Img(Child("Icon", root), Sp(PA.IconMusic), Color.white, preserve: true);
            Place(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(50, 0), new Vector2(96, 96));
            var label = Text(Child("Label", root), "Music", T.titleFont, T.buttonDarkMaterial, 46, T.darkText, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            Stretch(label.rectTransform, 118, 0, 200, 0);
            var sw = Child("Switch", root);
            Place(sw, new Vector2(1, 0.5f), new Vector2(-92, 0), new Vector2(180, 105));
            var bg = Img(Child("Background", sw), Sp(PA.ToggleOff), Color.white, raycast: true, preserve: true); Stretch(bg.rectTransform);
            var on = Img(Child("On", sw), Sp(PA.ToggleOn), Color.white, preserve: true); Stretch(on.rectTransform);
            var toggle = root.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = bg; toggle.graphic = on;
            toggle.transition = Selectable.Transition.None;
            toggle.toggleTransition = Toggle.ToggleTransition.Fade;
            toggle.isOn = true;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            SetRef(root.gameObject.AddComponent<UIButtonFeedback>(), "body", sw);
            return root.gameObject;
        }

        private static GameObject BuildProgressBar()
        {
            var root = NewRect("PF_ProgressBar", null); root.sizeDelta = new Vector2(640, 56);
            var frame = Img(Child("Frame", root), Sp(PA.BarBG), Color.white); Stretch(frame.rectTransform);
            frame.pixelsPerUnitMultiplier = 128f / 56f;
            var area = Child("FillArea", root); Stretch(area, 7, 7, 7, 7);
            var fill = Img(Child("Fill", area), Sp(PA.BarFill), Color.white);
            fill.pixelsPerUnitMultiplier = 128f / 42f;
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            SetRef(root.gameObject.AddComponent<UIProgressBar>(), "fill", fill.rectTransform);
            return root.gameObject;
        }

        private static GameObject BuildPopup()
        {
            var root = NewRect("PF_Popup_Base", null); Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var dim = Img(Child("Dimmer", root), null, WithA(T.deepViolet, 0.78f), raycast: true); Stretch(dim.rectTransform);
            var panel = Child("Panel", root);
            Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840, 980));
            Stretch(Img(Child("Frame", panel), Sp(PA.PopupPanel), Color.white, raycast: true).rectTransform);
            // ribbon header sits on the panel's top edge; the title reads below its star
            var plate = Child("TitlePlate", panel);
            Place(plate, new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(660, 220));
            Stretch(Img(Child("Plate", plate), Sp(PA.PopupHeader), Color.white, preserve: true).rectTransform);
            var title = Text(Child("Title", plate), "Settings", T.titleFont, T.buttonLightMaterial, 54, T.creamIvory, FontStyles.Bold);
            Stretch(title.rectTransform, 90, 46, 90, 78);
            var content = Child("Content", panel); Stretch(content, 96, 110, 96, 190);
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.UpperCenter; vlg.spacing = 26;
            vlg.childControlWidth = true; vlg.childForceExpandWidth = true;
            vlg.childControlHeight = false; vlg.childForceExpandHeight = false;

            var close = NewRect("CloseButton", panel);
            Place(close, new Vector2(1, 1), new Vector2(-34, -40), new Vector2(112, 112));
            var closeBody = Child("Body", close); Stretch(closeBody);
            var closeImg = Img(closeBody, Sp(PA.IconClose), Color.white, raycast: true, preserve: true);
            var closeBtn = close.gameObject.AddComponent<Button>();
            closeBtn.targetGraphic = closeImg; closeBtn.transition = Selectable.Transition.ColorTint;
            closeBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            SetRef(close.gameObject.AddComponent<UIButtonFeedback>(), "body", closeBody);

            var popup = root.gameObject.AddComponent<UIPopup>();
            SetRef(popup, "dimmer", dim); SetRef(popup, "panel", panel); SetRef(popup, "closeButton", closeBtn);
            return root.gameObject;
        }

        /// <summary>
        /// PF_Tile: VisualRoot{Base, BlockedOverlay, IngredientIcon, Highlight}, FXAnchor.
        /// Sizes come from measured visible bounds: Tile_Base 236×224 of 256; icons ~225 px tall of 256 → icon rect 0.84 × tile
        /// gives a visible icon ≈ 74 % of the tile. No Tile_Shadow plate under the tiles (art direction: cleaner layered board).
        /// </summary>
        private static GameObject BuildTile()
        {
            const float W = 184f;
            var root = NewRect("PF_Tile", null); root.sizeDelta = new Vector2(W, W);
            root.gameObject.AddComponent<CanvasGroup>();
            var body = Child("VisualRoot", root); Stretch(body);
            var baseImg = Img(Child("Base", body), PotionPalsGameFeelBuilder.TileBaseSprite(), Color.white, raycast: true); Stretch(baseImg.rectTransform);
            var blocked = Img(Child("BlockedOverlay", body), Sp(PA.TileBlocked), new Color(1f, 1f, 1f, 0f)); Stretch(blocked.rectTransform);
            var icon = Img(Child("IngredientIcon", body), null, Color.white, preserve: true);
            Place(icon.rectTransform, new Vector2(0.5f, 0.5f), PotionPalsGameFeelBuilder.TileIconPos, Vector2.one * (W * PotionPalsGameFeelBuilder.TileIconScale));
            var crack = Img(Child("Crack", body), AssetDatabase.LoadAssetAtPath<Sprite>(PotionPalsGameFeelBuilder.CrackPath), new Color(1f, 0.86f, 0.5f, 0f));
            Stretch(crack.rectTransform); crack.material = AssetDatabase.LoadAssetAtPath<Material>(PotionPalsVfxBuilder.MatGlowHDR); crack.enabled = false;
            var hl = Img(Child("Highlight", body), Sp(PA.TileHighlight), Color.white);
            Place(hl.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (W * 1.12f));
            hl.enabled = false;
            var fx = Child("FXAnchor", root);
            fx.anchorMin = fx.anchorMax = new Vector2(0.5f, 0.5f); fx.sizeDelta = Vector2.zero;

            var view = root.gameObject.AddComponent<TileView>();
            SetRef(view, "body", body); SetRef(view, "baseImage", baseImg); SetRef(view, "icon", icon); SetRef(view, "highlight", hl);
            SetRef(view, "blockedOverlay", blocked); SetRef(view, "crack", crack); SetRef(view, "fxAnchor", fx);
            var defs = PotionPalsArtPipeline.LoadTileDefinitions();
            if (defs.Length > 0) { SetRef(view, "definition", defs[0]); icon.sprite = defs[0].icon; }

            // one shared dissolve material; per-tile amount travels in vertex streams (no material instances)
            var dissolveMat = AssetDatabase.LoadAssetAtPath<Material>(PotionPalsVfxBuilder.MatDissolve);
            if (dissolveMat != null)
            {
                var targets = new[] { baseImg, blocked, icon };
                var vso = new SerializedObject(view);
                var arr = vso.FindProperty("dissolveTargets"); arr.arraySize = targets.Length;
                for (int i = 0; i < targets.Length; i++)
                {
                    targets[i].material = dissolveMat;
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = targets[i].gameObject.AddComponent<PotionPals.VFX.UIDissolveEffect>();
                }
                vso.ApplyModifiedPropertiesWithoutUndo();
            }
            return root.gameObject;
        }

        private static GameObject BuildTraySlot()
        {
            var root = NewRect("PF_TraySlot", null); root.sizeDelta = new Vector2(120, 120);
            var frame = Img(Child("Frame", root), Sp(PA.TraySlot), Color.white, preserve: true); Stretch(frame.rectTransform);
            var anchor = Child("Anchor", root); Stretch(anchor, 8, 8, 8, 8);
            var view = root.gameObject.AddComponent<TraySlotView>();
            SetRef(view, "frame", frame); SetRef(view, "anchor", anchor);
            SetRef(view, "emptySprite", Sp(PA.TraySlot)); SetRef(view, "filledSprite", Sp(PA.TraySlot));
            return root.gameObject;
        }

        // ================================================================== shared production compositions
        /// <summary>Full-screen background that keeps the art's aspect (envelope = cover, never stretched).</summary>
        internal static Image CoverImage(Transform parent, string name, string sprite)
        {
            var img = Img(Child(name, parent), Sp(sprite), Color.white);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
            var s = img.sprite;
            var fitter = rt.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = s != null ? s.rect.width / s.rect.height : 9f / 16f;
            return img;
        }

        /// <summary>
        /// Layered cauldron (all three parts share the same 1254² source frame): Glow (additive, behind the pot so only
        /// the part above the rim shows), Base, Liquid (scaled into the mouth). Offsets are fractions of the frame size,
        /// measured from the art: rim/mouth centre ≈ +0.24, liquid puddle ≈ −0.20 of its own frame, glow dome base ≈ −0.26.
        /// Returns the Visual container (pulsed as one) and the parts.
        /// </summary>
        internal static (RectTransform visual, Image glow, Image baseImg, RectTransform liquid) BuildCauldron(RectTransform parent, float size)
        {
            var visual = Child("Visual", parent); Stretch(visual);
            const float mouth = 0.16f, liquidScale = 0.56f, glowScale = 0.56f; // mouth = centre of the dark opening (measured on the art)
            var glow = Img(Child("Glow", visual), Sp(PA.CauldronGlow), new Color(1f, 1f, 1f, 0.3f), preserve: true);
            glow.rectTransform.pivot = new Vector2(0.5f, 0.24f);                    // dome base: scaling grows upwards
            Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, size * (mouth - 0.02f)), Vector2.one * size * glowScale);
            var baseImg = Img(Child("Base", visual), Sp(PA.CauldronBase), Color.white, preserve: true); Stretch(baseImg.rectTransform);
            var liquid = Img(Child("Liquid", visual), Sp(PA.CauldronLiquid), Color.white, preserve: true);
            Place(liquid.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, size * (mouth + 0.2f * liquidScale)), Vector2.one * size * liquidScale);
            return (visual, glow, baseImg, liquid.rectTransform);
        }

        // ================================================================== home screen (Production Assets)
        public static List<string> BuildHome(bool overwrite)
        {
            s_Log.Clear();
            T = PotionPalsArtPipeline.CreateTheme();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != PotionPalsPaths.MainScene)
            {
                if (scene.isDirty) { Debug.LogError("[PotionPals] Save the open scene first."); return s_Log; }
                scene = EditorSceneManager.OpenScene(PotionPalsPaths.MainScene);
            }
            var uiRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "UIRoot");
            var safe = uiRoot != null ? uiRoot.transform.Find("SafeArea") as RectTransform : null;
            if (safe == null) { Debug.LogError("[PotionPals] UIRoot/SafeArea missing – run Apply Project Setup first."); return s_Log; }

            var existing = safe.Find("Screen_Home");
            if (existing != null && !overwrite) return s_Log;
            foreach (var n in new[] { "Home_Background", "PopupLayer" })
            { var t = uiRoot.transform.Find(n); if (t != null) Object.DestroyImmediate(t.gameObject); }
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var bg = BuildHomeBackground(uiRoot.transform);
            bg.SetSiblingIndex(0);

            var screen = Child("Screen_Home", safe); Stretch(screen);
            var group = screen.gameObject.AddComponent<CanvasGroup>();

            var settings = Instantiate(BtnIcon, screen, "SettingsButton");
            Place(settings, new Vector2(0, 1), new Vector2(256, -100), new Vector2(104, 104)); // small, right next to the profile avatar (top-left)
            SetIcon(settings, PA.IconSettings);

            // logo (already contains "Magical Match" → no duplicate subtitle text)
            var logo = Child("Logo", screen);
            Place(logo, new Vector2(0.5f, 0.835f), new Vector2(0, -60), new Vector2(860, 535)); // a little lower/smaller: clear of the header coin bar + Shop button
            var logoImg = Img(Child("Image", logo), Sp(PA.Logo), Color.white, preserve: true); Stretch(logoImg.rectTransform);
            Idle(logoImg.gameObject, UIIdleMotion.Motion.Bob, 8f, 3.4f);
            // "titlePlate" slot of the controller = a small sparkle accent group (enters after the logo)
            var plate = Child("LogoSparkles", screen);
            Place(plate, new Vector2(0.5f, 0.835f), new Vector2(0, -60), new Vector2(860, 535));
            Sparkle(plate, PA.Star, new Vector2(390, 150), 70, T.goldenGlow, 2.4f);
            Sparkle(plate, PA.Star, new Vector2(-410, -60), 52, T.lavender, 3.0f);

            // stage: wizard cat behind the layered cauldron
            var stage = Child("Stage", screen);
            Place(stage, new Vector2(0.5f, 0.455f), Vector2.zero, new Vector2(1080, 1000));
            Glow(stage, "StageGlow", new Vector2(0, -170), 900, WithA(T.mintGreen, 0.22f), 3.6f, 0.08f);
            var mascot = Child("Mascot", stage);
            Place(mascot, new Vector2(0.5f, 0.5f), new Vector2(0, 300), new Vector2(640, 640)); // face clear above the rim, scarf tucked behind the splash
            var cat = Img(Child("Visual", mascot), Sp(PA.CatIdle), Color.white, preserve: true); Stretch(cat.rectTransform);
            cat.rectTransform.pivot = new Vector2(0.5f, 0.1f);
            Idle(cat.gameObject, UIIdleMotion.Motion.Breathe, 0.02f, 2.6f);
            var cauldron = Child("Cauldron", stage);
            Place(cauldron, new Vector2(0.5f, 0.5f), new Vector2(0, -215), new Vector2(600, 600));
            var parts = BuildCauldron(cauldron, 600f);
            Idle(parts.glow.gameObject, UIIdleMotion.Motion.Pulse, 0.25f, 2.2f);
            Idle(parts.liquid.gameObject, UIIdleMotion.Motion.Breathe, 0.03f, 1.6f);
            for (int i = 0; i < 4; i++)
            {
                var b = Img(Child("Bubble" + i, cauldron), Sp(PA.Glow), WithA(i % 2 == 0 ? T.mintGreen : T.creamIvory, 0.9f));
                Place(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-90 + i * 60, 150), Vector2.one * (34 + (i * 9) % 20));
                Idle(b.gameObject, UIIdleMotion.Motion.FloatUp, 170f + i * 20, 2.2f + i * 0.35f);
            }

            var play = Instantiate(BtnPrimary, screen, "PlayButton");
            Place(play, new Vector2(0.5f, 0), new Vector2(0, 360), new Vector2(620, 200));
            var playBody = play.Find("Body");
            playBody.GetComponent<Image>().pixelsPerUnitMultiplier = 256f / (200f * 1.15f);
            var playLabel = playBody.GetComponentInChildren<TextMeshProUGUI>();
            playLabel.text = "PLAY"; playLabel.fontSizeMax = 92; playLabel.fontSize = 92; playLabel.characterSpacing = 10;
            var playGlow = Img(Child("Glow", play), Sp(PA.Glow), WithA(T.goldenGlow, 0.45f));
            Place(playGlow.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 420));
            playGlow.transform.SetAsFirstSibling();
            Idle(playGlow.gameObject, UIIdleMotion.Motion.Pulse, 0.25f, 1.8f);

            var tagline = Child("Tagline", screen);
            Place(tagline, new Vector2(0.5f, 0), new Vector2(0, 205), new Vector2(900, 70));
            var tg = tagline.gameObject.AddComponent<CanvasGroup>();
            Stretch(Text(Child("Text", tagline), "A little magic awaits...", T.bodyFont, null, 44, T.creamIvory, FontStyles.Italic).rectTransform);

            var version = Text(Child("Version", screen), "v" + PotionPalsPaths.Version, T.bodyFont, null, 28, WithA(T.lavender, 0.5f), FontStyles.Normal);
            Place(version.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 70), new Vector2(400, 50));

            // ---------------- popup layer + settings
            var popupLayer = Child("PopupLayer", uiRoot.transform); Stretch(popupLayer);
            popupLayer.SetAsLastSibling();
            var popupRt = Instantiate(PopupBase, popupLayer, "Popup_Settings");
            Stretch(popupRt);
            var popup = popupRt.GetComponent<UIPopup>();
            var content = popupRt.Find("Panel/Content");
            foreach (var (label, icon) in new[] { ("Music", PA.IconMusic), ("Sound FX", PA.IconSound) })
            {
                var tgl = Instantiate(ToggleP, content, "Toggle_" + label.Replace(" ", ""));
                tgl.GetComponentInChildren<TextMeshProUGUI>().text = label;
                tgl.Find("Icon").GetComponent<Image>().sprite = Sp(icon);
                tgl.GetComponent<Toggle>().isOn = true;
            }
            var done = Instantiate(BtnSecondary, content, "DoneButton");
            done.sizeDelta = new Vector2(0, 130);
            done.GetComponentInChildren<TextMeshProUGUI>().text = "Done";
            UnityEventTools.AddPersistentListener(done.GetComponent<Button>().onClick, new UnityAction(popup.Hide));
            popupRt.gameObject.SetActive(false);

            var ctrl = screen.gameObject.AddComponent<HomeScreenController>();
            SetRef(ctrl, "screenGroup", group);
            SetRef(ctrl, "logo", logo); SetRef(ctrl, "titlePlate", plate);
            SetRef(ctrl, "mascot", mascot); SetRef(ctrl, "cauldron", cauldron);
            SetRef(ctrl, "tagline", tg);
            SetRef(ctrl, "playButtonRoot", play); SetRef(ctrl, "settingsButtonRoot", settings);
            SetRef(ctrl, "playButton", play.GetComponent<Button>());
            SetRef(ctrl, "settingsButton", settings.GetComponent<Button>());
            SetRef(ctrl, "settingsPopup", popup);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            s_Log.Add("Home screen built (Production Assets) in " + scene.path);
            return new List<string>(s_Log);
        }

        /// <summary>
        /// Shared full-bleed backdrop: PlayBG underneath, HomeBG + home-only decorations on top (CanvasGroups faded by
        /// GameFlowController when a level starts). Backgrounds already paint shelves/window/rune circle, so only two
        /// small foreground props are added (no duplicated shelves).
        /// </summary>
        private static RectTransform BuildHomeBackground(Transform uiRoot)
        {
            var bg = Child("Home_Background", uiRoot); Stretch(bg);
            CoverImage(bg, "BG_Play", PA.PlayBG).color = new Color(0.8f, 0.8f, 0.84f, 1f); // dusky veil; with the gameplay BackgroundDim (42 %) on top it lands a bit darker than Home
            var home = CoverImage(bg, "BG_Home", PA.HomeBG);
            home.color = new Color(0.62f, 0.62f, 0.66f, 1f); // ~38 % darker, a hint cooler (dusky veil) so the header, logo and buttons stand out
            home.gameObject.AddComponent<CanvasGroup>();
            PotionPalsAmbienceBuilder.Add(bg, null); // living backdrop (rays, fog, fireflies, dust, shooting stars); finds the flow at runtime

            var books = Img(Child("Deco_Books", bg), Sp(PA.DecoBooks), Color.white, preserve: true);
            books.rectTransform.pivot = new Vector2(0.5f, 0f);
            Place(books.rectTransform, new Vector2(0f, 0f), new Vector2(125, 40), new Vector2(230, 230));
            books.gameObject.AddComponent<CanvasGroup>();
            var lantern = Img(Child("Deco_Lantern", bg), Sp(PA.DecoLantern), Color.white, preserve: true);
            lantern.rectTransform.pivot = new Vector2(0.5f, 0f);
            Place(lantern.rectTransform, new Vector2(1f, 0f), new Vector2(-120, 40), new Vector2(215, 215));
            lantern.gameObject.AddComponent<CanvasGroup>();

            var stars = Child("Twinkles", bg); Stretch(stars);
            var rng = new System.Random(42);
            for (int i = 0; i < 7; i++)
            {
                var pos = new Vector2(Range(rng, -480, 480), Range(rng, 150, 900));
                var img = Img(Child("Star" + i, stars), Sp(PA.Star), WithA(i % 2 == 0 ? T.goldenGlow : T.lavender, Range(rng, 0.5f, 0.85f)));
                Place(img.rectTransform, new Vector2(0.5f, 0.5f), pos, Vector2.one * Range(rng, 26, 54));
                Idle(img.gameObject, UIIdleMotion.Motion.Twinkle, 0.5f, Range(rng, 1.8f, 3.4f));
            }
            return bg;
        }

        private static readonly Dictionary<string, Rect> s_Opaque = new Dictionary<string, Rect>();

        /// <summary>Normalized opaque rect of a PNG (read from the source file once; importer stays non-readable).</summary>
        internal static Rect OpaqueBounds(string assetPath)
        {
            if (s_Opaque.TryGetValue(assetPath, out var r)) return r;
            var tex = new Texture2D(2, 2);
            tex.LoadImage(File.ReadAllBytes(Path.GetFullPath(assetPath)));
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height, minX = w, minY = h, maxX = 0, maxY = 0;
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                    if (px[y * w + x].a > 24) { minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y); }
            Object.DestroyImmediate(tex);
            r = maxX < minX ? new Rect(0, 0, 1, 1) : Rect.MinMaxRect(minX / (float)w, minY / (float)h, (maxX + 1) / (float)w, (maxY + 1) / (float)h);
            s_Opaque[assetPath] = r;
            return r;
        }

        // ================================================================== capture (checkpoint screenshots)
        /// <summary>Renders Main Camera (incl. the Screen Space-Camera UI) at the given resolution to a PNG.</summary>
        public static string Capture(int width, int height, string path)
        {
            var cam = Camera.main;
            var canvas = Object.FindFirstObjectByType<Canvas>();
            var scaler = canvas != null ? canvas.GetComponent<CanvasScaler>() : null;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            try
            {
                cam.targetTexture = rt;
                if (scaler != null) { scaler.enabled = false; scaler.enabled = true; }
                Canvas.ForceUpdateCanvases();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                return "canvas=" + (canvas != null ? ((RectTransform)canvas.transform).rect.size.ToString() : "none");
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = prev;
                if (scaler != null) { scaler.enabled = false; scaler.enabled = true; }
                Canvas.ForceUpdateCanvases();
                rt.Release(); Object.DestroyImmediate(rt);
            }
        }

        // ================================================================== helpers
        internal static Sprite HB(string rel) => Sp(Sel.HB2x + rel);
        internal static Sprite Sp(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) Debug.LogWarning("[PotionPals] Sprite not found: " + path);
            return s;
        }

        internal static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            if (parent != null) go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }
        internal static RectTransform Child(string name, Transform parent) => NewRect(name, parent);

        internal static void Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }

        internal static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        internal static Image Img(RectTransform rt, Sprite s, Color c, bool raycast = false, bool preserve = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = s; img.color = c; img.raycastTarget = raycast;
            img.type = s != null && s.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = preserve && img.type == Image.Type.Simple;
            return img;
        }

        internal static TextMeshProUGUI Text(RectTransform rt, string text, TMP_FontAsset font, Material mat, float size, Color color,
                                            FontStyles style, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            if (mat != null) t.fontSharedMaterial = mat;
            t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style;
            t.alignment = align; t.raycastTarget = false; t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }

        internal static void Glow(RectTransform parent, string name, Vector2 pos, float size, Color c, float pulse, float amount)
        {
            var g = Img(Child(name, parent), Sp(PA.Glow), c); // production soft glow
            Place(g.rectTransform, new Vector2(0.5f, 0.5f), pos, Vector2.one * size);
            Idle(g.gameObject, UIIdleMotion.Motion.Pulse, amount, pulse);
        }

        internal static void Sparkle(RectTransform parent, string sprite, Vector2 pos, float size, Color c, float dur)
        {
            var s = Img(Child("Sparkle", parent), Sp(sprite), c);
            Place(s.rectTransform, new Vector2(0.5f, 0.5f), pos, Vector2.one * size);
            Idle(s.gameObject, UIIdleMotion.Motion.Twinkle, 0.55f, dur);
        }

        internal static void Idle(GameObject go, UIIdleMotion.Motion motion, float amplitude, float duration)
        {
            var m = go.AddComponent<UIIdleMotion>();
            var so = new SerializedObject(m);
            so.FindProperty("motion").enumValueIndex = (int)motion;
            so.FindProperty("amplitude").floatValue = amplitude;
            so.FindProperty("duration").floatValue = duration;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static RectTransform Instantiate(string prefabPath, Transform parent, string name)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            return (RectTransform)go.transform;
        }

        internal static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) { Debug.LogError("[PotionPals] Field not found: " + target.GetType().Name + "." + field); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Nested canvas sorting written through the serialized data: <c>Canvas.overrideSorting</c>'s setter is ignored while
        /// the canvas counts as a root (e.g. it sits under an inactive screen at build time), which silently left it at 0.
        /// </summary>
        internal static void SetCanvasSorting(Canvas c, string layer, int order)
        {
            if (c == null) return;
            var so = new SerializedObject(c);
            so.FindProperty("m_OverrideSorting").boolValue = true;
            so.FindProperty("m_SortingLayerID").intValue = SortingLayer.NameToID(layer);
            so.FindProperty("m_SortingOrder").intValue = order;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static Color WithA(Color c, float a) { c.a = a; return c; }
        internal static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }
        private static float Range(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
    }
}

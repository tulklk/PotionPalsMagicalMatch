using System.Collections.Generic;
using System.Linq;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Presentation;
using PotionPals.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using B = PotionPals.EditorTools.PotionPalsUIBuilder;
using Sel = PotionPals.EditorTools.PotionPalsArtSelection;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Phase 2 scene assembly: Gameplay screen, Result popup, Settings binding, AudioManager, GameFlowController.
    /// Run <see cref="RebuildAll"/> to regenerate prefabs → Home → Gameplay in the right order.
    /// </summary>
    public static class PotionPalsGameplayBuilder
    {
        public const string MotionPath = PotionPalsPaths.Root + "/Data/MotionSettings/MS_Default.asset";

        public static readonly string[] AudioClips =
        {
            PotionPalsAudioSetup.HomeMusic,                                                                        // BGM (Home)
            "Assets/ThirdParty/Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/click_02_potion_cork.ogg",                    // click
            "Assets/ThirdParty/Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/collect_01_herb_pickup.ogg",                  // select
            "Assets/ThirdParty/Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/error_01_hex_fizzle.ogg",                     // blocked
            "Assets/ThirdParty/chisper-magic-sound-effects/Chisper Magic Sound Effects/OGG/sparkle-burst.ogg",     // match (CC0)
            "Assets/ThirdParty/Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/success_01_potion_complete.ogg",              // victory
            "Assets/ThirdParty/Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/cancel_01_music_box_fall.ogg",                // defeat
            "Assets/ThirdParty/Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/menu_01_spellbook_open.ogg",                  // popup
        };

        [MenuItem("Tools/Potion Pals/Rebuild Game Scene (prefabs + Home + Gameplay)", priority = 5)]
        public static void RebuildAllMenu() => Debug.Log("[PotionPals] " + string.Join("\n", RebuildAll()));

        public static List<string> RebuildAll()
        {
            var log = new List<string>();
            log.Add(PotionPalsLevelTool.EnsureLevel(false));
            log.AddRange(B.BuildPrefabs(true));
            log.AddRange(B.BuildHome(true));
            log.AddRange(BuildGameplay());
            return log;
        }

        public static List<string> BuildGameplay()
        {
            var log = new List<string>();
            var T = PotionPalsArtPipeline.CreateTheme();
            var motion = EnsureMotion(log);
            var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(PotionPalsLevelTool.LevelPath);
            ConfigureAudioImports(log);

            var scene = EditorSceneManager.GetActiveScene();
            var roots = scene.GetRootGameObjects();
            var uiRoot = roots.First(g => g.name == "UIRoot").transform as RectTransform;
            var safe = uiRoot.Find("SafeArea") as RectTransform;
            var old = safe.Find("Screen_Gameplay"); if (old != null) Object.DestroyImmediate(old.gameObject);
            var oldResult = uiRoot.Find("PopupLayer/Popup_Result"); if (oldResult != null) Object.DestroyImmediate(oldResult.gameObject);

            // ================= Gameplay screen (Production Assets; PlayBG is revealed under the fading HomeBG)
            var screen = B.Child("Screen_Gameplay", safe); B.Stretch(screen);
            var group = screen.gameObject.AddComponent<CanvasGroup>();

            var plate = B.Child("LevelPlate", screen);
            B.Place(plate, new Vector2(0.5f, 1), new Vector2(0, -96), new Vector2(380, 116));
            var plateImg = B.Img(B.Child("Plate", plate), B.Sp(PA.BtnSecondary), Color.white); B.Stretch(plateImg.rectTransform);
            plateImg.pixelsPerUnitMultiplier = 256f / (116f * 1.15f);
            var levelLabel = B.Text(B.Child("Label", plate), "LEVEL 1", T.titleFont, T.buttonLightMaterial, 50, T.creamIvory, FontStyles.Bold);
            B.Stretch(levelLabel.rectTransform, 40, 18, 40, 12); levelLabel.characterSpacing = 6;

            var settingsBtn = B.Instantiate(B.BtnIcon, screen, "SettingsButton");
            B.Place(settingsBtn, new Vector2(1, 1), new Vector2(-92, -96), new Vector2(130, 130));
            B.SetIcon(settingsBtn, PA.IconSettings);

            var progressLabel = B.Text(B.Child("ProgressLabel", screen), "MAGIC PROGRESS 0/8", T.titleFont, T.buttonLightMaterial, 38, T.creamIvory, FontStyles.Bold);
            B.Place(progressLabel.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -200), new Vector2(800, 56)); progressLabel.characterSpacing = 4;
            var bar = B.Instantiate(B.ProgressBar, screen, "ProgressBar");
            B.Place(bar, new Vector2(0.5f, 1), new Vector2(0, -256), new Vector2(640, 56));
            bar.GetComponent<UIProgressBar>().SetValue(0f);

            // cauldron + wizard cat (upper middle)
            var stage = B.Child("CauldronArea", screen);
            B.Place(stage, new Vector2(0.5f, 0.77f), Vector2.zero, new Vector2(1000, 300)); // fractional: tracks the board on tall screens
            var cauldron = B.Child("Cauldron", stage);
            B.Place(cauldron, new Vector2(0.5f, 0.5f), new Vector2(110, -20), new Vector2(320, 320));
            B.BuildCauldron(cauldron, 320f);
            var mascot = B.Img(B.Child("Mascot", stage), B.Sp(PA.CatIdle), Color.white, preserve: true);
            mascot.rectTransform.pivot = new Vector2(0.5f, 0.1f);
            B.Place(mascot.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-220, -150), new Vector2(330, 330));

            // board (center) — darker soft backing keeps tiles readable on the busy PlayBG
            var boardShade = B.Img(B.Child("BoardShade", screen), B.Sp(PA.Glow), new Color(0.07f, 0.03f, 0.13f, 0.62f));
            B.Place(boardShade.rectTransform, new Vector2(0.5f, 0.47f), Vector2.zero, new Vector2(1250, 1150));
            var board = B.Child("Board", screen);
            B.Place(board, new Vector2(0.5f, 0.47f), Vector2.zero, new Vector2(780, 780));

            // tray (bottom): Tray_Frame 9-slice (border 124/84 px drawn at 1/1.6) + 7 equal Tray_Slots inside its inner area
            var tray = B.Child("Tray", screen);
            B.Place(tray, new Vector2(0.5f, 0), new Vector2(0, 340), new Vector2(1064, 252));
            var trayPanel = B.Img(B.Child("Panel", tray), B.Sp(PA.TrayFrame), Color.white);
            B.Stretch(trayPanel.rectTransform); trayPanel.pixelsPerUnitMultiplier = 1.6f;
            var slots = new RectTransform[7];
            for (int i = 0; i < 7; i++)
            {
                var s = B.Instantiate(B.TraySlot, tray, "Slot" + i);
                B.Place(s, new Vector2(0.5f, 0.5f), new Vector2((i - 3) * 127, 2), new Vector2(120, 120));
                slots[i] = s;
            }
            var hint = B.Text(B.Child("Hint", screen), "Collect 3 identical ingredients", T.bodyFont, null, 38, T.creamIvory, FontStyles.Italic);
            B.Place(hint.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 160), new Vector2(900, 60));

            var tileLayer = B.Child("TrayTiles", screen); B.Stretch(tileLayer);
            tileLayer.SetAsLastSibling();

            var boardCtrl = board.gameObject.AddComponent<BoardController>();
            B.SetRef(boardCtrl, "boardRoot", board);
            B.SetRef(boardCtrl, "tilePrefab", AssetDatabase.LoadAssetAtPath<GameObject>(B.Tile).GetComponent<TileView>());
            var trayCtrl = tray.gameObject.AddComponent<TrayController>();
            var tso = new SerializedObject(trayCtrl);
            var sp = tso.FindProperty("slots"); sp.arraySize = 7;
            for (int i = 0; i < 7; i++) sp.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            tso.FindProperty("tileLayer").objectReferenceValue = tileLayer;
            tso.FindProperty("trayTileSize").floatValue = 112f; // fits inside the 120 px slot frame
            tso.ApplyModifiedPropertiesWithoutUndo();

            // ================= Result screen: full-bleed WinBG / DefeatBG + panel + cat expression
            var popupLayer = uiRoot.Find("PopupLayer");
            var resultRt = B.Instantiate(B.PopupBase, popupLayer, "Popup_Result"); B.Stretch(resultRt);
            var dimmer = resultRt.Find("Dimmer").GetComponent<Image>();
            dimmer.sprite = B.Sp(PA.WinBG); dimmer.color = Color.white;
            dimmer.rectTransform.anchorMin = dimmer.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            var fit = dimmer.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = dimmer.sprite.rect.width / dimmer.sprite.rect.height;
            foreach (var (n, path, anchorX, x) in new[] { ("Deco_Shelf", PA.DecoShelf, 0f, 160f), ("Deco_Mushroom", PA.DecoMushroom, 1f, -150f) })
            {
                var d = B.Img(B.Child(n, resultRt), B.Sp(path), Color.white, preserve: true);
                d.rectTransform.pivot = new Vector2(0.5f, 0f);
                B.Place(d.rectTransform, new Vector2(anchorX, 0f), new Vector2(x, 70), new Vector2(290, 290));
                d.transform.SetSiblingIndex(1); // above the backdrop, behind the panel
            }
            var panel = resultRt.Find("Panel") as RectTransform; panel.sizeDelta = new Vector2(840, 1060);
            resultRt.Find("Panel/CloseButton").gameObject.SetActive(false); // a result needs an explicit choice
            var title = resultRt.Find("Panel/TitlePlate").GetComponentInChildren<TextMeshProUGUI>();
            title.text = "Magical!";
            var content = resultRt.Find("Panel/Content");
            var icon = B.Img(B.Child("Icon", content), B.Sp(PA.CatExcited), Color.white, preserve: true);
            icon.rectTransform.sizeDelta = new Vector2(0, 330);
            var msg = B.Text(B.Child("Message", content), "Potion Complete!", T.titleFont, T.buttonDarkMaterial, 54, T.darkText, FontStyles.Bold);
            msg.rectTransform.sizeDelta = new Vector2(0, 80);
            var replay = B.Instantiate(B.BtnPrimary, content, "ReplayButton");
            replay.sizeDelta = new Vector2(0, 150);
            replay.GetComponentInChildren<TextMeshProUGUI>().text = "Replay";
            B.AddLeadingIcon(replay, PA.IconReplay);
            var homeBtn = B.Instantiate(B.BtnSecondary, content, "HomeButton");
            homeBtn.sizeDelta = new Vector2(0, 130);
            homeBtn.GetComponentInChildren<TextMeshProUGUI>().text = "Home";
            B.AddLeadingIcon(homeBtn, PA.IconHome);
            var resultCtrl = resultRt.gameObject.AddComponent<ResultController>();
            B.SetRef(resultCtrl, "popup", resultRt.GetComponent<UIPopup>());
            B.SetRef(resultCtrl, "title", title); B.SetRef(resultCtrl, "message", msg); B.SetRef(resultCtrl, "icon", icon);
            B.SetRef(resultCtrl, "victoryIcon", B.Sp(PA.CatExcited));
            B.SetRef(resultCtrl, "defeatIcon", B.Sp(PA.CatSad));
            B.SetRef(resultCtrl, "replayButton", replay.GetComponent<Button>());
            B.SetRef(resultCtrl, "homeButton", homeBtn.GetComponent<Button>());
            B.SetRef(resultCtrl, "background", dimmer);
            B.SetRef(resultCtrl, "victoryBackground", B.Sp(PA.WinBG));
            B.SetRef(resultCtrl, "defeatBackground", B.Sp(PA.DefeatBG));
            resultRt.gameObject.SetActive(false);

            // ================= Audio
            var audioRoot = roots.First(g => g.name == "AudioRoot");
            foreach (var c in audioRoot.GetComponents<AudioManager>()) Object.DestroyImmediate(c);
            foreach (var c in audioRoot.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(c.gameObject == audioRoot ? (Object)c : c.gameObject);
            var musicSrc = new GameObject("Music", typeof(AudioSource)).GetComponent<AudioSource>(); musicSrc.transform.SetParent(audioRoot.transform, false);
            var sfxSrc = new GameObject("SFX", typeof(AudioSource)).GetComponent<AudioSource>(); sfxSrc.transform.SetParent(audioRoot.transform, false);
            musicSrc.playOnAwake = sfxSrc.playOnAwake = false;
            var audio = audioRoot.AddComponent<AudioManager>();
            var aso = new SerializedObject(audio);
            aso.FindProperty("musicSource").objectReferenceValue = musicSrc;
            aso.FindProperty("sfxSource").objectReferenceValue = sfxSrc;
            string[] fields = { "music", "click", "select", "blocked", "match", "victory", "defeat", "popup" };
            for (int i = 0; i < fields.Length; i++) aso.FindProperty(fields[i]).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioClips[i]);
            aso.ApplyModifiedPropertiesWithoutUndo();

            // ================= Settings popup binding (built by BuildHome)
            var settingsRt = popupLayer.Find("Popup_Settings");
            var sContent = settingsRt.Find("Panel/Content");
            var homeInSettings = sContent.Find("HomeButton");
            if (homeInSettings == null)
            {
                homeInSettings = B.Instantiate(B.BtnSecondary, sContent, "HomeButton");
                homeInSettings.GetComponentInChildren<TextMeshProUGUI>().text = "Home";
                ((RectTransform)homeInSettings).sizeDelta = new Vector2(0, 130);
                B.AddLeadingIcon((RectTransform)homeInSettings, PA.IconHome);
            }
            foreach (var c in settingsRt.GetComponents<SettingsController>()) Object.DestroyImmediate(c);
            var settingsCtrl = settingsRt.gameObject.AddComponent<SettingsController>();
            B.SetRef(settingsCtrl, "popup", settingsRt.GetComponent<UIPopup>());
            B.SetRef(settingsCtrl, "musicToggle", sContent.Find("Toggle_Music").GetComponent<Toggle>());
            B.SetRef(settingsCtrl, "soundToggle", sContent.Find("Toggle_SoundFX").GetComponent<Toggle>());
            B.SetRef(settingsCtrl, "homeButton", homeInSettings.GetComponent<Button>());
            B.SetRef(settingsCtrl, "audioManager", audio);

            // ================= Flow controller
            var systems = roots.First(g => g.name == "Systems");
            foreach (var c in systems.GetComponents<GameFlowController>()) Object.DestroyImmediate(c);
            var flow = systems.AddComponent<GameFlowController>();
            var homeScreen = safe.Find("Screen_Home");
            var decor = new List<CanvasGroup>();
            foreach (var n in new[] { "BG_Home", "Deco_Books", "Deco_Lantern" })
            {
                var t = uiRoot.Find("Home_Background/" + n);
                if (t == null) continue;
                var cg = t.GetComponent<CanvasGroup>();
                if (cg == null) cg = t.gameObject.AddComponent<CanvasGroup>(); // explicit Unity null check (no ??)
                decor.Add(cg);
            }
            var fso = new SerializedObject(flow);
            void R(string f, Object v) => fso.FindProperty(f).objectReferenceValue = v;
            R("level", level); R("motion", motion);
            R("home", homeScreen.GetComponent<HomeScreenController>());
            R("homeScreen", homeScreen.GetComponent<CanvasGroup>());
            R("gameplayScreen", group);
            var dp = fso.FindProperty("homeOnlyDecor"); dp.arraySize = decor.Count;
            for (int i = 0; i < decor.Count; i++) dp.GetArrayElementAtIndex(i).objectReferenceValue = decor[i];
            R("board", boardCtrl); R("tray", trayCtrl);
            R("progressBar", bar.GetComponent<UIProgressBar>()); R("progressLabel", progressLabel); R("levelLabel", levelLabel);
            R("cauldron", cauldron); R("gameplaySettingsButton", settingsBtn.GetComponent<Button>());
            R("settings", settingsCtrl); R("result", resultCtrl); R("audioManager", audio); R("uiRoot", uiRoot);
            fso.ApplyModifiedPropertiesWithoutUndo();

            screen.gameObject.SetActive(false);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Add("Gameplay screen, Result popup, Settings binding, AudioManager, GameFlowController built");
            return log;
        }

        private static MotionSettings EnsureMotion(List<string> log)
        {
            var m = AssetDatabase.LoadAssetAtPath<MotionSettings>(MotionPath);
            if (m != null) return m;
            PotionPalsArtPipeline.EnsureFolder(System.IO.Path.GetDirectoryName(MotionPath).Replace('\\', '/'));
            m = ScriptableObject.CreateInstance<MotionSettings>();
            AssetDatabase.CreateAsset(m, MotionPath);
            log.Add("MotionSettings: " + MotionPath);
            return m;
        }

        /// <summary>BGM streams (Vorbis), SFX decompress on load — only for the clips actually used.</summary>
        private static void ConfigureAudioImports(List<string> log)
        {
            for (int i = 0; i < AudioClips.Length; i++)
            {
                var imp = AssetImporter.GetAtPath(AudioClips[i]) as AudioImporter;
                if (imp == null) { log.Add("Missing audio: " + AudioClips[i]); continue; }
                var s = imp.defaultSampleSettings;
                var want = i == 0 ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                if (s.loadType == want && s.compressionFormat == AudioCompressionFormat.Vorbis && imp.forceToMono == (i != 0)) continue;
                s.loadType = want; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = i == 0 ? 0.5f : 0.7f;
                imp.defaultSampleSettings = s;
                imp.forceToMono = i != 0;
                imp.SaveAndReimport();
                log.Add("Audio import: " + System.IO.Path.GetFileName(AudioClips[i]));
            }
        }
    }
}

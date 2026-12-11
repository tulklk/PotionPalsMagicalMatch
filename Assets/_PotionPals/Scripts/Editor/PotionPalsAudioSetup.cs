using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PotionPals.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// Builds AM_PotionPals.mixer (Master → Music → BGM | SFX → UI, Gameplay, Magic, Ambient, Result) and wires the
    /// AudioManager cues chosen with PotionPalsAudioAnalysis. Unity has no public API to author mixer groups, so the
    /// internal AudioMixerController is driven by reflection (every step is checked and reported; the AudioManager
    /// falls back to source-level mute/gains if the mixer is missing).
    /// </summary>
    public static class PotionPalsAudioSetup
    {
        public const string MixerPath = PotionPalsPaths.Root + "/Audio/Mixers/AM_PotionPals.mixer";
        private const string T = "Assets/ThirdParty/";
        private const string SP = T + "softpop-ui-sounds-free-1.0.0/softpop-free/ogg/";
        private const string WI = T + "Witchy_UI_Sounds/Witchy_UI_Sounds/OGG/";
        private const string WC = T + "Witchcraft_and_Potions_SFX/Witchcraft_and_Potions_SFX/OGG/";
        private const string CH = T + "chisper-magic-sound-effects/Chisper Magic Sound Effects/OGG/";
        private const string JI = T + "kenney_music-jingles/Audio/Pizzicato jingles/";
        private const string FS = T + "Fantasy Song Pack Volume 1/";
        public const string HomeMusic = FS + "back_to_nature.mp3";
        /// <summary>Gameplay music per phase of <see cref="LevelsPerPhase"/> levels (phase 1 = levels 1-4, ...); wraps after the last.</summary>
        public static readonly string[] GameplayPhaseMusic =
        {
            FS + "bells_of_winter.mp3",      // phase 1: levels 1-4
            FS + "jaunt.mp3",                // phase 2: levels 5-8
            FS + "fairy_lights.mp3",         // phase 3: levels 9-12
            FS + "springly_sprigs.mp3",      // phase 4: levels 13-16
            FS + "homestead.mp3",            // phase 5: levels 17-20
            FS + "wandering_woodlands.mp3",  // phase 6: levels 21-24
            FS + "snow_day.mp3",             // phase 7: levels 25-28
        };
        public const int LevelsPerPhase = 4;
        public static string GameplayMusic => GameplayPhaseMusic[0];
        public const string AmbientLoop = WC + "cauldron_bubble_loop.ogg";

        /// <summary>Relative gains (spec): Master 80 %, BGM 30 %, UI 45 %, Gameplay 70 %, Magic 60 %, Ambient 15 %, Result 80 %.</summary>
        public static readonly (string group, string parent, float linear)[] Groups =
        {
            ("Music", "Master", 1f), ("BGM", "Music", 0.30f),
            ("SFX", "Master", 1f), ("UI", "SFX", 0.45f), ("Gameplay", "SFX", 0.70f), ("Magic", "SFX", 0.60f), ("Ambient", "SFX", 0.15f), ("Result", "SFX", 0.80f),
        };

        public static readonly (Sfx id, string path, AudioBus bus, float vol, float jitter, float cooldown)[] Cues =
        {
            (Sfx.Click, SP + "tap/tap_02.ogg", AudioBus.UI, 1f, 0.04f, 0.04f),
            (Sfx.Toggle, SP + "toggle/toggle_01.ogg", AudioBus.UI, 1f, 0.03f, 0.04f),
            (Sfx.Popup, SP + "panel/panel_02.ogg", AudioBus.UI, 0.9f, 0f, 0.1f),
            (Sfx.PopupClose, SP + "panel/panel_01.ogg", AudioBus.UI, 0.7f, 0f, 0.1f),
            (Sfx.Select, SP + "pop/pop_02.ogg", AudioBus.Gameplay, 0.9f, 0.08f, 0.03f),
            (Sfx.Landing, SP + "drop/drop_01.ogg", AudioBus.Gameplay, 0.75f, 0.06f, 0.03f),
            (Sfx.Blocked, SP + "error/error_01.ogg", AudioBus.Gameplay, 0.6f, 0.03f, 0.15f),
            (Sfx.Match, SP + "star/star_02.ogg", AudioBus.Gameplay, 1f, 0.05f, 0.05f),
            (Sfx.MatchSparkle, CH + "twinkle-star-sparkle.ogg", AudioBus.Magic, 0.9f, 0.05f, 0.05f),
            (Sfx.EnergyCharge, WC + "magic_sparkle_trail.ogg", AudioBus.Magic, 0.55f, 0.04f, 0.1f),
            (Sfx.CauldronPlop, WC + "potion_ingredient_drop.ogg", AudioBus.Gameplay, 0.75f, 0.05f, 0.1f),
            (Sfx.Warning, WI + "notify_01_crystal_ball.ogg", AudioBus.UI, 0.8f, 0f, 1f),
            (Sfx.Transition, SP + "whoosh/whoosh_01.ogg", AudioBus.Magic, 0.9f, 0f, 0.2f),
            (Sfx.Victory, WC + "potion_brew_complete.ogg", AudioBus.Result, 0.9f, 0f, 1f),
            (Sfx.VictoryJingle, JI + "jingles_PIZZI02.ogg", AudioBus.Result, 1f, 0f, 1f),
            (Sfx.Defeat, JI + "jingles_PIZZI01.ogg", AudioBus.Result, 1f, 0f, 1f),
            (Sfx.DefeatJingle, JI + "jingles_PIZZI01.ogg", AudioBus.Result, 1f, 0f, 1f),
            (Sfx.Smoke, WC + "vanish_in_smoke.ogg", AudioBus.Result, 0.8f, 0f, 1f),
            // Expansion Phase 2
            (Sfx.BoosterUnlock, WI + "success_05_familiar_unlocked.ogg", AudioBus.Magic, 0.9f, 0f, 0.5f),
            (Sfx.Rewind, CH + "teleport-out.ogg", AudioBus.Magic, 0.8f, 0.03f, 0.2f),
            (Sfx.ShuffleSwirl, CH + "magic-vortex-swirl.ogg", AudioBus.Magic, 0.8f, 0f, 0.3f),
            (Sfx.MagicWand, CH + "magic-wand-sparkle.ogg", AudioBus.Magic, 0.9f, 0.03f, 0.2f),
            (Sfx.Combo, SP + "star/star_01.ogg", AudioBus.Gameplay, 0.9f, 0f, 0.1f),
            (Sfx.ChestCharge, CH + "magic-shimmer-swell.ogg", AudioBus.Magic, 0.85f, 0f, 0.5f),
            (Sfx.ChestOpen, SP + "reward/reward_01.ogg", AudioBus.Result, 1f, 0f, 0.5f),
            (Sfx.RewardReveal, WI + "success_02_coven_level_up.ogg", AudioBus.Result, 0.9f, 0f, 0.5f),
            (Sfx.DialoguePop, SP + "text/text_01.ogg", AudioBus.UI, 0.7f, 0.03f, 0.15f),
            (Sfx.WarningSoft, SP + "notify/notify_01.ogg", AudioBus.UI, 0.6f, 0f, 1f),
            (Sfx.BoosterDenied, SP + "cancel/cancel_01.ogg", AudioBus.UI, 0.7f, 0f, 0.2f),
            // Game-feel phase: ceramic crack → shatter, tiered combo chimes (polyphony limited by per-cue cooldowns)
            (Sfx.TilePress, SP + "tap/tap_01.ogg", AudioBus.Gameplay, 0.55f, 0.06f, 0.05f),
            (Sfx.TileCrack, WI + "error_02_cracked_crystal.ogg", AudioBus.Gameplay, 0.45f, 0.05f, 0.12f),
            (Sfx.TileShatter, WC + "counterspell_break.ogg", AudioBus.Gameplay, 0.6f, 0.06f, 0.12f),
            (Sfx.TileUnblock, WI + "hover_02_crystal_twinkle.ogg", AudioBus.Magic, 0.45f, 0.08f, 0.12f),
            (Sfx.ComboNice, CH + "cartoon-wink-sparkle.ogg", AudioBus.Magic, 0.8f, 0.02f, 0.2f),
            (Sfx.ComboGreat, CH + "healing-spell.ogg", AudioBus.Magic, 0.8f, 0.02f, 0.2f),
            (Sfx.ComboAmazing, CH + "magical-transformation.ogg", AudioBus.Magic, 0.85f, 0f, 0.25f),
            (Sfx.ComboMagical, WI + "success_04_moon_blessing.ogg", AudioBus.Magic, 0.9f, 0f, 0.3f),
            (Sfx.FinalMatch, CH + "holy-light-spell.ogg", AudioBus.Result, 0.85f, 0f, 1f),
            // Last Chance – Magic Revival (no cat-sob clip exists in the project: none is faked)
            (Sfx.LastChanceAppear, WI + "cancel_01_music_box_fall.ogg", AudioBus.Result, 0.6f, 0f, 1f),
            (Sfx.CountdownTick, WI + "hover_01_music_box_tick.ogg", AudioBus.UI, 0.5f, 0f, 0.3f),
            (Sfx.ReviveConfirm, WI + "confirm_04_moon_chime.ogg", AudioBus.UI, 0.8f, 0f, 0.5f),
            (Sfx.HopeChime, WI + "confirm_01_music_box_rise.ogg", AudioBus.Magic, 0.55f, 0f, 0.5f),
            (Sfx.ReviveCast, WC + "charm_blessing_cast.ogg", AudioBus.Magic, 0.75f, 0f, 0.5f),
            (Sfx.ReviveSuccess, WC + "page_glow_reveal.ogg", AudioBus.Result, 0.75f, 0f, 0.5f),
            (Sfx.CatHappy, WC + "black_cat_familiar_purr.ogg", AudioBus.Magic, 0.35f, 0f, 1f),
        };

        public static float ToDb(float linear) => linear <= 0.0001f ? -80f : 20f * Mathf.Log10(linear);

        // ================================================================== mixer (reflection on internal editor API)
        public static AudioMixer EnsureMixer(List<string> log)
        {
            var existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (existing != null) return existing;
            PotionPalsArtPipeline.EnsureFolder(System.IO.Path.GetDirectoryName(MixerPath).Replace('\\', '/'));
            try
            {
                var asm = typeof(UnityEditor.Editor).Assembly;
                var ctrlT = asm.GetType("UnityEditor.Audio.AudioMixerController", true);
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
                var ctrl = ctrlT.GetMethods(F).First(m => m.Name == "CreateMixerControllerAtPath" && m.GetParameters().Length == 1).Invoke(null, new object[] { MixerPath });
                var master = ctrlT.GetProperty("masterGroup", F).GetValue(ctrl);
                var snapshot = ctrlT.GetProperty("TargetSnapshot", F)?.GetValue(ctrl) ?? ctrlT.GetProperty("startSnapshot", F).GetValue(ctrl);
                var create = ctrlT.GetMethods(F).First(m => m.Name == "CreateNewGroup" && m.GetParameters().Length == 2);
                var addChild = ctrlT.GetMethods(F).First(m => m.Name == "AddChildToParent" && m.GetParameters().Length == 2);
                var groups = new Dictionary<string, object> { ["Master"] = master };

                void SetVol(object g, float db)
                {
                    var m = g.GetType().GetMethods(F).First(x => x.Name == "SetValueForVolume" && x.GetParameters().Length == 3);
                    m.Invoke(g, new[] { ctrl, snapshot, (object)db });
                }

                foreach (var (name, parent, linear) in Groups)
                {
                    var g = create.Invoke(ctrl, new object[] { name, false });
                    addChild.Invoke(ctrl, new[] { g, groups[parent] });
                    groups[name] = g;
                    SetVol(g, ToDb(linear));
                }
                SetVol(master, ToDb(0.8f));

                // expose Music / SFX attenuation as "MusicVolume" / "SFXVolume" (Settings toggles)
                var pathT = asm.GetType("UnityEditor.Audio.AudioGroupParameterPath", true);
                var addExposed = ctrlT.GetMethods(F).First(m => m.Name == "AddExposedParameter" && m.GetParameters().Length == 1);
                var exposedProp = ctrlT.GetProperty("exposedParameters", F);
                foreach (var (groupName, paramName) in new[] { ("Music", "MusicVolume"), ("SFX", "SFXVolume") })
                {
                    var g = groups[groupName];
                    var guid = g.GetType().GetMethods(F).First(m => m.Name == "GetGUIDForVolume" && m.GetParameters().Length == 0).Invoke(g, null);
                    addExposed.Invoke(ctrl, new[] { Activator.CreateInstance(pathT, g, guid) });
                    var arr = (Array)exposedProp.GetValue(ctrl);
                    for (int i = 0; i < arr.Length; i++)
                    {
                        var e = arr.GetValue(i);
                        var gf = e.GetType().GetField("guid", F);
                        if (!gf.GetValue(e).Equals(guid)) continue;
                        e.GetType().GetField("name", F).SetValue(e, paramName);
                        arr.SetValue(e, i);
                    }
                    exposedProp.SetValue(ctrl, arr);
                }
                EditorUtility.SetDirty((UnityEngine.Object)ctrl);
                AssetDatabase.SaveAssets();
                log.Add("AudioMixer created: " + MixerPath);
            }
            catch (Exception ex)
            {
                log.Add("AudioMixer creation FAILED (fallback to source gains): " + ex.GetBaseException().Message);
            }
            return AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        }

        public static AudioMixerGroup Group(AudioMixer mixer, string name) =>
            mixer == null ? null : mixer.FindMatchingGroups(name).FirstOrDefault(g => g.name == name);

        // ================================================================== AudioManager wiring
        public static void Configure(AudioManager am, List<string> log)
        {
            var mixer = EnsureMixer(log);
            ConfigureImports(log);
            var root = am.gameObject;
            AudioSource Src(string name)
            {
                var t = root.transform.Find(name);
                if (t == null) { t = new GameObject(name).transform; t.SetParent(root.transform, false); }
                var s = t.GetComponent<AudioSource>(); if (s == null) s = t.gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                return s;
            }
            var so = new SerializedObject(am);
            void R(string f, UnityEngine.Object v) => so.FindProperty(f).objectReferenceValue = v;
            R("mixer", mixer);
            R("musicGroup", Group(mixer, "BGM"));
            R("uiGroup", Group(mixer, "UI")); R("gameplayGroup", Group(mixer, "Gameplay")); R("magicGroup", Group(mixer, "Magic"));
            R("ambientGroup", Group(mixer, "Ambient")); R("resultGroup", Group(mixer, "Result"));
            R("musicSource", Src("Music")); R("musicSourceB", Src("MusicB")); R("ambientSource", Src("Ambient")); R("sfxSource", Src("SFX"));
            R("music", Clip(HomeMusic)); R("gameplayMusic", Clip(GameplayMusic)); R("ambientLoop", Clip(AmbientLoop));
            var phases = so.FindProperty("gameplayPhaseMusic"); phases.arraySize = GameplayPhaseMusic.Length;
            for (int i = 0; i < GameplayPhaseMusic.Length; i++) phases.GetArrayElementAtIndex(i).objectReferenceValue = Clip(GameplayPhaseMusic[i]);
            so.FindProperty("levelsPerPhase").intValue = LevelsPerPhase;
            var list = so.FindProperty("cues"); list.arraySize = Cues.Length;
            for (int i = 0; i < Cues.Length; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                var c = Cues[i];
                e.FindPropertyRelative("id").enumValueIndex = (int)c.id;
                e.FindPropertyRelative("clip").objectReferenceValue = Clip(c.path);
                e.FindPropertyRelative("bus").enumValueIndex = (int)c.bus;
                e.FindPropertyRelative("volume").floatValue = c.vol;
                e.FindPropertyRelative("pitchJitter").floatValue = c.jitter;
                e.FindPropertyRelative("cooldown").floatValue = c.cooldown;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            log.Add("AudioManager: mixer " + (mixer != null ? "OK" : "missing") + ", " + Cues.Length + " cues");
        }

        private static AudioClip Clip(string path)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (c == null) Debug.LogWarning("[PotionPals] Audio clip not found: " + path);
            return c;
        }

        /// <summary>Music streams; ambient loop compressed in memory; SFX decompress on load (mono). Only the clips in use.</summary>
        private static void ConfigureImports(List<string> log)
        {
            var targets = Cues.Select(c => (c.path, AudioClipLoadType.DecompressOnLoad, true, 0.7f))
                .Concat(GameplayPhaseMusic.Select(p => (p, AudioClipLoadType.Streaming, false, 0.5f)))
                .Concat(new[] { (HomeMusic, AudioClipLoadType.Streaming, false, 0.5f),
                                (AmbientLoop, AudioClipLoadType.CompressedInMemory, true, 0.5f) })
                .GroupBy(t => t.Item1).Select(g => g.First());
            foreach (var (path, load, mono, quality) in targets)
            {
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                var s = imp.defaultSampleSettings;
                if (s.loadType == load && s.compressionFormat == AudioCompressionFormat.Vorbis && imp.forceToMono == mono) continue;
                s.loadType = load; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = quality;
                imp.defaultSampleSettings = s; imp.forceToMono = mono;
                imp.SaveAndReimport();
                log.Add("Audio import: " + System.IO.Path.GetFileName(path));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Core;
using UnityEngine;
using UnityEngine.Audio;

namespace PotionPals.Audio
{
    public enum Sfx
    {
        Click, Select, Blocked, Match, Victory, Defeat, Popup,
        PopupClose, Toggle, Landing, MatchSparkle, EnergyCharge, CauldronPlop, Warning, Transition, VictoryJingle, DefeatJingle, Smoke,
        // Expansion Phase 2 (FTUE / boosters / rewards) – appended so serialized cue ids stay valid
        BoosterUnlock, Rewind, ShuffleSwirl, MagicWand, Combo, ChestCharge, ChestOpen, RewardReveal, DialoguePop, WarningSoft, BoosterDenied,
        // Game-feel phase (shatter / combo tiers)
        TilePress, TileCrack, TileShatter, TileUnblock, ComboNice, ComboGreat, ComboAmazing, ComboMagical, FinalMatch,
        // Last Chance – Magic Revival
        LastChanceAppear, CountdownTick, ReviveConfirm, HopeChime, ReviveCast, ReviveSuccess, CatHappy,
    }

    public enum AudioBus { UI, Gameplay, Magic, Ambient, Result }

    /// <summary>
    /// Audio service on AudioRoot (passed by reference, no singleton).
    /// Routing: Master → Music | SFX → (UI, Gameplay, Magic, Ambient, Result) in AM_PotionPals.mixer.
    /// Settings toggles mute the whole Music / SFX group (exposed params MusicVolume / SFXVolume) and the sources as a fallback.
    /// SFX use a small voice pool so each shot can get its own pitch variation; a per-cue cooldown prevents stacking.
    /// Music crossfades between Home and Gameplay loops and never restarts when popups open.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioManager : MonoBehaviour
    {
        [Serializable]
        public sealed class Cue
        {
            public Sfx id;
            public AudioClip clip;
            public AudioBus bus = AudioBus.Gameplay;
            [Range(0f, 1f)] public float volume = 1f;
            [Range(0f, 0.3f)] public float pitchJitter;
            public float cooldown = 0.04f;
        }

        [Header("Mixer")]
        [SerializeField] private AudioMixer mixer;
        [SerializeField] private AudioMixerGroup musicGroup;
        [SerializeField] private AudioMixerGroup uiGroup, gameplayGroup, magicGroup, ambientGroup, resultGroup;

        [Header("Sources")]
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioSource musicSourceB;
        [SerializeField] private AudioSource ambientSource;
        [SerializeField, Range(1, 16)] private int voices = 10;

        [Header("Music")]
        [SerializeField] private AudioClip music;          // Home loop
        [SerializeField] private AudioClip gameplayMusic;  // fallback when no phase track is set
        [Tooltip("Gameplay music per phase: element 0 plays for levels 1..levelsPerPhase, element 1 for the next phase, and so on. After the last phase the list starts over.")]
        [SerializeField] private AudioClip[] gameplayPhaseMusic = Array.Empty<AudioClip>();
        [SerializeField, Min(1)] private int levelsPerPhase = 4;
        [SerializeField] private AudioClip ambientLoop;
        [SerializeField] private float musicFade = 0.8f;

        [Header("Cues")]
        [SerializeField] private List<Cue> cues = new List<Cue>();

        // legacy single-clip fields (Phase 2 scenes) – used when no cue is defined
        [SerializeField] private AudioClip click, select, blocked, match, victory, defeat, popup;

        public bool MusicEnabled => GameSettings.MusicEnabled;
        public bool SoundEnabled => GameSettings.SoundEnabled;
        /// <summary>The music source currently audible.</summary>
        public AudioSource MusicSource => _musicActive != null ? _musicActive : musicSource;
        public AudioSource SfxSource => _voices.Count > 0 ? _voices[0] : sfxSource;
        public Sfx? LastPlayed { get; private set; }
        public AudioMixer Mixer => mixer;
        public AudioClip CurrentMusic => MusicSource != null ? MusicSource.clip : null;

        private readonly List<AudioSource> _voices = new List<AudioSource>();
        private readonly Dictionary<Sfx, Cue> _cueMap = new Dictionary<Sfx, Cue>();
        private readonly Dictionary<Sfx, float> _lastTime = new Dictionary<Sfx, float>();
        private AudioSource _musicActive;
        private int _nextVoice;
        private float _musicVolume = 1f;

        private void Awake()
        {
            foreach (var c in cues) if (c != null && c.clip != null) _cueMap[c.id] = c;

            if (sfxSource != null) { sfxSource.playOnAwake = false; sfxSource.outputAudioMixerGroup = gameplayGroup; _voices.Add(sfxSource); }
            for (int i = _voices.Count; i < voices; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                _voices.Add(s);
            }
            foreach (var s in new[] { musicSource, musicSourceB })
            {
                if (s == null) continue;
                s.loop = true; s.playOnAwake = false; s.outputAudioMixerGroup = musicGroup; s.volume = 0f;
            }
            if (ambientSource != null)
            {
                ambientSource.loop = true; ambientSource.playOnAwake = false; ambientSource.clip = ambientLoop;
                ambientSource.outputAudioMixerGroup = ambientGroup; ambientSource.volume = 1f;
            }
            ApplySettings();
            PlayMusic(music, 0f);
        }

        // ------------------------------------------------------------------ settings
        public void SetMusicEnabled(bool on) { GameSettings.MusicEnabled = on; ApplySettings(); }
        public void SetSoundEnabled(bool on) { GameSettings.SoundEnabled = on; ApplySettings(); }

        public void ApplySettings()
        {
            bool m = GameSettings.MusicEnabled, s = GameSettings.SoundEnabled;
            if (mixer != null)
            {
                mixer.SetFloat("MusicVolume", m ? 0f : -80f);
                mixer.SetFloat("SFXVolume", s ? 0f : -80f);
            }
            // source-level mute as well: works even without the mixer and silences the whole category instantly
            if (musicSource != null) musicSource.mute = !m;
            if (musicSourceB != null) musicSourceB.mute = !m;
            if (ambientSource != null) ambientSource.mute = !s;
            foreach (var v in _voices) v.mute = !s;
        }

        // ------------------------------------------------------------------ music
        /// <summary>Crossfades to <paramref name="clip"/>. Calling it again with the playing clip does nothing (no restart).</summary>
        public void PlayMusic(AudioClip clip, float fade = -1f)
        {
            if (clip == null || musicSource == null) return;
            if (fade < 0f) fade = musicFade;
            if (_musicActive != null && _musicActive.clip == clip && _musicActive.isPlaying) return;

            var from = _musicActive;
            var to = from == musicSource && musicSourceB != null ? musicSourceB : musicSource;
            to.DOKill(); to.clip = clip; to.time = 0f; to.volume = fade > 0f ? 0f : _musicVolume; to.Play();
            if (fade > 0f) to.DOFade(_musicVolume, fade).SetLink(gameObject);
            if (from != null && from != to)
            {
                from.DOKill();
                if (fade > 0f) from.DOFade(0f, fade).SetLink(gameObject).OnComplete(from.Stop);
                else from.Stop();
            }
            _musicActive = to;
        }

        public void PlayHomeMusic() => PlayMusic(music);
        public void PlayGameplayMusic() => PlayMusic(gameplayMusic != null ? gameplayMusic : music);

        /// <summary>Plays the phase track of <paramref name="levelNumber"/> (1-based). Replaying a level of the same phase does not restart it.</summary>
        public void PlayGameplayMusic(int levelNumber) => PlayMusic(GameplayMusicFor(levelNumber) ?? (gameplayMusic != null ? gameplayMusic : music));

        /// <summary>The phase track for a level, or null when no phase tracks are set.</summary>
        public AudioClip GameplayMusicFor(int levelNumber)
        {
            int i = PhaseTrackIndex(levelNumber, levelsPerPhase, gameplayPhaseMusic != null ? gameplayPhaseMusic.Length : 0);
            return i >= 0 ? gameplayPhaseMusic[i] : null;
        }

        /// <summary>Phase of a level (levels 1..perPhase = phase 0, ...), wrapped over <paramref name="trackCount"/>; -1 without tracks.</summary>
        public static int PhaseTrackIndex(int levelNumber, int perPhase, int trackCount)
        {
            if (trackCount <= 0) return -1;
            int phase = (Mathf.Max(1, levelNumber) - 1) / Mathf.Max(1, perPhase);
            return phase % trackCount;
        }

        /// <summary>Temporarily lowers the music (result stingers) and restores it.</summary>
        public void DuckMusic(float level, float hold)
        {
            if (_musicActive == null) return;
            _musicActive.DOKill();
            DOTween.Sequence().SetLink(gameObject)
                .Append(_musicActive.DOFade(_musicVolume * level, 0.25f))
                .AppendInterval(hold)
                .Append(_musicActive.DOFade(_musicVolume, 1.2f));
        }

        public void SetAmbient(bool on)
        {
            if (ambientSource == null || ambientSource.clip == null) return;
            if (on && !ambientSource.isPlaying) ambientSource.Play();
            else if (!on && ambientSource.isPlaying) ambientSource.Stop();
        }

        // ------------------------------------------------------------------ sfx
        public void Play(Sfx sfx, float volumeScale = 1f) => Play(sfx, volumeScale, 0f);

        /// <summary><paramref name="pitchOffset"/> raises the pitch on top of the cue's jitter (combo tiers).</summary>
        public void Play(Sfx sfx, float volumeScale, float pitchOffset)
        {
            if (!GameSettings.SoundEnabled) return;
            var cue = ResolveCue(sfx);
            if (cue == null || cue.clip == null) return;
            float now = Time.unscaledTime;
            if (_lastTime.TryGetValue(sfx, out var last) && now - last < cue.cooldown) return;
            _lastTime[sfx] = now;

            var voice = NextVoice();
            voice.clip = cue.clip;
            voice.outputAudioMixerGroup = Group(cue.bus);
            voice.volume = cue.volume * volumeScale;
            voice.pitch = 1f + pitchOffset + (cue.pitchJitter > 0f ? UnityEngine.Random.Range(-cue.pitchJitter, cue.pitchJitter) : 0f);
            voice.Play();
            LastPlayed = sfx;
        }

        private AudioSource NextVoice()
        {
            for (int i = 0; i < _voices.Count; i++)
            {
                var v = _voices[(_nextVoice + i) % _voices.Count];
                if (!v.isPlaying) { _nextVoice = (_nextVoice + i + 1) % _voices.Count; return v; }
            }
            var steal = _voices[_nextVoice];               // all busy: steal the oldest round-robin voice
            _nextVoice = (_nextVoice + 1) % _voices.Count;
            return steal;
        }

        private Cue ResolveCue(Sfx sfx)
        {
            if (_cueMap.TryGetValue(sfx, out var c)) return c;
            AudioClip legacy = sfx switch
            {
                Sfx.Click => click, Sfx.Select => select, Sfx.Blocked => blocked, Sfx.Match => match,
                Sfx.Victory => victory, Sfx.Defeat => defeat, Sfx.Popup => popup, _ => null,
            };
            if (legacy == null) return null;
            var cue = new Cue { id = sfx, clip = legacy, bus = AudioBus.Gameplay };
            _cueMap[sfx] = cue;
            return cue;
        }

        private AudioMixerGroup Group(AudioBus bus) => bus switch
        {
            AudioBus.UI => uiGroup, AudioBus.Magic => magicGroup, AudioBus.Ambient => ambientGroup,
            AudioBus.Result => resultGroup, _ => gameplayGroup,
        };

        /// <summary>Stops all one-shots (Home / Replay).</summary>
        public void StopAllSfx()
        {
            foreach (var v in _voices) v.Stop();
        }
    }
}

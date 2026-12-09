using DG.Tweening;
using PotionPals.Core;
using UnityEngine;

namespace PotionPals.Loading
{
    /// <summary>
    /// Loading-scene audio: soft ambience loop + a gentle chime on open + a whoosh on exit.
    /// Respects the saved Music / Sound settings. The ambience fades out before SCN_Main activates (no overlap with Home BGM).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoadingAudio : MonoBehaviour
    {
        [SerializeField] private AudioSource ambience;
        [SerializeField] private AudioSource sfx;
        [SerializeField] private AudioClip ambienceClip;
        [SerializeField] private AudioClip openChime;
        [SerializeField] private AudioClip transitionWhoosh;
        [SerializeField, Range(0f, 1f)] private float ambienceVolume = 0.35f;

        private void Awake()
        {
            ambience.loop = true; ambience.playOnAwake = false; ambience.clip = ambienceClip; ambience.volume = 0f;
            sfx.playOnAwake = false;
        }

        private void Start()
        {
            ApplySettings();
            if (GameSettings.MusicEnabled && ambienceClip != null)
            {
                ambience.Play();
                ambience.DOFade(ambienceVolume, 1.2f).SetLink(gameObject);
            }
            if (GameSettings.SoundEnabled && openChime != null) sfx.PlayOneShot(openChime, 0.7f);
        }

        public void ApplySettings()
        {
            ambience.mute = !GameSettings.MusicEnabled;
            sfx.mute = !GameSettings.SoundEnabled;
        }

        public void PlayTransition()
        {
            if (GameSettings.SoundEnabled && transitionWhoosh != null) sfx.PlayOneShot(transitionWhoosh, 0.8f);
            ambience.DOKill();
            ambience.DOFade(0f, 0.35f).SetLink(gameObject);
        }

        private void OnDestroy() => ambience.DOKill();
    }
}

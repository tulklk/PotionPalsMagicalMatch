using PotionPals.Audio;
using PotionPals.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>Binds the Settings popup toggles to GameSettings (PlayerPrefs) and the AudioManager.</summary>
    [DisallowMultipleComponent]
    public sealed class SettingsController : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private Toggle musicToggle;
        [SerializeField] private Toggle soundToggle;
        [SerializeField] private Button homeButton;
        [SerializeField] private AudioManager audioManager;

        public UIPopup Popup => popup;
        public Button HomeButton => homeButton;
        public Toggle MusicToggle => musicToggle;
        public Toggle SoundToggle => soundToggle;

        private void Awake()
        {
            musicToggle.onValueChanged.AddListener(on => { if (audioManager != null) audioManager.SetMusicEnabled(on); else GameSettings.MusicEnabled = on; });
            soundToggle.onValueChanged.AddListener(on => { if (audioManager != null) audioManager.SetSoundEnabled(on); else GameSettings.SoundEnabled = on; });
            popup.Opened += Sync;
            Sync();
        }

        private void OnEnable() => Sync();

        /// <summary>Show the in-game "Home" button only while a level is running.</summary>
        public void Open(bool showHomeButton)
        {
            if (homeButton != null) homeButton.gameObject.SetActive(showHomeButton);
            Sync();
            popup.Show();
        }

        private void Sync()
        {
            musicToggle.SetIsOnWithoutNotify(GameSettings.MusicEnabled);
            soundToggle.SetIsOnWithoutNotify(GameSettings.SoundEnabled);
        }
    }
}

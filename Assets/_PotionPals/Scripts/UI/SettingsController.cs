using System;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Settings popup (redesigned): Music / Sound / Haptics (/ Alerts) round switches, Language picker, Feedback, Home
    /// (gameplay only, behind a Leave confirmation) and the primary CTA (RESUME in a level, DONE from Home).
    /// <list type="bullet">
    /// <item>Preferences persist in <see cref="GameSettings"/> (PlayerPrefs) — never in the progression save.</item>
    /// <item>Alerts is hidden: the project has no local-notification system, so a switch would be fake.</item>
    /// <item>Feedback is hidden unless <see cref="feedbackUrl"/> is configured (no invented address).</item>
    /// <item>Version text comes from <see cref="Application.version"/>.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsController : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private RectTransform header;

        [Header("Switches")]
        [SerializeField] private SettingsToggleButton musicToggle;
        [SerializeField] private SettingsToggleButton soundToggle;
        [SerializeField] private SettingsToggleButton hapticsToggle;
        [SerializeField] private SettingsToggleButton alertsToggle;

        [Header("Rows")]
        [SerializeField] private Button languageButton;
        [SerializeField] private TextMeshProUGUI languageValue;
        [SerializeField] private RectTransform secondaryRow;
        [SerializeField] private Button feedbackButton;
        [SerializeField] private Button homeButton;
        [SerializeField] private Button primaryButton;
        [SerializeField] private LocalizedText primaryLabel;
        [SerializeField] private TextMeshProUGUI versionText;

        [Header("Child popups")]
        [SerializeField] private UIPopup languagePopup;
        [SerializeField] private Button englishButton;
        [SerializeField] private Button vietnameseButton;
        [SerializeField] private Image englishCheck;
        [SerializeField] private Image vietnameseCheck;
        [SerializeField] private UIPopup confirmPopup;
        [SerializeField] private Button confirmLeaveButton;
        [SerializeField] private Button confirmCancelButton;

        [Header("Services")]
        [SerializeField] private AudioManager audioManager;
        [Tooltip("Support page / mailto link. Empty = the Feedback button is hidden (no invented address).")]
        [SerializeField] private string feedbackUrl = "";

        /// <summary>The player confirmed leaving the running level (Home → Leave).</summary>
        public event Action LeaveConfirmed;

        public UIPopup Popup => popup;
        public Button HomeButton => homeButton;
        public SettingsToggleButton Music => musicToggle;
        public SettingsToggleButton Sound => soundToggle;
        public SettingsToggleButton HapticsToggle => hapticsToggle;
        public SettingsToggleButton Alerts => alertsToggle;
        public UIPopup LanguagePopup => languagePopup;
        public UIPopup ConfirmPopup => confirmPopup;
        public bool InGame { get; private set; }
        public string PrimaryKey => InGame ? "resume" : "done";

        private bool _wired;

        private void Awake() => Wire();

        private void Wire()
        {
            if (_wired) return;
            _wired = true;
            if (musicToggle != null) musicToggle.Changed += on => { if (audioManager != null) audioManager.SetMusicEnabled(on); else GameSettings.MusicEnabled = on; };
            if (soundToggle != null) soundToggle.Changed += on => { if (audioManager != null) audioManager.SetSoundEnabled(on); else GameSettings.SoundEnabled = on; };
            if (hapticsToggle != null) hapticsToggle.Changed += on => { GameSettings.HapticsEnabled = on; if (on) Haptics.Play(Haptics.Strength.Light); };
            if (alertsToggle != null) alertsToggle.Changed += on => GameSettings.NotificationsEnabled = on;
            if (languageButton != null) languageButton.onClick.AddListener(OpenLanguage);
            if (englishButton != null) englishButton.onClick.AddListener(() => ChooseLanguage(Loc.English));
            if (vietnameseButton != null) vietnameseButton.onClick.AddListener(() => ChooseLanguage(Loc.Vietnamese));
            if (feedbackButton != null) feedbackButton.onClick.AddListener(() => { if (!string.IsNullOrEmpty(feedbackUrl)) Application.OpenURL(feedbackUrl); });
            if (homeButton != null) homeButton.onClick.AddListener(AskLeave);
            if (confirmCancelButton != null) confirmCancelButton.onClick.AddListener(() => confirmPopup.Hide());
            if (confirmLeaveButton != null) confirmLeaveButton.onClick.AddListener(ConfirmLeave);
            if (primaryButton != null) primaryButton.onClick.AddListener(() => popup.Hide());
            if (popup != null)
            {
                popup.Showing += OnShowing;
                popup.Hiding += () => { if (languagePopup != null) languagePopup.Hide(); if (confirmPopup != null) confirmPopup.Hide(); };
            }
            Loc.Changed += Sync;
        }

        private void OnDestroy() => Loc.Changed -= Sync;

        /// <summary>Gameplay → Home + RESUME; Home screen → no Home, DONE.</summary>
        public void Open(bool inGame)
        {
            Wire();
            InGame = inGame;
            Sync();
            popup.Show();
        }

        private void OnShowing()
        {
            Sync();
            if (header == null) return;
            header.DOKill(true);
            header.localScale = Vector3.one;
            header.DOPunchScale(new Vector3(0.06f, 0.1f, 0f), 0.4f, 5, 0.6f).SetDelay(0.12f).SetUpdate(true).SetLink(gameObject);
        }

        private void Sync()
        {
            if (musicToggle != null) musicToggle.SetWithoutNotify(GameSettings.MusicEnabled);
            if (soundToggle != null) soundToggle.SetWithoutNotify(GameSettings.SoundEnabled);
            if (hapticsToggle != null) hapticsToggle.SetWithoutNotify(GameSettings.HapticsEnabled);
            if (alertsToggle != null) { alertsToggle.gameObject.SetActive(false); alertsToggle.SetWithoutNotify(GameSettings.NotificationsEnabled); }
            if (languageValue != null) languageValue.text = UIText.Normalize(Loc.NativeName(Loc.Language));
            if (englishCheck != null) englishCheck.enabled = Loc.Language == Loc.English;
            if (vietnameseCheck != null) vietnameseCheck.enabled = Loc.Language == Loc.Vietnamese;
            bool feedback = !string.IsNullOrEmpty(feedbackUrl);
            if (feedbackButton != null) feedbackButton.gameObject.SetActive(feedback);
            if (homeButton != null) homeButton.gameObject.SetActive(InGame);
            if (secondaryRow != null) secondaryRow.gameObject.SetActive(feedback || InGame);
            if (primaryLabel != null) primaryLabel.SetKey(PrimaryKey);
            if (versionText != null) versionText.text = UIText.Normalize(Loc.T("version", Application.version));
        }

        public void OpenLanguage()
        {
            Sync();
            if (languagePopup != null) languagePopup.Show();
        }

        public void ChooseLanguage(string code)
        {
            Loc.SetLanguage(code); // raises Loc.Changed → every LocalizedText / label owner re-renders now
            Sync();
            if (languagePopup != null) languagePopup.Hide();
        }

        public void AskLeave()
        {
            if (!InGame) return;
            if (confirmPopup != null) confirmPopup.Show(); else ConfirmLeave();
        }

        public void ConfirmLeave()
        {
            if (!InGame) return;
            if (confirmPopup != null) confirmPopup.Hide();
            LeaveConfirmed?.Invoke();
            popup.Hide();
        }
    }
}

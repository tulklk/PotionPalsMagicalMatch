using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// Persisted player preferences (PlayerPrefs, one key each). Static on purpose: plain data, no lifecycle.
    /// Kept apart from <see cref="PlayerProgressService"/> so a preference change can never touch progression.
    /// </summary>
    public static class GameSettings
    {
        public const string MusicKey = "potionpals.music";
        public const string SoundKey = "potionpals.sound";
        public const string HapticsKey = "potionpals.haptics";
        public const string NotificationsKey = "potionpals.notifications";
        public const string LanguageKey = "potionpals.language";

        public static bool MusicEnabled
        {
            get => PlayerPrefs.GetInt(MusicKey, 1) == 1;
            set { PlayerPrefs.SetInt(MusicKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool SoundEnabled
        {
            get => PlayerPrefs.GetInt(SoundKey, 1) == 1;
            set { PlayerPrefs.SetInt(SoundKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static bool HapticsEnabled
        {
            get => PlayerPrefs.GetInt(HapticsKey, 1) == 1;
            set { PlayerPrefs.SetInt(HapticsKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Stored for a future local-notification feature; no notification system ships yet (Alerts is hidden).</summary>
        public static bool NotificationsEnabled
        {
            get => PlayerPrefs.GetInt(NotificationsKey, 0) == 1;
            set { PlayerPrefs.SetInt(NotificationsKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Language code ("en", "vi"). Empty until the player picks one.</summary>
        public static string Language
        {
            get => PlayerPrefs.GetString(LanguageKey, "");
            set { PlayerPrefs.SetString(LanguageKey, value ?? ""); PlayerPrefs.Save(); }
        }
    }
}

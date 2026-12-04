using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>Persisted player preferences (PlayerPrefs). Static on purpose: plain data, no lifecycle.</summary>
    public static class GameSettings
    {
        public const string MusicKey = "potionpals.music";
        public const string SoundKey = "potionpals.sound";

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
    }
}

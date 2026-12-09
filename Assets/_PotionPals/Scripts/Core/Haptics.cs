using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// Short vibrations, gated by <see cref="GameSettings.HapticsEnabled"/>. Android: Vibrator service with a duration
    /// (falls back to Handheld.Vibrate); any failure (no vibrator, no permission) is swallowed. Editor / other platforms: no-op.
    /// </summary>
    public static class Haptics
    {
        public enum Strength { Light = 18, Medium = 32, Strong = 60 }

        /// <summary>Last request (for tests / QA): what would have vibrated.</summary>
        public static int RequestCount { get; private set; }
        public static Strength LastStrength { get; private set; }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject s_Vibrator;
        private static bool s_Resolved;
#endif

        public static void Play(Strength strength)
        {
            if (!GameSettings.HapticsEnabled) return;
            RequestCount++;
            LastStrength = strength;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (!s_Resolved)
                {
                    s_Resolved = true;
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        s_Vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (s_Vibrator != null && s_Vibrator.Call<bool>("hasVibrator")) s_Vibrator.Call("vibrate", (long)(int)strength);
                else Handheld.Vibrate();
            }
            catch (System.Exception) { /* devices without a vibrator / permission: silently skip */ }
#endif
        }
    }
}

using UnityEditor;

namespace PotionPals.EditorTools
{
    public static class PotionPalsEditorUtil
    {
        /// <summary>Clears the Console so a following check only sees new messages.</summary>
        public static void ClearConsole()
        {
            var type = System.Type.GetType("UnityEditor.LogEntries, UnityEditor");
            type?.GetMethod("Clear")?.Invoke(null, null);
        }

        /// <summary>Repacks every Sprite Atlas for Android (same as a build would).</summary>
        [MenuItem("Tools/Potion Pals/Art/Repack Sprite Atlases (Android)", priority = 41)]
        public static void RepackAtlases() =>
            UnityEditor.U2D.SpriteAtlasUtility.PackAllAtlases(BuildTarget.Android, false);
    }
}

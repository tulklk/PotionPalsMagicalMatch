namespace PotionPals.EditorTools
{
    /// <summary>Single source of truth for project paths and target values used by setup + validation.</summary>
    public static class PotionPalsPaths
    {
        public const string Root = "Assets/_PotionPals";
        public const string UrpAsset = "Assets/Settings/UniversalRP.asset";
        public const string Renderer2DAsset = "Assets/Settings/Renderer2D.asset";
        public const string SampleScene = "Assets/Scenes/SampleScene.unity";
        public const string MainScene = Root + "/Scenes/SCN_Main.unity";
        public const string LoadingScene = Root + "/Scenes/SCN_Loading.unity";
        public const string VolumeProfile = Root + "/Settings/Volumes/VP_PotionPals_Global.asset";

        public const string ProductName = "Potion Pals - Magical Match";
        public const string Version = "0.1.0";
        public const string PackageName = "com.potionpals.magicalmatch";
        public const string QualityLevelName = "Medium";

        public static readonly string[] SortingLayers =
        {
            "Default", "Background", "Environment", "Board", "Tiles", "Characters", "VFX", "UI", "UIEffects", "Overlay",
        };

        public static readonly string[] Folders =
        {
            "Art/Backgrounds", "Art/Characters", "Art/Tiles",
            "Art/UI/Buttons", "Art/UI/Panels", "Art/UI/Icons", "Art/UI/Frames",
            "Art/Props", "Art/Textures", "Art/SpriteAtlases", "Art/Fonts",
            "Audio/BGM", "Audio/SFX", "Audio/Mixers",
            "Animations/Controllers", "Animations/Clips",
            "Data/Tiles", "Data/Levels", "Data/MotionSettings", "Data/VFXSettings",
            "Materials/UI", "Materials/Sprites", "Materials/VFX",
            "Shaders/UI", "Shaders/Sprites", "Shaders/VFX", "Shaders/SubGraphs",
            "VFX/Particles", "VFX/Flipbooks", "VFX/Textures",
            "Prefabs/Core", "Prefabs/Gameplay", "Prefabs/UI", "Prefabs/VFX",
            "Scenes",
            "Scripts/Core", "Scripts/Gameplay", "Scripts/Presentation", "Scripts/UI",
            "Scripts/Audio", "Scripts/VFX", "Scripts/Utilities", "Scripts/Editor",
            "Settings/Rendering", "Settings/Volumes",
            "Tests/EditMode", "Tests/PlayMode",
        };

        // Deep Violet #30204D
        public static readonly UnityEngine.Color32 CameraBackground = new UnityEngine.Color32(0x30, 0x20, 0x4D, 0xFF);
    }
}

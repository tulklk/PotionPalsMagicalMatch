using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// The imported Magic Shop sprite pack (Assets/ThirdParty/Magic_Shop_Sprites): resolved paths + import configuration.
    /// Only the importer settings (.meta) change — the PNG sources are untouched. Sprites become Single (the pack shipped as
    /// "Multiple" without sub-sprites), no mip-maps, clamp, bilinear, high-quality compression, ASTC 4×4 on Android, and real
    /// 9-slice borders where the art stretches (panels, buy buttons, tab / capsule pills, blank badges).
    /// Unused currencies (Gem, Energy, Ticket, Star token), UFO / Gems / Others tabs, Planet / Comet and baked-text badges are
    /// deliberately not used by the shop.
    /// </summary>
    public static class PotionPalsShopSkin
    {
        public const string Root = "Assets/ThirdParty/Magic_Shop_Sprites";
        public static readonly string DailyRewardIcon = Root + "/DailyRewardIcon.png", ShopIcon = Root + "/ShopIcon.png";
        static string P(string folder, string name) => Root + "/" + folder + "/" + name + ".png";

        public static readonly string TabOffers = P("01_Tabs", "Tab_Offers"), TabBundles = P("01_Tabs", "Tab_Bundles"),
            TabCoins = P("01_Tabs", "Tab_Coins"), TabBoosters = P("01_Tabs", "Tab_Boosters");
        public static readonly string Coin = P("02_Currencies", "Coin");
        public static readonly string Plus = P("03_Controls", "Plus"), Lock = P("03_Controls", "Lock"), Info = P("03_Controls", "Info");
        public static readonly string ChestGold = P("05_Packages", "Chest_Gold"), ChestLegendary = P("05_Packages", "Chest_Legendary"),
            CoinBag = P("05_Packages", "Coin_Bag"), CoinPouch = P("05_Packages", "Coin_Pouch"), CoinTreasure = P("05_Packages", "Coin_Treasure_Box"),
            GiftBox = P("05_Packages", "Gift_Box"), GiftPremium = P("05_Packages", "Gift_Premium");
        public static readonly string PanelCream = P("06_Panels", "Panel_Cream"), PanelLavender = P("06_Panels", "Panel_Lavender"), PanelPurple = P("06_Panels", "Panel_Purple");
        public static readonly string Back = P("07_Buttons", "Back"), Close = P("07_Buttons", "Close"),
            BuyNormal = P("07_Buttons", "Buy_Normal"), BuyPressed = P("07_Buttons", "Buy_Pressed"), BuyDisabled = P("07_Buttons", "Buy_Disabled"),
            TabNormal = P("07_Buttons", "Tab_Normal"), TabSelected = P("07_Buttons", "Tab_Selected"), TabDisabled = P("07_Buttons", "Tab_Disabled");
        public static readonly string BadgeGold = P("09_Blank_Badges", "Badge_Gold"), BadgeGreen = P("09_Blank_Badges", "Badge_Green"),
            BadgePurple = P("09_Blank_Badges", "Badge_Purple"), BadgeRed = P("09_Blank_Badges", "Badge_Red");
        public static readonly string SparkleLarge = P("10_Decorations", "Sparkle_Large"), SparkleMedium = P("10_Decorations", "Sparkle_Medium"),
            SparkleSmall = P("10_Decorations", "Sparkle_Small"), StarLarge = P("10_Decorations", "Star_Large"), StarSmall = P("10_Decorations", "Star_Small");

        /// <summary>Every sprite of the pack the shop uses, with its 9-slice border (zero = not stretched).</summary>
        public static readonly Dictionary<string, Vector4> Used = new Dictionary<string, Vector4>
        {
            [TabOffers] = Vector4.zero, [TabBundles] = Vector4.zero, [TabCoins] = Vector4.zero, [TabBoosters] = Vector4.zero,
            [Coin] = Vector4.zero, [Plus] = Vector4.zero, [Lock] = Vector4.zero, [Info] = Vector4.zero,
            [ChestGold] = Vector4.zero, [ChestLegendary] = Vector4.zero, [CoinBag] = Vector4.zero, [CoinPouch] = Vector4.zero,
            [CoinTreasure] = Vector4.zero, [GiftBox] = Vector4.zero, [GiftPremium] = Vector4.zero,
            [PanelCream] = new Vector4(46, 46, 46, 46), [PanelLavender] = new Vector4(46, 46, 46, 46), [PanelPurple] = new Vector4(46, 46, 46, 46),
            [Back] = Vector4.zero, [Close] = Vector4.zero,
            [BuyNormal] = new Vector4(56, 50, 56, 52), [BuyPressed] = new Vector4(56, 48, 56, 48), [BuyDisabled] = new Vector4(56, 48, 56, 48),
            [TabNormal] = new Vector4(50, 44, 50, 44), [TabSelected] = new Vector4(50, 44, 50, 44), [TabDisabled] = new Vector4(50, 44, 50, 44),
            [BadgeGold] = new Vector4(46, 40, 46, 40), [BadgeGreen] = new Vector4(46, 40, 46, 40), [BadgePurple] = new Vector4(46, 40, 46, 40), [BadgeRed] = new Vector4(46, 40, 46, 40),
            [DailyRewardIcon] = Vector4.zero, [ShopIcon] = Vector4.zero,
            [SparkleLarge] = Vector4.zero, [SparkleMedium] = Vector4.zero, [SparkleSmall] = Vector4.zero, [StarLarge] = Vector4.zero, [StarSmall] = Vector4.zero,
        };

        [MenuItem("Tools/Potion Pals/Shop/Configure Magic Shop Sprite Pack", priority = 162)]
        public static void ConfigureMenu() => Debug.Log("[PotionPals] " + string.Join("\n", Configure()));

        public static List<string> Configure()
        {
            var log = new List<string>();
            int changed = 0;
            foreach (var kv in Used)
            {
                var imp = AssetImporter.GetAtPath(kv.Key) as TextureImporter;
                if (imp == null) { log.Add("MISSING sprite " + kv.Key); continue; }
                var android = imp.GetPlatformTextureSettings("Android");
                bool needs = imp.textureType != TextureImporterType.Sprite || imp.spriteImportMode != SpriteImportMode.Single || imp.spriteBorder != kv.Value
                             || imp.mipmapEnabled || imp.isReadable || imp.wrapMode != TextureWrapMode.Clamp || imp.filterMode != FilterMode.Bilinear
                             || imp.textureCompression != TextureImporterCompression.CompressedHQ || !android.overridden || android.format != TextureImporterFormat.ASTC_4x4;
                if (!needs) continue;
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spriteBorder = kv.Value;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.isReadable = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Bilinear;
                imp.maxTextureSize = 1024;
                imp.textureCompression = TextureImporterCompression.CompressedHQ; // gold outlines stay clean
                android.overridden = true; android.maxTextureSize = 1024; android.format = TextureImporterFormat.ASTC_4x4;
                imp.SetPlatformTextureSettings(android);
                imp.SaveAndReimport();
                changed++;
            }
            log.Add($"Magic Shop sprite pack: {Used.Count} sprites used, {changed} import settings updated (sources untouched)");
            return log;
        }
    }
}

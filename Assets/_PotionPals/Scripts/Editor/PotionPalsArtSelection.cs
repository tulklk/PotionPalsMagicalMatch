using System.Collections.Generic;

namespace PotionPals.EditorTools
{
    /// <summary>
    /// The curated list of third-party assets actually used by the game (picked from contact sheets).
    /// Assets stay in place under Assets/ThirdParty; only these get their import settings tuned.
    /// </summary>
    public static class PotionPalsArtSelection
    {
        public const string Hearthbrew = "Assets/ThirdParty/cozy-apothecary-ui-kit-hearthbrew-lite-assets/Hearthbrew_Cozy_Apothecary_UI_Lite";
        public const string HB2x = Hearthbrew + "/2x/";
        public const string HBManifest = Hearthbrew + "/manifest.json";
        public const string Alchemy256 = "Assets/ThirdParty/32_free_fantasy_alchemy_icons/256x256/";
        public const string Alchemy512 = "Assets/ThirdParty/32_free_fantasy_alchemy_icons/512x512/";
        public const string Potions = "Assets/ThirdParty/ce_freebie_potion_pack_01/";
        public const string Particles = "Assets/ThirdParty/kenney_particle-pack/PNG (Transparent)/";
        public const string LightMasks = "Assets/ThirdParty/kenney_light-masks-1.0/Transparent/";

        public const string FontFraunces = Hearthbrew + "/fonts/Fraunces[SOFT,WONK,opsz,wght].ttf";
        public const string FontAndika = Hearthbrew + "/fonts/Andika-Regular.ttf";

        // Hearthbrew UI chrome (2x scale = 1 px per canvas unit in our 1080x1920 canvas).
        public static readonly string[] UIChrome =
        {
            "button/btn_primary_md_normal.png", "button/btn_primary_md_pressed.png", "button/btn_primary_md_disabled.png",
            "panels/panel_list_row_9s_normal.png", "panels/panel_list_row_9s_selected.png",
            "icon_button/ibtn_square_md_normal.png", "icon_button/ibtn_square_md_pressed.png", "icon_button/ibtn_square_md_disabled.png",
            "icon_button/ibtn_square_md_selected.png",
            "icon_button/ibtn_close_md_normal.png", "icon_button/ibtn_close_md_pressed.png",
            "panels/panel_window_main_9s.png", "panels/panel_title_plate_9s.png", "panels/panel_tooltip_9s.png",
            "bar/bar_frame_md_9s.png", "bar/bar_fill_mana.png",
            "toggle/toggle_switch_off_normal.png", "toggle/toggle_switch_on_normal.png",
            "slot/slot_square_md_empty.png", "slot/slot_square_md_normal.png",
            "dividers/divider_rule_oak.png",
        };

        public static readonly string[] UIIcons =
        {
            "icons/ui_system/ui_settings.png", "icons/ui_system/ui_volume_on.png", "icons/ui_system/ui_volume_off.png",
            "icons/ui_system/ui_play.png", "icons/ui_system/ui_pause.png",
        };

        /// <summary>id, display name, icon file (256px set), accent colour hex. 8 distinct silhouettes + hues.</summary>
        public static readonly (string id, string name, string file, string accent)[] Tiles =
        {
            // Production Assets (order = LevelDefinition type index; existing TD assets are remapped in place)
            ("health_potion",  "Health Potion",  "Tile_Icon_HealthPotion.png",  "#FF4D63"),
            ("mana_potion",    "Mana Potion",    "Tile_Icon_ManaPotion.png",    "#4DA6FF"),
            ("magic_leaf",     "Magic Leaf",     "Tile_Icon_MagicLeaf.png",     "#5ED16A"),
            ("sun_star",       "Sun Star",       "Tile_Icon_SunStar.png",       "#FFC845"),
            ("magic_mushroom", "Magic Mushroom", "Tile_Icon_MagicMushroom.png", "#FF7A6B"),
            ("frost_crystal",  "Frost Crystal",  "Tile_Icon_FrostCrystal.png",  "#6FD3FF"),
            ("fire_essence",   "Fire Essence",   "Tile_Icon_FireEssence.png",   "#FF8A1F"),
            ("amethyst",       "Amethyst",       "Tile_Icon_Amethyst.png",      "#B06CFF"),
        };

        public const string Mascot = Alchemy512 + "roots_magic_01.png";
        public const string Cauldron = HB2x + "icons/tools_crafting/tool_cauldron.png";

        public static readonly string[] PropPotions =
        {
            Potions + "ce_potion_pack_blue_potions_freebie_02.png",
            Potions + "ce_potion_pack_pink_potions_freebie_02.png",
            Potions + "ce_potion_pack_green_potions_freebie_01.png",
            Potions + "ce_potion_pack_gold_potions_freebie_01.png",
            Potions + "ce_potion_pack_teal_potions_freebie_01.png",
            Potions + "ce_potion_pack_red_potions_freebie_02.png",
        };

        public static readonly string[] Glows =
        {
            LightMasks + "circle_a.png",
            Particles + "star_06.png", Particles + "star_01.png", Particles + "magic_05.png",
            Particles + "circle_05.png",
        };

        public const string GeneratedBackground = PotionPalsPaths.Root + "/Art/Backgrounds/BG_Workshop_Gradient.png";

        public static IEnumerable<string> UIChromePaths() { foreach (var p in UIChrome) yield return HB2x + p; }
        public static IEnumerable<string> UIIconPaths() { foreach (var p in UIIcons) yield return HB2x + p; }
        public static IEnumerable<string> TilePaths() { foreach (var t in Tiles) yield return PA.Tile + t.file; }
    }

    /// <summary>Official Potion Pals Production Assets (AI-assisted art made for this game). Single source of truth for paths.</summary>
    public static class PA
    {
        public const string Root = "Assets/ThirdParty/PotionPals_Production_Assets/";
        public const string Char = Root + "Character_Props/", Env = Root + "Environment/", Tile = Root + "Tile/", UI = Root + "UI/", VFX = Root + "VFX/";

        // Character_Props (renamed from 1..8 after visual verification)
        public static readonly (string from, string to)[] CharacterRenames =
        {
            ("1", "Cauldron_Liquid"), ("2", "Wizard_Cat_Excited"), ("3", "Wizard_Cat_Happy"), ("4", "Wizard_Cat_Idle"),
            ("5", "Wizard_Cat_Sad"), ("6", "Wizard_Cat_Worried"), ("7", "Cauldron_Base"), ("8", "Cauldron_Glow"),
        };
        public const string CatIdle = Char + "Wizard_Cat_Idle.png", CatHappy = Char + "Wizard_Cat_Happy.png", CatExcited = Char + "Wizard_Cat_Excited.png";
        public const string CatWorried = Char + "Wizard_Cat_Worried.png", CatSad = Char + "Wizard_Cat_Sad.png";
        public const string CauldronBase = Char + "Cauldron_Base.png", CauldronLiquid = Char + "Cauldron_Liquid.png", CauldronGlow = Char + "Cauldron_Glow.png";
        public static readonly string[] Cats = { CatIdle, CatHappy, CatExcited, CatWorried, CatSad };

        public const string HomeBG = Env + "HomeBG.png", PlayBG = Env + "PlayBG.png", WinBG = Env + "WinBG.png", DefeatBG = Env + "DefeatBG.png";
        public static readonly string[] Backgrounds = { HomeBG, PlayBG, WinBG, DefeatBG };
        public const string DecoShelf = Env + "Foreground_Decoration_01_AlchemyShelf.png", DecoBooks = Env + "Foreground_Decoration_02_CrystalBooks.png";
        public const string DecoLantern = Env + "Foreground_Decoration_03_PotionsLantern.png", DecoMushroom = Env + "Foreground_Decoration_04_MushroomPlanter.png";
        public static readonly string[] Decorations = { DecoShelf, DecoBooks, DecoLantern, DecoMushroom };

        public const string TileBase = Tile + "Tile_Base.png", TileBlocked = Tile + "Tile_Base_Blocked.png", TileHighlight = Tile + "Tile_Highlight.png", TileShadow = Tile + "Tile_Shadow.png";
        public const string TrayFrame = Tile + "Tray_Frame.png", TraySlot = Tile + "Tray_Slot.png";

        public const string BtnPrimary = UI + "Button_Primary.png", BtnSecondary = UI + "Button_Secondary.png", BtnDisabled = UI + "Button_Disabled.png";
        public const string Logo = UI + "Game_Logo.png", PopupHeader = UI + "Popup_Header.png", PopupPanel = UI + "Popup_Panel.png";
        public const string BarBG = UI + "Progress_Bar_BG.png", BarFill = UI + "Progress_Bar_Fill.png", ToggleOn = UI + "Toggle_On.png", ToggleOff = UI + "Toggle_Off.png";
        public const string IconClose = UI + "Icon_Close.png", IconHome = UI + "Icon_Home.png", IconMusic = UI + "Icon_Music.png";
        public const string IconReplay = UI + "Icon_Replay.png", IconSettings = UI + "Icon_Settings.png", IconSound = UI + "Icon_Sound.png";

        public const string Confetti = VFX + "Confetti.png", Glow = VFX + "Glow_Particle.png", Trail = VFX + "Magic_Trail.png";
        public const string Ring = VFX + "Shockwave_Ring.png", Smoke = VFX + "Smoke_Particle.png", Star = VFX + "Star_Particle.png";
        public static readonly string[] VfxTextures = { Confetti, Glow, Trail, Ring, Smoke, Star };

        // Tile_Shadow is no longer used (tiles have no shadow plate) → not packed; the asset itself is kept
        public static readonly string[] AtlasTiles = { TileBase, TileBlocked, TileHighlight, TraySlot };
        public static readonly string[] AtlasUI = { BtnPrimary, BtnSecondary, BtnDisabled, PopupHeader, PopupPanel, BarBG, BarFill, ToggleOn, ToggleOff,
                                                    IconClose, IconHome, IconMusic, IconReplay, IconSettings, IconSound, TrayFrame };
        public static readonly string[] AtlasCharacters = { CauldronBase, CauldronLiquid, CauldronGlow };
    }
}

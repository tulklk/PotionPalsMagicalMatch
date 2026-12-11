using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace PotionPals.Core
{
    /// <summary>
    /// Lightweight localization: one key → text table per language, kept in one place (no strings scattered in components).
    /// <list type="bullet">
    /// <item><see cref="T"/> resolves a key (with string.Format args).</item>
    /// <item><see cref="Line"/> translates an authored English line (tutorial dialogue, victory copy, dynamic labels such as
    /// "LEVEL 3") so data assets stay in English and the UI still switches language.</item>
    /// </list>
    /// Switching raises <see cref="Changed"/>; <c>LocalizedText</c> components and label owners re-render immediately,
    /// nothing restarts, progression is untouched. Adding a language = one more table.
    /// </summary>
    public static class Loc
    {
        public const string English = "en", Vietnamese = "vi";
        public static readonly string[] Supported = { English, Vietnamese };

        public static event Action Changed;

        private static string s_Lang;

        /// <summary>Current language: the saved choice, else English (the default until the player picks one).</summary>
        public static string Language
        {
            get
            {
                if (string.IsNullOrEmpty(s_Lang))
                {
                    var saved = GameSettings.Language;
                    s_Lang = IsSupported(saved) ? saved : English;
                }
                return s_Lang;
            }
        }

        public static bool IsSupported(string code) => code == English || code == Vietnamese;

        public static void SetLanguage(string code)
        {
            if (!IsSupported(code)) code = English;
            GameSettings.Language = code;
            if (code == s_Lang) return;
            s_Lang = code;
            Changed?.Invoke();
        }

        /// <summary>Display name of a language in its own language.</summary>
        public static string NativeName(string code) => code == Vietnamese ? "Tiếng Việt" : "English";

        public static string T(string key, params object[] args)
        {
            var table = Language == Vietnamese ? Vi : En;
            if (!table.TryGetValue(key, out var s) && !En.TryGetValue(key, out s)) return key;
            return args != null && args.Length > 0 ? string.Format(s, args) : s;
        }

        public static bool HasKey(string key) => En.ContainsKey(key);
        public static IEnumerable<string> Keys => En.Keys;
        public static bool HasVietnamese(string key) => Vi.ContainsKey(key);

        // ------------------------------------------------------------------ authored English lines
        private static readonly (Regex re, string key)[] Patterns =
        {
            (new Regex(@"^LEVEL (\d+)$"), "level_n"),
            (new Regex(@"^MAGIC PROGRESS (\d+)/(\d+)$"), "magic_progress"),
            (new Regex(@"^(\d+) more levels to your reward!$"), "reward_more_levels"),
        };

        /// <summary>Translates an English source line (exact match or a known pattern); unknown lines pass through.</summary>
        public static string Line(string english)
        {
            if (string.IsNullOrEmpty(english) || Language == English) return english;
            if (LinesVi.TryGetValue(english, out var vi)) return vi;
            foreach (var (re, key) in Patterns)
            {
                var m = re.Match(english);
                if (!m.Success) continue;
                var args = new object[m.Groups.Count - 1];
                for (int i = 1; i < m.Groups.Count; i++) args[i - 1] = m.Groups[i].Value;
                return T(key, args);
            }
            return english;
        }

        public static IEnumerable<string> TranslatedLines => LinesVi.Keys;

        // ------------------------------------------------------------------ tables
        private static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            ["settings_title"] = "SETTINGS",
            ["music"] = "Music", ["sound"] = "Sound", ["haptics"] = "Haptics", ["alerts"] = "Alerts",
            ["language"] = "Language", ["feedback"] = "Feedback", ["home"] = "Home",
            ["resume"] = "RESUME", ["done"] = "DONE",
            ["version"] = "Version {0}",
            ["language_title"] = "LANGUAGE",
            ["leave_title"] = "LEAVE LEVEL?",
            ["leave_body"] = "Your progress in this level will be lost. Your rewards and unlocked levels are safe.",
            ["cancel"] = "Cancel", ["leave"] = "Leave",
            ["level_n"] = "LEVEL {0}",
            ["magic_progress"] = "MAGIC PROGRESS {0}/{1}",
            ["tagline"] = "A little magic awaits...",
            ["booster_undo"] = "Undo", ["booster_shuffle"] = "Shuffle", ["booster_magic"] = "Magic", ["booster_hint"] = "Try me!",
            ["tap_to_continue"] = "Tap to continue",
            ["claim_reward"] = "CLAIM REWARD",
            ["reward_one_more"] = "Just 1 more level!",
            ["reward_more_levels"] = "{0} more levels to your reward!",
            // Daily Magic Rewards
            ["daily_title"] = "Daily Magic Rewards", ["day_n"] = "Day {0}", ["day_short"] = "DAY\n{0}",
            ["daily_choose"] = "Choose one mystery gift!", ["daily_choose_sub"] = "A little magic awaits you!",
            ["daily_your_reward"] = "Your reward!", ["daily_grand"] = "Grand Magic Chest!", ["daily_grand_sub"] = "Seven magical days completed!",
            ["daily_claimed"] = "Already claimed", ["daily_next_in"] = "Next reward in", ["daily_continue"] = "Continue", ["daily_collect"] = "Collect", ["daily_collect_x2"] = "Collect x2", ["daily_ad_soon"] = "Watching an ad for x2 is coming soon!",
            ["lc_title"] = "LAST CHANCE!", ["lc_tagline"] = "One more spell, one more chance!", ["lc_revive"] = "REVIVE", ["lc_watch_ad"] = "WATCH AD", ["lc_free_revive"] = "FREE REVIVE", ["lc_revive_coins"] = "{0} coins", ["lc_tiles_cleared"] = "TILES CLEARED", ["lc_restarting"] = "Restarting in {0}s", ["lc_restored"] = "Magic restored!", ["lc_try_again"] = "Let's try again!", ["lc_unavailable"] = "Revive unavailable.", ["lc_retry_now"] = "TRY AGAIN",
            ["daily_free"] = "FREE", ["daily_tomorrow"] = "Come back tomorrow!", ["daily_unavailable"] = "Reward unavailable",
            ["daily_retry"] = "Could not save. Tap a gift to try again.", ["daily_clock"] = "Check your device time, then come back!",
            // Daily Magic Streak
            ["streak_title"] = "Daily Magic Streak", ["streak_continue"] = "Continue", ["streak_collect"] = "Collect", ["streak_claim"] = "Claim Reward",
            ["streak_claim_next"] = "Next Chest", ["streak_next_reward"] = "Next Reward", ["streak_day"] = "Day {0}",
            ["streak_longest"] = "Longest Streak: {0}", ["streak_tomorrow"] = "Return tomorrow!", ["streak_days"] = "day streak",
            ["streak_next_day_in"] = "Next streak day in", ["streak_reward_ready"] = "A magical chest is ready to open!",
            ["streak_retry"] = "Could not save. Tap to try again.",
            ["streak_dialog_start"] = "Complete a level today to begin your magical streak!",
            ["streak_dialog_continue"] = "Complete a level today to continue your streak!",
            ["streak_dialog_grow"] = "Wonderful! Your magic is growing!",
            ["streak_dialog_treasure"] = "Amazing! You discovered a magical treasure!",
            ["streak_dialog_ready"] = "Your magical reward is ready!",
            ["streak_dialog_done"] = "Great work! Return tomorrow to continue your streak.",
            ["streak_dialog_cycle"] = "Seven magical days! The legendary chest is yours!",
            ["streak_dialog_reset"] = "A new magical journey awaits. Let's begin again!",
            ["streak_chest_bronze"] = "Bronze Magic Chest", ["streak_chest_silver"] = "Silver Magic Chest",
            ["streak_chest_golden"] = "Golden Magic Chest", ["streak_chest_legendary"] = "Legendary Magic Chest",
            ["coins"] = "Coins",
            // Magic Shop
            ["shop_title"] = "Magic Shop", ["shop_button"] = "SHOP", ["shop_open"] = "Shop",
            ["tab_offers"] = "Offers", ["tab_bundles"] = "Bundles", ["tab_coins"] = "Coins", ["tab_boosters"] = "Boosters",
            ["shop_badge_popular"] = "MOST POPULAR", ["shop_badge_best"] = "BEST VALUE", ["shop_badge_starter"] = "STARTER",
            ["shop_buy"] = "Buy", ["shop_purchased"] = "Purchased", ["shop_demo"] = "DEMO",
            ["shop_demo_title"] = "Store Unavailable", ["shop_demo_body"] = "Real-money purchases are not available yet.",
            ["shop_coming_soon"] = "Coming soon", ["shop_coming_soon_body"] = "This option will arrive in a future update.",
            ["shop_unavailable"] = "Unavailable", ["shop_restore_button"] = "Restore",
            ["shop_restore_unavailable"] = "Restoring needs a connected store. Please try again later.", ["shop_restore_done"] = "Your purchases were restored.",
            ["shop_not_enough"] = "Not Enough Coins", ["shop_not_enough_body"] = "You need {0} more coins.", ["shop_get_coins"] = "Get Coins",
            ["shop_locked"] = "Locked", ["shop_unlocks_at"] = "Unlocks at Level {0}", ["shop_limit_body"] = "You already own this one-time offer.",
            ["shop_purchase_done"] = "Purchase complete!", ["shop_error_title"] = "Oops!", ["shop_error_body"] = "Something went wrong. Please try again.",
            ["shop_save_failed"] = "Could not save. Nothing was spent, please try again.",
            ["shop_out_of"] = "Out of {0}!", ["shop_out_of_body"] = "Get more in the Magic Shop.", ["shop_daily_home"] = "Claim your daily gift from the Home screen.",
            ["shop_starter_name"] = "Starter Offer", ["shop_starter_desc"] = "One time only: 800 coins + 2 of every booster.",
            ["shop_daily_name"] = "Daily Free Gift", ["shop_daily_desc"] = "Pick a mystery gift every day!",
            ["shop_noads_name"] = "Remove Ads", ["shop_noads_desc"] = "Play without ads – coming soon!",
            ["shop_restore_name"] = "Restore Purchases", ["shop_restore_desc"] = "Get your purchases back on a new device.",
            ["shop_bundle_apprentice"] = "Apprentice Pack", ["shop_bundle_alchemist"] = "Alchemist Pack", ["shop_bundle_grand"] = "Grand Wizard Pack",
            ["shop_bundle_legendary"] = "Legendary Sorcerer Pack",
            ["shop_coin_small"] = "Handful of Coins", ["shop_coin_medium"] = "Coin Pouch", ["shop_coin_large"] = "Coin Bag", ["shop_coin_xl"] = "Treasure Box",
            ["shop_coin_mega"] = "Golden Chest", ["shop_coin_legendary"] = "Legendary Chest",
            ["shop_booster_undo"] = "Undo ×3", ["shop_booster_undo_desc"] = "Sends your last ingredient back to the board.",
            ["shop_booster_shuffle"] = "Shuffle ×3", ["shop_booster_shuffle_desc"] = "Re-deals the board into a winnable mix.",
            ["shop_booster_magic"] = "Magic Match ×3", ["shop_booster_magic_desc"] = "Brews one match instantly.",
            ["shop_booster_bundle"] = "All Boosters ×3", ["shop_booster_bundle_desc"] = "3 of each booster – the best price!",
            ["shop_confirm_title"] = "Confirm Purchase", ["shop_confirm"] = "Buy", ["shop_demo_notice"] = "Demo Purchase — No real payment",
            ["shop_processing"] = "Processing...", ["shop_pending"] = "Waiting for the store...",
            ["shop_failed_title"] = "Purchase Failed", ["shop_failed_body"] = "The purchase did not go through. Nothing was charged.",
            ["shop_cancelled"] = "The purchase was cancelled. Nothing was charged.", ["shop_timeout"] = "The store did not answer. Nothing was charged.",
            ["shop_not_enough_detail"] = "You have {0} coins and need {1} more.",
            ["cos_avatar_01"] = "Wizard Cat", ["cos_avatar_01_desc"] = "The apprentice who started it all.",
            ["cos_avatar_02"] = "Pink Cat", ["cos_avatar_02_desc"] = "Sweet, sleepy and always cheerful.",
            ["cos_avatar_03"] = "Forest Cat", ["cos_avatar_03_desc"] = "A quiet friend of every forest herb.",
            ["cos_avatar_04"] = "Explorer Husky", ["cos_avatar_04_desc"] = "Goggles on, ready for any quest.",
            ["cos_avatar_05"] = "Flower Rabbit", ["cos_avatar_05_desc"] = "Brings a little spring to every brew.",
            ["cos_avatar_06"] = "Scholar Owl", ["cos_avatar_06_desc"] = "Reads spellbooks by golden candlelight.",
            ["cos_avatar_07"] = "Orange Fox", ["cos_avatar_07_desc"] = "Warm sparks follow this clever fox.",
            ["cos_avatar_08"] = "Bamboo Panda", ["cos_avatar_08_desc"] = "Calm as a bamboo grove in the breeze.",
            ["cos_avatar_09"] = "Flower Deer", ["cos_avatar_09_desc"] = "Petals drift wherever she wanders.",
            ["cos_avatar_10"] = "Winter Penguin", ["cos_avatar_10_desc"] = "Snowflakes dance around this cozy friend.",
            ["cos_avatar_11"] = "Potion Frog", ["cos_avatar_11_desc"] = "Bubbles with bright potion magic.",
            ["cos_avatar_12"] = "Explorer Raccoon", ["cos_avatar_12_desc"] = "Golden dust from far-away ruins.",
            ["cos_avatar_13"] = "Fluffy Alpaca", ["cos_avatar_13_desc"] = "Soft as a cloud, sparkly as candy.",
            ["cos_avatar_14"] = "Potion Hedgehog", ["cos_avatar_14_desc"] = "A tiny brewer with a glowing flask.",
            ["cos_avatar_15"] = "Magic Penguin", ["cos_avatar_15_desc"] = "Wrapped in a cool blue energy aura.",
            ["cos_avatar_16"] = "Fire Dragon", ["cos_avatar_16_desc"] = "A baby dragon with a warm, flickering glow.",
            ["cos_avatar_17"] = "Rainbow Unicorn", ["cos_avatar_17_desc"] = "Rainbows and stars follow her everywhere.",
            ["cos_avatar_18"] = "Crystal Otter", ["cos_avatar_18_desc"] = "Crystal energy swirls around its orb.",
            ["cos_avatar_19"] = "Star Mouse", ["cos_avatar_19_desc"] = "A tiny wizard who speaks with the stars.",
            ["cos_avatar_20"] = "Mystic Kitsune", ["cos_avatar_20_desc"] = "A legendary spirit fox of gold and crimson light.",
            ["cos_frame_01"] = "Classic Gold", ["cos_frame_01_desc"] = "A timeless golden frame.",
            ["cos_frame_02"] = "Amethyst Gem", ["cos_frame_02_desc"] = "Polished amethyst and gold.",
            ["cos_frame_03"] = "Silver Moon", ["cos_frame_03_desc"] = "Soft silver under a crescent moon.",
            ["cos_frame_04"] = "Emerald Vine", ["cos_frame_04_desc"] = "Leafy vines from the potion garden.",
            ["cos_frame_05"] = "Ice Crystal", ["cos_frame_05_desc"] = "Clear ice from the northern peaks.",
            ["cos_frame_06"] = "Ruby Flame", ["cos_frame_06_desc"] = "Rubies wrapped in dancing flames.",
            ["cos_frame_07"] = "Pink Blossom", ["cos_frame_07_desc"] = "A wreath of falling blossoms.",
            ["cos_frame_08"] = "Ocean Shell", ["cos_frame_08_desc"] = "Pearls and shells from the deep sea.",
            ["cos_frame_09"] = "Celestial Moon", ["cos_frame_09_desc"] = "Moonlight and twinkling night stars.",
            ["cos_frame_10"] = "Royal Crown", ["cos_frame_10_desc"] = "Fit for the realm's finest alchemist.",
            ["cos_frame_11"] = "Steampunk Gears", ["cos_frame_11_desc"] = "Ticking gears with gleaming highlights.",
            ["cos_frame_12"] = "Spellbook", ["cos_frame_12_desc"] = "Bound in an ancient book of spells.",
            ["cos_frame_13"] = "Alchemy Potion", ["cos_frame_13_desc"] = "Bubbling flasks of every colour.",
            ["cos_frame_14"] = "Halloween", ["cos_frame_14_desc"] = "Pumpkins, purple magic and orange embers.",
            ["cos_frame_15"] = "Snowflake", ["cos_frame_15_desc"] = "Frosted with sparkling snowflakes.",
            ["cos_frame_16"] = "Rainbow Cloud", ["cos_frame_16_desc"] = "A rainbow resting on fluffy clouds.",
            ["cos_frame_17"] = "Sakura", ["cos_frame_17_desc"] = "Cherry petals on a spring breeze.",
            ["cos_frame_18"] = "Purple Crystal", ["cos_frame_18_desc"] = "Glowing crystals full of magic.",
            ["cos_frame_19"] = "Tropical Island", ["cos_frame_19_desc"] = "Palm leaves and warm sunshine.",
            ["cos_frame_20"] = "Coral Reef", ["cos_frame_20_desc"] = "Coral, bubbles and ocean light.",
            ["cos_frame_21"] = "Angel Wings", ["cos_frame_21_desc"] = "Soft wings carried by starlight.",
            ["cos_frame_22"] = "Kitsune Charm", ["cos_frame_22_desc"] = "A spirit charm of red and gold.",
            ["cos_frame_23"] = "Lucky Clover", ["cos_frame_23_desc"] = "Four leaves of very good luck.",
            ["cos_frame_24"] = "Legendary Gold", ["cos_frame_24_desc"] = "The crown jewel of every collection.",
            ["profile_title"] = "Magic Profile", ["profile_tab_avatars"] = "Avatars", ["profile_tab_frames"] = "Frames",
            ["profile_equip"] = "Equip", ["profile_equipped"] = "Equipped", ["profile_owned"] = "Owned", ["profile_buy"] = "Buy",
            ["profile_confirm"] = "Confirm", ["profile_edit_name"] = "Edit Name", ["profile_not_enough"] = "Not Enough Coins",
            ["profile_purchase_success"] = "Purchase Successful", ["profile_level"] = "Level {0}",
            ["profile_progress_avatars"] = "Avatars owned {0}/{1}", ["profile_progress_frames"] = "Frames owned {0}/{1}",
            ["profile_cancel"] = "Cancel", ["profile_save"] = "Save", ["profile_buy_title"] = "Unlock Cosmetic",
            ["profile_balance"] = "Your coins: {0}", ["profile_need_more"] = "You need {0} more coins.", ["profile_get_coins"] = "Get Coins",
            ["profile_name_hint"] = "3–20 characters", ["profile_name_empty"] = "Please enter a name.", ["profile_name_short"] = "At least 3 characters.",
            ["profile_name_long"] = "At most 20 characters.", ["profile_name_invalid"] = "This name has characters that can't be used.",
            ["profile_name_failed"] = "Could not save. Please try again.", ["profile_animated"] = "Animated",
            ["profile_purchase_failed"] = "Purchase failed. No coins were spent.",
            ["rarity_common"] = "Common", ["rarity_uncommon"] = "Uncommon", ["rarity_rare"] = "Rare", ["rarity_epic"] = "Epic",
            ["rarity_legendary"] = "Legendary", ["rarity_mythic"] = "Mythic",
            ["profile_rank_0"] = "Magic Apprentice", ["profile_rank_1"] = "Potion Adept", ["profile_rank_2"] = "Grand Alchemist", ["profile_rank_3"] = "Archmage Collector",
            ["profile_get_more_coins"] = "GET MORE COINS", ["profile_required"] = "Required", ["profile_missing"] = "Missing {0} coins",
            ["profile_filter_all"] = "All", ["profile_filter_owned"] = "Owned", ["profile_filter_locked"] = "Locked", ["profile_new"] = "NEW",
            ["profile_complete_reward"] = "Complete all: +{0}", ["profile_collection_complete"] = "Collection complete! +{0} coins",
            // phase completion reward screen
            ["phase_completed"] = "PHASE COMPLETED", ["phase_rewards"] = "Magical Rewards!", ["phase_n"] = "Phase {0}",
            ["phase_chest_tap"] = "Tap the chest to open it!", ["title_new"] = "NEW TITLE UNLOCKED",
            ["title_apprentice"] = "Apprentice Wizard", ["title_apprentice_desc"] = "Your magical journey has just begun!",
            ["rewards_yours"] = "YOUR REWARDS", ["rewards_collected"] = "Your rewards have been collected.",
            ["reward_name_magic"] = "Magic Match", ["btn_continue"] = "CONTINUE",
        };

        private static readonly Dictionary<string, string> Vi = new Dictionary<string, string>
        {
            ["settings_title"] = "CÀI ĐẶT",
            ["music"] = "Nhạc", ["sound"] = "Âm thanh", ["haptics"] = "Rung", ["alerts"] = "Thông báo",
            ["language"] = "Ngôn ngữ", ["feedback"] = "Góp ý", ["home"] = "Trang chủ",
            ["resume"] = "TIẾP TỤC", ["done"] = "XONG",
            ["version"] = "Phiên bản {0}",
            ["language_title"] = "NGÔN NGỮ",
            ["leave_title"] = "RỜI MÀN CHƠI?",
            ["leave_body"] = "Tiến trình của màn này sẽ bị mất. Phần thưởng và các màn đã mở khóa vẫn được giữ nguyên.",
            ["cancel"] = "Hủy", ["leave"] = "Rời đi",
            ["level_n"] = "MÀN {0}",
            ["magic_progress"] = "NĂNG LƯỢNG PHÉP {0}/{1}",
            ["tagline"] = "Phép màu nhỏ đang chờ bạn...",
            ["booster_undo"] = "Hoàn tác", ["booster_shuffle"] = "Xáo trộn", ["booster_magic"] = "Phép thuật", ["booster_hint"] = "Dùng thử nhé!",
            ["tap_to_continue"] = "Chạm để tiếp tục",
            ["claim_reward"] = "NHẬN THƯỞNG",
            ["reward_one_more"] = "Chỉ còn 1 màn nữa!",
            ["reward_more_levels"] = "Còn {0} màn nữa để nhận thưởng!",
            // Daily Magic Rewards
            ["daily_title"] = "Phần thưởng hằng ngày", ["day_n"] = "Ngày {0}", ["day_short"] = "NGÀY\n{0}",
            ["daily_choose"] = "Chọn một hộp quà bí ẩn!", ["daily_choose_sub"] = "Một bất ngờ phép thuật đang chờ bạn!",
            ["daily_your_reward"] = "Phần thưởng của bạn!", ["daily_grand"] = "Rương phép thuật!", ["daily_grand_sub"] = "Hoàn thành 7 ngày phép thuật!",
            ["daily_claimed"] = "Đã nhận thưởng", ["daily_next_in"] = "Phần thưởng tiếp theo sau", ["daily_continue"] = "Tiếp tục", ["daily_collect"] = "Nhận", ["daily_collect_x2"] = "Nhận x2", ["daily_ad_soon"] = "Xem quảng cáo để nhận x2 sắp ra mắt!",
            ["lc_title"] = "CƠ HỘI CUỐI!", ["lc_tagline"] = "Thêm một phép thuật, thêm một cơ hội!", ["lc_revive"] = "HỒI SINH", ["lc_watch_ad"] = "XEM QUẢNG CÁO", ["lc_free_revive"] = "HỒI SINH MIỄN PHÍ", ["lc_revive_coins"] = "{0} xu", ["lc_tiles_cleared"] = "Ô ĐÃ GHÉP", ["lc_restarting"] = "Chơi lại sau {0} giây", ["lc_restored"] = "Phép thuật đã được khôi phục!", ["lc_try_again"] = "Thử lại nào!", ["lc_unavailable"] = "Hiện chưa thể hồi sinh.", ["lc_retry_now"] = "CHƠI LẠI",
            ["daily_free"] = "MIỄN PHÍ", ["daily_tomorrow"] = "Hẹn gặp lại vào ngày mai!", ["daily_unavailable"] = "Chưa thể nhận thưởng",
            ["daily_retry"] = "Chưa lưu được. Chạm vào hộp quà để thử lại.", ["daily_clock"] = "Hãy kiểm tra giờ trên thiết bị rồi quay lại nhé!",
            // Daily Magic Streak
            ["streak_title"] = "Chuỗi phép thuật mỗi ngày", ["streak_continue"] = "Tiếp tục", ["streak_collect"] = "Nhận", ["streak_claim"] = "Nhận thưởng",
            ["streak_claim_next"] = "Rương tiếp theo", ["streak_next_reward"] = "Phần thưởng tiếp theo", ["streak_day"] = "Ngày {0}",
            ["streak_longest"] = "Chuỗi dài nhất: {0}", ["streak_tomorrow"] = "Hãy quay lại vào ngày mai!", ["streak_days"] = "ngày liên tiếp",
            ["streak_next_day_in"] = "Ngày tiếp theo sau", ["streak_reward_ready"] = "Một rương phép thuật đang chờ bạn mở!",
            ["streak_retry"] = "Chưa lưu được. Chạm để thử lại.",
            ["streak_dialog_start"] = "Hoàn thành một màn chơi hôm nay để bắt đầu chuỗi phép thuật!",
            ["streak_dialog_continue"] = "Hoàn thành một màn chơi hôm nay để duy trì chuỗi phép thuật!",
            ["streak_dialog_grow"] = "Tuyệt quá! Phép thuật của bạn đang lớn dần!",
            ["streak_dialog_treasure"] = "Tuyệt vời! Bạn vừa khám phá một kho báu phép thuật!",
            ["streak_dialog_ready"] = "Phần thưởng phép thuật của bạn đã sẵn sàng!",
            ["streak_dialog_done"] = "Làm tốt lắm! Hãy quay lại vào ngày mai để duy trì chuỗi nhé.",
            ["streak_dialog_cycle"] = "Bảy ngày phép thuật! Rương huyền thoại là của bạn!",
            ["streak_dialog_reset"] = "Một hành trình phép thuật mới đang chờ. Cùng bắt đầu lại nào!",
            ["streak_chest_bronze"] = "Rương phép thuật Đồng", ["streak_chest_silver"] = "Rương phép thuật Bạc",
            ["streak_chest_golden"] = "Rương phép thuật Vàng", ["streak_chest_legendary"] = "Rương phép thuật Huyền thoại",
            ["coins"] = "Xu",
            // Magic Shop
            ["shop_title"] = "Cửa hàng phép thuật", ["shop_button"] = "CỬA HÀNG", ["shop_open"] = "Cửa hàng",
            ["tab_offers"] = "Ưu đãi", ["tab_bundles"] = "Gói vật phẩm", ["tab_coins"] = "Tiền vàng", ["tab_boosters"] = "Trợ giúp",
            ["shop_badge_popular"] = "PHỔ BIẾN", ["shop_badge_best"] = "GIÁ TRỊ TỐT NHẤT", ["shop_badge_starter"] = "KHỞI ĐẦU",
            ["shop_buy"] = "Mua", ["shop_purchased"] = "Đã mua", ["shop_demo"] = "DEMO",
            ["shop_demo_title"] = "Cửa hàng chưa sẵn sàng", ["shop_demo_body"] = "Hiện chưa hỗ trợ thanh toán bằng tiền thật.",
            ["shop_coming_soon"] = "Sắp ra mắt", ["shop_coming_soon_body"] = "Tính năng này sẽ có trong bản cập nhật tới.",
            ["shop_unavailable"] = "Chưa khả dụng", ["shop_restore_button"] = "Khôi phục",
            ["shop_restore_unavailable"] = "Cần kết nối cửa hàng để khôi phục. Vui lòng thử lại sau.", ["shop_restore_done"] = "Đã khôi phục giao dịch của bạn.",
            ["shop_not_enough"] = "Không đủ tiền vàng", ["shop_not_enough_body"] = "Bạn cần thêm {0} tiền vàng.", ["shop_get_coins"] = "Nhận tiền vàng",
            ["shop_locked"] = "Chưa mở khóa", ["shop_unlocks_at"] = "Mở khóa ở màn {0}", ["shop_limit_body"] = "Bạn đã sở hữu ưu đãi chỉ mua một lần này.",
            ["shop_purchase_done"] = "Mua thành công!", ["shop_error_title"] = "Ôi!", ["shop_error_body"] = "Đã có lỗi xảy ra. Vui lòng thử lại.",
            ["shop_save_failed"] = "Không lưu được. Bạn chưa bị trừ gì, hãy thử lại.",
            ["shop_out_of"] = "Hết {0}!", ["shop_out_of_body"] = "Mua thêm trong Cửa hàng phép thuật nhé.", ["shop_daily_home"] = "Hãy nhận quà hằng ngày ở màn hình chính nhé.",
            ["shop_starter_name"] = "Ưu đãi khởi đầu", ["shop_starter_desc"] = "Chỉ mua một lần: 800 tiền vàng + 2 mỗi loại trợ giúp.",
            ["shop_daily_name"] = "Quà miễn phí mỗi ngày", ["shop_daily_desc"] = "Mỗi ngày chọn một hộp quà bí ẩn!",
            ["shop_noads_name"] = "Xóa quảng cáo", ["shop_noads_desc"] = "Chơi không quảng cáo – sắp ra mắt!",
            ["shop_restore_name"] = "Khôi phục giao dịch", ["shop_restore_desc"] = "Lấy lại giao dịch trên thiết bị mới.",
            ["shop_bundle_apprentice"] = "Gói Học Việc", ["shop_bundle_alchemist"] = "Gói Giả Kim", ["shop_bundle_grand"] = "Gói Đại Pháp Sư",
            ["shop_bundle_legendary"] = "Gói Phù Thủy Huyền Thoại",
            ["shop_coin_small"] = "Nắm tiền vàng", ["shop_coin_medium"] = "Túi tiền vàng", ["shop_coin_large"] = "Bao tiền vàng", ["shop_coin_xl"] = "Hộp kho báu",
            ["shop_coin_mega"] = "Rương vàng", ["shop_coin_legendary"] = "Rương huyền thoại",
            ["shop_booster_undo"] = "Hoàn tác ×3", ["shop_booster_undo_desc"] = "Trả nguyên liệu vừa chọn về bàn.",
            ["shop_booster_shuffle"] = "Xáo trộn ×3", ["shop_booster_shuffle_desc"] = "Xáo lại bàn thành thế có thể thắng.",
            ["shop_booster_magic"] = "Phép thuật ×3", ["shop_booster_magic_desc"] = "Ghép ngay một bộ ba.",
            ["shop_booster_bundle"] = "Trọn Bộ ×3", ["shop_booster_bundle_desc"] = "Mỗi loại 3 lượt – giá hời nhất!",
            ["shop_confirm_title"] = "Xác nhận mua", ["shop_confirm"] = "Mua", ["shop_demo_notice"] = "Giao dịch mô phỏng — Không thu tiền thật",
            ["shop_processing"] = "Đang xử lý...", ["shop_pending"] = "Đang chờ cửa hàng xác nhận...",
            ["shop_failed_title"] = "Giao dịch thất bại", ["shop_failed_body"] = "Giao dịch chưa hoàn tất. Bạn không bị trừ tiền.",
            ["shop_cancelled"] = "Đã hủy giao dịch. Bạn không bị trừ tiền.", ["shop_timeout"] = "Cửa hàng không phản hồi. Bạn không bị trừ tiền.",
            ["shop_not_enough_detail"] = "Bạn có {0} tiền vàng, cần thêm {1}.",
            ["cos_avatar_01"] = "Mèo Phù Thủy", ["cos_avatar_01_desc"] = "Cậu học trò mở đầu mọi chuyến phiêu lưu.",
            ["cos_avatar_02"] = "Mèo Hồng", ["cos_avatar_02_desc"] = "Ngọt ngào, buồn ngủ và luôn vui vẻ.",
            ["cos_avatar_03"] = "Mèo Rừng Xanh", ["cos_avatar_03_desc"] = "Người bạn hiền của mọi loài thảo mộc.",
            ["cos_avatar_04"] = "Husky Thám Hiểm", ["cos_avatar_04_desc"] = "Kính đã đeo, sẵn sàng mọi nhiệm vụ.",
            ["cos_avatar_05"] = "Thỏ Hoa", ["cos_avatar_05_desc"] = "Mang chút mùa xuân vào mỗi mẻ thuốc.",
            ["cos_avatar_06"] = "Cú Học Giả", ["cos_avatar_06_desc"] = "Đọc sách phép dưới ánh nến vàng.",
            ["cos_avatar_07"] = "Cáo Cam", ["cos_avatar_07_desc"] = "Những tia lửa ấm áp theo chân chú cáo lanh lợi.",
            ["cos_avatar_08"] = "Gấu Trúc Tre", ["cos_avatar_08_desc"] = "Bình yên như rừng tre trong gió.",
            ["cos_avatar_09"] = "Nai Hoa", ["cos_avatar_09_desc"] = "Cánh hoa bay theo mỗi bước chân.",
            ["cos_avatar_10"] = "Cánh Cụt Mùa Đông", ["cos_avatar_10_desc"] = "Bông tuyết nhảy múa quanh người bạn ấm áp.",
            ["cos_avatar_11"] = "Ếch Độc Dược", ["cos_avatar_11_desc"] = "Sủi bọt với phép thuật độc dược rực rỡ.",
            ["cos_avatar_12"] = "Gấu Mèo Thám Hiểm", ["cos_avatar_12_desc"] = "Bụi vàng từ những tàn tích xa xôi.",
            ["cos_avatar_13"] = "Lạc Đà Bông", ["cos_avatar_13_desc"] = "Mềm như mây, lấp lánh như kẹo.",
            ["cos_avatar_14"] = "Nhím Độc Dược", ["cos_avatar_14_desc"] = "Nhà pha chế tí hon với bình thuốc phát sáng.",
            ["cos_avatar_15"] = "Cánh Cụt Phép Thuật", ["cos_avatar_15_desc"] = "Được bao bọc bởi luồng năng lượng xanh mát.",
            ["cos_avatar_16"] = "Rồng Lửa Nhỏ", ["cos_avatar_16_desc"] = "Chú rồng con với ánh lửa bập bùng ấm áp.",
            ["cos_avatar_17"] = "Kỳ Lân Cầu Vồng", ["cos_avatar_17_desc"] = "Cầu vồng và sao trời luôn theo cô ấy.",
            ["cos_avatar_18"] = "Rái Cá Pha Lê", ["cos_avatar_18_desc"] = "Năng lượng pha lê xoáy quanh quả cầu.",
            ["cos_avatar_19"] = "Chuột Tinh Tú", ["cos_avatar_19_desc"] = "Pháp sư tí hon trò chuyện cùng các vì sao.",
            ["cos_avatar_20"] = "Hồ Ly Thần Bí", ["cos_avatar_20_desc"] = "Hồ ly linh thiêng của ánh sáng vàng và đỏ thắm.",
            ["cos_frame_01"] = "Vàng Cổ Điển", ["cos_frame_01_desc"] = "Khung vàng không bao giờ lỗi thời.",
            ["cos_frame_02"] = "Đá Thạch Anh Tím", ["cos_frame_02_desc"] = "Thạch anh tím đánh bóng viền vàng.",
            ["cos_frame_03"] = "Trăng Bạc", ["cos_frame_03_desc"] = "Ánh bạc dịu dưới vầng trăng khuyết.",
            ["cos_frame_04"] = "Dây Leo Ngọc Lục", ["cos_frame_04_desc"] = "Dây leo từ khu vườn thảo dược.",
            ["cos_frame_05"] = "Pha Lê Băng", ["cos_frame_05_desc"] = "Băng trong suốt từ đỉnh núi phương bắc.",
            ["cos_frame_06"] = "Lửa Hồng Ngọc", ["cos_frame_06_desc"] = "Hồng ngọc trong ngọn lửa nhảy múa.",
            ["cos_frame_07"] = "Hoa Hồng Phấn", ["cos_frame_07_desc"] = "Vòng hoa với cánh hoa rơi nhẹ.",
            ["cos_frame_08"] = "Vỏ Sò Đại Dương", ["cos_frame_08_desc"] = "Ngọc trai và vỏ sò từ biển sâu.",
            ["cos_frame_09"] = "Trăng Thiên Hà", ["cos_frame_09_desc"] = "Ánh trăng và những vì sao đêm.",
            ["cos_frame_10"] = "Vương Miện Hoàng Gia", ["cos_frame_10_desc"] = "Xứng với nhà giả kim tài ba nhất vương quốc.",
            ["cos_frame_11"] = "Bánh Răng Cơ Khí", ["cos_frame_11_desc"] = "Bánh răng tích tắc với ánh kim lấp lánh.",
            ["cos_frame_12"] = "Sách Phép", ["cos_frame_12_desc"] = "Đóng khung trong cuốn sách phép cổ.",
            ["cos_frame_13"] = "Bình Giả Kim", ["cos_frame_13_desc"] = "Những bình thuốc sủi bọt đủ màu.",
            ["cos_frame_14"] = "Đêm Halloween", ["cos_frame_14_desc"] = "Bí ngô, phép thuật tím và tàn lửa cam.",
            ["cos_frame_15"] = "Bông Tuyết", ["cos_frame_15_desc"] = "Phủ đầy bông tuyết lấp lánh.",
            ["cos_frame_16"] = "Mây Cầu Vồng", ["cos_frame_16_desc"] = "Cầu vồng nằm trên những đám mây bông.",
            ["cos_frame_17"] = "Hoa Anh Đào", ["cos_frame_17_desc"] = "Cánh anh đào bay trong gió xuân.",
            ["cos_frame_18"] = "Pha Lê Tím", ["cos_frame_18_desc"] = "Pha lê phát sáng tràn đầy phép thuật.",
            ["cos_frame_19"] = "Đảo Nhiệt Đới", ["cos_frame_19_desc"] = "Lá cọ và nắng ấm nhiệt đới.",
            ["cos_frame_20"] = "Rạn San Hô", ["cos_frame_20_desc"] = "San hô, bọt biển và ánh sáng đại dương.",
            ["cos_frame_21"] = "Cánh Thiên Thần", ["cos_frame_21_desc"] = "Đôi cánh dịu dàng nâng bởi ánh sao.",
            ["cos_frame_22"] = "Bùa Hồ Ly", ["cos_frame_22_desc"] = "Lá bùa linh hồn đỏ và vàng.",
            ["cos_frame_23"] = "Cỏ Bốn Lá", ["cos_frame_23_desc"] = "Bốn chiếc lá đầy may mắn.",
            ["cos_frame_24"] = "Vàng Huyền Thoại", ["cos_frame_24_desc"] = "Viên ngọc quý nhất của mọi bộ sưu tập.",
            ["profile_title"] = "Hồ sơ phép thuật", ["profile_tab_avatars"] = "Ảnh đại diện", ["profile_tab_frames"] = "Khung đại diện",
            ["profile_equip"] = "Trang bị", ["profile_equipped"] = "Đang sử dụng", ["profile_owned"] = "Đã sở hữu", ["profile_buy"] = "Mua",
            ["profile_confirm"] = "Xác nhận", ["profile_edit_name"] = "Đổi tên", ["profile_not_enough"] = "Không đủ vàng",
            ["profile_purchase_success"] = "Mua thành công", ["profile_level"] = "Cấp {0}",
            ["profile_progress_avatars"] = "Đã sở hữu {0}/{1} ảnh", ["profile_progress_frames"] = "Đã sở hữu {0}/{1} khung",
            ["profile_cancel"] = "Hủy", ["profile_save"] = "Lưu", ["profile_buy_title"] = "Mở khóa vật phẩm",
            ["profile_balance"] = "Vàng của bạn: {0}", ["profile_need_more"] = "Bạn cần thêm {0} vàng.", ["profile_get_coins"] = "Nhận thêm vàng",
            ["profile_name_hint"] = "3–20 ký tự", ["profile_name_empty"] = "Hãy nhập tên.", ["profile_name_short"] = "Tối thiểu 3 ký tự.",
            ["profile_name_long"] = "Tối đa 20 ký tự.", ["profile_name_invalid"] = "Tên có ký tự không dùng được.",
            ["profile_name_failed"] = "Chưa lưu được, hãy thử lại.", ["profile_animated"] = "Hiệu ứng động",
            ["profile_purchase_failed"] = "Mua chưa thành công. Bạn không bị trừ vàng.",
            ["rarity_common"] = "Phổ thông", ["rarity_uncommon"] = "Cao cấp", ["rarity_rare"] = "Hiếm", ["rarity_epic"] = "Sử thi",
            ["rarity_legendary"] = "Huyền thoại", ["rarity_mythic"] = "Thần thoại",
            ["profile_rank_0"] = "Pháp sư tập sự", ["profile_rank_1"] = "Thợ pha chế lành nghề", ["profile_rank_2"] = "Đại giả kim sư", ["profile_rank_3"] = "Đại pháp sư sưu tầm",
            ["profile_get_more_coins"] = "NHẬN THÊM VÀNG", ["profile_required"] = "Cần", ["profile_missing"] = "Còn thiếu {0} vàng",
            ["profile_filter_all"] = "Tất cả", ["profile_filter_owned"] = "Đã có", ["profile_filter_locked"] = "Chưa có", ["profile_new"] = "MỚI",
            ["profile_complete_reward"] = "Đủ bộ: +{0}", ["profile_collection_complete"] = "Hoàn thành bộ sưu tập! +{0} vàng",
            ["phase_completed"] = "HOÀN THÀNH CHƯƠNG", ["phase_rewards"] = "PHẦN THƯỞNG PHÉP THUẬT!", ["phase_n"] = "Chương {0}",
            ["phase_chest_tap"] = "Chạm vào rương để mở!", ["title_new"] = "ĐÃ MỞ KHÓA DANH HIỆU MỚI",
            ["title_apprentice"] = "Pháp Sư Tập Sự", ["title_apprentice_desc"] = "Hành trình phép thuật của bạn vừa bắt đầu!",
            ["rewards_yours"] = "PHẦN THƯỞNG CỦA BẠN", ["rewards_collected"] = "Bạn đã nhận được phần thưởng.",
            ["reward_name_magic"] = "Phép thuật", ["btn_continue"] = "TIẾP TỤC",
        };

        /// <summary>Authored English copy (tutorial narrator, victory subtitles) → Vietnamese.</summary>
        private static readonly Dictionary<string, string> LinesVi = new Dictionary<string, string>
        {
            ["Tap three matching ingredients!"] = "Chạm vào ba nguyên liệu giống nhau!",
            ["Match the top tiles to uncover hidden ingredients!"] = "Ghép các ô phía trên để lộ nguyên liệu ẩn!",
            ["Time Rewind unlocked! It sends your last ingredient back."] = "Đã mở khóa Hoàn tác! Nó trả nguyên liệu vừa chọn về chỗ cũ.",
            ["Pick any ingredient – then we'll turn back time!"] = "Chọn một nguyên liệu bất kỳ – rồi ta sẽ quay ngược thời gian!",
            ["Made a mistake? Turn back time!"] = "Chọn nhầm à? Quay ngược thời gian nào!",
            ["Now uncover the rest on your own!"] = "Giờ hãy tự mình khám phá phần còn lại!",
            ["Be careful! Your tray only holds seven ingredients."] = "Cẩn thận! Khay chỉ chứa được bảy nguyên liệu.",
            ["Need a little help? Try a magical shuffle!"] = "Cần giúp một chút? Thử xáo trộn phép thuật nhé!",
            ["A fresh board! Keep the tray tidy and brew on."] = "Bàn mới rồi! Giữ khay gọn gàng và tiếp tục pha chế nào.",
            ["Careful! Don't fill your tray!"] = "Cẩn thận! Đừng để khay bị đầy!",
            ["Your magic wand can help you complete a match!"] = "Đũa phép có thể giúp bạn hoàn thành một bộ ghép!",
            ["Tap the wand to brew a match instantly!"] = "Chạm vào đũa phép để ghép ngay lập tức!",
            ["Match sets back to back for a Magic Combo!"] = "Ghép liên tiếp để tạo Combo Phép Thuật!",
            ["Your first spell is complete!"] = "Câu thần chú đầu tiên đã hoàn thành!",
            ["You're becoming a wonderful wizard!"] = "Bạn đang trở thành một phù thủy tuyệt vời!",
            ["Amazing work, potion apprentice!"] = "Tuyệt lắm, phù thủy tập sự!",
            ["You're ready for a magical adventure!"] = "Bạn đã sẵn sàng cho chuyến phiêu lưu phép thuật!",
            ["Tap to continue"] = "Chạm để tiếp tục",
            ["Just 1 more level!"] = "Chỉ còn 1 màn nữa!",
            ["CLAIM REWARD"] = "NHẬN THƯỞNG",
            ["MAGICAL!"] = "TUYỆT DIỆU!",
            ["Potion Complete!"] = "Bình thuốc đã hoàn thành!",
            ["REPLAY"] = "CHƠI LẠI",
            ["HOME"] = "TRANG CHỦ",
            ["Your Apprentice Chest is ready!"] = "Rương Tập Sự của bạn đã sẵn sàng!",
        };
    }
}

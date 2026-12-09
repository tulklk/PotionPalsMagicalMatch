using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using UnityEditor;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>Magic Profile data: catalog mapping (44 sprites), pricing / rarity / animation progression, save migration, purchase, equip, names.</summary>
    public class ProfileTests
    {
        private bool _hadSave;
        private string _savedJson;
        private string _language;

        [SetUp]
        public void SetUp()
        {
            _hadSave = PlayerPrefs.HasKey(PlayerProgressService.SaveKey);
            _savedJson = PlayerPrefs.GetString(PlayerProgressService.SaveKey, "");
            _language = GameSettings.Language;
            ProfileService.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            PlayerProgressService.SaveFaultInjector = null;
            if (_hadSave) PlayerPrefs.SetString(PlayerProgressService.SaveKey, _savedJson); else PlayerPrefs.DeleteKey(PlayerProgressService.SaveKey);
            PlayerPrefs.Save();
            ProfileService.ResetForTests();
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private static CosmeticCatalog Catalog()
        {
            var c = PotionPalsProfileBuilder.LoadCatalog();
            Assert.NotNull(c, "CC_Cosmetics.asset (run Tools/Potion Pals/Profile/Build Magic Profile)");
            return c;
        }

        private static PlayerProgressData Fresh(CosmeticCatalog c)
        {
            var p = PlayerProgressData.FreshInstall;
            ProfileRules.EnsureDefaults(p, c, (a, b) => 1234);
            return p;
        }

        // ------------------------------------------------------------------ catalog
        [Test]
        public void Catalog_MapsAll44Sprites_ByNumericPrefix()
        {
            var c = Catalog();
            Assert.IsTrue(c.Validate(out var err), err);
            Assert.AreEqual(20, c.Count(CosmeticType.Avatar));
            Assert.AreEqual(24, c.Count(CosmeticType.Frame));
            foreach (var d in c.items)
            {
                var path = AssetDatabase.GetAssetPath(d.sprite);
                int n = int.Parse(d.id.Substring(d.id.IndexOf('_') + 1));
                Assert.IsTrue(PotionPalsProfileBuilder.TryMap(path, out bool isAvatar, out int mapped), d.id + " sprite " + path);
                StringAssert.StartsWith(PotionPalsProfileBuilder.SourceRoot, path, d.id);
                Assert.AreEqual(d.type == CosmeticType.Avatar, isAvatar, d.id); Assert.AreEqual(n, mapped, d.id + " ← " + path);
                Assert.AreEqual(n, d.sortOrder, d.id);
            }
        }

        [Test]
        public void Catalog_PricesAndRarity_FollowTheDesign()
        {
            var c = Catalog();
            int[] prices = { 0, 0, 0, 0, 0, 300, 450, 600, 800, 1000, 1300, 1600, 2000, 2500, 3000, 3800, 4800, 6000, 8000, 12000, 15000, 18000, 22000, 30000 };
            foreach (var d in c.items)
            {
                Assert.AreEqual(prices[d.sortOrder - 1], d.coinPrice, d.id + " price");
                Assert.AreEqual(d.sortOrder <= 5, d.defaultOwned, d.id + " free");
            }
            Assert.AreEqual(CosmeticRarity.Mythic, c.Find("avatar_20").rarity);
            Assert.AreEqual(CosmeticRarity.Legendary, c.Find("avatar_18").rarity);
            Assert.AreEqual(CosmeticRarity.Epic, c.Find("avatar_15").rarity);
            Assert.AreEqual(CosmeticRarity.Rare, c.Find("avatar_11").rarity);
            Assert.AreEqual(CosmeticRarity.Uncommon, c.Find("avatar_06").rarity);
            Assert.AreEqual(CosmeticRarity.Mythic, c.Find("frame_24").rarity);
            Assert.AreEqual(CosmeticRarity.Legendary, c.Find("frame_19").rarity);
            Assert.AreEqual(CosmeticRarity.Epic, c.Find("frame_18").rarity);
            Assert.AreEqual("avatar_01", c.DefaultOf(CosmeticType.Avatar).id);
            Assert.AreEqual("frame_01", c.DefaultOf(CosmeticType.Frame).id);
        }

        [Test]
        public void Catalog_Animation_GrowsWithRarity_MythicIsRichest()
        {
            var c = Catalog();
            foreach (var t in new[] { CosmeticType.Avatar, CosmeticType.Frame })
            {
                var items = c.OfType(t);
                foreach (var d in items.Where(d => d.defaultOwned)) Assert.IsFalse(d.animation.animated, d.id + " common stays static");
                foreach (var d in items.Where(d => !d.defaultOwned)) Assert.IsTrue(d.animation.animated, d.id + " paid items animate");
                var best = items.OrderByDescending(d => d.animation.Weight).First();
                Assert.AreEqual(t == CosmeticType.Avatar ? "avatar_20" : "frame_24", best.id, "Mythic has the richest animation");
                Assert.AreEqual(CosmeticReveal.Mythic, items.Last().animation.reveal);
                float AvgWeight(CosmeticRarity r) => (float)items.Where(d => d.rarity == r).Average(d => d.animation.Weight);
                Assert.Less(AvgWeight(CosmeticRarity.Uncommon), AvgWeight(CosmeticRarity.Rare), t + " rare > uncommon");
                Assert.Less(AvgWeight(CosmeticRarity.Rare), AvgWeight(CosmeticRarity.Epic), t + " epic > rare");
                Assert.Less(AvgWeight(CosmeticRarity.Epic), AvgWeight(CosmeticRarity.Legendary), t + " legendary > epic");
            }
            // per-avatar themes are distinct (no shared animation for every paid avatar)
            var themes = c.OfType(CosmeticType.Avatar).Where(d => !d.defaultOwned).Select(d => d.animation.particle + "/" + d.animation.motion + "/" + d.animation.primary).Distinct().Count();
            Assert.AreEqual(15, themes);
            Assert.Greater(c.Find("frame_24").animation.accents.Length, 0, "pink gem accents found on Frame 24");
        }

        [Test]
        public void Catalog_FrameWindows_AreCentredAndInsideTheArt()
        {
            foreach (var d in Catalog().OfType(CosmeticType.Frame))
            {
                var r = d.contentRect;
                Assert.Greater(r.width, 0.35f, d.id); Assert.Greater(r.height, 0.3f, d.id);
                Assert.Greater(r.xMin, 0.08f, d.id); Assert.Less(r.xMax, 0.92f, d.id);
                Assert.Greater(r.yMin, 0.08f, d.id); Assert.Less(r.yMax, 0.92f, d.id);
                Assert.That(r.center.x, Is.InRange(0.4f, 0.6f), d.id);
            }
            foreach (var d in Catalog().OfType(CosmeticType.Avatar)) Assert.Greater(d.contentRect.width, 0.5f, d.id + " art rect");
        }

        [Test]
        public void Catalog_EveryTextIsLocalized_EnAndVi()
        {
            var c = Catalog();
            var keys = c.items.SelectMany(d => new[] { d.nameKey, d.descriptionKey })
                .Concat(System.Enum.GetValues(typeof(CosmeticRarity)).Cast<CosmeticRarity>().Select(r => PotionPals.UI.ProfileStyle.RarityKey(r)))
                .Concat(new[] { "profile_title", "profile_tab_avatars", "profile_tab_frames", "profile_equip", "profile_equipped", "profile_owned", "profile_buy",
                                "profile_confirm", "profile_edit_name", "profile_not_enough", "profile_purchase_success" });
            foreach (var k in keys)
            {
                Assert.IsTrue(Loc.HasKey(k), "EN " + k);
                Assert.IsTrue(Loc.HasVietnamese(k), "VI " + k);
            }
            Loc.SetLanguage(Loc.Vietnamese);
            Assert.AreEqual("Hồ sơ phép thuật", Loc.T("profile_title"));
            Assert.AreEqual("Thần thoại", Loc.T("rarity_mythic"));
        }

        // ------------------------------------------------------------------ migration / defaults
        [Test]
        public void NewPlayer_OwnsFiveFreeOfEach_DefaultsEquipped_NameOnce()
        {
            var c = Catalog();
            var p = Fresh(c);
            Assert.AreEqual(5, p.profile.ownedAvatars.Count);
            Assert.AreEqual(5, p.profile.ownedFrames.Count);
            Assert.AreEqual("avatar_01", p.profile.equippedAvatar);
            Assert.AreEqual("frame_01", p.profile.equippedFrame);
            Assert.AreEqual("Apprentice1234", p.profile.displayName);
            Assert.IsFalse(ProfileRules.EnsureDefaults(p, c, (a, b) => 9999), "second run changes nothing (idempotent)");
            Assert.AreEqual("Apprentice1234", p.profile.displayName, "default name generated once");
        }

        [Test]
        public void OldSave_Migrates_WithoutLosingAnything()
        {
            const string v3 = "{\"saveVersion\":3,\"ftueCompleted\":true,\"tutorialLevelsCompleted\":4,\"highestUnlockedLevel\":5,\"unlockedBoostersMask\":14," +
                              "\"undoCharges\":4,\"shuffleCharges\":3,\"magicMatchCharges\":2,\"coins\":2750,\"dailyRewards\":{\"cyclesCompleted\":3,\"lastClaimDayKey\":20000}}";
            PlayerPrefs.SetString(PlayerProgressService.SaveKey, v3);
            ProfileService.Configure(Catalog());
            var p = PlayerProgressService.Load();
            Assert.AreEqual(PlayerProgressData.CurrentVersion, p.saveVersion);
            Assert.AreEqual(2750, p.coins);
            Assert.AreEqual(4, p.undoCharges); Assert.AreEqual(3, p.shuffleCharges); Assert.AreEqual(2, p.magicMatchCharges);
            Assert.AreEqual(5, p.highestUnlockedLevel);
            Assert.AreEqual(3, p.dailyRewards.cyclesCompleted); Assert.AreEqual(20000, p.dailyRewards.lastClaimDayKey);
            Assert.AreEqual(5, p.profile.ownedAvatars.Count);
            Assert.AreEqual(5, p.profile.ownedFrames.Count);
            Assert.AreEqual(ProfileSaveData.CurrentVersion, p.profile.version);
        }

        [Test]
        public void Migration_KeepsPurchases_DropsUnknownIds_FallsBackFromInvalidEquip()
        {
            var c = Catalog();
            var p = Fresh(c);
            p.profile.ownedAvatars.Add("avatar_12");
            p.profile.ownedAvatars.Add("avatar_99");          // removed from the catalog
            p.profile.ownedAvatars.Add("avatar_12");          // duplicate
            p.profile.equippedFrame = "frame_20";              // not owned
            p.profile.equippedAvatar = "avatar_12";
            Assert.IsTrue(ProfileRules.EnsureDefaults(p, c));
            CollectionAssert.Contains(p.profile.ownedAvatars, "avatar_12");
            CollectionAssert.DoesNotContain(p.profile.ownedAvatars, "avatar_99");
            Assert.AreEqual(1, p.profile.ownedAvatars.Count(i => i == "avatar_12"));
            Assert.AreEqual("avatar_12", p.profile.equippedAvatar, "owned paid avatar stays equipped");
            Assert.AreEqual("frame_01", p.profile.equippedFrame, "invalid equip falls back to the free default");
        }

        // ------------------------------------------------------------------ purchase / equip
        [Test]
        public void Buy_DebitsOnce_AddsOwnership_RejectsDuplicatesAndShortfall()
        {
            var c = Catalog();
            var p = Fresh(c);
            p.coins = 500;
            Assert.AreEqual(CosmeticResult.NotEnoughCoins, ProfileRules.TryBuy(p, c, "avatar_08"));
            Assert.AreEqual(500, p.coins);
            Assert.AreEqual(CosmeticResult.Ok, ProfileRules.TryBuy(p, c, "avatar_06"));
            Assert.AreEqual(200, p.coins);
            Assert.IsTrue(p.profile.Owns(c.Find("avatar_06")));
            Assert.AreEqual(CosmeticResult.AlreadyOwned, ProfileRules.TryBuy(p, c, "avatar_06"));
            Assert.AreEqual(200, p.coins, "no second debit");
            var lost = Fresh(c); lost.profile.ownedAvatars.Remove("avatar_02");
            Assert.AreEqual(CosmeticResult.InvalidPrice, ProfileRules.TryBuy(lost, c, "avatar_02"), "free items are granted, never sold");
            Assert.AreEqual(CosmeticResult.InvalidItem, ProfileRules.TryBuy(p, c, "avatar_404"));
            Assert.AreEqual(CosmeticResult.NotOwned, ProfileRules.TryEquip(p, c, "frame_24"));
            Assert.AreEqual(CosmeticResult.Ok, ProfileRules.TryEquip(p, c, "avatar_06"));
            Assert.AreEqual("avatar_06", p.profile.equippedAvatar);
        }

        [Test]
        public void Service_Purchase_IsAtomic_AndPersists()
        {
            var c = Catalog();
            var p = Fresh(c); p.coins = 1000;
            PlayerProgressService.Save(p);
            ProfileService.Configure(c);
            int purchased = 0;
            void Count(CosmeticDefinition _) => purchased++;
            ProfileService.Purchased += Count;
            try
            {
                PlayerProgressService.SaveFaultInjector = _ => true; // the write fails: nothing may change
                Assert.AreEqual(CosmeticResult.SaveFailed, ProfileService.Purchase("frame_06"));
                PlayerProgressService.SaveFaultInjector = null;
                var after = PlayerProgressService.Load();
                Assert.AreEqual(1000, after.coins, "no debit without the item");
                Assert.IsFalse(after.profile.ownedFrames.Contains("frame_06"));

                Assert.AreEqual(CosmeticResult.Ok, ProfileService.Purchase("frame_06"));
                Assert.AreEqual(CosmeticResult.AlreadyOwned, ProfileService.Purchase("frame_06"), "double tap");
                var saved = PlayerProgressService.Load();
                Assert.AreEqual(1000 - 300, saved.coins);
                Assert.IsTrue(saved.profile.ownedFrames.Contains("frame_06"), "ownership survives a reload");
                Assert.AreEqual(1, purchased);
                Assert.AreEqual(CosmeticResult.Ok, ProfileService.Equip("frame_06"));
                Assert.AreEqual("frame_06", PlayerProgressService.Load().profile.equippedFrame);
                Assert.AreEqual(CosmeticResult.NotOwned, ProfileService.Equip("frame_07"));
            }
            finally { ProfileService.Purchased -= Count; }
        }


        [Test]
        public void CollectionReward_GrantedOnce_WhenTheLastItemIsBought_NewBadgeTracked()
        {
            var c = Catalog();
            var p = Fresh(c);
            p.coins = 1_000_000;
            foreach (var d in c.OfType(CosmeticType.Avatar).Where(d => !d.defaultOwned).Take(14)) Assert.AreEqual(CosmeticResult.Ok, ProfileRules.TryBuy(p, c, d.id));
            Assert.AreEqual(0, ProfileRules.ClaimCollectionReward(p, c, CosmeticType.Avatar), "19/20: not complete yet");
            Assert.AreEqual(CosmeticResult.Ok, ProfileRules.TryBuy(p, c, "avatar_20"));
            int before = p.coins;
            Assert.AreEqual(c.avatarCollectionReward, ProfileRules.ClaimCollectionReward(p, c, CosmeticType.Avatar));
            Assert.AreEqual(before + c.avatarCollectionReward, p.coins);
            Assert.AreEqual(0, ProfileRules.ClaimCollectionReward(p, c, CosmeticType.Avatar), "never twice");
            CollectionAssert.Contains(p.profile.unseen, "avatar_20");
            Assert.AreEqual(CosmeticResult.Ok, ProfileRules.TryEquip(p, c, "avatar_20"));
            CollectionAssert.DoesNotContain(p.profile.unseen, "avatar_20", "equipping clears NEW");
            Assert.AreEqual(2, ProfileRules.Rank(p, c), "25 owned → Grand Alchemist");
        }
        // ------------------------------------------------------------------ names
        [TestCase("  Mia  ", NameError.None)]
        [TestCase("Nguyễn Văn An", NameError.None)]
        [TestCase("   ", NameError.Empty)]
        [TestCase("ab", NameError.TooShort)]
        [TestCase("ABCDEFGHIJKLMNOPQRSTU", NameError.TooLong)]
        [TestCase("Line\nBreak", NameError.InvalidCharacters)]
        [TestCase("<b>Boss</b>", NameError.InvalidCharacters)]
        [TestCase("Tab\there", NameError.InvalidCharacters)]
        public void Name_Validation(string raw, NameError expected) => Assert.AreEqual(expected, ProfileRules.ValidateName(raw, out _));

        [Test]
        public void Name_VietnameseDiacritics_CountOnce_AndAreNormalized()
        {
            string decomposed = "Hoàng Anh Thứ"; // combining marks → NFC
            Assert.AreEqual(NameError.None, ProfileRules.ValidateName(decomposed, out var clean));
            Assert.AreEqual(decomposed.Normalize(System.Text.NormalizationForm.FormC), clean);
            Assert.AreEqual(NameError.None, ProfileRules.ValidateName(new string('ệ', 20), out _), "20 accented letters are allowed");
            Assert.AreEqual(NameError.TooLong, ProfileRules.ValidateName(new string('ệ', 21), out _));
        }

        [Test]
        public void Service_Rename_TrimsAndSaves()
        {
            ProfileService.Configure(Catalog());
            Assert.AreEqual(NameError.None, ProfileService.Rename("  Phù Thủy Nhỏ  "));
            Assert.AreEqual("Phù Thủy Nhỏ", PlayerProgressService.Load().profile.displayName);
            Assert.AreEqual(NameError.TooShort, ProfileService.Rename("x"));
            Assert.AreEqual("Phù Thủy Nhỏ", PlayerProgressService.Load().profile.displayName);
        }
    }
}

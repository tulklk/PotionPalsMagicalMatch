using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.EditorTools;
using PotionPals.Gameplay;
using PotionPals.UI;
using UnityEditor;
using UnityEngine;

namespace PotionPals.Tests
{
    /// <summary>Magic Shop: catalog data, coin purchases, provider (mock) purchases and transactions, limits, recovery, formatting, assets.</summary>
    public class ShopTests
    {
        private string _savedJson;
        private bool _hadSave;
        private string _language;

        [SetUp]
        public void SetUp()
        {
            _hadSave = PlayerPrefs.HasKey(PlayerProgressService.SaveKey);
            _savedJson = PlayerPrefs.GetString(PlayerProgressService.SaveKey, "");
            _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English);
        }

        [TearDown]
        public void TearDown()
        {
            PlayerProgressService.SaveFaultInjector = null;
            ShopService.Provider = new UnavailablePurchaseProvider();
            if (_hadSave) PlayerPrefs.SetString(PlayerProgressService.SaveKey, _savedJson); else PlayerPrefs.DeleteKey(PlayerProgressService.SaveKey);
            PlayerPrefs.Save();
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private static ShopCatalog Catalog()
        {
            var c = PotionPalsShopBuilder.LoadCatalog();
            Assert.NotNull(c, "run Tools/Potion Pals/Shop/Build Magic Shop");
            return c;
        }

        private static PlayerProgressData Veteran(int coins)
        {
            var p = new PlayerProgressData(4, false, false);
            ProgressRules.ClaimApprenticeReward(p);
            p.coins = coins;
            PlayerProgressService.Save(p);
            return PlayerProgressService.Load();
        }

        private static MockPurchaseProvider Mock(PurchaseStatus outcome = PurchaseStatus.Ok)
        {
            var m = new MockPurchaseProvider { Latency = 0f, NextOutcome = outcome };
            ShopService.Provider = m;
            return m;
        }

        private static PurchaseResult Buy(ShopCatalog c, string id)
        {
            PurchaseResult last = default;
            ShopService.BuyWithProvider(c, id, r => { if (r.Status != PurchaseStatus.Pending) last = r; });
            return last;
        }

        [Test]
        public void Catalog_HasSpecProducts_ValidAndLocalized()
        {
            var c = Catalog();
            Assert.IsTrue(c.Validate(out var err), err);
            void Bundle(string id, int coins, int each, long vnd)
            {
                var d = c.Find(id);
                Assert.NotNull(d, id);
                Assert.AreEqual(ShopCategory.Bundles, d.category);
                Assert.AreEqual(coins, d.Amount(RewardKind.Coins), id);
                Assert.AreEqual(each, d.Amount(RewardKind.Undo)); Assert.AreEqual(each, d.Amount(RewardKind.Shuffle)); Assert.AreEqual(each, d.Amount(RewardKind.MagicMatch));
                Assert.AreEqual(vnd, d.demoPriceVnd, id);
            }
            Bundle("bundle_apprentice", 1200, 3, 149000); Bundle("bundle_alchemist", 3000, 6, 299000);
            Bundle("bundle_grand_wizard", 6800, 12, 599000); Bundle("bundle_legendary", 15000, 25, 999000);
            Assert.AreEqual(ShopBadge.Popular, c.Find("bundle_alchemist").badge);
            var coinPacks = new[] { ("coin_small", 240, 19000L), ("coin_medium", 720, 59000L), ("coin_large", 1500, 119000L),
                                    ("coin_extra_large", 3200, 239000L), ("coin_mega", 6200, 449000L), ("coin_legendary", 15000, 899000L) };
            foreach (var (id, coins, vnd) in coinPacks)
            {
                var d = c.Find(id);
                Assert.AreEqual(ShopCategory.Coins, d.category, id); Assert.AreEqual(coins, d.Amount(RewardKind.Coins), id); Assert.AreEqual(vnd, d.demoPriceVnd, id);
            }
            Assert.AreEqual(150, c.Find("booster_undo").coinCost); Assert.AreEqual(200, c.Find("booster_shuffle").coinCost);
            Assert.AreEqual(300, c.Find("booster_magic").coinCost); Assert.AreEqual(550, c.Find("booster_bundle").coinCost);
            Assert.AreEqual(1, c.Find("offer_starter").purchaseLimit, "starter offer: one purchase only");
            foreach (var d in c.products)
            {
                Assert.NotNull(d.artwork, d.productId + " artwork");
                Assert.IsTrue(Loc.HasKey(d.nameKey) && Loc.HasVietnamese(d.nameKey), d.nameKey);
                if (!string.IsNullOrEmpty(d.descriptionKey)) Assert.IsTrue(Loc.HasKey(d.descriptionKey) && Loc.HasVietnamese(d.descriptionKey), d.descriptionKey);
            }
            foreach (var k in new[] { "shop_confirm_title", "shop_demo_notice", "shop_processing", "shop_failed_title", "shop_cancelled", "shop_not_enough_detail", "shop_timeout", "shop_pending" })
                Assert.IsTrue(Loc.HasKey(k) && Loc.HasVietnamese(k), k);
        }

        [Test]
        public void BestValueBadge_IsJustifiedByActualValue()
        {
            var c = Catalog();
            var bundles = c.InCategory(ShopCategory.Bundles).ToList();
            var best = bundles.First(d => d.badge == ShopBadge.BestValue);
            foreach (var d in bundles) Assert.GreaterOrEqual(c.ValuePerThousandVnd(best), c.ValuePerThousandVnd(d) - 1e-3f, d.productId);
            Assert.Less(c.Find("booster_bundle").coinCost, c.Find("booster_undo").coinCost + c.Find("booster_shuffle").coinCost + c.Find("booster_magic").coinCost);
        }

        [Test]
        public void BoosterPurchase_SpendsExactCoins_InsufficientAndLockedChangeNothing()
        {
            var c = Catalog();
            int undoBefore = Veteran(1000).undoCharges;
            var r = ShopService.BuyWithCoins(c, "booster_undo");
            Assert.IsTrue(r.Ok, r.ToString());
            Assert.IsNotEmpty(r.TransactionId);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(850, p.coins);
            Assert.AreEqual(undoBefore + 3, p.undoCharges);
            Assert.AreEqual(1, ShopService.PurchaseCount(p, "booster_undo"));
            Assert.AreEqual(PurchaseStatus.Duplicate, ShopService.BuyWithCoins(c, "booster_undo", r.TransactionId).Status, "the same transaction is never applied twice");
            Assert.AreEqual(850, EconomyService.Balance, "coins are not taken twice");

            Veteran(100);
            int undo = PlayerProgressService.Load().undoCharges;
            Assert.AreEqual(PurchaseStatus.NotEnoughCoins, ShopService.BuyWithCoins(c, "booster_shuffle").Status);
            Assert.AreEqual(100, EconomyService.Balance);
            Assert.AreEqual(undo, PlayerProgressService.Load().undoCharges);

            var early = new PlayerProgressData(1, false, false); early.coins = 5000; PlayerProgressService.Save(early);
            Assert.AreEqual(PurchaseStatus.Locked, ShopService.BuyWithCoins(c, "booster_magic").Status);
            Assert.AreEqual(5000, EconomyService.Balance);
            Assert.AreEqual(BoosterLogic.UnlockLevel(BoosterType.MagicMatch), ShopService.RequiredLevel(c.Find("booster_magic")));

            Veteran(1000);
            PlayerProgressService.SaveFaultInjector = _ => true;
            Assert.AreEqual(PurchaseStatus.SaveFailed, ShopService.BuyWithCoins(c, "booster_bundle").Status);
            PlayerProgressService.SaveFaultInjector = null;
            Assert.AreEqual(1000, EconomyService.Balance, "a failed save spends nothing");
        }

        [Test]
        public void MockBundle_GrantsEveryReward_CoinPackAddsCoins()
        {
            var c = Catalog();
            var before = Veteran(10);
            Mock();
            var r = Buy(c, "bundle_alchemist");
            Assert.IsTrue(r.Ok, r.ToString());
            StringAssert.StartsWith("MOCK-", r.TransactionId);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(10 + 3000, p.coins);
            Assert.AreEqual(before.undoCharges + 6, p.undoCharges); Assert.AreEqual(before.shuffleCharges + 6, p.shuffleCharges);
            Assert.AreEqual(before.magicMatchCharges + 6, p.magicMatchCharges);
            Assert.IsTrue(Buy(c, "coin_medium").Ok);
            Assert.AreEqual(10 + 3000 + 720, EconomyService.Balance);
        }

        [Test]
        public void FailedCancelled_GrantNothing_DuplicateCallback_GrantsOnce_PendingThenOk()
        {
            var c = Catalog();
            Veteran(0);
            var mock = Mock(PurchaseStatus.Failed);
            Assert.AreEqual(PurchaseStatus.Failed, Buy(c, "coin_large").Status);
            mock.NextOutcome = PurchaseStatus.Cancelled;
            Assert.AreEqual(PurchaseStatus.Cancelled, Buy(c, "coin_large").Status);
            Assert.AreEqual(0, EconomyService.Balance, "failed / cancelled purchases grant nothing");
            Assert.AreEqual(0, ShopService.PurchaseCount(PlayerProgressService.Load(), "coin_large"));

            mock.NextOutcome = PurchaseStatus.Ok; mock.DuplicateCallback = true;
            int calls = 0;
            ShopService.BuyWithProvider(c, "coin_large", r => calls++);
            Assert.AreEqual(1, calls, "the caller hears one final result");
            Assert.AreEqual(1500, EconomyService.Balance, "a store re-delivering the transaction never grants twice");
            Assert.AreEqual(1, ShopService.PurchaseCount(PlayerProgressService.Load(), "coin_large"));

            mock.DuplicateCallback = false; mock.SimulatePending = true;
            var states = new System.Collections.Generic.List<PurchaseStatus>();
            ShopService.BuyWithProvider(c, "coin_small", r => states.Add(r.Status));
            CollectionAssert.AreEqual(new[] { PurchaseStatus.Pending, PurchaseStatus.Ok }, states);
            Assert.AreEqual(1500 + 240, EconomyService.Balance, "pending grants only when the store confirms");
        }

        [Test]
        public void StarterOffer_OnlyOnce_SurvivesReload_OldSaveMigrates()
        {
            var c = Catalog();
            Veteran(0);
            var mock = Mock();
            Assert.IsTrue(Buy(c, "offer_starter").Ok);
            Assert.AreEqual(PurchaseStatus.LimitReached, Buy(c, "offer_starter").Status);
            Assert.AreEqual(1, mock.Calls, "the store is not even asked again");
            // restart: everything comes back from the single save
            var reloaded = JsonUtility.FromJson<PlayerProgressData>(PlayerPrefs.GetString(PlayerProgressService.SaveKey));
            ProgressRules.Normalize(reloaded);
            Assert.AreEqual(800, reloaded.coins);
            Assert.AreEqual(1, ShopService.PurchaseCount(reloaded, "offer_starter"));
            Assert.AreEqual(1, reloaded.shopTransactions.Count);
            // a save written before the shop existed (no shop fields) keeps its progress and starts with empty shop records
            const string v2 = "{\"saveVersion\":2,\"ftueCompleted\":true,\"tutorialLevelsCompleted\":4,\"highestUnlockedLevel\":5,\"unlockedBoostersMask\":14,\"undoCharges\":4}";
            PlayerPrefs.SetString(PlayerProgressService.SaveKey, v2);
            var old = PlayerProgressService.Load();
            Assert.AreEqual(4, old.undoCharges); Assert.AreEqual(5, old.highestUnlockedLevel);
            Assert.IsNotNull(old.shopPurchases); Assert.IsNotNull(old.shopTransactions); Assert.AreEqual(0, old.coins);
        }

        [Test]
        public void RewardGrants_NeverNegative()
        {
            var p = new PlayerProgressData(4, false, false) { coins = -50 };
            p.SetCharges(BoosterType.Undo, -3);
            RewardGrants.Apply(p, new RewardBundle(new RewardItem(RewardKind.Coins, 10), new RewardItem(RewardKind.Undo, -5), new RewardItem(RewardKind.Undo, 2)));
            Assert.AreEqual(10, p.coins);
            Assert.AreEqual(2, p.undoCharges);
        }

        [Test]
        public void Prices_FormatPerLanguage_MockShowsDemoLabels()
        {
            Assert.AreEqual("149.000 " + ShopFormat.DongSign, ShopFormat.Vnd(149000), "store-style VND price in every language");
            Assert.AreEqual("15,000", ShopFormat.Group(15000));
            Loc.SetLanguage(Loc.Vietnamese);
            Assert.AreEqual("149.000 " + ShopFormat.DongSign, ShopFormat.Vnd(149000));
            Assert.AreEqual("15.000", ShopFormat.Group(15000));
            Loc.SetLanguage(Loc.English);
            var d = Catalog().Find("bundle_apprentice");
            Assert.AreEqual("149.000 " + ShopFormat.DongSign, ShopService.PriceLabel(d, out bool demo)); Assert.IsTrue(demo, "no store: demo price");
            Mock();
            ShopService.PriceLabel(d, out demo); Assert.IsTrue(demo, "mock store: still labelled demo");
        }

        [Test]
        public void MagicShopSpritePack_IsConfigured_AndDrivesTheShop()
        {
            foreach (var kv in PotionPalsShopSkin.Used)
            {
                var imp = AssetImporter.GetAtPath(kv.Key) as TextureImporter;
                Assert.NotNull(imp, kv.Key);
                Assert.AreEqual(SpriteImportMode.Single, imp.spriteImportMode, kv.Key);
                Assert.AreEqual(kv.Value, imp.spriteBorder, kv.Key + " 9-slice border");
                Assert.IsFalse(imp.mipmapEnabled, kv.Key); Assert.AreEqual(TextureWrapMode.Clamp, imp.wrapMode, kv.Key);
                Assert.NotNull(AssetDatabase.LoadAssetAtPath<Sprite>(kv.Key), kv.Key);
            }
            string P(Object o) => AssetDatabase.GetAssetPath(o);
            var bundle = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsShopBuilder.BundlePrefab);
            Assert.AreEqual(PotionPalsShopSkin.PanelCream, P(bundle.transform.Find("Background").GetComponent<UnityEngine.UI.Image>().sprite));
            Assert.AreEqual(PotionPalsShopSkin.PanelLavender, P(bundle.transform.Find("RewardPanel").GetComponent<UnityEngine.UI.Image>().sprite));
            var buy = AssetDatabase.LoadAssetAtPath<GameObject>(PotionPalsShopBuilder.ButtonPrefab).GetComponent<UnityEngine.UI.Button>();
            Assert.AreEqual(UnityEngine.UI.Selectable.Transition.SpriteSwap, buy.transition);
            Assert.AreEqual(PotionPalsShopSkin.BuyNormal, P(((UnityEngine.UI.Image)buy.targetGraphic).sprite));
            Assert.AreEqual(PotionPalsShopSkin.BuyPressed, P(buy.spriteState.pressedSprite));
            var c = Catalog();
            Assert.AreEqual(PotionPalsShopSkin.ChestLegendary, P(c.Find("bundle_legendary").artwork));
            Assert.AreEqual(PotionPalsShopSkin.ChestGold, P(c.Find("bundle_grand_wizard").artwork));
            Assert.AreEqual(PotionPalsShopSkin.CoinPouch, P(c.Find("bundle_apprentice").artwork));
            var coinPacks = c.InCategory(ShopCategory.Coins).ToList();
            Assert.AreEqual(6, coinPacks.Select(d => d.artwork).Distinct().Count(), "every coin tier has its own artwork");
            for (int i = 1; i < coinPacks.Count; i++) Assert.Greater(coinPacks[i].artworkScale, coinPacks[i - 1].artworkScale, "art grows with the pack");
            Assert.AreEqual(1f, c.Find("booster_undo").artworkScale, 1e-4f, "boosters keep the gameplay icons at full size");
        }

        [Test]
        public void ShopArt_AndPrefabs_AreReady()
        {
            foreach (var path in PotionPalsSettingsArt.ShopAll)
            {
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.NotNull(imp, path);
                Assert.AreEqual(TextureImporterType.Sprite, imp.textureType, path);
                Assert.IsTrue(imp.alphaIsTransparency, path); Assert.IsFalse(imp.mipmapEnabled, path);
            }
            foreach (var nine in new[] { PotionPalsSettingsArt.ShopBundleCard, PotionPalsSettingsArt.ShopCoinCard, PotionPalsSettingsArt.ShopBuy, PotionPalsSettingsArt.ShopTabSelected, PotionPalsSettingsArt.ShopHeader })
                Assert.AreNotEqual(Vector4.zero, ((TextureImporter)AssetImporter.GetAtPath(nine)).spriteBorder, nine + " is 9-sliced");
            foreach (var path in new[] { PotionPalsShopBuilder.BundlePrefab, PotionPalsShopBuilder.CoinPrefab, PotionPalsShopBuilder.BoosterPrefab, PotionPalsShopBuilder.OfferPrefab })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.NotNull(go, path);
                Assert.NotNull(go.GetComponent<ShopProductCardView>(), path);
                Assert.NotNull(go.GetComponent<CanvasGroup>(), path + " (entrance fade)");
                var button = go.GetComponentInChildren<PurchaseButtonView>(true);
                Assert.NotNull(button, path + " purchase button");
                Assert.AreEqual(PotionPalsShopBuilder.ButtonPrefab, AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject)), "nested PF_Shop_PurchaseButton");
                foreach (var g in go.GetComponentsInChildren<UnityEngine.UI.Graphic>(true).Where(g => g.name == "Glow" || g.name == "Shine" || g.name == "Sparkle"))
                    Assert.IsFalse(g.raycastTarget, path + "/" + g.name + ": decorations never catch taps");
            }
        }
    }
}

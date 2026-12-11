using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>
    /// Magic Shop in SCN_Main: entry points, tabs + scroll, live resources, confirm → processing → success (mock store, demo-labelled),
    /// cancel, double tap, not-enough-coins, out-of-booster, pause / resume in a level, sound / haptics settings, EN/VI.
    /// </summary>
    public class ShopFlowTests
    {
        private string _language;
        private bool _sound, _haptics;
        private GameFlowController _flow;
        private ShopController _shop;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _language = GameSettings.Language; _sound = GameSettings.SoundEnabled; _haptics = GameSettings.HapticsEnabled;
            Loc.SetLanguage(Loc.English);
            var p = TestProgress.ReturningPlayer();
            p.coins = 1000;
            TestProgress.Push(p);
            Time.timeScale = 3f;
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            yield return null;
            _flow = Find<GameFlowController>();
            _shop = Find<ShopController>();
            if (ShopService.Provider is MockPurchaseProvider m) { m.Latency = 0.25f; m.NextOutcome = PurchaseStatus.Ok; m.SimulatePending = false; m.DuplicateCallback = false; }
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            TestProgress.Pop();
            GameSettings.SoundEnabled = _sound; GameSettings.HapticsEnabled = _haptics;
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private static T Find<T>() where T : UnityEngine.Object => UnityEngine.Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);

        private static IEnumerator WaitFor(Func<bool> cond, float timeout = 8f, string what = "condition")
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private ShopProductCardView Card(string id) => _shop.Cards.First(c => c.Definition.productId == id);
        private void Tab(ShopCategory c) => _shop.GetComponentsInChildren<ShopTabView>(true).First(t => t.Category == c).Button.onClick.Invoke();
        private void Back() => _shop.transform.Find("Screen_MagicShop/SafeArea/FixedHeader/BackButton").GetComponent<Button>().onClick.Invoke();
        private Button HomeShopButton() => GameObject.Find("UIRoot").transform.Find("SafeArea/Screen_Home/ShopButton").GetComponent<Button>();
        private void MessageAction() => _shop.transform.parent.Find("Popup_ShopMessage/Panel/Content/ActionButton").GetComponent<Button>().onClick.Invoke();

        private IEnumerator FinishSuccess()
        {
            yield return WaitFor(() => _shop.Success.IsOpen, 5f, "success popup");
            yield return WaitFor(() => _shop.Success.Revealed, 4f, "reveal");
            yield return new WaitForSecondsRealtime(1.2f); // coin / booster flights land
            _shop.Success.ContinueButton.onClick.Invoke();
            yield return WaitFor(() => !_shop.Success.IsOpen);
        }

        [UnityTest]
        public IEnumerator Home_OpensFullScreenShop_TabsScroll_ResourcesLive_CancelChangesNothing()
        {
            Assert.NotNull(_shop, "MagicShop in SCN_Main");
            Assert.IsInstanceOf<MockPurchaseProvider>(ShopService.Provider, "portfolio demo store");
            HomeShopButton().onClick.Invoke();
            yield return WaitFor(() => _shop.IsOpen, 3f, "shop opens from Home");
            Assert.AreEqual(ShopCategory.Bundles, _shop.Current);
            Assert.AreEqual(4, _shop.Cards.Count(c => c.Definition.category == ShopCategory.Bundles && c.gameObject.activeInHierarchy), "four bundles");
            var bar = Find<ShopResourceBarView>();
            var p = PlayerProgressService.Load();
            Assert.AreEqual(p.coins, bar.Item(RewardKind.Coins).Value, "real coin balance");
            Assert.AreEqual(p.undoCharges, bar.Item(RewardKind.Undo).Value);
            var scroll = _shop.GetComponentInChildren<ScrollRect>(true);
            foreach (var (cat, count) in new[] { (ShopCategory.Coins, 6), (ShopCategory.Boosters, 4), (ShopCategory.Offers, 4), (ShopCategory.Bundles, 4) })
            {
                Tab(cat);
                yield return null;
                Assert.AreEqual(count, _shop.Cards.Count(c => c.Definition.category == cat && c.gameObject.activeInHierarchy), cat.ToString());
                Assert.AreEqual(scroll.content.name, "Page_" + cat);
            }
            Assert.AreEqual(4 * 400 + 3 * 24 + 46 + 60, scroll.content.rect.height, 1f, "the page sizes itself to its cards");
            Tab(ShopCategory.Offers);
            yield return null;
            Assert.AreEqual("Unavailable", Card("offer_restore").BuyButton.Text, "the mock store cannot restore: never a fake live Restore");
            Assert.AreEqual("Coming soon", Card("offer_remove_ads").BuyButton.Text);
            Tab(ShopCategory.Bundles);
            yield return null;

            var price = Card("bundle_apprentice").BuyButton;
            Assert.IsFalse(price.DemoVisible, "prices are shown on their own (no DEMO tag)");
            StringAssert.EndsWith(" " + ShopFormat.DongSign, price.Text, "store-style VND price (underlined đ, the label's own font)");
            int coins = EconomyService.Balance;
            price.Button.onClick.Invoke();
            yield return WaitFor(() => _shop.Confirm.IsOpen);
            Assert.AreEqual(ShopPurchaseState.Confirming, _shop.PurchaseState);
            Assert.IsFalse(_shop.Confirm.DemoVisible, "no demo wording on the confirmation");
            _shop.Confirm.CancelButton.onClick.Invoke();
            yield return WaitFor(() => !_shop.Confirm.IsOpen);
            Assert.AreEqual(ShopPurchaseState.Idle, _shop.PurchaseState);
            Assert.AreEqual(coins, EconomyService.Balance, "cancel grants and charges nothing");

            Back();
            yield return WaitFor(() => !_shop.IsOpen, 3f, "Back closes");
            Assert.AreEqual(FlowState.Home, _flow.State);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator MockBundle_Confirm_Processing_Success_GrantsAll_CountersEndOnCommittedValues()
        {
            HomeShopButton().onClick.Invoke();
            yield return WaitFor(() => _shop.IsOpen);
            var before = PlayerProgressService.Load();
            int calls = ((MockPurchaseProvider)ShopService.Provider).Calls;
            Card("bundle_apprentice").BuyButton.Button.onClick.Invoke();
            yield return WaitFor(() => _shop.Confirm.IsOpen);
            _shop.Confirm.ConfirmButton.onClick.Invoke();
            _shop.Confirm.ConfirmButton.onClick.Invoke(); // double tap
            Assert.AreEqual(ShopPurchaseState.Processing, _shop.PurchaseState);
            Assert.IsTrue(_shop.Confirm.Processing, "spinner while the store answers");
            Assert.AreEqual(calls + 1, ((MockPurchaseProvider)ShopService.Provider).Calls, "one store request for a double tap");
            yield return FinishSuccess();
            var p = PlayerProgressService.Load();
            Assert.AreEqual(before.coins + 1200, p.coins);
            Assert.AreEqual(before.undoCharges + 3, p.undoCharges); Assert.AreEqual(before.shuffleCharges + 3, p.shuffleCharges);
            Assert.AreEqual(before.magicMatchCharges + 3, p.magicMatchCharges);
            Assert.AreEqual(1, ShopService.PurchaseCount(p, "bundle_apprentice"));
            var bar = Find<ShopResourceBarView>();
            Assert.AreEqual(p.coins, bar.Item(RewardKind.Coins).Value, "counter ends on the committed balance");
            Assert.AreEqual(p.magicMatchCharges, bar.Item(RewardKind.MagicMatch).Value);
            Assert.AreEqual(ShopPurchaseState.Idle, _shop.PurchaseState);
            Back();
            yield return WaitFor(() => !_shop.IsOpen);
        }

        [UnityTest]
        public IEnumerator Gameplay_ShopPauses_BuyBooster_ResumesSameLevel_SoundAndHapticsOff()
        {
            GameSettings.SoundEnabled = false; GameSettings.HapticsEnabled = false;
            Find<AudioManager>().ApplySettings();
            var p0 = PlayerProgressService.Load(); p0.undoCharges = 0; PlayerProgressService.Save(p0); // the "+" is the in-level way into the shop
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 8f);
            _flow.Board.Views[_flow.Session.SelectableTiles().First()].OnPointerClick(null);
            yield return WaitFor(() => _flow.PendingMoves == 0);
            int tray = _flow.Session.Tray.Count, board = _flow.Board.Views.Count, picks = _flow.Session.Picks;

            Assert.IsFalse(GameObject.Find("UIRoot").transform.Find("SafeArea/Screen_Gameplay/CoinHud").gameObject.activeSelf, "no coin bar during a level");
            Find<BoosterBarController>().Button(BoosterType.Undo).Button.onClick.Invoke();   // empty booster: its "+" opens the shop
            yield return WaitFor(() => _shop.IsOpen);
            Assert.AreEqual(FlowState.Paused, _flow.State, "gameplay paused under the shop");
            Assert.AreEqual(ShopCategory.Boosters, _shop.Current);
            _flow.Board.Views[_flow.Session.SelectableTiles().First()].OnPointerClick(null);
            Assert.AreEqual(tray, _flow.Session.Tray.Count, "no tile input through the shop");

            int haptics = Haptics.RequestCount;
            int undo = PlayerProgressService.Load().undoCharges;
            Card("booster_undo").BuyButton.Button.onClick.Invoke();
            yield return WaitFor(() => _shop.Confirm.IsOpen);
            Assert.IsFalse(_shop.Confirm.DemoVisible, "coins are real in-game currency: no demo line");
            _shop.Confirm.ConfirmButton.onClick.Invoke();
            Assert.IsTrue(_shop.LastResult.Ok, _shop.LastResult.ToString());
            Assert.AreEqual(850, EconomyService.Balance, "coins taken once");
            Assert.AreEqual(undo + 3, PlayerProgressService.Load().undoCharges);
            yield return FinishSuccess();
            Assert.AreEqual(haptics, Haptics.RequestCount, "no vibration with Haptics off");
            Assert.IsTrue(Find<AudioManager>().SfxSource.mute, "shop sounds follow the Sound setting");

            Back();
            yield return WaitFor(() => !_shop.IsOpen);
            Assert.AreEqual(FlowState.Playing, _flow.State, "back to the same level");
            Assert.AreEqual(tray, _flow.Session.Tray.Count); Assert.AreEqual(board, _flow.Board.Views.Count); Assert.AreEqual(picks, _flow.Session.Picks);
            Assert.AreEqual(undo + 3, Find<BoosterBarController>().Button(BoosterType.Undo).Count, "booster HUD shows the bought charges");
        }

        [UnityTest]
        public IEnumerator NotEnoughCoins_And_OutOfBooster_LeadIntoTheShop()
        {
            var p = PlayerProgressService.Load(); p.coins = 50; p.undoCharges = 0; PlayerProgressService.Save(p);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 8f);
            _flow.Board.Views[_flow.Session.SelectableTiles().First()].OnPointerClick(null);
            yield return WaitFor(() => _flow.PendingMoves == 0);

            var undoButton = Find<BoosterBarController>().Button(BoosterType.Undo);
            Assert.IsTrue(undoButton.PlusVisible, "an empty booster shows a + badge");
            undoButton.Button.onClick.Invoke();                                              // no charges left: tap the +
            yield return WaitFor(() => _shop.IsOpen, 3f, "+ opens the Magic Shop directly");
            Assert.IsFalse(_shop.Message.IsOpen, "no extra prompt in between");
            Assert.AreEqual(FlowState.Paused, _flow.State, "the level waits under the shop");
            Assert.AreEqual(ShopCategory.Boosters, _shop.Current);

            Card("booster_undo").BuyButton.Button.onClick.Invoke();
            Assert.AreEqual(PurchaseStatus.NotEnoughCoins, _shop.LastResult.Status);
            Assert.IsFalse(_shop.Confirm.IsOpen, "no confirmation without enough coins");
            Assert.AreEqual(50, EconomyService.Balance);
            yield return WaitFor(() => _shop.Message.IsOpen);
            Assert.AreEqual("Not Enough Coins", _shop.Message.Title);
            MessageAction();
            yield return null;
            Assert.AreEqual(ShopCategory.Coins, _shop.Current, "Get Coins → Coins tab");

            Back();
            yield return WaitFor(() => !_shop.IsOpen);
            Assert.AreEqual(FlowState.Playing, _flow.State, "the level resumes after the shop");
        }

        [UnityTest]
        public IEnumerator FailedMockPurchase_GrantsNothing_ShowsFailure()
        {
            ((MockPurchaseProvider)ShopService.Provider).NextOutcome = PurchaseStatus.Failed;
            HomeShopButton().onClick.Invoke();
            yield return WaitFor(() => _shop.IsOpen);
            Tab(ShopCategory.Coins);
            int coins = EconomyService.Balance;
            Card("coin_small").BuyButton.Button.onClick.Invoke();
            yield return WaitFor(() => _shop.Confirm.IsOpen);
            _shop.Confirm.ConfirmButton.onClick.Invoke();
            yield return WaitFor(() => _shop.Message.IsOpen, 4f, "failure message");
            Assert.AreEqual("Purchase Failed", _shop.Message.Title);
            Assert.AreEqual(coins, EconomyService.Balance);
            Assert.IsFalse(_shop.Success.IsOpen);
            Assert.AreEqual(ShopPurchaseState.Idle, _shop.PurchaseState);
            _shop.Message.Hide();
            Back();
            yield return WaitFor(() => !_shop.IsOpen);
        }

        [UnityTest]
        public IEnumerator Vietnamese_ShopTexts_AndPrices()
        {
            Loc.SetLanguage(Loc.Vietnamese);
            HomeShopButton().onClick.Invoke();
            yield return WaitFor(() => _shop.IsOpen);
            var title = _shop.transform.Find("Screen_MagicShop/SafeArea/FixedHeader/SH_Title").GetComponent<TMPro.TextMeshProUGUI>();
            Assert.AreEqual("Cửa hàng phép thuật", title.text);
            Assert.AreEqual("Gói Giả Kim", Card("bundle_alchemist").NameText);
            StringAssert.Contains("299.000", Card("bundle_alchemist").BuyButton.Text);
            Card("bundle_alchemist").BuyButton.Button.onClick.Invoke();
            yield return WaitFor(() => _shop.Confirm.IsOpen);
            var notice = _shop.Confirm.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true).First(t => t.name == "SH_Notice");
            Assert.AreEqual("Giao dịch mô phỏng — Không thu tiền thật", notice.text);
            bool all = notice.font.HasCharacters(notice.text, out uint[] missing, true, true);
            Assert.IsTrue(all, "missing glyphs: " + (missing != null ? string.Join(",", missing.Select(u => "U+" + u.ToString("X4"))) : ""));
            _shop.Confirm.CancelButton.onClick.Invoke();
            yield return WaitFor(() => !_shop.Confirm.IsOpen);
            Loc.SetLanguage(Loc.English);
            yield return null;
            Assert.AreEqual("Magic Shop", title.text, "language switches live");
            Back();
            yield return WaitFor(() => !_shop.IsOpen);
        }
    }
}

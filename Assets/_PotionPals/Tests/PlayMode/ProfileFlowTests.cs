using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>
    /// Magic Profile in SCN_Main: Home entry, tabs / grid / progress, preview of locked items, confirmed purchase (one debit even on a
    /// double tap), equip → Home avatar refresh, Not Enough Coins → Shop coins tab, name editing, EN/VI and clean shutdown of animations.
    /// </summary>
    public class ProfileFlowTests
    {
        private string _language;
        private bool _sound, _haptics;
        private GameFlowController _flow;
        private ProfilePanelController _profile;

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
            _profile = Find<ProfilePanelController>();
            yield return WaitFor(() => _flow.State == FlowState.Home, what: "Home");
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
        private static Button ButtonIn(Component root, string name) => root.GetComponentsInChildren<Button>(true).First(b => b.name == name);

        private static IEnumerator WaitFor(Func<bool> cond, float timeout = 8f, string what = "condition")
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private CosmeticItemView Card(string id) => _profile.Cards.First(c => c.Item.id == id);

        private IEnumerator OpenProfile()
        {
            var home = Find<HomeScreenController>().transform;
            ButtonIn(home, "ProfileButton").onClick.Invoke();
            yield return WaitFor(() => _profile.IsOpen, what: "profile open");
            yield return new WaitForSecondsRealtime(0.4f);
        }

        [UnityTest]
        public IEnumerator Home_ProfileButton_TopLeft_DoesNotOverlapHeaderButtons()
        {
            var home = (RectTransform)Find<HomeScreenController>().transform;
            var profile = (RectTransform)home.Find("ProfileButton");
            Assert.NotNull(profile, "ProfileButton on Home");
            Rect R(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
            foreach (var n in new[] { "SettingsButton", "ShopButton", "CoinHud", "DailyRewardButton" })
            {
                var other = (RectTransform)home.Find(n);
                Assert.NotNull(other, n);
                Assert.IsFalse(R(profile).Overlaps(R(other)), "profile button overlaps " + n);
            }
            Assert.Less(R(profile).center.x, R((RectTransform)home.Find("SettingsButton")).center.x, "profile left, settings right");
            var widget = profile.GetComponentInChildren<ProfileAvatarWidget>();
            Assert.AreEqual("avatar_01", widget.Avatar.id);
            Assert.AreEqual("frame_01", widget.Frame.id);
            yield break;
        }

        [UnityTest]
        public IEnumerator Open_ShowsTabsGridProgress_AndPreviewsLockedItems()
        {
            yield return OpenProfile();
            Assert.AreEqual(44, _profile.Cards.Count);
            Assert.AreEqual(20, _profile.Cards.Count(c => c.gameObject.activeSelf), "avatar tab shows the 20 avatars");
            StringAssert.Contains("5/20", _profile.ProgressText);
            Assert.IsTrue(Card("avatar_06").LockVisible);
            Assert.IsFalse(Card("avatar_01").LockVisible);
            Assert.IsTrue(Card("avatar_01").EquippedVisible);

            Card("avatar_20").Button.onClick.Invoke();   // preview a locked Mythic
            yield return null;
            Assert.AreEqual("avatar_20", _profile.Preview.Avatar.id);
            Assert.IsTrue(_profile.Preview.Animating, "the big preview animates");
            Assert.AreEqual(ProfilePanelController.ActionState.NotEnough, _profile.Action);
            Assert.AreEqual("avatar_01", ProfileService.Current.equippedAvatar, "preview never equips");

            _profile.SelectTab(CosmeticType.Frame, true);
            yield return null;
            Assert.AreEqual(24, _profile.Cards.Count(c => c.gameObject.activeSelf));
            StringAssert.Contains("5/24", _profile.ProgressText);
            Assert.AreEqual("avatar_20", _profile.Preview.Avatar.id, "avatar preview kept across tabs");
            var scroll = _profile.GetComponentInChildren<ScrollRect>(true);
            Assert.Greater(scroll.content.rect.height, ((RectTransform)scroll.transform).rect.height, "frames grid scrolls");
        }

        [UnityTest]
        public IEnumerator Buy_DoubleTap_DebitsOnce_ThenEquip_RefreshesHome()
        {
            yield return OpenProfile();
            Card("avatar_06").Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ProfilePanelController.ActionState.Buy, _profile.Action);
            ButtonIn(_profile, "ActionButton").onClick.Invoke();
            yield return WaitFor(() => _profile.PurchasePopup.IsOpen, what: "purchase popup");
            Assert.IsFalse(_profile.PurchasePopup.InsufficientMode);
            Assert.AreEqual(1000, EconomyService.Balance, "nothing spent before Buy");
            var buy = ButtonIn(_profile.PurchasePopup, "BuyButton");
            buy.onClick.Invoke(); buy.onClick.Invoke();            // double tap
            yield return null;
            Assert.AreEqual(700, EconomyService.Balance, "one debit");
            Assert.IsTrue(ProfileService.Owns("avatar_06"));
            Assert.AreEqual(ProfilePanelController.ActionState.Equip, _profile.Action, "bought, not auto-equipped");
            Assert.AreEqual("avatar_01", ProfileService.Current.equippedAvatar);
            StringAssert.Contains("6/20", _profile.ProgressText);

            ButtonIn(_profile, "ActionButton").onClick.Invoke();
            yield return null;
            Assert.AreEqual("avatar_06", ProfileService.Current.equippedAvatar);
            Assert.AreEqual(ProfilePanelController.ActionState.Equipped, _profile.Action);
            var home = Find<HomeScreenController>().transform.Find("ProfileButton").GetComponentInChildren<ProfileAvatarWidget>();
            Assert.AreEqual("avatar_06", home.Avatar.id, "Home avatar refreshed by event");
            Assert.AreEqual("avatar_06", PlayerProgressService.Load().profile.equippedAvatar, "saved");
        }

        [UnityTest]
        public IEnumerator NotEnoughCoins_OffersShopCoins_ProfileKeepsPreview()
        {
            yield return OpenProfile();
            _profile.SelectTab(CosmeticType.Frame, true);
            Card("frame_24").Button.onClick.Invoke();
            yield return null;
            Assert.AreEqual(ProfilePanelController.ActionState.NotEnough, _profile.Action);
            StringAssert.Contains("29,000", _profile.FooterDescText, "footer shows the missing coins");
            Assert.AreEqual("GET MORE COINS", _profile.ActionText);
            ButtonIn(_profile, "ActionButton").onClick.Invoke(); // straight to the shop (no dead grey button)
            var shop = Find<ShopController>();
            yield return WaitFor(() => shop.IsOpen, what: "shop open");
            Assert.AreEqual(ShopCategory.Coins, shop.Current);
            Assert.AreEqual(1000, EconomyService.Balance, "nothing spent");
            shop.Close();
            yield return WaitFor(() => !shop.IsOpen, what: "shop closed");
            Assert.IsTrue(_profile.IsOpen, "back to the profile");
            Assert.AreEqual("frame_24", _profile.Preview.Frame.id, "preview kept");
        }


        [UnityTest]
        public IEnumerator Filters_NewBadge_Rank_AndLiteHomeIsCalmerThanPreview()
        {
            yield return OpenProfile();
            Assert.AreEqual("Magic Apprentice", _profile.RankText);
            _profile.SetFilter(ProfilePanelController.Filter.Owned, true);
            Assert.AreEqual(5, _profile.Cards.Count(c => c.gameObject.activeSelf), "owned filter");
            _profile.SetFilter(ProfilePanelController.Filter.Locked, true);
            Assert.AreEqual(15, _profile.Cards.Count(c => c.gameObject.activeSelf), "locked filter");
            _profile.SetFilter(ProfilePanelController.Filter.All, true);

            Assert.AreEqual(CosmeticResult.Ok, _profile.DoPurchase(ProfileService.Catalog.Find("avatar_07")));
            yield return null;
            Assert.IsTrue(Card("avatar_07").NewVisible, "NEW badge after purchase");
            Assert.AreEqual(CosmeticItemView.CardState.Owned, Card("avatar_07").State);
            Card("avatar_07").Button.onClick.Invoke();
            yield return null;
            Assert.IsFalse(Card("avatar_07").NewVisible, "seen after tapping");
            Assert.IsFalse(PlayerProgressService.Load().profile.unseen.Contains("avatar_07"));

            // Home runs a lighter version of the same cosmetics than the full preview
            var cat = ProfileService.Catalog;
            _profile.Preview.Show(cat.Find("avatar_20"), cat.Find("frame_24"));
            var home = Find<HomeScreenController>().transform.Find("ProfileButton").GetComponentInChildren<ProfileAvatarWidget>(true);
            home.Show(cat.Find("avatar_20"), cat.Find("frame_24"));
            yield return null;
            Assert.Greater(home.ActiveFxElements, 0);
            Assert.Less(home.ActiveFxElements, _profile.Preview.ActiveFxElements * 0.6f, "Home ≈ 30–40 %");
            _profile.ReplayPreview(); // tap on the big portrait replays the reveal (must not throw)
        }
        [UnityTest]
        public IEnumerator EditName_ValidatesAndSaves()
        {
            yield return OpenProfile();
            StringAssert.StartsWith("Apprentice", _profile.NameText);
            ButtonIn(_profile, "EditNameButton").onClick.Invoke();
            var popup = _profile.NamePopup;
            yield return WaitFor(() => popup.IsOpen, what: "name popup");
            popup.Input.text = "ab";
            yield return null;
            Assert.IsFalse(popup.CanSave);
            popup.Input.text = "  Phù Thủy Mèo  ";
            yield return null;
            Assert.IsTrue(popup.CanSave);
            ButtonIn(popup, "SaveButton").onClick.Invoke();
            yield return null;
            Assert.AreEqual("Phù Thủy Mèo", PlayerProgressService.Load().profile.displayName);
            Assert.AreEqual("Phù Thủy Mèo", _profile.NameText);
        }

        [UnityTest]
        public IEnumerator Vietnamese_Labels_AndClose_StopsAnimations()
        {
            yield return OpenProfile();
            Loc.SetLanguage(Loc.Vietnamese);
            yield return null;
            StringAssert.Contains("Đã sở hữu", _profile.ProgressText);
            var tab = _profile.GetComponentsInChildren<TMPro.TMP_Text>(true).First(t => t.name == "PF_Tab");
            Assert.AreEqual("Ảnh đại diện", tab.text);
            Card("avatar_20").Button.onClick.Invoke();
            yield return null;
            Assert.IsTrue(_profile.Preview.Animating);
            Assert.Greater(_profile.Preview.ActiveFxElements, 0);
            _profile.Close();
            yield return WaitFor(() => !_profile.Preview.isActiveAndEnabled, what: "closed");
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.IsFalse(_profile.Preview.Animating, "animations stop when the panel closes");
            Assert.AreEqual(0, _profile.Preview.ActiveFxElements);
        }

        [UnityTest]
        public IEnumerator Frames_NeverCoverThePortrait_AvatarStaysInsideTheFrame()
        {
            yield return OpenProfile();
            var cat = ProfileService.Catalog;
            var w = _profile.Preview;
            foreach (var f in cat.OfType(CosmeticType.Frame))
            {
                w.Show(cat.Find("avatar_01"), f);
                var p = w.Portrait;
                Assert.That(p.anchorMin.x, Is.GreaterThanOrEqualTo(0f)); Assert.That(p.anchorMax.x, Is.LessThanOrEqualTo(1f));
                Assert.That(p.anchorMin.y, Is.GreaterThanOrEqualTo(0f)); Assert.That(p.anchorMax.y, Is.LessThanOrEqualTo(1f));
                Assert.NotNull(p.GetComponent<RectMask2D>(), "portrait clipped to the window");
                Assert.That((p.anchorMin.x + p.anchorMax.x) / 2f, Is.InRange(0.4f, 0.6f), f.id);
                Assert.Less(p.GetSiblingIndex(), w.FrameImage.transform.parent.GetSiblingIndex(), "avatar renders behind the frame");
            }
            yield break;
        }
    }
}

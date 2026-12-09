using System;
using System.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PotionPals.Tests
{
    /// <summary>Daily Magic Rewards end to end in SCN_Main: Home button, auto-open, single pick, reveal, coins to HUD, Grand Chest, safety.</summary>
    public class DailyRewardFlowTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        private string _language;
        private FakeDailyClock _clock;
        private GameFlowController _flow;
        private DailyRewardPanel _panel;
        private DailyRewardHomeButton _button;
        private CoinHudView _hud;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English);
            TestProgress.Push(TestProgress.ReturningPlayer());
            var p = PlayerProgressService.Load();
            p.dailyRewards = new DailyRewardSaveData(); // today's reward is waiting
            p.coins = 0;
            PlayerProgressService.Save(p);
            _clock = new FakeDailyClock(T0);
            DailyRewardService.Clock = _clock;
            DailyRewardService.Random = new SystemRewardRandom(42);
            DailyRewardHomeButton.ResetAutoOpenMemory();
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            yield return null;
            _flow = Find<GameFlowController>(); _panel = Find<DailyRewardPanel>(); _button = Find<DailyRewardHomeButton>(); _hud = UnityEngine.Object.FindObjectsByType<CoinHudView>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(h => h.transform.parent.name == "Screen_Home"); // the Home coin bar (gameplay has its own)
        }

        [TearDown]
        public void TearDown()
        {
            TestProgress.Pop();
            DailyRewardService.ResetProviders();
            DailyRewardHomeButton.ResetAutoOpenMemory();
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private static T Find<T>() where T : UnityEngine.Object => UnityEngine.Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);

        private static IEnumerator WaitFor(Func<bool> cond, float timeout = 8f, string what = "condition")
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private void Continue() => _panel.transform.Find("Panel/ContinueButton").GetComponent<Button>().onClick.Invoke();

        [UnityTest]
        public IEnumerator Home_AutoOpens_ThreeGifts_OnePick_RevealsCommittedReward_CoinsFlyToHudAfterClose()
        {
            Assert.NotNull(_panel, "Popup_DailyRewards in SCN_Main"); Assert.NotNull(_button); Assert.NotNull(_hud);
            yield return WaitFor(() => _panel.IsOpen, 8f, "auto-open on Home");
            Assert.IsTrue(_button.Visible && _button.BadgeVisible, "badge while a reward waits");
            yield return WaitFor(() => _panel.State == DailyRewardPanelState.Available);
            Assert.AreEqual(3, _panel.Gifts.Count(g => g.gameObject.activeInHierarchy), "exactly three mystery gifts");

            int before = EconomyService.Balance;
            var first = _panel.Gifts[0].GetComponent<Button>();
            first.onClick.Invoke(); first.onClick.Invoke(); _panel.Gifts[2].GetComponent<Button>().onClick.Invoke(); // double tap + another gift
            Assert.AreEqual(3, _panel.ClaimRequests);
            Assert.IsTrue(_panel.LastClaim.Ok, _panel.LastClaim.ToString());
            var p = PlayerProgressService.Load();
            Assert.AreEqual(1, p.dailyRewards.totalClaims, "one claim only");
            Assert.AreEqual(before + _panel.LastClaim.Reward.Amount(RewardKind.Coins), p.coins, "balance committed before any animation");

            yield return WaitFor(() => _panel.State == DailyRewardPanelState.RewardRevealed, 5f, "reveal");
            var card = _panel.Cards[0];
            Assert.IsTrue(card.gameObject.activeInHierarchy);
            Assert.AreEqual("\u00D7" + _panel.LastClaim.Reward.items[0].amount, card.Amount.text, "the reveal shows the committed reward");
            Assert.IsTrue(_hud.gameObject.activeInHierarchy, "the Home coin bar stays visible under the panel");
            bool coins = _panel.LastClaim.Reward.Amount(RewardKind.Coins) > 0;
            if (coins)
            {
                Assert.IsTrue(_panel.CoinFlightPending, "won coins wait for the panel to close");
                Assert.AreEqual(before, _hud.Shown, "the bar keeps the old value until the coins land");
            }

            Continue();
            yield return WaitFor(() => !_panel.IsOpen, 3f, "panel closes");
            if (coins) yield return WaitFor(() => _panel.CoinsFlying, 2f, "coins pop at the screen centre and fly to the bar after the panel has closed");
            yield return WaitFor(() => _hud.Shown == EconomyService.Balance && !_panel.CoinsFlying, 5f, "coin bar catches up when the coins land");
            Assert.IsFalse(PlayerProgressService.Load().dailyRewards.pendingReveal);
            yield return null;
            Assert.IsFalse(_button.BadgeVisible);
            Assert.IsTrue(_button.TimerVisible);
            StringAssert.IsMatch(@"^\d\d:\d\d:\d\d$", _button.TimerText);
            Assert.AreEqual("07:00:00", _button.TimerText, "17:00 in Vietnam → 7 h to midnight (real clock, not deltaTime)");

            _panel.Open();
            yield return WaitFor(() => _panel.IsOpen);
            Assert.AreEqual(DailyRewardPanelState.Claimed, _panel.State, "already claimed today");
            Assert.IsFalse(_panel.Gifts[0].gameObject.activeInHierarchy, "no clickable gifts once claimed");
            _panel.Close();
            yield return WaitFor(() => !_panel.IsOpen);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator Day7_GrandMagicChest_Celebrates_ThenNextDayStartsNewCycle()
        {
            if (_panel.IsOpen) { _panel.Close(); yield return WaitFor(() => !_panel.IsOpen); }
            var p = PlayerProgressService.Load();
            p.dailyRewards.completedDays = 6; p.dailyRewards.lastClaimDayKey = DailyRewardRules.DayKey(T0, 420) - 1; p.dailyRewards.hasOffer = false;
            PlayerProgressService.Save(p);
            _panel.Open();
            yield return WaitFor(() => _panel.State == DailyRewardPanelState.Available);
            StringAssert.Contains("Chest_Closed", _panel.Gifts[1].Body.sprite.name, "day 7 offers Grand Magic Chests");
            Assert.AreEqual(DailyDayState.Current, _panel.Days[6].State);
            _panel.Gifts[1].GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(_panel.LastClaim.Ok && _panel.LastClaim.Grand);
            yield return WaitFor(() => _panel.State == DailyRewardPanelState.GrandRewardRevealed, 5f, "grand reveal");
            Assert.GreaterOrEqual(_panel.Cards.Count(c => c.gameObject.activeSelf), 4, "bundle shows every item");
            Assert.IsTrue(_panel.Days.All(d => d.State == DailyDayState.Completed), "the whole track completes");
            Continue();
            yield return WaitFor(() => !_panel.IsOpen);
            _clock.Advance(TimeSpan.FromDays(1));
            yield return WaitFor(() => _button.BadgeVisible, 3f, "new day: badge back without reopening the game");
            Assert.AreEqual(1, DailyRewardRules.CycleDay(PlayerProgressService.Load().dailyRewards, _panel.Config), "new cycle from day 1");
        }

        [UnityTest]
        public IEnumerator Panel_LeavesWithHome_NeverDuringGameplay_HiddenBeforeUnlock()
        {
            yield return WaitFor(() => _panel.IsOpen, 8f, "auto-open");
            _flow.StartLevel();
            yield return WaitFor(() => !_panel.IsOpen, 3f, "the panel never stays over a level");
            yield return WaitFor(() => _flow.State == FlowState.Playing, 8f);
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsFalse(_panel.IsOpen, "no auto-open during gameplay");
            Assert.AreEqual(0, PlayerProgressService.Load().dailyRewards.totalClaims, "closing never claims");

            var locked = TestProgress.TutorialNext(3);
            PlayerProgressService.Save(locked);
            _button.Refresh();
            Assert.IsFalse(_button.Visible, "hidden until Tutorial Level 4 is completed");
            Assert.AreEqual(DailyRewardStatus.Locked, _button.Status);
        }
    }
}

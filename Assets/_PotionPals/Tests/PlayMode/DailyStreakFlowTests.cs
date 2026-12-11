using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.Tutorial;
using PotionPals.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PotionPals.Tests
{
    /// <summary>
    /// Daily Magic Streak end to end in SCN_Main: a real level victory counts once (defeats never), Home auto-opens the popup,
    /// the chest is claimed once (double tap, skip, app killed mid-animation), coins reach the HUD, tooltip, Vietnamese, midnight.
    /// </summary>
    public class DailyStreakFlowTests
    {
        // 10:00 UTC = 17:00 in Vietnam
        private static readonly DateTime T0 = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        private string _language;
        private FakeDailyClock _clock;
        private GameFlowController _flow;
        private DailyStreakPopupController _popup;
        private DailyStreakHomeButton _button;
        private DailyStreakTracker _tracker;
        private CoinHudView _hud;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _language = GameSettings.Language;
            Loc.SetLanguage(Loc.English);
            Time.timeScale = 4f;
            var p = TestProgress.ReturningPlayer();
            p.coins = 0;
            TestProgress.Push(p);                                            // daily gift quiet; streak auto-open off until a test wants it
            _clock = new FakeDailyClock(T0);
            DailyStreakService.Clock = _clock;
            DailyRewardService.Clock = _clock;
            DailyStreakHomeButton.ResetAutoOpenMemory();
            yield return LoadMain();
        }

        private IEnumerator LoadMain()
        {
            SceneManager.LoadScene("SCN_Main");
            yield return null;
            yield return null;
            _flow = Find<GameFlowController>(); _popup = Find<DailyStreakPopupController>(); _button = Find<DailyStreakHomeButton>();
            _tracker = Find<DailyStreakTracker>(); _hud = UnityEngine.Object.FindObjectsByType<CoinHudView>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(h => h.transform.parent.name == "Screen_Home"); // the Home coin bar (gameplay has its own)
            _flow.PlayLevelProvider = null; // PLAY keeps the serialized Level 1 (24-tile board)
        }

        [TearDown]
        public void TearDown()
        {
            TestProgress.Pop();
            Time.timeScale = 1f;
            DailyStreakService.ResetProviders();
            DailyRewardService.ResetProviders();
            DailyStreakHomeButton.ResetAutoOpenMemory();
            Loc.SetLanguage(string.IsNullOrEmpty(_language) ? Loc.English : _language);
        }

        private static T Find<T>() where T : UnityEngine.Object => UnityEngine.Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);

        private static IEnumerator WaitFor(Func<bool> cond, float timeout = 10f, string what = "condition")
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            Assert.IsTrue(cond(), what + " timed out");
        }

        private IEnumerator PlayLevel(bool win)
        {
            yield return new WaitForSecondsRealtime(0.2f);
            if (_flow.State == FlowState.Home) _flow.StartLevel(); else _flow.Replay();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 10f, "level started");
            var a = LevelSolver.Analyze(_flow.Session.Layout, randomPlayouts: 0);
            foreach (var id in win ? a.WinningSequence : a.LosingSequence)
            {
                yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 10f, "ready to tap");
                _flow.Board.Views[id].OnPointerClick(null);
                yield return WaitFor(() => _flow.State != FlowState.ResolvingMove && _flow.PendingMoves == 0, 10f, "move resolved");
                if (_flow.State == FlowState.Victory || _flow.State == FlowState.Defeat) break;
            }
            yield return WaitFor(() => _flow.State == (win ? FlowState.Victory : FlowState.Defeat), 15f, win ? "victory" : "defeat");
        }

        private IEnumerator Home()
        {
            _flow.GoHome();
            yield return WaitFor(() => _flow.State == FlowState.Home, 8f, "home");
        }

        private void Tap() => _popup.ActionButton.onClick.Invoke();

        // ------------------------------------------------------------------ victory → Home → popup → claim
        [UnityTest]
        public IEnumerator Victory_CountsOnce_HomeAutoOpens_ClaimBronzeOnce_CoinsReachHud()
        {
            Assert.NotNull(_popup, "Popup_DailyStreak in SCN_Main"); Assert.NotNull(_button); Assert.NotNull(_tracker); Assert.NotNull(_hud);
            yield return null;
            Assert.IsTrue(_button.Visible, "veteran: unlocked");
            Assert.AreEqual("0", _button.CounterText);
            Assert.IsFalse(_button.BadgeVisible);

            yield return PlayLevel(win: true);
            Assert.IsTrue(_tracker.LastResult.Counted, _tracker.LastResult.ToString());
            var p = PlayerProgressService.Load();
            Assert.AreEqual(1, p.streak.currentStreak, "saved at the victory, before any popup");
            Assert.AreEqual(1, p.streak.pending.Count);
            Assert.AreEqual(0, p.coins, "earning is not granting");

            DailyStreakHomeButton.AutoOpenEnabled = true;
            yield return Home();
            yield return WaitFor(() => _popup.IsOpen, 10f, "auto-open on Home after a counted victory");
            Assert.AreEqual(StreakViewState.RewardAvailable, _popup.View);
            Assert.AreEqual("Amazing! You discovered a magical treasure!", _popup.SpeechText);
            Assert.AreEqual("Claim Reward", _popup.ActionText);
            Assert.AreEqual(StreakSlotState.Claimable, _popup.Slots[0].State);
            Assert.IsFalse(_popup.Diorama.ChestVisible, "no chest beside the cat: it comes out of the cauldron on Claim Reward");
            yield return WaitFor(() => _popup.CounterText == "1", 3f, "counter punches to 1");
            Assert.AreEqual(1, PlayerProgressService.Load().streak.presentedEligibleDays, "the increase is celebrated once");

            Tap(); Tap(); Tap();                                                     // impatient triple tap
            Assert.IsTrue(_popup.LastClaim.Ok, _popup.LastClaim.ToString());
            Assert.AreEqual(3, _popup.ClaimRequests);
            p = PlayerProgressService.Load();
            Assert.AreEqual(10, p.coins, "granted once, saved before the animation");
            Assert.AreEqual(1, p.streak.totalClaims);
            // the cat brews, the chest flies out of the cauldron to the centre, the panel fades, the chest bursts open with
            // fireworks and vanishes → the rewards alone in the middle + a small hint
            yield return WaitFor(() => _popup.RewardPanelShown, 8f, "rewards shown");
            Assert.IsFalse(_popup.RevealChest.gameObject.activeInHierarchy, "the opened chest has vanished");
            Assert.AreEqual("×10", _popup.Cards[0].Amount.text, "shows the committed reward");
            Assert.IsTrue(_popup.Cards[0].gameObject.activeInHierarchy);
            Assert.AreEqual(0, _hud.Shown, "the coin bar waits for Collect");
            Assert.AreEqual(0f, _popup.PanelAlpha, 0.01f, "the Daily Magic Streak panel is hidden while the chest is revealed");
            Assert.AreEqual("Tap to continue", _popup.TapHintText, "no reward panel: just the rewards and a small hint");
            _popup.CollectButton.onClick.Invoke();                                   // tap anywhere
            _popup.CollectButton.onClick.Invoke();                                   // double tap: collected once
            yield return WaitFor(() => !_popup.IsOpen, 3f, "back to the main menu (the Daily panel does not come back)");
            Assert.IsTrue(_popup.RewardFlying, "the coins keep flying to the Home coin bar while the popup closes");
            // IsOpen drops when the close starts; the phase becomes Closed when the close fade completes
            yield return WaitFor(() => _popup.Phase == StreakPopupPhase.Closed, 2f, "popup phase Closed after the fade");
            yield return WaitFor(() => _hud.Shown == 10, 5f, "the Home coin bar catches up when the coins land");
            Assert.AreEqual(10, PlayerProgressService.Load().coins, "never granted twice");
            Assert.AreEqual(1, PlayerProgressService.Load().streak.totalClaims);
            Assert.IsFalse(PlayerProgressService.Load().streak.pendingReveal);
            yield return null;
            Assert.IsFalse(_button.BadgeVisible);
            Assert.AreEqual("1", _button.CounterText);
            Assert.IsTrue(_button.TimerVisible, "today is done: countdown to the next streak day");
            Assert.AreEqual("07:00:00", _button.TimerText, "17:00 in Vietnam → 7 h to midnight");

            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            Assert.AreEqual(StreakViewState.CompletedToday, _popup.View, "state E");
            Assert.AreEqual("Great work! Return tomorrow to continue your streak.", _popup.SpeechText);
            _popup.Close();
            yield return WaitFor(() => !_popup.IsOpen);
        }

        // ------------------------------------------------------------------ Level 5+: a counted win opens the streak screen first
        [UnityTest]
        public IEnumerator Level5Win_StreakScreenOpensFirst_ChestOpensItself_ContinueShowsVictory()
        {
            var ftue = Find<FTUEController>();
            Assume.That(ftue.Levels.Count >= 5 && ftue.Levels[4] != null, "Level 5 is in the campaign");
            _flow.PlayLevelProvider = () => ftue.Levels[4];
            DailyStreakHomeButton.AutoOpenEnabled = true;               // the after-win streak screen follows the same switch
            var victory = Find<VictoryScreenController>();

            // Level 5 is big (72 tiles): play it with the board solver one tap at a time
            yield return new WaitForSecondsRealtime(0.2f);
            _flow.StartLevel();
            yield return WaitFor(() => _flow.State == FlowState.Playing && _flow.PendingMoves == 0, 10f, "level started");
            for (int guard = 0; guard < 200 && _flow.State != FlowState.Victory; guard++)
            {
                yield return WaitFor(() => (_flow.State == FlowState.Playing && _flow.PendingMoves == 0) || _flow.State == FlowState.Victory, 10f, "ready to tap");
                if (_flow.State == FlowState.Victory) break;
                var s = _flow.Session;
                var plan = BoardSolver.Solve(s.Layout.WithTypes(s.Layout.Types), s.OnBoardSnapshot(), 300000);
                Assert.IsTrue(plan.IsSolved, "Level 5 stays solvable: " + plan);
                _flow.Board.Views[plan.Sequence[0]].OnPointerClick(null);
                yield return null;
            }
            yield return WaitFor(() => _flow.State == FlowState.Victory, 15f, "victory");
            Assert.AreEqual(5, _flow.Level.levelNumber);
            Assert.IsTrue(_tracker.LastResult.Counted, _tracker.LastResult.ToString());
            yield return WaitFor(() => _popup.IsOpen && _popup.AfterVictory, 10f, "the streak screen opens right after the win");
            Assert.IsFalse(victory.IsVisible, "the Victory screen waits for the streak screen");
            Assert.IsTrue(_hud.Hidden, "no coin bar on the streak screen");
            Assert.AreEqual(FlowState.Victory, _flow.State, "still on the level's result (not Home)");

            // (a default StreakClaimResult already reads Ok: wait for the committed reward itself)
            yield return WaitFor(() => _popup.LastClaim.Ok && _popup.LastClaim.Reward != null, 8f, "the chest opens by itself");
            int coins = _popup.LastClaim.Reward.reward.Amount(RewardKind.Coins);
            Assert.AreEqual(coins, PlayerProgressService.Load().coins, "granted once, saved before the animation");
            Assert.AreEqual(1, PlayerProgressService.Load().streak.totalClaims);
            yield return WaitFor(() => _popup.RewardPanelShown, 8f, "rewards shown");
            _popup.CollectButton.onClick.Invoke();                       // tap to continue
            yield return WaitFor(() => !_popup.IsOpen, 3f, "the streak screen closes");
            yield return WaitFor(() => victory.IsVisible && victory.Current.ResultMode, 5f, "then the Victory screen");
            Assert.IsFalse(_popup.RewardFlying, "no flight to the hidden Home coin bar");
            Assert.AreEqual(coins, PlayerProgressService.Load().coins, "never granted twice");
            Assert.IsFalse(PlayerProgressService.Load().streak.pendingReveal);
            yield return Home();
            yield return new WaitForSecondsRealtime(2.5f);
            Assert.IsFalse(_popup.IsOpen, "already celebrated: Home does not open it again");
            Assert.IsFalse(_hud.Hidden, "the coin bar is back on Home");
        }

        [UnityTest]
        public IEnumerator Defeat_NeverCounts_SecondVictorySameDay_DoesNotCountAgain()
        {
            yield return PlayLevel(win: false);
            Assert.AreEqual(0, PlayerProgressService.Load().streak.currentStreak, "a defeat never counts");
            Assert.AreEqual(0, PlayerProgressService.Load().streak.totalEligibleDays);
            yield return PlayLevel(win: true);                                       // Replay → win
            Assert.AreEqual(1, PlayerProgressService.Load().streak.currentStreak);
            yield return PlayLevel(win: true);                                       // same calendar day
            Assert.AreEqual(StreakVictoryStatus.AlreadyCountedToday, _tracker.LastResult.Status);
            var p = PlayerProgressService.Load();
            Assert.AreEqual(1, p.streak.currentStreak);
            Assert.AreEqual(1, p.streak.pending.Count, "no duplicate chest");
            _clock.Advance(TimeSpan.FromDays(1));
            yield return PlayLevel(win: true);                                       // a replayed level, the next day
            Assert.AreEqual(2, PlayerProgressService.Load().streak.currentStreak, "consecutive day");
        }

        // ------------------------------------------------------------------ Day 7: skip, app killed mid-animation, balances
        [UnityTest]
        public IEnumerator Legendary_ClaimSkipped_ThenAppKilledMidAnimation_RewardKeptAndShownAgain_NeverRegranted()
        {
            var p = PlayerProgressService.Load();
            int undo = p.undoCharges, shuffle = p.shuffleCharges, magic = p.magicMatchCharges;
            var cfg = _popup.Config;
            p.streak.unlocked = true;
            p.streak.currentStreak = 6; p.streak.longestStreak = 6; p.streak.cycleDay = 6; p.streak.totalEligibleDays = 6; p.streak.presentedEligibleDays = 6;
            p.streak.lastEligibleDayKey = DailyStreakRules.DayKey(T0, cfg) - 1;
            PlayerProgressService.Save(p);
            Assert.IsTrue(DailyStreakService.RecordVictory(cfg, false, true).Counted);   // Day 7 victory
            p = PlayerProgressService.Load();
            Assert.AreEqual(StreakChestTier.Legendary, p.streak.pending[0].chest);

            _popup.Open();
            yield return WaitFor(() => _popup.Phase == StreakPopupPhase.Showing);
            Assert.IsTrue(_popup.Slots[6].IsFinal);
            Assert.Greater(_popup.Slots[6].transform.localScale.x, _popup.Slots[0].transform.localScale.x, "Day 7 reads bigger");
            Tap();
            Assert.IsTrue(_popup.LastClaim.Ok);
            yield return new WaitForSecondsRealtime(0.5f);
            Tap();                                                                   // skip the presentation
            Assert.AreEqual(StreakPopupPhase.Revealed, _popup.Phase, "skipped straight to the committed result");
            Assert.AreEqual(3, _popup.Cards.Count(c => c.gameObject.activeSelf), "coins + shuffle + magic");
            p = PlayerProgressService.Load();
            Assert.AreEqual(100, p.coins);
            Assert.AreEqual(undo + shuffle + magic + 2, p.undoCharges + p.shuffleCharges + p.magicMatchCharges, "two boosters (random kinds)");
            foreach (var it in p.streak.lastClaim.reward.items)
                if (it.kind != RewardKind.Coins) Assert.IsTrue(p.IsBoosterUnlocked(it.kind == RewardKind.Undo ? BoosterType.Undo : it.kind == RewardKind.Shuffle ? BoosterType.Shuffle : BoosterType.MagicMatch), "only unlocked boosters");
            int boosters = p.undoCharges + p.shuffleCharges + p.magicMatchCharges;
            Assert.AreEqual(100, _hud.Shown, "skip syncs the HUD to the saved balance");

            // "app killed" before the player acknowledged: reload the whole scene
            yield return LoadMain();
            p = PlayerProgressService.Load();
            Assert.IsTrue(p.streak.pendingReveal, "the reveal was never acknowledged");
            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            Assert.AreEqual(StreakViewState.RewardClaimed, _popup.View, "state D shown again");
            Assert.AreEqual(StreakPopupPhase.Revealed, _popup.Phase);
            Assert.AreEqual("Your magical reward is ready!", _popup.SpeechText);
            Tap(); Tap();
            yield return WaitFor(() => !_popup.IsOpen, 3f);
            p = PlayerProgressService.Load();
            Assert.AreEqual(100, p.coins, "never granted twice"); Assert.AreEqual(boosters, p.undoCharges + p.shuffleCharges + p.magicMatchCharges);
            Assert.IsFalse(p.streak.pendingReveal);
            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            Assert.AreEqual(StreakViewState.CycleCompleted, _popup.View, "state F: seven days completed");
            Assert.IsTrue(_popup.Slots.All(s => s.State == StreakSlotState.Completed || s.State == StreakSlotState.Claimed), "the whole track is complete");
        }

        // ------------------------------------------------------------------ tooltip, language, midnight, unlock
        [UnityTest]
        public IEnumerator ChestTooltip_ShowsExactRewards_Vietnamese_AndMidnightRefreshesWhileOpen()
        {
            var cfg = _popup.Config;
            DailyStreakService.RecordVictory(cfg, false, true);
            DailyStreakService.Claim(); DailyStreakService.AcknowledgeReveal(); DailyStreakService.MarkPresented();
            _popup.Open();
            yield return WaitFor(() => _popup.Phase == StreakPopupPhase.Showing);
            Assert.AreEqual(StreakViewState.CompletedToday, _popup.View);
            _popup.Slots[6].Button.onClick.Invoke();
            Assert.IsTrue(_popup.Tooltip.IsShown);
            Assert.AreEqual(7, _popup.Tooltip.Day);
            Assert.AreEqual("Legendary Magic Chest", _popup.Tooltip.TitleText);
            Assert.AreEqual(3, _popup.Tooltip.RowsShown);
            _popup.Slots[1].Button.onClick.Invoke();
            Assert.AreEqual(7, _popup.Tooltip.Day, "rune days have no tooltip");
            _popup.Slots[6].Button.onClick.Invoke();
            Assert.IsFalse(_popup.Tooltip.IsShown, "tap again closes");
            Assert.AreEqual(0, PlayerProgressService.Load().streak.pending.Count, "the tooltip never grants");

            Loc.SetLanguage(Loc.Vietnamese);
            yield return null;
            Assert.AreEqual("Ngày 1", _popup.Slots[0].LabelText);
            Assert.AreEqual("Chuỗi phép thuật mỗi ngày", _popup.transform.Find("Panel/Header/ST_Title").GetComponent<TMP_Text>().text, "localized title");
            Assert.AreEqual("Làm tốt lắm! Hãy quay lại vào ngày mai để duy trì chuỗi nhé.", _popup.SpeechText);
            StringAssert.Contains("Rương phép thuật Bạc", _popup.NextRewardText);
            foreach (var t in _popup.GetComponentsInChildren<TextMeshProUGUI>(false))
            {
                t.ForceMeshUpdate();
                Assert.IsFalse(t.isTextOverflowing, t.name + " overflows in Vietnamese: " + t.text);
            }

            _clock.UtcNow = new DateTime(2026, 12, 6, 16, 59, 58, DateTimeKind.Utc);   // 23:59:58 in Vietnam
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.AreEqual(StreakViewState.CompletedToday, _popup.View);
            _clock.UtcNow = new DateTime(2026, 12, 6, 17, 0, 1, DateTimeKind.Utc);     // midnight passed while open
            yield return WaitFor(() => _popup.View == StreakViewState.NoProgressToday, 3f, "midnight refresh");
            Assert.AreEqual(StreakSlotState.Current, _popup.Slots[1].State, "Day 2 is today's goal");
            Assert.IsTrue(_popup.Slots[1].Today);
            _popup.Close();
            yield return WaitFor(() => !_popup.IsOpen);
        }

        [UnityTest]
        public IEnumerator WizardCat_BrewsInThePopup_PlaysStreakIncreasedOnTheRealEvent_StopsWhenClosed()
        {
            var cat = _popup.Diorama.WizardCat;
            Assert.NotNull(cat, "the popup hosts the rigged Wizard Cat");
            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            float phase = cat.StirPhase;
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.Greater(cat.StirPhase, phase, "the cat keeps stirring (real time)");
            Assert.AreEqual(PotionPals.WizardCat.CatAction.IdleBrewing, cat.Current, "brewing by default (streak 0)");
            _popup.Close();
            yield return WaitFor(() => !_popup.IsOpen);

            Assert.IsTrue(DailyStreakService.RecordVictory(_popup.Config, false, true).Counted);   // a real counted victory
            int streak = PlayerProgressService.Load().streak.currentStreak;
            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            Assert.AreEqual(PotionPals.WizardCat.CatAction.StreakIncreased, cat.Current, "the increase is celebrated by the cat");
            Assert.AreEqual(streak, PlayerProgressService.Load().streak.currentStreak, "the animation never changes the data");
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.Greater(cat.Vfx.Alive, 0, "magic particles while celebrating");
            _popup.Close();
            yield return WaitFor(() => !_popup.gameObject.activeInHierarchy, 3f, "popup fully closed (after its fade-out)");
            Assert.IsFalse(cat.isActiveAndEnabled, "the animator stops processing when the popup is hidden");
            Assert.AreEqual(0, cat.Vfx.Alive, "VFX stop with the popup");
            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            Assert.AreNotEqual(PotionPals.WizardCat.CatAction.StreakIncreased, cat.Current, "reopening never replays the celebration");
        }

        [UnityTest]
        public IEnumerator Hidden_BeforeLevel4_PopupClosesWhenALevelStarts()
        {
            var locked = TestProgress.TutorialNext(3); TestProgress.QuietDailyRewards(locked);
            PlayerProgressService.Save(locked);
            _button.Refresh();
            Assert.IsFalse(_button.Visible, "hidden until Level 4 is completed");
            Assert.IsFalse(_button.Unlocked);
            var veteran = TestProgress.ReturningPlayer(); TestProgress.QuietDailyRewards(veteran);
            PlayerProgressService.Save(veteran);
            _button.Refresh();
            Assert.IsTrue(_button.Visible);
            _popup.Open();
            yield return WaitFor(() => _popup.IsOpen);
            Assert.AreEqual(StreakViewState.NoProgressToday, _popup.View, "state A");
            Assert.AreEqual("Complete a level today to begin your magical streak!", _popup.SpeechText);
            _flow.StartLevel();
            yield return WaitFor(() => !_popup.IsOpen, 3f, "never stays over a level");
        }
    }
}

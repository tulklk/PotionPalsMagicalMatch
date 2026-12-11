using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.VFX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    public enum StreakPopupPhase { Closed, Showing, Committing, Claiming, Revealed }

    /// <summary>
    /// Daily Magic Streak popup: Wizard Cat dialogue, alchemy diorama, big streak counter, 7-day track, next reward and one action
    /// button. States A–G come from <see cref="DailyStreakRules.View"/>. A claim is committed (reward + bookkeeping saved together)
    /// BEFORE anything animates; the animation only shows the committed reward and can be skipped; closing at any moment never loses
    /// or repeats it (an unfinished reveal is replayed on the next open, without granting again).
    /// Claim presentation: the Wizard Cat brews, the chest flies out of the cauldron to the centre of the screen, the screen dims,
    /// the Daily Magic Streak panel fades away, the chest shakes, bursts open with fireworks and vanishes, and only the rewards
    /// (icon + amount) stay in the middle with a small "Tap to continue"; a tap closes the popup (back to the main menu) while
    /// the coins fly from the middle of the screen to the Home coin bar (boosters to the Home LEVEL button). The fly layer lives
    /// next to the popup, so the flights keep going after it closed. A pending chest is never shown beside the cat.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyStreakPopupController : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] private DailyStreakConfig config;
        [SerializeField] private UIPopup popup;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private VfxPool pool;
        [SerializeField] private VfxEffect burstFx;
        [SerializeField] private VfxEffect sparkleFx;
        [SerializeField] private VfxEffect confettiFx;
        [SerializeField] private CoinHudView coinHud;
        [Tooltip("Where granted boosters fly (the booster inventory lives in the Magic Shop on Home).")]
        [SerializeField] private RectTransform boosterTarget;
        [Tooltip("The popup belongs to Home: it closes itself if a level starts.")]
        [SerializeField] private GameFlowController flow;
        [Tooltip("Full-screen backdrop behind the popup (near black, like a focused reward screen).")]
        [SerializeField] private Color backdrop = new Color(0.01f, 0.005f, 0.02f, 0.94f);
        [Tooltip("After a counted level win: seconds before a ready chest opens by itself.")]
        [SerializeField] private float autoClaimDelay = 1.1f;

        [Header("Dialogue & diorama")]
        [SerializeField] private RectTransform speechBubble;
        [SerializeField] private TextMeshProUGUI speech;
        [SerializeField] private DailyStreakAnimationController diorama;

        [Header("Counter")]
        [SerializeField] private RectTransform counterRoot;
        [SerializeField] private TextMeshProUGUI counter;
        [SerializeField] private TextMeshProUGUI counterCaption;
        [SerializeField] private TextMeshProUGUI longest;

        [Header("Track")]
        [SerializeField] private DailyStreakDaySlot[] slots = new DailyStreakDaySlot[0];
        [SerializeField] private Image trackFill;

        [Header("Next reward")]
        [SerializeField] private TextMeshProUGUI nextRewardLabel;
        [SerializeField] private TextMeshProUGUI nextReward;
        [SerializeField] private Image nextIcon;
        [SerializeField] private TextMeshProUGUI countdown;

        [Header("Rewards")]
        [SerializeField] private CanvasGroup rewardRow;
        [SerializeField] private DailyRewardCardView[] cards = new DailyRewardCardView[0];

        [Header("Footer")]
        [SerializeField] private Button actionButton;
        [SerializeField] private TextMeshProUGUI actionLabel;
        [SerializeField] private TextMeshProUGUI message;

        [Header("Tooltip")]
        [SerializeField] private DailyStreakRewardTooltip tooltip;

        [Header("Sprites")]
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite undoIcon;
        [SerializeField] private Sprite shuffleIcon;
        [SerializeField] private Sprite magicIcon;

        [Header("Flights")]
        [SerializeField] private Image[] flyCoins = new Image[0];
        [SerializeField] private Image[] flyBoosters = new Image[0];

        public StreakViewState View { get; private set; } = StreakViewState.Locked;
        public StreakPopupPhase Phase { get; private set; } = StreakPopupPhase.Closed;
        public bool IsOpen => popup != null && popup.IsOpen;
        public UIPopup Popup => popup;
        public DailyStreakConfig Config => config;
        public IReadOnlyList<DailyStreakDaySlot> Slots => slots;
        public IReadOnlyList<DailyRewardCardView> Cards => cards;
        public DailyStreakAnimationController Diorama => diorama;
        public DailyStreakRewardTooltip Tooltip => tooltip;
        public Button ActionButton => actionButton;
        public string SpeechText => speech != null ? speech.text : "";
        public string CounterText => counter != null ? counter.text : "";
        public string ActionText => actionLabel != null ? actionLabel.text : "";
        public string NextRewardText => nextReward != null ? nextReward.text : "";
        public float TrackFill => trackFill != null ? trackFill.fillAmount : 0f;
        public StreakClaimResult LastClaim { get; private set; }
        public int ClaimRequests { get; private set; }
        public int FlightsStarted { get; private set; }
        public event Action<StreakPopupPhase> PhaseChanged;
        /// <summary>The reward panel (dimmed screen, open chest, rewards) is waiting for "Collect".</summary>
        public bool RewardPanelShown => _awaitingCollect;
        /// <summary>The whole dimmed reveal is the "tap to continue" button.</summary>
        public Button CollectButton => _collect;
        public string TapHintText => _tapHint != null ? _tapHint.text : "";
        /// <summary>The popup panel's opacity (0 while the chest reveal is on screen).</summary>
        public float PanelAlpha => _panelGroup != null ? _panelGroup.alpha : 1f;
        public Image RevealChest => _revealChest;
        /// <summary>Opened right after a counted level win (over the gameplay screen); closing it shows the Victory screen.</summary>
        public bool AfterVictory => _afterVictory;

        private bool _afterVictory;
        private Action _afterVictoryDone;

        private Sequence _seq;
        private readonly List<Tween> _flights = new List<Tween>();
        private bool _deferredHud;
        private float _claimStarted;
        private long _shownSecond = -1;
        private bool _shownTodayDone;
        private StreakPendingReward _claiming;

        private void Awake()
        {
            if (actionButton != null) actionButton.onClick.AddListener(OnAction);
            if (popup != null) { popup.Hiding += OnHiding; popup.Closed += OnClosed; popup.SetDimmerColor(backdrop); }
            foreach (var s in slots) if (s != null) s.Tapped += OnSlotTapped;
            Loc.Changed += OnLanguage;
            if (flow != null) flow.StateChanged += OnFlowState;
            // the fly layer lives next to the popup (not inside it): reward flights keep going after the popup closed
            var flyLayer = flyCoins.Length > 0 && flyCoins[0] != null ? flyCoins[0].transform.parent : null;
            if (flyLayer != null && popup != null && flyLayer.IsChildOf(popup.transform) && popup.transform.parent != null)
                flyLayer.SetParent(popup.transform.parent, false);
        }

        private void OnDestroy()
        {
            Loc.Changed -= OnLanguage;
            if (flow != null) flow.StateChanged -= OnFlowState;
            KillRewardFlights();
            KillAll();
        }

        // flights that outlive the popup (coins → Home coin bar, boosters → LEVEL button)
        private readonly List<Tween> _rewardFlights = new List<Tween>();
        /// <summary>Coins / boosters still flying to the main menu after the popup closed.</summary>
        public bool RewardFlying { get { _rewardFlights.RemoveAll(t => t == null || !t.IsActive()); return _rewardFlights.Count > 0; } }

        private void KillRewardFlights()
        {
            foreach (var t in _rewardFlights) t?.Kill();
            _rewardFlights.Clear();
            foreach (var c in flyCoins) if (c != null) c.gameObject.SetActive(false);
            foreach (var c in flyBoosters) if (c != null) c.gameObject.SetActive(false);
        }

        private void OnFlowState(FlowState s) { if (s != FlowState.Home && IsOpen && !_afterVictory) Close(); }

        // ================================================================== open / close
        public void Open()
        {
            if (popup == null || popup.IsOpen || config == null) return;
            if (RewardFlying) KillRewardFlights();
            if (_deferredHud && coinHud != null) { coinHud.SyncNow(); _deferredHud = false; } // an interrupted flight: show the saved balance
            DailyStreakService.Sync(config);
            popup.Show();
            Play(config.popupOpen);
            if (coinHud != null) coinHud.SetHidden(true); // a focused, dark streak screen: no coin bar while it is open
            Refresh(animate: true);
        }

        /// <summary>
        /// Right after a level win that counted for today's streak (Level 5+): the popup opens over the gameplay screen on the dark
        /// backdrop, the streak counts up and a ready chest opens by itself; Continue / tap closes it and <paramref name="onDone"/>
        /// shows the Victory screen. Rewards were saved by the rules before anything here; nothing flies to the (hidden) Home bar.
        /// </summary>
        public bool TryOpenAfterVictory(Action onDone)
        {
            if (popup == null || config == null || popup.IsOpen) return false;
            _afterVictory = true;
            _afterVictoryDone = onDone;
            Open();
            if (!IsOpen) { _afterVictory = false; _afterVictoryDone = null; return false; }
            if (View == StreakViewState.RewardAvailable)
                _flights.Add(DOVirtual.DelayedCall(autoClaimDelay, () =>
                {
                    if (IsOpen && Phase == StreakPopupPhase.Showing && View == StreakViewState.RewardAvailable) DoClaim(); // the gift opens by itself
                }, true).SetLink(gameObject));
            return true;
        }

        private void FinishAfterVictory()
        {
            if (!_afterVictory) return;
            _afterVictory = false;
            var done = _afterVictoryDone;
            _afterVictoryDone = null;
            done?.Invoke();
        }

        public void Close() { if (popup != null && popup.IsOpen) popup.Hide(); }

        private void OnHiding()
        {
            Play(config.popupClose);
            if (tooltip != null) tooltip.Hide();
            // a claim that is being shown (or was skipped) counts as seen; the reward itself was saved before any animation
            if (Phase == StreakPopupPhase.Claiming || Phase == StreakPopupPhase.Revealed) DailyStreakService.AcknowledgeReveal();
        }

        private void OnClosed()
        {
            KillAll();
            if (coinHud != null) { coinHud.SetRaised(false, null); coinHud.SetHidden(false); }
            // coins still flying to the main menu release the bar when they land; otherwise the HUD ends on the saved balance
            if (!RewardFlying) { if (coinHud != null) coinHud.SyncNow(); _deferredHud = false; }
            SetPhase(StreakPopupPhase.Closed);
            FinishAfterVictory(); // after a level win: on to the Victory screen
        }

        private void SetPhase(StreakPopupPhase p)
        {
            if (Phase == p) return;
            Phase = p;
            PhaseChanged?.Invoke(p);
        }

        // ================================================================== state → view
        /// <summary>Re-reads the save and shows the matching state (A–G). <paramref name="animate"/> plays the streak increase once.</summary>
        public void Refresh(bool animate)
        {
            KillAll();
            SetMessage(null);
            if (tooltip != null) tooltip.Hide();
            var p = PlayerProgressService.Load();
            var now = DailyStreakService.Now;
            var d = p.streak;
            View = DailyStreakRules.View(p, config, now);
            int streak = DailyStreakRules.EffectiveStreak(p, config, now);
            bool increase = d.totalEligibleDays > d.presentedEligibleDays && !DailyStreakRules.IsBroken(p, config, now);

            UpdateTrack(p, now, animate && increase);
            if (counterCaption != null) counterCaption.text = Loc.T("streak_days");
            if (longest != null) longest.text = Loc.T("streak_longest", d.longestStreak);
            if (animate && increase)
            {
                CountUp(Mathf.Max(0, streak - 1), streak);
                DailyStreakService.MarkPresented(); // celebrated once, even if the popup is closed mid-animation
            }
            else SetCounter(streak);

            ShowRewardRow(false);
            if (diorama != null)
            {
                diorama.StartIdle();
                diorama.SetMood(View switch
                {
                    StreakViewState.StreakIncreased or StreakViewState.CompletedToday => StreakCatMood.Happy,
                    StreakViewState.RewardAvailable or StreakViewState.RewardClaimed => StreakCatMood.Excited,
                    StreakViewState.CycleCompleted => StreakCatMood.Celebrate,
                    _ => StreakCatMood.Idle,
                });
                if (animate && increase) diorama.CastSpell();
            }
            UpdateChest(p, animate);
            SetSpeech(SpeechKey(View, p, streak), animate);
            UpdateNextReward(p, now);
            _shownSecond = -1;
            _shownTodayDone = DailyStreakRules.TodayDone(p, config, now);
            UpdateCountdown();

            if (View == StreakViewState.RewardClaimed)
            {
                // committed earlier but the presentation was interrupted: show it again (never granted again)
                ShowRewardRow(true);
                ShowRewards(d.lastClaim.reward, animate: false);
                SetAction("streak_continue");
                SetPhase(StreakPopupPhase.Revealed);
                return;
            }
            SetAction(View == StreakViewState.RewardAvailable ? "streak_claim" : "streak_continue");
            if (animate && View == StreakViewState.CycleCompleted) Celebrate(light: true);
            SetPhase(StreakPopupPhase.Showing);
        }

        private string SpeechKey(StreakViewState v, PlayerProgressData p, int streak) => v switch
        {
            StreakViewState.StreakIncreased => p.streak.lastWinRestarted ? "streak_dialog_reset" : "streak_dialog_grow",
            StreakViewState.RewardAvailable => "streak_dialog_treasure",
            StreakViewState.RewardClaimed => "streak_dialog_ready",
            StreakViewState.CompletedToday => "streak_dialog_done",
            StreakViewState.CycleCompleted => "streak_dialog_cycle",
            StreakViewState.StreakReset => "streak_dialog_reset",
            _ => streak > 0 ? "streak_dialog_continue" : "streak_dialog_start",
        };

        private void UpdateTrack(PlayerProgressData p, DateTime now, bool animateIncrease)
        {
            var d = p.streak;
            int n = config.daysPerCycle;
            int completed = DailyStreakRules.TrackCompleted(p, config, now);
            bool todayDone = DailyStreakRules.TodayDone(p, config, now);
            int todaySlot = DailyStreakRules.TodaySlot(p, config, now);
            // the cycle the track shows: after a missed day / a finished cycle the next victory starts a new one
            int shownCycle = completed == 0 && d.cycleDay > 0 && !todayDone ? d.cycleId + 1 : d.cycleId;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s == null) continue;
                int day = i + 1;
                bool inCycle = day <= n;
                s.gameObject.SetActive(inCycle);
                if (!inCycle) continue;
                s.Setup(day, config.Day(day), day == n);
                string tx = DailyStreakRules.TransactionId(shownCycle, day);
                StreakSlotState state;
                if (day <= completed)
                    state = !s.IsMilestone ? StreakSlotState.Completed
                          : DailyStreakRules.IsPending(d, tx) ? StreakSlotState.Claimable
                          : DailyStreakRules.IsClaimed(d, tx) ? StreakSlotState.Claimed : StreakSlotState.Completed;
                else state = day == todaySlot && !todayDone ? StreakSlotState.Current : StreakSlotState.Locked;
                s.SetState(state, day == todaySlot);
            }
            float Frac(int c) => n <= 1 ? 1f : Mathf.Clamp01((c - 1) / (float)(n - 1));
            if (trackFill == null) return;
            trackFill.DOKill();
            if (animateIncrease && completed >= 1)
            {
                trackFill.fillAmount = Frac(completed - 1);
                trackFill.DOFillAmount(Frac(completed), config.trackFill).SetEase(Ease.OutCubic).SetDelay(0.35f).SetUpdate(true).SetLink(gameObject);
                var lit = slots[Mathf.Clamp(completed - 1, 0, slots.Length - 1)];
                if (lit != null)
                {
                    lit.PlayLight(0.35f + config.trackFill * 0.8f);
                    DOVirtual.DelayedCall(0.35f + config.trackFill * 0.8f, () => Play(config.nodeLight)).SetUpdate(true).SetLink(gameObject);
                }
            }
            else trackFill.fillAmount = completed <= 0 ? 0f : Frac(completed);
        }

        private void UpdateChest(PlayerProgressData p, bool animate)
        {
            if (diorama == null) return;
            var d = p.streak;
            // a chest to claim (or one being shown again) stays hidden: it comes out of the cauldron on "Claim Reward"
            if (View == StreakViewState.RewardClaimed || d.pending.Count > 0) { diorama.HideChest(); return; }
            if (View == StreakViewState.CycleCompleted)
            {
                var last = config.Day(config.daysPerCycle);
                if (last != null && last.chestSprite != null) { diorama.ShowChest(last.chestSprite, last.chestTint * new Color(1f, 1f, 1f, 0.95f), animate, config.chestAppear, ChestScale(last.chest)); return; }
            }
            diorama.HideChest();
        }

        private static float ChestScale(StreakChestTier t) => t == StreakChestTier.Legendary ? 1.25f : 1f;

        private void UpdateNextReward(PlayerProgressData p, DateTime now)
        {
            if (nextReward == null) return;
            var d = p.streak;
            StreakDayDefinition def = null;
            if (d.pending.Count > 0)
            {
                def = config.Day(d.pending[0].cycleDay);
                if (nextRewardLabel != null) nextRewardLabel.text = Loc.T("streak_reward_ready");
                nextReward.text = def == null ? "" : Loc.T(def.nameKey) + " · " + Loc.T("streak_day", d.pending[0].cycleDay);
            }
            else
            {
                int done = DailyStreakRules.TodayDone(p, config, now) ? d.cycleDay : DailyStreakRules.TrackCompleted(p, config, now);
                int day = config.NextMilestoneDay(done);
                def = config.Day(day);
                if (nextRewardLabel != null) nextRewardLabel.text = Loc.T("streak_next_reward");
                nextReward.text = def == null ? "" : Loc.T(def.nameKey) + " · " + Loc.T("streak_day", day);
            }
            if (nextIcon != null)
            {
                nextIcon.gameObject.SetActive(def != null && def.chestSprite != null);
                if (def != null) { nextIcon.sprite = def.chestSprite; nextIcon.color = def.chestTint; }
            }
            CenterNextRow();
        }

        /// <summary>
        /// The "Next Reward" row (chest icon + two left-aligned lines) is centred as one group under the track, whatever the
        /// text length (day / chest name / language): icon, a small gap, then the text block as wide as its longer line.
        /// </summary>
        private void CenterNextRow()
        {
            if (nextReward == null) return;
            const float gap = 20f;
            var textRt = nextReward.rectTransform;
            float maxW = textRt.rect.width;
            float textW = Mathf.Min(maxW, Mathf.Max(nextReward.GetPreferredValues(nextReward.text).x,
                nextRewardLabel != null ? nextRewardLabel.GetPreferredValues(nextRewardLabel.text).x : 0f));
            bool icon = nextIcon != null && nextIcon.gameObject.activeSelf;
            float iconW = icon ? nextIcon.rectTransform.rect.width : 0f;
            float left = -(iconW + (icon ? gap : 0f) + textW) * 0.5f;
            if (icon) { var ip = nextIcon.rectTransform.anchoredPosition; ip.x = left + iconW * 0.5f; nextIcon.rectTransform.anchoredPosition = ip; }
            float textLeft = left + iconW + (icon ? gap : 0f);
            foreach (var t in new[] { nextRewardLabel, nextReward })
            {
                if (t == null) continue;
                t.alignment = TextAlignmentOptions.MidlineLeft;
                var rt = t.rectTransform;
                var p = rt.anchoredPosition;
                p.x = textLeft + rt.rect.width * rt.pivot.x; // the rect's left edge sits at textLeft
                rt.anchoredPosition = p;
            }
            CenterNextRowVertically();
        }

        private readonly Vector3[] _corners = new Vector3[4];

        /// <summary>
        /// Vertically: the Next Reward row (plus the countdown line when it shows) sits in the middle of the free space
        /// between the day track and the action button, measured from their real rects.
        /// </summary>
        private void CenterNextRowVertically()
        {
            var content = nextReward.rectTransform.parent as RectTransform;
            var track = content != null ? content.Find("Track") as RectTransform : null;
            var action = content != null && content.parent != null ? content.parent.Find("ActionButton") as RectTransform : null;
            if (track == null || action == null) return;
            track.GetWorldCorners(_corners);
            float top = content.InverseTransformPoint(_corners[0]).y;    // bottom edge of the track (day labels included)
            action.GetWorldCorners(_corners);
            float bottom = content.InverseTransformPoint(_corners[1]).y; // top edge of the button
            const float lineGap = 2f, timerGap = 18f;
            float labelH = nextRewardLabel != null ? nextRewardLabel.rectTransform.rect.height : 0f;
            float nameH = nextReward.rectTransform.rect.height;
            float rowH = Mathf.Max(labelH + lineGap + nameH, nextIcon != null && nextIcon.gameObject.activeSelf ? nextIcon.rectTransform.rect.height : 0f);
            bool timer = countdown != null && countdown.gameObject.activeSelf;
            float timerH = timer ? countdown.rectTransform.rect.height : 0f;
            float total = rowH + (timer ? timerGap + timerH : 0f);
            float blockTop = (top + bottom) * 0.5f + total * 0.5f;
            float textTop = blockTop - (rowH - (labelH + lineGap + nameH)) * 0.5f;
            Place(nextRewardLabel, content, textTop - labelH * 0.5f);
            Place(nextReward, content, textTop - labelH - lineGap - nameH * 0.5f);
            if (nextIcon != null) PlaceY(nextIcon.rectTransform, content, blockTop - rowH * 0.5f);
            if (timer) Place(countdown, content, blockTop - rowH - timerGap - timerH * 0.5f);
        }

        private static void Place(TextMeshProUGUI t, RectTransform content, float centerY) { if (t != null) PlaceY(t.rectTransform, content, centerY); }

        /// <summary>Moves a child so its rect centre lands at <paramref name="centerY"/> (content-local), keeping x.</summary>
        private static void PlaceY(RectTransform rt, RectTransform content, float centerY)
        {
            float current = content.InverseTransformPoint(rt.TransformPoint(rt.rect.center)).y;
            var p = rt.anchoredPosition; p.y += centerY - current; rt.anchoredPosition = p;
        }

        // ================================================================== counter / speech
        private void SetCounter(int v) { if (counter != null) counter.text = v.ToString(); }

        private void CountUp(int from, int to)
        {
            SetCounter(from);
            if (counterRoot == null || counter == null) { SetCounter(to); return; }
            var s = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            s.AppendInterval(0.3f);
            s.AppendCallback(() => { SetCounter(to); Play(config.streakUp); Haptics.Play(Haptics.Strength.Light); });
            s.Append(counterRoot.DOPunchScale(Vector3.one * 0.35f, config.counterPunch, 6, 0.6f));
            s.InsertCallback(0.3f, () => Spawn(sparkleFx, counterRoot.position, new Color(1f, 0.85f, 0.45f)));
            _flights.Add(s);
        }

        private void SetSpeech(string key, bool animate)
        {
            if (speech == null) return;
            speech.text = Loc.T(key);
            if (!animate || speechBubble == null) return;
            speechBubble.DOKill(true);
            speechBubble.localScale = Vector3.one * 0.85f;
            speechBubble.DOScale(1f, 0.28f).SetEase(Ease.OutBack, 2f).SetUpdate(true).SetLink(gameObject);
        }

        // ================================================================== action / claim
        private void OnAction()
        {
            ClaimRequests++;
            switch (Phase)
            {
                case StreakPopupPhase.Committing: return;                       // the claim is being saved: extra taps do nothing
                case StreakPopupPhase.Claiming:
                    if (Time.unscaledTime - _claimStarted > 0.35f) SkipClaim();   // a deliberate tap skips the presentation
                    return;
                case StreakPopupPhase.Revealed:
                    DailyStreakService.AcknowledgeReveal();
                    if (PlayerProgressService.Load().streak.pending.Count > 0) { Refresh(animate: true); return; } // next chest
                    Close();
                    return;
            }
            if (View == StreakViewState.RewardAvailable) { DoClaim(); return; }
            Close();
        }

        private void DoClaim()
        {
            SetPhase(StreakPopupPhase.Committing);
            if (actionButton != null) actionButton.interactable = false;
            Haptics.Play(Haptics.Strength.Light);
            if (coinHud != null) coinHud.Defer(); // before the save: its balance event must not count the bar up yet (coins fly later)
            var r = DailyStreakService.Claim(null, config.randomBoosters);
            LastClaim = r;
            if (actionButton != null) actionButton.interactable = true;
            if (!r.Ok)
            {
                if (coinHud != null) coinHud.SyncNow();
                if (r.Status == StreakClaimStatus.SaveFailed) { SetMessage(Loc.T("streak_retry")); SetPhase(StreakPopupPhase.Showing); return; } // nothing granted
                Refresh(animate: false);
                return;
            }
            if (coinHud != null) { if (r.Reward.reward.Amount(RewardKind.Coins) > 0) _deferredHud = true; else coinHud.SyncNow(); }
            PlayClaim(r.Reward);
        }

        private void PlayClaim(StreakPendingReward reward)
        {
            KillAll();
            _claiming = reward;
            _claimStarted = Time.unscaledTime;
            SetPhase(StreakPopupPhase.Claiming);
            View = StreakViewState.RewardClaimed;
            var def = config.Day(reward.cycleDay);
            bool legendary = reward.chest == StreakChestTier.Legendary;
            float scale = ChestScale(reward.chest);
            Sprite closed = def != null ? def.chestSprite : null, open = def != null && def.chestOpenSprite != null ? def.chestOpenSprite : closed;
            Color tint = def != null ? def.chestTint : Color.white;
            // 1. the Wizard Cat brews: a spell into the cauldron (presentation only)
            float brew = 1.1f;
            if (diorama != null)
            {
                diorama.SetMood(StreakCatMood.Excited);
                if (diorama.WizardCat != null) diorama.WizardCat.Play(PotionPals.WizardCat.CatAction.MagicCasting, 0.15f);
                else brew = Mathf.Max(0.6f, diorama.CastSpell());
                diorama.Flare();
            }
            SetSpeech("streak_dialog_ready", true);
            EnsureReveal();
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            float t = brew;
            // 2. the chest flies out of the cauldron to the centre of the screen while the screen dims
            const float fly = 0.65f;
            _seq.InsertCallback(t, () =>
            {
                Play(config.chestAppearSfx);
                ShowReveal(closed, tint, scale);
                var from = CauldronPoint();
                var target = _revealChest.rectTransform.position;
                var chestRt = _revealChest.rectTransform;
                chestRt.position = from; chestRt.localScale = Vector3.one * 0.2f;
                float dist = Vector3.Distance(from, target);
                var c1 = from + new Vector3(dist * 0.25f, dist * 0.55f, 0f);
                var c2 = target + new Vector3(dist * 0.15f, dist * 0.35f, 0f);
                _flights.Add(Bezier.WorldPath(chestRt, from, c1, c2, target, fly).SetEase(Ease.OutCubic).SetUpdate(true));
                _flights.Add(chestRt.DOScale(scale, fly).SetEase(Ease.OutBack, 1.4f).SetUpdate(true));
                _flights.Add(_revealDim.DOFade(0.82f, 0.4f).From(0f).SetUpdate(true));
                if (_panelGroup != null) _flights.Add(_panelGroup.DOFade(0f, 0.3f).SetUpdate(true)); // only the chest on the dimmed screen
                Spawn(sparkleFx, from, new Color(0.7f, 1f, 0.55f));
            });
            t += fly;
            // 3. shake (harder and harder), then the chest bursts open: squash, pop, flash + fireworks, and it vanishes
            _seq.InsertCallback(t, () =>
            {
                Play(config.chestShakeSfx);
                var rt = _revealChest.rectTransform;
                rt.DOShakeRotation(config.chestShake, new Vector3(0f, 0f, 16f), 18, 0f).SetUpdate(true).SetLink(gameObject);
                rt.DOScale(scale * 1.08f, config.chestShake).SetEase(Ease.InQuad).SetUpdate(true).SetLink(gameObject);
            });
            t += config.chestShake;
            const float squash = 0.14f, pop = 0.32f;
            _seq.InsertCallback(t, () =>
            {
                var rt = _revealChest.rectTransform;
                rt.DOKill(); rt.localRotation = Quaternion.identity;
                rt.DOScale(new Vector3(scale * 1.22f, scale * 0.82f, 1f), squash).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject); // gathers…
            });
            t += squash;
            _seq.InsertCallback(t, () =>
            {
                Play(config.chestOpenSfx);
                Haptics.Play(Haptics.Strength.Medium);
                var rt = _revealChest.rectTransform;
                if (open != null) _revealChest.sprite = open;
                rt.DOScale(scale * 1.45f, pop).SetEase(Ease.OutBack, 2f).SetUpdate(true).SetLink(gameObject);             // …and bursts open
                rt.DOAnchorPosY(rt.anchoredPosition.y + 40f, pop).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
                _revealChest.DOFade(0f, pop * 0.9f).SetDelay(pop * 0.55f).SetUpdate(true).SetLink(gameObject);           // the chest vanishes
                Fireworks(rt.position, legendary);
                if (legendary) Celebrate(light: false);
            });
            t += pop + 0.12f;
            // 4. the rewards alone (icon + amount) in the middle of the screen, and a small "Tap to continue"
            _seq.InsertCallback(t, () =>
            {
                _revealChest.gameObject.SetActive(false);
                _revealPanel.gameObject.SetActive(true);
                _revealPanel.localScale = Vector3.one;
                ShowRewardRow(true);
                ShowRewards(reward.reward, animate: true);
                MarkClaimedSlot(reward);
                if (_tapHint != null)
                {
                    _tapHint.text = Loc.T("tap_to_continue");
                    _tapHint.alpha = 0f;
                    _tapHint.DOFade(1f, 0.3f).SetDelay(0.45f).SetUpdate(true).SetLink(gameObject)
                        .OnComplete(() => { if (_tapHint != null) _tapHint.DOFade(0.45f, 0.8f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject); });
                }
                _awaitingCollect = true;
            });
            // a second volley of fireworks while the rewards land
            _seq.InsertCallback(t + 0.35f, () => Fireworks(_revealPanel.position, legendary, second: true));
        }

        /// <summary>Fireworks around a point: a central burst, colourful bursts around it (pooled VFX) and confetti fired from both screen sides.</summary>
        private void Fireworks(Vector3 at, bool legendary, bool second = false)
        {
            var space = _revealPanel != null ? (RectTransform)_revealPanel.parent : (RectTransform)transform;
            float unit = space.lossyScale.x;
            var colours = new[] { new Color(1f, 0.82f, 0.35f), new Color(0.85f, 0.55f, 1f), new Color(0.45f, 0.9f, 1f), new Color(1f, 0.5f, 0.65f), new Color(0.55f, 1f, 0.6f) };
            if (!second)
            {
                Spawn(burstFx, at, legendary ? colours[0] : colours[1]);
                Play(config.legendary);
            }
            ConfettiCannons.Fire(this, confettiFx, second ? 0.55f : 1f); // side cannons, not a rain from the top
            var offsets = second
                ? new[] { new Vector2(-300f, 260f), new Vector2(310f, 300f), new Vector2(0f, 420f) }
                : new[] { new Vector2(-260f, 120f), new Vector2(270f, 160f), new Vector2(-180f, 380f), new Vector2(200f, 420f) };
            for (int i = 0; i < offsets.Length; i++)
            {
                var p = at + (Vector3)(offsets[i] * unit);
                var c = colours[(i + (second ? 2 : 0)) % colours.Length];
                bool spark = i % 2 == 1;
                var tw = DOVirtual.DelayedCall(0.08f + i * 0.14f, () => Spawn(spark ? sparkleFx : burstFx, p, c)).SetUpdate(true).SetLink(gameObject);
                _flights.Add(tw);
            }
        }

        /// <summary>
        /// "Tap to continue": back to the main menu — the popup closes (no panel again) while the coins fly from the middle of the
        /// screen to the Home coin bar and boosters to the Home LEVEL button.
        /// </summary>
        private void OnCollect()
        {
            if (!_awaitingCollect || _claiming == null) return;
            _awaitingCollect = false;
            var reward = _claiming;
            Play(config.coinCollect);
            if (_tapHint != null) { _tapHint.DOKill(); _tapHint.alpha = 0f; }
            DailyStreakService.AcknowledgeReveal();   // seen: never replayed
            if (_afterVictory)
            {
                // over the gameplay screen: the Home bar is not on screen, so no flight — the saved balance just shows
                if (coinHud != null) coinHud.SyncNow();
                _deferredHud = false;
                if (_revealPanel != null) _revealPanel.gameObject.SetActive(false);
                _claiming = null;
                Close();
                return;
            }
            if (coinHud != null) { coinHud.SetRaised(false, null); coinHud.SetHidden(false); } // the Home coin bar comes back for the landing coins
            RaiseFlights(flyCoins); RaiseFlights(flyBoosters);
            int before = _flights.Count;
            Fly(reward.reward);                       // flights start from the rewards where they are now (the middle)
            for (int i = before; i < _flights.Count; i++) _rewardFlights.Add(_flights[i]);
            _flights.RemoveRange(before, _flights.Count - before);
            _rewardFlights.Add(DOVirtual.DelayedCall(config.flight + 0.6f, () => { }).SetUpdate(true)); // keeps the HUD deferral until the last landing
            _revealPanel.gameObject.SetActive(false); // the flying coins replace the rewards in the middle
            _claiming = null;
            Close();                                  // back to the main menu (the reveal fades with the popup)
        }

        // ------------------------------------------------------------------ reveal overlay (built once at runtime from the popup's own art)
        private RectTransform _reveal, _revealPanel, _rowHome;
        private Image _revealDim, _revealChest;
        private Button _collect;
        private TextMeshProUGUI _tapHint;
        private CanvasGroup _panelGroup;
        private Image _rowPlate;
        private bool _awaitingCollect;
        private int _rowIndex;
        private Vector2 _rowAnchorMin, _rowAnchorMax, _rowPivot, _rowPos, _rowSize;
        private Vector3 _rowScale;

        private void EnsureReveal()
        {
            if (_reveal != null) return;
            var root = (RectTransform)popup.transform;
            _reveal = NewRect("ChestReveal", root);
            _reveal.anchorMin = Vector2.zero; _reveal.anchorMax = Vector2.one; _reveal.offsetMin = new Vector2(-300f, -500f); _reveal.offsetMax = new Vector2(300f, 500f);
            _revealDim = _reveal.gameObject.AddComponent<Image>();
            _revealDim.color = new Color(0.03f, 0.01f, 0.07f, 0f); _revealDim.raycastTarget = true; // blocks the popup while open
            var centre = NewRect("Centre", _reveal); // the visible screen centre (the overlay is oversized for notches)
            centre.anchorMin = centre.anchorMax = new Vector2(0.5f, 0.5f); centre.sizeDelta = Vector2.zero;
            _revealChest = NewRect("Chest", centre).gameObject.AddComponent<Image>();
            _revealChest.raycastTarget = false; _revealChest.preserveAspect = true;
            _revealChest.rectTransform.anchoredPosition = new Vector2(0f, 60f); _revealChest.rectTransform.sizeDelta = new Vector2(380f, 380f); // the middle
            _revealPanel = NewRect("Rewards", centre);   // the rewards alone: no panel, no title, no button
            _revealPanel.anchoredPosition = new Vector2(0f, 40f); _revealPanel.sizeDelta = new Vector2(860f, 320f); // where the chest opened
            // tap anywhere to continue (the dim covers the whole screen)
            _collect = _reveal.gameObject.AddComponent<Button>();
            _collect.targetGraphic = _revealDim; _collect.transition = Selectable.Transition.None;
            _collect.navigation = new Navigation { mode = Navigation.Mode.None };
            _collect.onClick.AddListener(OnCollect);
            var hintSrc = longest != null ? longest : counterCaption;
            if (hintSrc != null)
            {
                _tapHint = Instantiate(hintSrc, centre); StripDrivers(_tapHint.gameObject);
                _tapHint.name = "TapToContinue";
                var hr = _tapHint.rectTransform;
                hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0.5f); hr.pivot = new Vector2(0.5f, 0.5f);
                hr.anchoredPosition = new Vector2(0f, -200f); hr.sizeDelta = new Vector2(700f, 60f); hr.localScale = Vector3.one;
                _tapHint.alignment = TextAlignmentOptions.Center; _tapHint.raycastTarget = false;
                _tapHint.text = Loc.T("tap_to_continue");
            }
            // the popup panel fades away while the chest is revealed
            var panel = popup.transform.Find("Panel");
            if (panel != null) { _panelGroup = panel.GetComponent<CanvasGroup>(); if (_panelGroup == null) _panelGroup = panel.gameObject.AddComponent<CanvasGroup>(); }
            _reveal.gameObject.SetActive(false);
        }

        private void ShowReveal(Sprite chest, Color tint, float scale)
        {
            EnsureReveal();
            _reveal.SetAsLastSibling();
            _reveal.gameObject.SetActive(true);
            _revealDim.color = new Color(_revealDim.color.r, _revealDim.color.g, _revealDim.color.b, 0f);
            _revealChest.sprite = chest; _revealChest.color = tint;
            _revealChest.rectTransform.localRotation = Quaternion.identity;
            _revealChest.rectTransform.anchoredPosition = new Vector2(0f, 60f);
            _revealChest.rectTransform.localScale = Vector3.one * scale;
            _revealChest.gameObject.SetActive(true);
            _revealPanel.gameObject.SetActive(false);
            if (_tapHint != null) { _tapHint.DOKill(); _tapHint.alpha = 0f; }
            // the reward cards move into the panel for the reveal (put back afterwards)
            if (rewardRow != null && _rowHome == null)
            {
                var rr = (RectTransform)rewardRow.transform;
                _rowHome = (RectTransform)rr.parent; _rowIndex = rr.GetSiblingIndex();
                _rowAnchorMin = rr.anchorMin; _rowAnchorMax = rr.anchorMax; _rowPivot = rr.pivot; _rowPos = rr.anchoredPosition; _rowSize = rr.sizeDelta; _rowScale = rr.localScale;
                rr.SetParent(_revealPanel, false);
                rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0.5f); rr.pivot = new Vector2(0.5f, 0.5f);
                rr.anchoredPosition = Vector2.zero; rr.localScale = Vector3.one * 1.3f;
                // only the icons and amounts: the row's backing plate is hidden during the reveal
                var plate = rr.Find("Plate");
                _rowPlate = plate != null ? plate.GetComponent<Image>() : null;
                if (_rowPlate != null) _rowPlate.enabled = false;
            }
        }

        /// <summary>Hides the overlay and puts the reward cards back in the popup (instant).</summary>
        private void HideReveal(bool restorePanel = true)
        {
            _awaitingCollect = false;
            if (_rowPlate != null) { _rowPlate.enabled = true; _rowPlate = null; }
            if (restorePanel && _panelGroup != null) { _panelGroup.DOKill(); _panelGroup.alpha = 1f; }
            if (_tapHint != null) { _tapHint.DOKill(); _tapHint.alpha = 0f; }
            if (rewardRow != null && _rowHome != null)
            {
                var rr = (RectTransform)rewardRow.transform;
                rr.SetParent(_rowHome, false); rr.SetSiblingIndex(_rowIndex);
                rr.anchorMin = _rowAnchorMin; rr.anchorMax = _rowAnchorMax; rr.pivot = _rowPivot; rr.anchoredPosition = _rowPos; rr.sizeDelta = _rowSize; rr.localScale = _rowScale;
                _rowHome = null;
            }
            if (_reveal == null) return;
            _revealPanel.DOKill(); _revealChest.DOKill(); _revealChest.rectTransform.DOKill(); _revealDim.DOKill();
            _revealChest.color = new Color(_revealChest.color.r, _revealChest.color.g, _revealChest.color.b, 1f);
            _reveal.gameObject.SetActive(false);
        }

        /// <summary>Where the chest comes from: the potion in the Wizard Cat's cauldron (or the diorama's chest anchor).</summary>
        private Vector3 CauldronPoint()
        {
            var cat = diorama != null ? diorama.WizardCat : null;
            if (cat != null && cat.Rig != null && cat.Rig.liquid != null) return cat.Rig.liquid.rectTransform.position;
            return diorama != null && diorama.ChestRect != null ? diorama.ChestRect.position : _revealChest.rectTransform.position;
        }

        private void RaiseFlights(Image[] imgs)
        {
            foreach (var i in imgs)
            {
                if (i == null) continue;
                var layer = i.transform.parent;           // the fly layer (beside the popup since Awake): above every popup
                if (layer != null && layer != popup.transform) layer.SetAsLastSibling();
            }
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            return rt;
        }

        private static void Stretch(RectTransform rt, float l = 0f, float b = 0f, float r = 0f, float t = 0f)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t); rt.localScale = Vector3.one; rt.localRotation = Quaternion.identity;
        }

        /// <summary>Copies of the popup's own art / button: without the localisation driver (their text is set here).</summary>
        private static void StripDrivers(GameObject go)
        {
            foreach (var lt in go.GetComponentsInChildren<LocalizedText>(true)) Destroy(lt);
        }

        /// <summary>Skip: jump to the final committed state (no second grant, HUD synced to the saved balance).</summary>
        public void SkipClaim()
        {
            if (Phase != StreakPopupPhase.Claiming || _claiming == null) return;
            var reward = _claiming;
            KillAll();                               // also hides the reveal overlay (no chest beside the cat)
            ShowRewardRow(true);
            ShowRewards(reward.reward, animate: false);
            MarkClaimedSlot(reward);
            SetSpeech("streak_dialog_ready", false);
            FinishClaim();
        }

        private void FinishClaim()
        {
            if (_deferredHud && coinHud != null) { coinHud.SyncNow(); _deferredHud = false; }
            bool more = PlayerProgressService.Load().streak.pending.Count > 0;
            SetAction(more ? "streak_claim_next" : "streak_continue");
            SetPhase(StreakPopupPhase.Revealed);
        }

        private void MarkClaimedSlot(StreakPendingReward reward)
        {
            foreach (var s in slots)
                if (s != null && s.gameObject.activeSelf && s.Day == reward.cycleDay && s.State == StreakSlotState.Claimable)
                {
                    s.SetState(StreakSlotState.Claimed, s.Today);
                    s.PopCheck(0.05f);
                }
        }

        private void Celebrate(bool light)
        {
            if (!light) { Play(config.legendary); Haptics.Play(Haptics.Strength.Medium); }
            if (diorama != null) { diorama.Celebrate(); ConfettiCannons.Fire(this, confettiFx, 0.8f); }
            for (int i = 0; i < slots.Length; i++) if (slots[i] != null && slots[i].gameObject.activeSelf) slots[i].Celebrate(0.1f + i * 0.06f);
        }

        // ================================================================== reward cards + flights
        private void ShowRewardRow(bool on)
        {
            if (rewardRow == null) return;
            rewardRow.gameObject.SetActive(on);
            rewardRow.alpha = on ? 1f : 0f;
        }

        private void ShowRewards(RewardBundle reward, bool animate)
        {
            int n = reward?.items?.Count ?? 0;
            for (int i = 0; i < cards.Length; i++)
            {
                bool on = i < n;
                cards[i].gameObject.SetActive(on);
                if (!on) continue;
                var it = reward.items[i];
                cards[i].Set(IconFor(it.kind), it.amount, GlowFor(it.kind));
                var rt = cards[i].Rect;
                rt.DOKill();
                rt.localScale = animate ? Vector3.zero : Vector3.one;
                if (animate) rt.DOScale(1f, config.rewardPop).SetEase(Ease.OutBack, 2.2f).SetDelay(i * 0.09f).SetUpdate(true).SetLink(gameObject);
            }
            if (animate && n > 0 && reward.items.Exists(i => i.kind != RewardKind.Coins))
                DOVirtual.DelayedCall(0.2f, () => Play(config.boosterCollect)).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>Coins fly to the HUD, boosters to the booster inventory entry — only what the committed reward contains.</summary>
        private void Fly(RewardBundle reward)
        {
            int coins = reward.Amount(RewardKind.Coins);
            int coinCard = reward.items.FindIndex(i => i.kind == RewardKind.Coins);
            if (coins > 0 && coinCard >= 0 && coinCard < cards.Length && coinHud != null && coinHud.isActiveAndEnabled && flyCoins.Length > 0)
            {
                int n = Mathf.Clamp(config.flyingCoins, 1, flyCoins.Length);
                for (int i = 0; i < n; i++)
                {
                    bool first = i == 0, final = i == n - 1;
                    Launch(flyCoins[i], coinIcon, cards[coinCard].Icon.rectTransform, coinHud.Icon.position, i * 0.045f, () =>
                    {
                        if (first && coinHud != null) { coinHud.Release(config.flight * 0.9f); _deferredHud = false; }
                        if (coinHud != null) coinHud.Punch();
                        if (first || final) Play(config.coinCollect);
                    });
                }
            }
            else if (_deferredHud && coinHud != null) { coinHud.Release(0.3f); _deferredHud = false; }

            int b = 0;
            for (int c = 0; c < reward.items.Count && c < cards.Length; c++)
            {
                var it = reward.items[c];
                if (it.kind == RewardKind.Coins || boosterTarget == null || b >= flyBoosters.Length) continue;
                var target = boosterTarget;
                Launch(flyBoosters[b], IconFor(it.kind), cards[c].Icon.rectTransform, target.position, 0.12f + b * 0.12f, () =>
                {
                    Play(config.boosterCollect);
                    target.DOKill(true);
                    target.DOPunchScale(Vector3.one * 0.18f, 0.35f, 5, 0.6f).SetUpdate(true).SetLink(gameObject);
                });
                b++;
            }
        }

        private void Launch(Image img, Sprite sprite, RectTransform from, Vector3 target, float delay, Action arrived)
        {
            if (img == null) return;
            FlightsStarted++;
            var tr = img.rectTransform;
            img.sprite = sprite;
            img.gameObject.SetActive(true);
            var rng = new System.Random(FlightsStarted * 7919 + Environment.TickCount);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            float spread = from.rect.width * from.lossyScale.x * 0.35f;
            var p0 = from.position + new Vector3(R(-spread, spread), R(-spread, spread) * 0.6f, 0f);
            tr.position = p0;
            tr.localScale = Vector3.zero;
            float dur = config.flight * R(0.85f, 1.1f);
            var dist = Vector3.Distance(p0, target);
            var c1 = p0 + new Vector3(R(-0.35f, 0.35f) * dist, dist * 0.35f, 0f);
            var c2 = target + new Vector3(R(-0.2f, 0.2f) * dist, -dist * 0.15f, 0f);
            var s = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .AppendInterval(delay)
                .Append(tr.DOScale(1f, 0.12f).SetEase(Ease.OutBack))
                .Append(Bezier.WorldPath(tr, p0, c1, c2, target, dur).SetEase(Ease.InCubic))
                .Join(tr.DOScale(0.6f, dur).SetEase(Ease.InQuad))
                .OnComplete(() => { img.gameObject.SetActive(false); arrived?.Invoke(); });
            _flights.Add(s);
        }

        private Sprite IconFor(RewardKind k) => k switch { RewardKind.Undo => undoIcon, RewardKind.Shuffle => shuffleIcon, RewardKind.MagicMatch => magicIcon, _ => coinIcon };

        private static Color GlowFor(RewardKind k) => k switch
        {
            RewardKind.Undo => new Color(0.55f, 0.9f, 1f, 0.55f), RewardKind.Shuffle => new Color(0.75f, 0.55f, 1f, 0.55f),
            RewardKind.MagicMatch => new Color(1f, 0.6f, 0.9f, 0.55f), _ => new Color(1f, 0.82f, 0.4f, 0.6f),
        };

        // ================================================================== tooltip
        private void OnSlotTapped(DailyStreakDaySlot slot)
        {
            if (tooltip == null || !slot.IsMilestone || Phase == StreakPopupPhase.Committing) return;
            if (tooltip.IsShown && tooltip.Day == slot.Day) { tooltip.Hide(); return; }
            Play(config.tooltip);
            tooltip.Show(slot.Day, config.Day(slot.Day), slot.ChestRect, coinIcon, undoIcon, shuffleIcon, magicIcon);
        }

        // ================================================================== countdown / language
        private void Update()
        {
            if (popup == null || !popup.IsOpen || config == null) return;
            UpdateCountdown();
        }

        private void UpdateCountdown()
        {
            if (countdown == null) return;
            var now = DailyStreakService.Now;
            long sec = now.Ticks / TimeSpan.TicksPerSecond;
            if (sec == _shownSecond) return; // the text only changes when the visible second does
            _shownSecond = sec;
            var p = PlayerProgressService.Load();
            bool done = DailyStreakRules.TodayDone(p, config, now);
            if (done != _shownTodayDone && Phase == StreakPopupPhase.Showing) { Refresh(animate: false); return; } // midnight passed while open
            if (countdown.gameObject.activeSelf != done) { countdown.gameObject.SetActive(done); CenterNextRow(); }
            if (done) countdown.text = Loc.T("streak_next_day_in") + " " + DailyRewardRules.FormatCountdown(DailyStreakRules.TimeUntilReset(now, config));
        }

        private void OnLanguage()
        {
            if (!IsOpen) return;
            foreach (var s in slots) if (s != null) s.RefreshLabel();
            if (Phase == StreakPopupPhase.Showing) Refresh(animate: false);
        }

        // ================================================================== helpers
        private void SetAction(string key)
        {
            if (actionLabel != null) actionLabel.text = Loc.T(key);
            if (actionButton == null) return;
            actionButton.interactable = true;
            var rt = (RectTransform)actionButton.transform;
            rt.DOKill();
            rt.localScale = Vector3.one;
        }

        private void SetMessage(string text)
        {
            if (message == null) return;
            message.gameObject.SetActive(!string.IsNullOrEmpty(text));
            message.text = text ?? "";
        }

        private void Play(Sfx sfx) { if (audioManager != null) audioManager.Play(sfx); }
        private void Spawn(VfxEffect fx, Vector3 at, Color c) { if (pool != null && fx != null) pool.Spawn(fx, at, c); }

        private void KillAll()
        {
            _seq?.Kill();
            _seq = null;
            foreach (var f in _flights) f?.Kill();
            _flights.Clear();
            if (!RewardFlying)
            {
                foreach (var c in flyCoins) if (c != null) c.gameObject.SetActive(false);
                foreach (var c in flyBoosters) if (c != null) c.gameObject.SetActive(false);
            }
            foreach (var c in cards) if (c != null) c.Rect.DOKill();
            if (counterRoot != null) { counterRoot.DOKill(); counterRoot.localScale = Vector3.one; }
            if (trackFill != null) trackFill.DOKill();
            if (speechBubble != null) { speechBubble.DOKill(); speechBubble.localScale = Vector3.one; }
            if (diorama != null) diorama.StopAll();
            HideReveal();
        }
    }
}

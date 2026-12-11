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
    public enum DailyRewardPanelState { Locked, Available, Selecting, Committing, Opening, RewardRevealed, Claimed, GrandRewardRevealed, Error }

    /// <summary>
    /// Daily Magic Rewards popup (one prefab-like object, one small state machine):
    /// Available (three mystery gifts) → Committing (input locked, claim saved) → Opening (selected gift opens) →
    /// RewardRevealed / GrandRewardRevealed (real committed reward; two buttons: Collect and Collect x2 — the x2 is an ad, raised as
    /// <see cref="DoubleRequested"/>) → Collect closes the panel, the rewards pop at the screen centre (icon + amount), then coins
    /// fly to the Home coin bar and boosters into the Home LEVEL button → Claimed (countdown).
    /// Every reward shown comes from the committed transaction; animations never grant anything.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyRewardPanel : MonoBehaviour
    {
        [Header("Wiring")]
        [SerializeField] private DailyRewardConfig config;
        [SerializeField] private UIPopup popup;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private VfxPool pool;
        [SerializeField] private VfxEffect burstFx;
        [SerializeField] private VfxEffect sparkleFx;
        [SerializeField] private VfxEffect confettiFx;
        [SerializeField] private CoinHudView coinHud;
        [Tooltip("The panel belongs to Home: it closes itself if the game leaves Home (e.g. a level starts).")]
        [SerializeField] private GameFlowController flow;

        [Header("Header")]
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private RectTransform cat;

        [Header("Track")]
        [SerializeField] private DailyRewardDayView[] days = new DailyRewardDayView[0];

        [Header("Gifts")]
        [SerializeField] private CanvasGroup giftArea;
        [SerializeField] private TextMeshProUGUI instruction;
        [SerializeField] private TextMeshProUGUI subtext;
        [SerializeField] private DailyGiftButtonView[] gifts = new DailyGiftButtonView[0];
        [SerializeField] private RectTransform openPoint;

        [Header("Reveal")]
        [SerializeField] private CanvasGroup revealArea;
        [SerializeField] private TextMeshProUGUI revealTitle;
        [SerializeField] private TextMeshProUGUI revealSub;
        [SerializeField] private RectTransform cardRow;
        [SerializeField] private DailyRewardCardView[] cards = new DailyRewardCardView[0];

        [Header("Claimed")]
        [SerializeField] private CanvasGroup claimedArea;
        [SerializeField] private TextMeshProUGUI claimedLabel;
        [SerializeField] private TextMeshProUGUI countdown;
        [SerializeField] private TextMeshProUGUI tomorrowLabel;

        [Header("Footer")]
        [SerializeField] private TextMeshProUGUI message;
        [SerializeField] private Button continueButton;

        [Header("Sprites")]
        [SerializeField] private Sprite giftBody;
        [SerializeField] private Sprite giftLid;
        [SerializeField] private Sprite chestClosed;
        [SerializeField] private Sprite chestOpen;
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite undoIcon;
        [SerializeField] private Sprite shuffleIcon;
        [SerializeField] private Sprite magicIcon;

        [Header("Collect")]
        [Tooltip("Where won boosters fly (the Home LEVEL button). Found on the Home screen when empty.")]
        [SerializeField] private RectTransform boosterTarget;

        [Header("Coin fly")]
        [SerializeField] private RectTransform flyLayer;
        [SerializeField] private Image[] flyCoins = new Image[0];

        public DailyRewardPanelState State { get; private set; } = DailyRewardPanelState.Locked;
        public bool IsOpen => popup != null && popup.IsOpen;
        public UIPopup Popup => popup;
        public IReadOnlyList<DailyGiftButtonView> Gifts => gifts;
        public IReadOnlyList<DailyRewardDayView> Days => days;
        public IReadOnlyList<DailyRewardCardView> Cards => cards;
        public DailyRewardConfig Config => config;
        public ClaimResult LastClaim { get; private set; }
        public int ClaimRequests { get; private set; }
        /// <summary>Coins won in this opening wait for the panel to close, then fly from the screen centre to the coin bar.</summary>
        public bool CoinFlightPending => _coinFlightPending;
        public bool CoinsFlying { get { foreach (var t in _flights) if (t != null && t.IsActive()) return true; return false; } }
        /// <summary>Coin bar target of the flight (the Home coin HUD).</summary>
        public CoinHudView CoinHud => coinHud;
        public event Action<DailyRewardPanelState> StateChanged;
        /// <summary>"Collect x2" (watch an ad): the committed reward on screen. Hook the rewarded ad here; nothing is granted by the panel.</summary>
        public event Action<RewardBundle> DoubleRequested;
        /// <summary>The "Collect x2" button (created next to Collect in the reveal).</summary>
        public Button DoubleButton => _double;
        /// <summary>Rewards shown at the screen centre after Collect, before they fly.</summary>
        public int CentrePopsShown { get; private set; }

        private RewardBundle _centreReward;
        private Button _double;
        private TextMeshProUGUI _contLabel, _doubleLabel;
        private bool _layoutCaptured;
        private Vector2 _contPos, _contSize;
        private readonly List<RectTransform> _pops = new List<RectTransform>();
        private readonly List<Image> _popIcons = new List<Image>();
        private readonly List<TextMeshProUGUI> _popAmounts = new List<TextMeshProUGUI>();

        private DailyRewardOffer _offer;
        private Sequence _seq;
        private readonly List<Tween> _flights = new List<Tween>();
        private long _shownSecond = -1;
        private bool _deferredHud;
        private bool _coinFlightPending;
        private int _coinsInFlight;

        private void Awake()
        {
            foreach (var g in gifts) if (g != null) g.Clicked += OnGiftClicked;
            if (continueButton != null) continueButton.onClick.AddListener(OnContinue);
            if (popup != null) { popup.Closed += OnClosed; popup.Hiding += OnHiding; }
            Loc.Changed += OnLanguage;
            if (flow != null) flow.StateChanged += OnFlowState;
            // the fly layer lives next to the panel (not inside it): the coins keep flying after the panel has closed
            if (flyLayer != null && popup != null && flyLayer.IsChildOf(popup.transform) && popup.transform.parent != null)
                flyLayer.SetParent(popup.transform.parent, false);
        }

        private void OnDestroy()
        {
            Loc.Changed -= OnLanguage;
            if (flow != null) flow.StateChanged -= OnFlowState;
            KillAll();
        }

        private void OnFlowState(FlowState s)
        {
            if (s != FlowState.Home) { _coinFlightPending = false; _centreReward = null; } // no flight over the level: the bar syncs when the panel closes
            if (s != FlowState.Home && popup != null && popup.IsOpen) Close(); // committed rewards are safe; only the view goes away
            if (s != FlowState.Home && _flights.Count > 0) SettleCoins(); // leaving Home mid-flight: the bar just shows the saved balance
        }

        // ================================================================== open / close
        public void Open()
        {
            if (popup == null || popup.IsOpen) return;
            if (_flights.Count > 0) SettleCoins();
            DailyRewardService.Observe();
            popup.Show();
            Play(config.panelOpen);
            // the Home coin bar stays where it is (under the panel's dimmer); won coins reach it after the panel closes
            Refresh(animateGifts: true);
        }

        public void Close() { if (popup != null) popup.Hide(); }

        private void OnHiding()
        {
            Play(config.panelClose);
            // a reveal that is still on screen counts as seen; the reward itself was committed long before
            if (State == DailyRewardPanelState.RewardRevealed || State == DailyRewardPanelState.GrandRewardRevealed) DailyRewardService.AcknowledgeReveal();
        }

        private void OnClosed()
        {
            KillAll();
            if (coinHud != null) coinHud.SetRaised(false, null);
            if (_centreReward != null) { var r = _centreReward; _centreReward = null; _coinFlightPending = false; ShowCentreRewards(r); return; }
            if (_coinFlightPending) { _coinFlightPending = false; FlyCoinsFrom(CentreOfScreen()); return; }
            if (coinHud != null) coinHud.SyncNow(); // the HUD always ends on the real balance
            _deferredHud = false;
        }

        // ================================================================== state
        private void SetState(DailyRewardPanelState s)
        {
            if (State == s) return;
            State = s;
            StateChanged?.Invoke(s);
        }

        /// <summary>Re-reads the save and shows the matching state (gifts / pending reveal / claimed / error).</summary>
        public void Refresh(bool animateGifts)
        {
            KillAll();
            SetMessage(null);
            var p = PlayerProgressService.Load();
            var status = DailyRewardRules.Status(p, config, DailyRewardService.Now);
            UpdateTrack(p);
            if (p.dailyRewards.pendingReveal && p.dailyRewards.lastReward != null && p.dailyRewards.lastReward.IsValid)
            {
                // committed earlier but the app closed mid-animation: show it again, never grant it again
                ShowReveal(p.dailyRewards.lastReward, p.dailyRewards.lastRewardWasGrand, animate: true);
                return;
            }
            switch (status)
            {
                case DailyRewardStatus.Available:
                    _offer = DailyRewardService.GetOrCreateOffer(config);
                    if (_offer == null) { ShowError("daily_unavailable"); return; }
                    ShowGifts(_offer, animateGifts);
                    break;
                case DailyRewardStatus.Claimed:
                    ShowClaimed();
                    break;
                case DailyRewardStatus.ClockRollback:
                    ShowClaimed();
                    SetMessage(Loc.T("daily_clock"));
                    SetState(DailyRewardPanelState.Error);
                    break;
                default:
                    ShowError("daily_unavailable");
                    SetState(DailyRewardPanelState.Locked);
                    break;
            }
        }

        private void ShowArea(CanvasGroup area)
        {
            foreach (var a in new[] { giftArea, revealArea, claimedArea })
            {
                if (a == null) continue;
                bool on = a == area;
                a.gameObject.SetActive(on);
                a.alpha = on ? 1f : 0f;
                a.blocksRaycasts = on;
            }
        }

        private void ShowGifts(DailyRewardOffer offer, bool animate)
        {
            bool grand = offer.IsGrand(config.daysPerCycle);
            title.text = Loc.T("daily_title");
            instruction.text = Loc.T(grand ? "daily_grand" : "daily_choose");
            subtext.text = Loc.T(grand ? "daily_grand_sub" : "daily_choose_sub");
            ShowArea(giftArea);
            SetContinue(false);
            for (int i = 0; i < gifts.Length; i++)
            {
                var g = gifts[i];
                g.gameObject.SetActive(i < offer.gifts.Count);
                g.ResetLook(grand ? chestClosed : giftBody, grand ? null : giftLid);
                g.SetInteractable(true);
                if (animate) g.PopIn(0.12f + i * 0.08f);
                g.StartIdle(0.1f + i * 0.35f, 2f + i * 0.18f);
            }
            SetState(DailyRewardPanelState.Available);
        }

        private void ShowClaimed()
        {
            title.text = Loc.T("daily_title");
            claimedLabel.text = Loc.T("daily_claimed");
            tomorrowLabel.text = Loc.T("daily_tomorrow");
            ShowArea(claimedArea);
            _shownSecond = -1;
            UpdateCountdown();
            SetContinue(true);
            SetState(DailyRewardPanelState.Claimed);
        }

        private void ShowError(string key)
        {
            ShowArea(claimedArea);
            claimedLabel.text = Loc.T("daily_unavailable");
            tomorrowLabel.text = "";
            countdown.text = "";
            SetMessage(Loc.T(key));
            SetContinue(true);
            SetState(DailyRewardPanelState.Error);
        }

        private void UpdateTrack(PlayerProgressData p)
        {
            var now = DailyRewardService.Now;
            int completed = DailyRewardRules.CompletedOnTrack(p, config, now);
            var status = DailyRewardRules.Status(p, config, now);
            for (int i = 0; i < days.Length; i++)
            {
                int day = i + 1;
                var s = day <= completed ? DailyDayState.Completed
                      : day == completed + 1 && status == DailyRewardStatus.Available ? DailyDayState.Current : DailyDayState.Future;
                days[i].Set(day, s, day == config.daysPerCycle, completed >= config.daysPerCycle - 1);
            }
        }

        // ================================================================== selection → commit → open
        private void OnGiftClicked(DailyGiftButtonView view)
        {
            ClaimRequests++;
            if (State != DailyRewardPanelState.Available || _offer == null) return; // double tap / second gift: ignored
            SetState(DailyRewardPanelState.Committing);
            foreach (var g in gifts) g.SetInteractable(false);
            Play(config.giftTap);
            Haptics.Play(Haptics.Strength.Light);

            // hold the coin bar BEFORE the claim saves: the balance event of the save must not count it up yet (coins land later)
            if (coinHud != null) coinHud.Defer();
            var result = DailyRewardService.Claim(config, _offer.offerId, view.Index);
            LastClaim = result;
            if (!result.Ok)
            {
                if (coinHud != null) coinHud.SyncNow(); // nothing (new) to fly: the bar shows the saved balance
                if (result.Status == ClaimStatus.SaveFailed)
                {
                    // nothing was granted: let the player try again (same offer, same gifts)
                    foreach (var g in gifts) g.SetInteractable(true);
                    SetMessage(Loc.T("daily_retry"));
                    SetState(DailyRewardPanelState.Available);
                    return;
                }
                if (result.Status == ClaimStatus.AlreadyClaimed) { Refresh(false); return; }
                ShowError(result.Status == ClaimStatus.ClockRollback ? "daily_clock" : "daily_unavailable");
                return;
            }
            if (coinHud != null) { if (result.Reward.Amount(RewardKind.Coins) > 0) _deferredHud = true; else coinHud.SyncNow(); }
            PlayOpening(view, result);
        }

        private void PlayOpening(DailyGiftButtonView chosen, ClaimResult result)
        {
            SetState(DailyRewardPanelState.Opening);
            var c = config;
            bool grand = result.Grand;
            foreach (var g in gifts) g.StopIdle();

            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            // 1. tap feedback 1.0 → 0.92 → 1.06 + highlight ring
            _seq.Append(chosen.Visual.DOScale(0.92f, c.selectFeedback * 0.5f).SetEase(Ease.OutQuad));
            _seq.Append(chosen.Visual.DOScale(1.06f, c.selectFeedback).SetEase(Ease.OutBack));
            if (chosen.Ring != null)
            {
                chosen.Ring.gameObject.SetActive(true);
                chosen.Ring.rectTransform.localScale = Vector3.one * 0.8f;
                _seq.Insert(0f, chosen.Ring.DOFade(0.9f, 0.12f));
                _seq.Insert(0f, chosen.Ring.rectTransform.DOScale(1.12f, 0.3f).SetEase(Ease.OutCubic));
            }
            // 2. the other gifts shrink and fade (never opened, never revealed)
            float t = _seq.Duration();
            foreach (var g in gifts)
            {
                if (g == chosen || !g.gameObject.activeSelf) continue;
                _seq.Insert(t, g.Rect.DOScale(0.55f, 0.24f).SetEase(Ease.InBack));
                _seq.Insert(t, g.Group.DOFade(0f, 0.22f));
            }
            // 3. move to the centre of the purple frame, a little bigger
            var center = AnchoredAt(chosen.Rect, openPoint.position);
            _seq.Insert(t, chosen.Rect.DOAnchorPos(center, c.moveToCenter).SetEase(Ease.OutCubic));
            _seq.Insert(t, chosen.Rect.DOScale(grand ? 1.3f : 1.22f, c.moveToCenter).SetEase(Ease.OutBack));
            if (chosen.Ring != null) _seq.Insert(t + 0.1f, chosen.Ring.DOFade(0f, 0.25f));
            // 4. anticipation: 2–3 shakes while the golden glow grows
            t += c.moveToCenter;
            _seq.InsertCallback(t, () => { Play(c.giftShake); Spawn(sparkleFx, chosen.Visual.position, new Color(1f, 0.85f, 0.5f)); });
            _seq.Insert(t, chosen.Visual.DOPunchRotation(new Vector3(0f, 0f, 9f), c.anticipationShake, 3, 0.5f));
            if (chosen.Glow != null)
            {
                _seq.Insert(t, chosen.Glow.DOFade(0.85f, c.anticipationShake));
                _seq.Insert(t, chosen.Glow.rectTransform.DOScale(1.35f, c.anticipationShake).SetEase(Ease.OutQuad));
            }
            // 5. open: the lid pops up and away (Grand Chest swaps to its open art), shockwave + magic burst
            t += c.anticipationShake;
            _seq.InsertCallback(t, () =>
            {
                Play(c.giftOpen);
                Haptics.Play(Haptics.Strength.Medium);
                Spawn(burstFx, chosen.Visual.position, grand ? new Color(1f, 0.8f, 0.4f) : new Color(0.85f, 0.6f, 1f));
                if (grand && chestOpen != null) chosen.Body.sprite = chestOpen;
            });
            if (chosen.Lid != null && chosen.Lid.gameObject.activeSelf)
            {
                _seq.Insert(t, chosen.Lid.DOAnchorPos(chosen.Lid.anchoredPosition + new Vector2(70f, 170f), c.opening).SetEase(Ease.OutCubic));
                _seq.Insert(t, chosen.Lid.DOLocalRotate(new Vector3(0f, 0f, -28f), c.opening).SetEase(Ease.OutCubic));
                var lidImg = chosen.Lid.GetComponentInChildren<Image>();
                if (lidImg != null) _seq.Insert(t + c.opening * 0.4f, lidImg.DOFade(0f, c.opening * 0.6f));
            }
            _seq.Insert(t, chosen.Visual.DOPunchScale(new Vector3(0.12f, -0.1f, 0f), c.opening, 4, 0.6f));
            // 6. reveal the committed reward
            t += c.opening;
            _seq.InsertCallback(t, () =>
            {
                ShowReveal(result.Reward, grand, animate: true);
                if (grand) Celebrate();
            });
            _seq.Play();
        }

        private void ShowReveal(RewardBundle reward, bool grand, bool animate)
        {
            KillFlights();
            ShowArea(revealArea);
            title.text = Loc.T(grand ? "daily_grand" : "daily_title");
            revealTitle.text = Loc.T(grand ? "daily_grand" : "daily_your_reward");
            revealSub.text = grand ? Loc.T("daily_grand_sub") : "";
            int n = reward.items.Count;
            if (cardRow != null) cardRow.localScale = Vector3.one * (n <= 1 ? 1.45f : n == 2 ? 1.25f : n == 3 ? 1.1f : 1f); // one reward reads big
            for (int i = 0; i < cards.Length; i++)
            {
                bool on = i < n;
                cards[i].gameObject.SetActive(on);
                if (!on) continue;
                var item = reward.items[i];
                cards[i].Set(IconFor(item.kind), item.amount, GlowFor(item.kind));
                var rt = cards[i].Rect;
                rt.DOKill();
                rt.localScale = animate ? Vector3.zero : Vector3.one;
                if (animate) rt.DOScale(1f, config.rewardReveal).SetEase(Ease.OutBack, 2.2f).SetDelay(0.06f + i * 0.09f).SetUpdate(true).SetLink(gameObject);
            }
            revealArea.alpha = 0f;
            revealArea.DOFade(1f, 0.18f).SetUpdate(true).SetLink(gameObject);
            Play(config.magicReveal);
            bool hasBooster = false;
            foreach (var it in reward.items) if (it.kind != RewardKind.Coins) hasBooster = true;
            if (hasBooster) DOVirtual.DelayedCall(0.2f, () => Play(config.boosterReward)).SetUpdate(true).SetLink(gameObject);
            int coinCard = reward.items.FindIndex(i => i.kind == RewardKind.Coins);
            // won coins: the bar keeps the old value until they land (they fly when the panel closes)
            if (coinCard >= 0 && animate && _deferredHud) _coinFlightPending = true;
            else if (_deferredHud && coinHud != null) { coinHud.Release(0.3f); _deferredHud = false; }
            _centreReward = animate ? reward : null; // shown at the screen centre (then flown) once the panel closes
            SetContinue(true, 0.35f, pair: true);    // Collect + Collect x2
            SetState(grand ? DailyRewardPanelState.GrandRewardRevealed : DailyRewardPanelState.RewardRevealed);
            UpdateTrack(PlayerProgressService.Load());
        }

        private void Celebrate()
        {
            ConfettiCannons.Fire(this, confettiFx); // confetti fired from both screen sides (not a rain from the top)
            Play(config.grandCelebration);
            Haptics.Play(Haptics.Strength.Medium);
            if (cat != null) cat.DOPunchScale(Vector3.one * 0.16f, 0.5f, 5, 0.6f).SetUpdate(true).SetLink(gameObject);
            for (int i = 0; i < days.Length; i++) days[i].Celebrate(i * 0.06f);
        }

        // ================================================================== coins → HUD
        /// <summary>
        /// After the panel closes: a small group of coins (never one per unit) pops out at the centre of the screen, hangs there a
        /// moment, then flies to the Home coin bar, which counts up when the first coin lands. The balance was saved long before.
        /// </summary>
        private Vector3 CentreOfScreen() => flyLayer != null ? flyLayer.TransformPoint(flyLayer.rect.center) : transform.position;

        private void FlyCoinsFrom(Vector3 centre, bool fresh = true)
        {
            if (coinHud == null || !coinHud.isActiveAndEnabled || flyLayer == null || !flyLayer.gameObject.activeInHierarchy || flyCoins.Length == 0)
            {
                SettleCoins();
                return;
            }
            if (fresh) KillFlights();
            flyLayer.SetAsLastSibling();
            int n = Mathf.Clamp(config.flyingCoins, 1, flyCoins.Length);
            var target = coinHud.Icon.position;
            float unit = flyLayer.lossyScale.x; // UI units → world
            var rng = new System.Random(n * 7919 + Environment.TickCount);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Play(config.magicReveal);
            _coinsInFlight = n;
            for (int i = 0; i < n; i++)
            {
                var coin = flyCoins[i];
                var tr = coin.rectTransform;
                coin.gameObject.SetActive(true);
                // burst: a ring of coins around the centre
                float ang = (i / (float)n) * Mathf.PI * 2f + R(-0.25f, 0.25f);
                float rad = R(70f, 150f) * unit;
                var p0 = centre + new Vector3(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad * 0.8f, 0f);
                tr.position = centre;
                tr.localScale = Vector3.zero;
                tr.localRotation = Quaternion.Euler(0f, 0f, R(-30f, 30f));
                float pop = 0.32f, hold = 0.28f + i * 0.05f;
                float dur = config.coinFlight * R(0.95f, 1.15f);
                var dist = Vector3.Distance(p0, target);
                var c1 = p0 + new Vector3(R(-0.3f, 0.3f) * dist, dist * 0.25f, 0f);
                var c2 = target + new Vector3(R(-0.2f, 0.2f) * dist, -dist * 0.2f, 0f);
                bool first = i == 0, final = i == n - 1;
                var s = DOTween.Sequence().SetUpdate(true).SetLink(flyLayer.gameObject)
                    .Append(tr.DOMove(p0, pop).SetEase(Ease.OutCubic))
                    .Join(tr.DOScale(1.15f, pop).SetEase(Ease.OutBack, 2f))
                    .Append(tr.DOScale(1f, 0.12f))
                    .AppendInterval(hold)
                    .Append(Bezier.WorldPath(tr, p0, c1, c2, target, dur).SetEase(Ease.InCubic))
                    .Join(tr.DORotate(new Vector3(0f, 0f, R(-200f, 200f)), dur, RotateMode.FastBeyond360))
                    .Join(tr.DOScale(0.6f, dur).SetEase(Ease.InQuad))
                    .OnComplete(() =>
                    {
                        coin.gameObject.SetActive(false);
                        if (first && coinHud != null) { coinHud.Release(config.coinFlight * 0.9f); _deferredHud = false; }
                        if (coinHud != null) coinHud.Punch();
                        if (first || final) Play(config.coinCollect);
                        --_coinsInFlight;
                    });
                _flights.Add(s);
            }
        }

        // ================================================================== Collect → rewards at the centre → fly
        /// <summary>
        /// After Collect (the panel has closed): each won reward pops at the centre of the screen (big icon + "×amount"), holds a
        /// moment, then coins burst out and fly to the Home coin bar while boosters fly into the Home LEVEL button. Everything was
        /// saved before the panel even opened the gift: this only shows it.
        /// </summary>
        private void ShowCentreRewards(RewardBundle reward)
        {
            if (flyLayer == null || !flyLayer.gameObject.activeInHierarchy || reward == null || reward.items.Count == 0) { SettleCoins(); return; }
            if (boosterTarget == null)
            {
                var home = FindFirstObjectByType<HomeScreenController>(FindObjectsInactive.Include);
                if (home != null) boosterTarget = home.PlayButtonRoot;
            }
            KillFlights();
            flyLayer.SetAsLastSibling();
            int n = Mathf.Min(reward.items.Count, 4);
            EnsurePops(n);
            var centre = CentreOfScreen();
            float unit = flyLayer.lossyScale.x;
            float spacing = (n <= 2 ? 300f : 230f) * unit;
            CentrePopsShown = n;
            Play(config.magicReveal);
            for (int i = 0; i < n; i++)
            {
                var item = reward.items[i];
                var pop = _pops[i]; var icon = _popIcons[i]; var amount = _popAmounts[i];
                pop.gameObject.SetActive(true);
                pop.position = centre + new Vector3((i - (n - 1) * 0.5f) * spacing, 40f * unit, 0f);
                pop.localScale = Vector3.zero;
                icon.sprite = IconFor(item.kind);
                icon.rectTransform.localPosition = Vector3.zero; icon.rectTransform.localScale = Vector3.one;
                var ic = icon.color; ic.a = 1f; icon.color = ic;
                if (amount != null) { amount.text = "×" + item.amount; amount.alpha = 1f; }
                bool coins = item.kind == RewardKind.Coins;
                float hold = 0.75f + i * 0.12f;
                var s = DOTween.Sequence().SetUpdate(true).SetLink(flyLayer.gameObject)
                    .Append(pop.DOScale(1.12f, 0.3f).SetEase(Ease.OutBack, 2.2f))
                    .Append(pop.DOScale(1f, 0.12f))
                    .AppendInterval(hold);
                if (coins)
                {
                    // the coin bursts into a few coins that fly up to the coin bar
                    s.AppendCallback(() => { FlyCoinsFrom(pop.position, fresh: false); });
                    s.Append(pop.DOScale(0f, 0.18f).SetEase(Ease.InBack));
                }
                else
                {
                    var target = boosterTarget != null && boosterTarget.gameObject.activeInHierarchy ? boosterTarget : null;
                    if (amount != null) s.Join(DOTween.To(() => amount.alpha, a => amount.alpha = a, 0f, 0.2f).SetDelay(0.6f));
                    if (target != null)
                    {
                        var from = pop.position; var to = target.position;
                        var dist = Vector3.Distance(from, to);
                        var c1 = from + new Vector3(0f, dist * 0.25f, 0f); var c2 = to + new Vector3((from.x - to.x) * 0.3f, dist * 0.3f, 0f);
                        float dur = config.coinFlight * 1.1f;
                        s.Append(Bezier.WorldPath(pop, from, c1, c2, to, dur).SetEase(Ease.InCubic))
                         .Join(pop.DOScale(0.45f, dur).SetEase(Ease.InQuad))
                         .AppendCallback(() =>
                         {
                             Play(config.boosterReward);
                             target.DOKill(true);
                             target.DOPunchScale(Vector3.one * 0.12f, 0.35f, 6, 0.6f).SetUpdate(true).SetLink(target.gameObject);
                         });
                    }
                    else s.Append(pop.DOScale(0f, 0.2f).SetEase(Ease.InBack));
                }
                s.AppendCallback(() => pop.gameObject.SetActive(false));
                _flights.Add(s);
            }
            if (reward.items.FindIndex(x => x.kind == RewardKind.Coins) < 0 && coinHud != null) { coinHud.SyncNow(); _deferredHud = false; }
        }

        /// <summary>Centre reward pops (icon + amount), built once in the fly layer from the panel's own card art.</summary>
        private void EnsurePops(int n)
        {
            while (_pops.Count < n)
            {
                var go = new GameObject("RewardPop" + _pops.Count, typeof(RectTransform)) { layer = flyLayer.gameObject.layer };
                var rt = (RectTransform)go.transform;
                rt.SetParent(flyLayer, false);
                rt.sizeDelta = new Vector2(200f, 240f);
                var iconGo = new GameObject("Icon", typeof(RectTransform)) { layer = go.layer };
                var irt = (RectTransform)iconGo.transform; irt.SetParent(rt, false); irt.sizeDelta = new Vector2(170f, 170f); irt.anchoredPosition = new Vector2(0f, 20f);
                var img = iconGo.AddComponent<Image>(); img.preserveAspect = true; img.raycastTarget = false;
                TextMeshProUGUI amount = null;
                var src = cards.Length > 0 && cards[0] != null ? cards[0].Amount : null;
                if (src != null)
                {
                    amount = Instantiate(src, rt);
                    amount.name = "Amount"; amount.raycastTarget = false;
                    var art = amount.rectTransform;
                    art.anchorMin = art.anchorMax = new Vector2(0.5f, 0.5f); art.pivot = new Vector2(0.5f, 0.5f);
                    art.anchoredPosition = new Vector2(0f, -95f); art.sizeDelta = new Vector2(260f, 70f); art.localScale = Vector3.one;
                    amount.alignment = TextAlignmentOptions.Center;
                    amount.enableAutoSizing = false; amount.fontSize = 58f;
                }
                go.SetActive(false);
                _pops.Add(rt); _popIcons.Add(img); _popAmounts.Add(amount);
            }
        }

        /// <summary>Stops a coin flight and shows the saved balance at once (nothing is granted or lost here).</summary>
        private void SettleCoins()
        {
            _coinFlightPending = false;
            KillFlights();
            if (coinHud != null) coinHud.SyncNow();
            _deferredHud = false;
        }

        private void KillFlights()
        {
            foreach (var f in _flights) f?.Kill();
            _flights.Clear();
            foreach (var c in flyCoins) if (c != null) c.gameObject.SetActive(false);
            foreach (var p in _pops) if (p != null) p.gameObject.SetActive(false);
            CentrePopsShown = 0;
        }

        // ================================================================== footer / countdown
        private void OnContinue()
        {
            if (State == DailyRewardPanelState.RewardRevealed || State == DailyRewardPanelState.GrandRewardRevealed) DailyRewardService.AcknowledgeReveal();
            if (State == DailyRewardPanelState.Opening || State == DailyRewardPanelState.Committing) return;
            Close();
        }

        /// <param name="pair">The reveal: "Collect" + "Collect x2" side by side; otherwise one centred "Continue".</param>
        private void SetContinue(bool on, float delay = 0f, bool pair = false)
        {
            if (continueButton == null) return;
            EnsureDouble();
            var rt = (RectTransform)continueButton.transform;
            rt.DOKill();
            float w = Mathf.Min(_contSize.x, 330f), half = w * 0.5f + 18f;
            rt.sizeDelta = pair ? new Vector2(w, _contSize.y) : _contSize;
            rt.anchoredPosition = pair ? _contPos + new Vector2(-half, 0f) : _contPos;
            if (_contLabel != null) _contLabel.text = Loc.T(pair ? "daily_collect" : "daily_continue");
            continueButton.gameObject.SetActive(on);
            continueButton.interactable = on;
            if (_double != null)
            {
                var drt = (RectTransform)_double.transform;
                drt.DOKill();
                bool show = on && pair;
                _double.gameObject.SetActive(show);
                _double.interactable = show;
                if (show)
                {
                    drt.sizeDelta = new Vector2(w, _contSize.y);
                    drt.anchoredPosition = _contPos + new Vector2(half, 0f);
                    if (_doubleLabel != null) _doubleLabel.text = Loc.T("daily_collect_x2");
                    drt.localScale = Vector3.zero;
                    drt.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f).SetDelay(delay + 0.08f).SetUpdate(true).SetLink(gameObject);
                }
            }
            if (!on) return;
            rt.localScale = Vector3.zero;
            rt.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>"Collect x2" is a copy of the Continue button (same art, green tint), made once next to it.</summary>
        private void EnsureDouble()
        {
            if (_layoutCaptured) return;
            _layoutCaptured = true;
            var rt = (RectTransform)continueButton.transform;
            _contPos = rt.anchoredPosition; _contSize = rt.sizeDelta;
            _contLabel = continueButton.GetComponentInChildren<TextMeshProUGUI>(true);
            _double = Instantiate(continueButton, rt.parent);
            _double.name = "DoubleButton";
            _double.onClick.RemoveAllListeners();
            _double.onClick.AddListener(OnDouble);
            if (_double.targetGraphic is Image di) di.color = new Color(0.55f, 1f, 0.5f, 1f); // green: the "watch an ad" offer
            _doubleLabel = _double.GetComponentInChildren<TextMeshProUGUI>(true);
            _double.gameObject.SetActive(false);
        }

        private void OnDouble()
        {
            if (State != DailyRewardPanelState.RewardRevealed && State != DailyRewardPanelState.GrandRewardRevealed) return;
            if (DoubleRequested != null)
            {
                var p = PlayerProgressService.Load();
                DoubleRequested(p.dailyRewards.lastReward); // the rewarded ad + the extra grant are handled by the listener
                return;
            }
            SetMessage(Loc.T("daily_ad_soon"));             // ads are not wired yet
        }

        private void SetMessage(string text)
        {
            if (message == null) return;
            message.gameObject.SetActive(!string.IsNullOrEmpty(text));
            message.text = text ?? "";
        }

        private void Update()
        {
            if (State != DailyRewardPanelState.Claimed || popup == null || !popup.IsOpen) return;
            UpdateCountdown();
        }

        private void UpdateCountdown()
        {
            var now = DailyRewardService.Now;
            long sec = now.Ticks / TimeSpan.TicksPerSecond;
            if (sec == _shownSecond) return; // text only changes when the visible second does
            _shownSecond = sec;
            var left = DailyRewardRules.TimeUntilReset(now, config.resetUtcOffsetMinutes);
            countdown.text = Loc.T("daily_next_in") + "\n<size=140%>" + DailyRewardRules.FormatCountdown(left) + "</size>";
            if (left <= TimeSpan.Zero || DailyRewardService.GetStatus(config) == DailyRewardStatus.Available) Refresh(animateGifts: true);
        }

        private void OnLanguage()
        {
            if (popup == null || !popup.IsOpen) return;
            if (State == DailyRewardPanelState.Available && _offer != null)
            {
                bool grand = _offer.IsGrand(config.daysPerCycle);
                instruction.text = Loc.T(grand ? "daily_grand" : "daily_choose");
                subtext.text = Loc.T(grand ? "daily_grand_sub" : "daily_choose_sub");
                title.text = Loc.T("daily_title");
            }
            else if (State == DailyRewardPanelState.Claimed) { ShowClaimed(); }
            UpdateTrack(PlayerProgressService.Load());
        }

        // ================================================================== helpers
        private Sprite IconFor(RewardKind k) => k switch
        {
            RewardKind.Undo => undoIcon, RewardKind.Shuffle => shuffleIcon, RewardKind.MagicMatch => magicIcon, _ => coinIcon,
        };

        private static Color GlowFor(RewardKind k) => k switch
        {
            RewardKind.Undo => new Color(0.55f, 0.9f, 1f, 0.55f), RewardKind.Shuffle => new Color(0.75f, 0.55f, 1f, 0.55f),
            RewardKind.MagicMatch => new Color(1f, 0.6f, 0.9f, 0.55f), _ => new Color(1f, 0.82f, 0.4f, 0.6f),
        };

        private void Play(Sfx sfx) { if (audioManager != null) audioManager.Play(sfx); }

        private void Spawn(VfxEffect fx, Vector3 at, Color c) { if (pool != null && fx != null) pool.Spawn(fx, at, c); }

        /// <summary>The anchoredPosition that puts <paramref name="rt"/>'s pivot on a world point (anchoredPosition is measured from the anchor, not from the parent's pivot).</summary>
        private static Vector2 AnchoredAt(RectTransform rt, Vector3 world)
        {
            var parent = (RectTransform)rt.parent;
            Vector2 local = parent.InverseTransformPoint(world);
            var r = parent.rect;
            var anchor = (rt.anchorMin + rt.anchorMax) * 0.5f;
            return local - (r.min + Vector2.Scale(anchor, r.size));
        }

        private void KillAll()
        {
            _seq?.Kill();
            _seq = null;
            KillFlights();
            foreach (var g in gifts) if (g != null) g.KillTweens();
            if (continueButton != null) continueButton.transform.DOKill();
            foreach (var c in cards) if (c != null) c.Rect.DOKill();
            if (revealArea != null) revealArea.DOKill();
            if (cat != null) cat.DOKill(true);
        }
    }
}

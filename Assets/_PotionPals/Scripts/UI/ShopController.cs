using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using PotionPals.VFX;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    public enum ShopPurchaseState { Idle, Confirming, Processing, Pending, Success, Failed, Cancelled }

    /// <summary>
    /// Full-screen Magic Shop (Screen_MagicShop in the popup layer). Fixed header, live resource bar, four tabs, one ScrollRect whose
    /// content is the selected category page; cards are spawned once from the <see cref="ShopCatalog"/> and only refreshed.
    /// Purchase flow: validate → (Not Enough Coins / Locked / Limit) or Confirm popup → Processing (inputs locked, timeout) →
    /// provider result → rewards granted once and saved by <see cref="ShopService"/> → Success popup (reveal + coin / booster
    /// flights into the resource bar) → back to the shop, or to the paused level exactly as it was.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopController : MonoBehaviour
    {
        [Serializable]
        public sealed class ShopAudio
        {
            public Sfx open = Sfx.Popup, close = Sfx.PopupClose, tab = Sfx.Toggle, click = Sfx.Click, confirm = Sfx.Select,
                       failed = Sfx.BoosterDenied, reveal = Sfx.RewardReveal;
        }

        [Header("Wiring")]
        [SerializeField] private ShopCatalog catalog;
        [SerializeField] private UIPopup popup;
        [SerializeField] private GameFlowController flow;
        [SerializeField] private BoosterBarController boosterBar;
        [SerializeField] private DailyRewardPanel dailyPanel;
        [SerializeField] private DailyRewardConfig dailyConfig;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private VfxPool pool;
        [SerializeField] private VfxEffect purchaseFx;
        [SerializeField] private ShopMessagePopup message;
        [SerializeField] private ShopConfirmPopup confirm;
        [SerializeField] private ShopSuccessPopup success;
        [SerializeField] private ShopResourceBarView resources;

        [Header("Store")]
        [Tooltip("Portfolio demo: real-money products go through MockPurchaseProvider (no payment, clearly labelled). Off = no store.")]
        [SerializeField] private bool useMockProvider = true;
        [Tooltip("Seconds without a provider answer before the purchase is reported as failed (nothing charged).")]
        [SerializeField] private float providerTimeout = 8f;
        [SerializeField] private ShopAudio sounds = new ShopAudio();

        [Header("Layout")]
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private RectTransform header;
        [SerializeField] private ShopTabView[] tabs = new ShopTabView[0];
        [Tooltip("One content page per category, in ShopCategory order (Offers, Bundles, Coins, Boosters).")]
        [SerializeField] private RectTransform[] pages = new RectTransform[4];

        [Header("Card prefabs")]
        [SerializeField] private ShopProductCardView bundleCard;
        [SerializeField] private ShopProductCardView coinCard;
        [SerializeField] private ShopProductCardView boosterCard;
        [SerializeField] private ShopProductCardView offerCard;

        [Header("Message icons")]
        [SerializeField] private Sprite coinIcon;
        [SerializeField] private Sprite lockIcon;
        [SerializeField] private Sprite shopIcon;
        [SerializeField] private Sprite undoIcon, shuffleIcon, magicIcon;

        public bool IsOpen => popup != null && popup.IsOpen;
        public ShopCategory Current { get; private set; } = ShopCategory.Bundles;
        public ShopPurchaseState PurchaseState { get; private set; } = ShopPurchaseState.Idle;
        public IReadOnlyList<ShopProductCardView> Cards => _cards;
        public ShopCatalog Catalog => catalog;
        public ShopMessagePopup Message => message;
        public ShopConfirmPopup Confirm => confirm;
        public ShopSuccessPopup Success => success;
        public PurchaseResult LastResult { get; private set; }
        public UIPopup Popup => popup;
        public event Action<ShopPurchaseState> PurchaseStateChanged;

        private readonly List<ShopProductCardView> _cards = new List<ShopProductCardView>();
        private ShopProductCardView _dailyCard;
        private bool _built;
        private bool _pausedGame;
        private bool _messagePausedGame;
        private long _second = -1;
        private Tween _timeout;
        private int _attempt;
        private Vector2 _headerHome;
        private bool _headerKnown;

        private void Awake()
        {
            if (useMockProvider && (ShopService.Provider == null || ShopService.Provider is UnavailablePurchaseProvider))
                ShopService.Provider = new MockPurchaseProvider();
            foreach (var t in tabs) if (t != null) t.Clicked += c => SelectTab(c, true);
            if (popup != null) popup.Hiding += OnHiding;
            if (boosterBar != null) boosterBar.OutOfCharges += OnOutOfCharges;
            if (message != null && message.Popup != null) message.Popup.Closed += OnMessageClosed;
            PlayerProgressService.Saved += OnSaved;
            Loc.Changed += Refresh;
            DailyRewardService.Changed += Refresh;
        }

        private void OnDestroy()
        {
            PlayerProgressService.Saved -= OnSaved;
            Loc.Changed -= Refresh;
            DailyRewardService.Changed -= Refresh;
            if (boosterBar != null) boosterBar.OutOfCharges -= OnOutOfCharges;
            _timeout?.Kill();
        }

        private void SetPurchaseState(ShopPurchaseState s)
        {
            if (PurchaseState == s) return;
            PurchaseState = s;
            PurchaseStateChanged?.Invoke(s);
        }

        // ================================================================== open / close
        /// <summary>Opens on <paramref name="tab"/>. From a level the game pauses (no input reaches the board); Home just overlays.</summary>
        public void Open(ShopCategory tab)
        {
            if (popup == null) return;
            if (popup.IsOpen) { SelectTab(tab, true); return; }
            if (flow != null)
            {
                var s = flow.State;
                if (s == FlowState.Playing) _pausedGame = flow.PauseForOverlay();
                else if (s == FlowState.Paused) _pausedGame = _pausedGame || _messagePausedGame; // came from the out-of-booster prompt
                else if (s != FlowState.Home) return;                                            // victory / transition / booster in progress
            }
            _messagePausedGame = false;
            Build();
            popup.Show();
            Play(sounds.open);
            Refresh();
            SelectTab(tab, false);
            PlayEntrance();
        }

        public void Close() { if (popup != null) popup.Hide(); }

        /// <summary>Back pressed: the level resumes at once (the fading shop still swallows taps until it is gone).</summary>
        private void OnHiding()
        {
            Play(sounds.close);
            if (resources != null) resources.ReleaseAll();
            if (_pausedGame && flow != null) flow.ResumeFromOverlay(); // same board, tray, progress
            _pausedGame = false;
        }

        /// <summary>Header slides in, the first visible cards fade / scale in with a short stagger (only on open).</summary>
        private void PlayEntrance()
        {
            if (header != null)
            {
                if (!_headerKnown) { _headerHome = header.anchoredPosition; _headerKnown = true; }
                header.DOKill();
                header.anchoredPosition = _headerHome + new Vector2(0f, 90f);
                header.DOAnchorPos(_headerHome, 0.24f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
            }
            StaggerCards(pages[(int)Current]);
        }

        private void StaggerCards(RectTransform page)
        {
            if (page == null) return;
            int shown = 0;
            for (int i = 0; i < page.childCount && shown < 5; i++) // cards beyond the first screen are left alone
            {
                var c = page.GetChild(i);
                if (!c.gameObject.activeSelf || !c.TryGetComponent<CanvasGroup>(out var g)) continue;
                c.DOKill(true); g.DOKill(true);
                g.alpha = 0f; c.localScale = Vector3.one * 0.94f;
                float d = 0.06f + shown * 0.045f;
                g.DOFade(1f, 0.2f).SetDelay(d).SetUpdate(true).SetLink(c.gameObject);
                c.DOScale(1f, 0.26f).SetDelay(d).SetEase(Ease.OutBack, 1.6f).SetUpdate(true).SetLink(c.gameObject);
                shown++;
            }
        }

        // ================================================================== tabs / cards
        private void Build()
        {
            if (_built || catalog == null) return;
            _built = true;
            foreach (ShopCategory c in Enum.GetValues(typeof(ShopCategory)))
            {
                var page = pages[(int)c];
                if (page == null) continue;
                foreach (var d in catalog.InCategory(c))
                {
                    var prefab = d.type == ShopProductType.Bundle ? bundleCard : d.type == ShopProductType.CoinPack ? coinCard
                               : d.type == ShopProductType.BoosterPack ? boosterCard : offerCard;
                    if (prefab == null) continue;
                    var card = Instantiate(prefab, page);
                    card.Bind(d);
                    card.BuyClicked += OnBuy;
                    _cards.Add(card);
                    if (d.type == ShopProductType.DailyGift) _dailyCard = card;
                }
            }
        }

        public void SelectTab(ShopCategory c, bool animate)
        {
            bool changed = c != Current || !animate;
            Current = c;
            foreach (var t in tabs) if (t != null) t.SetSelected(t.Category == c, animate && t.Category == c);
            for (int i = 0; i < pages.Length; i++) if (pages[i] != null) pages[i].gameObject.SetActive(i == (int)c);
            var page = pages[(int)c];
            if (scroll != null && page != null)
            {
                scroll.StopMovement();
                scroll.content = page;
                LayoutRebuilder.ForceRebuildLayoutImmediate(page);
                scroll.verticalNormalizedPosition = 1f;
            }
            if (animate && changed && page != null && page.TryGetComponent<CanvasGroup>(out var g))
            {
                g.DOKill();
                g.alpha = 0f;
                g.DOFade(1f, 0.2f).SetUpdate(true).SetLink(gameObject);
                Play(sounds.tab);
                StaggerCards(page);
            }
        }

        private void OnSaved(PlayerProgressData _) => Refresh();

        public void Refresh()
        {
            if (!_built) return;
            var p = PlayerProgressService.Load();
            bool provider = ShopService.Provider != null && ShopService.Provider.IsAvailable;
            foreach (var c in _cards) c.Refresh(p, provider);
            RefreshDaily(true);
        }

        private void RefreshDaily(bool force)
        {
            if (_dailyCard == null || dailyConfig == null) return;
            var now = DailyRewardService.Now;
            long sec = now.Ticks / TimeSpan.TicksPerSecond;
            if (!force && sec == _second) return;
            _second = sec;
            _dailyCard.SetDailyGift(DailyRewardService.GetStatus(dailyConfig),
                                    DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(now, dailyConfig.resetUtcOffsetMinutes)));
        }

        private void Update()
        {
            // only the Daily Free Gift countdown ticks, once per visible second, while the Offers tab is open
            if (popup != null && popup.IsOpen && Current == ShopCategory.Offers) RefreshDaily(false);
        }

        // ================================================================== purchase flow
        private void OnBuy(ShopProductCardView card)
        {
            if (PurchaseState == ShopPurchaseState.Processing || PurchaseState == ShopPurchaseState.Pending || PurchaseState == ShopPurchaseState.Confirming) return;
            var d = card.Definition;
            Play(sounds.click);
            Haptics.Play(Haptics.Strength.Light);
            switch (d.type)
            {
                case ShopProductType.DailyGift:
                    if (flow != null && flow.State != FlowState.Home) { Show("shop_daily_name", "shop_daily_home", shopIcon); return; }
                    if (dailyPanel != null) dailyPanel.Open(); // the existing Daily Magic Rewards (drawn above the shop)
                    return;
                case ShopProductType.RemoveAds:
                    Show("shop_noads_name", "shop_coming_soon_body", shopIcon);
                    return;
                case ShopProductType.RestorePurchases:
                    if (ShopService.Provider == null || !ShopService.Provider.SupportsRestore) { Show("shop_restore_name", "shop_restore_unavailable", shopIcon); return; }
                    ShopService.Provider.Restore(ok => Show("shop_restore_name", ok ? "shop_restore_done" : "shop_restore_unavailable", shopIcon));
                    return;
            }

            var p = PlayerProgressService.Load();
            var pre = ShopService.Check(p, d);
            if (pre != PurchaseStatus.Ok) { Handle(card, new PurchaseResult(pre, d.productId)); return; }
            if (d.currency == ShopCurrency.RealMoney && (ShopService.Provider == null || !ShopService.Provider.IsAvailable))
            { Handle(card, new PurchaseResult(PurchaseStatus.ProviderUnavailable, d.productId)); return; }

            bool coins = d.currency == ShopCurrency.Coins;
            string price = coins ? ShopFormat.Group(d.coinCost) : ShopService.PriceLabel(d, out _);
            bool demo = !coins && ShopService.Provider.IsMock;
            if (confirm == null) { Execute(card); return; }
            SetPurchaseState(ShopPurchaseState.Confirming);
            confirm.Show(d, price, coins, demo, () => Execute(card), () => { SetPurchaseState(ShopPurchaseState.Cancelled); SetPurchaseState(ShopPurchaseState.Idle); });
        }

        /// <summary>Confirmed: lock everything, ask the coin wallet or the provider, then show the outcome.</summary>
        private void Execute(ShopProductCardView card)
        {
            var d = card.Definition;
            int attempt = ++_attempt;
            SetPurchaseState(ShopPurchaseState.Processing);
            Play(sounds.confirm);
            if (confirm != null) confirm.SetProcessing(true, null);
            if (d.currency == ShopCurrency.Coins) { Finish(card, ShopService.BuyWithCoins(catalog, d.productId), attempt); return; }

            _timeout?.Kill();
            _timeout = DOVirtual.DelayedCall(providerTimeout, () =>
            {
                if (attempt != _attempt || PurchaseState == ShopPurchaseState.Success) return;
                Finish(card, new PurchaseResult(PurchaseStatus.Timeout, d.productId), attempt);
            }, true).SetLink(gameObject);
            ShopService.BuyWithProvider(catalog, d.productId, r =>
            {
                if (attempt != _attempt) return;
                if (r.Status == PurchaseStatus.Pending)
                {
                    SetPurchaseState(ShopPurchaseState.Pending);
                    if (confirm != null) confirm.SetProcessing(true, Loc.T("shop_pending"));
                    return;
                }
                Finish(card, r, attempt);
            });
        }

        private void Finish(ShopProductCardView card, PurchaseResult r, int attempt)
        {
            if (attempt != _attempt) return;
            _attempt++;          // later callbacks of this attempt are ignored by the UI (the service never grants twice anyway)
            _timeout?.Kill();
            if (confirm != null && confirm.IsOpen) confirm.Close();
            Handle(card, r);
        }

        private void Handle(ShopProductCardView card, PurchaseResult r)
        {
            LastResult = r;
            var d = card.Definition;
            switch (r.Status)
            {
                case PurchaseStatus.Ok:
                    SetPurchaseState(ShopPurchaseState.Success);
                    Haptics.Play(Haptics.Strength.Light);
                    ShopAnim.Punch(card.transform, 0.06f);
                    if (pool != null && purchaseFx != null) pool.Spawn(purchaseFx, card.BuyButton.transform.position, new Color(1f, 0.85f, 0.45f));
                    ShowSuccess(r, d);
                    break;
                case PurchaseStatus.NotEnoughCoins:
                    Fail();
                    int have = EconomyService.Balance;
                    Show(Loc.T("shop_not_enough"), Loc.T("shop_not_enough_detail", ShopFormat.Group(have), ShopFormat.Group(Math.Max(0, d.coinCost - have))), coinIcon,
                         Loc.T("shop_get_coins"), () => SelectTab(ShopCategory.Coins, true));
                    break;
                case PurchaseStatus.Locked:
                    Fail();
                    Show(Loc.T("shop_locked"), Loc.T("shop_unlocks_at", ShopService.RequiredLevel(d)), lockIcon);
                    break;
                case PurchaseStatus.LimitReached:
                    Fail();
                    Show(Loc.T("shop_purchased"), Loc.T("shop_limit_body"), IconFor(d));
                    break;
                case PurchaseStatus.ProviderUnavailable:
                    Fail();
                    Show(Loc.T("shop_demo_title"), Loc.T("shop_demo_body"), shopIcon);
                    break;
                case PurchaseStatus.Cancelled:
                    SetPurchaseState(ShopPurchaseState.Cancelled);
                    Show(Loc.T("shop_failed_title"), Loc.T("shop_cancelled"), shopIcon);
                    SetPurchaseState(ShopPurchaseState.Idle);
                    break;
                case PurchaseStatus.Timeout:
                    Fail();
                    Show(Loc.T("shop_failed_title"), Loc.T("shop_timeout"), shopIcon);
                    break;
                case PurchaseStatus.SaveFailed:
                    Fail();
                    Show(Loc.T("shop_error_title"), Loc.T("shop_save_failed"), shopIcon);
                    break;
                case PurchaseStatus.Duplicate:
                    SetPurchaseState(ShopPurchaseState.Idle); // already fulfilled earlier: nothing new to show
                    break;
                default:
                    Fail();
                    Show(Loc.T("shop_failed_title"), Loc.T("shop_failed_body"), shopIcon);
                    break;
            }
            Refresh();
        }

        private void Fail()
        {
            SetPurchaseState(ShopPurchaseState.Failed);
            Play(sounds.failed);
            SetPurchaseState(ShopPurchaseState.Idle);
        }

        private void ShowSuccess(PurchaseResult r, ShopProductDefinition d)
        {
            if (success == null || r.Reward == null) { Show(Loc.T("shop_purchase_done"), "", IconFor(d)); SetPurchaseState(ShopPurchaseState.Idle); return; }
            var kinds = new List<RewardKind>();
            foreach (var i in r.Reward.items) if (!kinds.Contains(i.kind)) kinds.Add(i.kind);
            bool flyToBar = resources != null && IsOpen;
            if (flyToBar) resources.Hold(kinds); // the counters move when the icons land (values are already saved)
            bool demo = d.currency == ShopCurrency.RealMoney && ShopService.Provider != null && ShopService.Provider.IsMock;
            success.Show(r.Reward, demo,
                k => flyToBar ? resources.Item(k)?.Icon : null,
                k => { if (flyToBar) resources.Release(k, 0.45f); },
                () => { if (resources != null) resources.ReleaseAll(); SetPurchaseState(ShopPurchaseState.Idle); });
        }

        private Sprite IconFor(ShopProductDefinition d) => d.artwork != null ? d.artwork : coinIcon;

        private void Show(string titleKey, string bodyKey, Sprite icon) => Show(Loc.T(titleKey), Loc.T(bodyKey), icon, null, null);

        private void Show(string title, string body, Sprite icon, string action = null, Action onAction = null)
        {
            if (message != null) message.Show(title, body, icon, action, onAction);
        }

        // ================================================================== out of booster (gameplay)
        private void OnOutOfCharges(BoosterType t)
        {
            if (message == null || IsOpen) return;
            _messagePausedGame = flow != null && flow.PauseForOverlay(); // the prompt is modal: no tile input behind it
            string name = Loc.T(t == BoosterType.Undo ? "booster_undo" : t == BoosterType.Shuffle ? "booster_shuffle" : "booster_magic");
            var icon = t == BoosterType.Undo ? undoIcon : t == BoosterType.Shuffle ? shuffleIcon : magicIcon;
            message.Show(Loc.T("shop_out_of", name), Loc.T("shop_out_of_body"), icon, Loc.T("shop_open"), () => Open(ShopCategory.Boosters));
        }

        private void OnMessageClosed()
        {
            // prompt dismissed without opening the shop: give the level back
            if (_messagePausedGame && !IsOpen) { _messagePausedGame = false; if (flow != null) flow.ResumeFromOverlay(); }
        }

        private void Play(Sfx s) { if (audioManager != null) audioManager.Play(s); }
    }
}

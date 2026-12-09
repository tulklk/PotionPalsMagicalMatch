using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Magic Profile: header plaque, big animated preview (tap = replay its reveal), name + pencil, rank title, level and coins,
    /// Avatars | Frames tabs, a collection progress bar with the "complete all" reward, All / Owned / Locked filters, a 3-column
    /// grid of static cards (Owned / Equipped / Purchasable bars, NEW badge, separate Selected glow) and a fixed footer: rarity
    /// badge, Animated tag, name, description and ONE action — Equip, Equipped, Buy (price → confirmation popup) or, when coins
    /// are short, the missing amount and GET MORE COINS (→ Shop coins tab, the profile stays open underneath).
    /// All state comes from <see cref="ProfileService"/>; the grid is built once and only re-bound.
    /// </summary>
    public sealed class ProfilePanelController : MonoBehaviour
    {
        [Serializable]
        public sealed class ProfileAudio
        {
            public Sfx open = Sfx.Popup, close = Sfx.PopupClose, tab = Sfx.Toggle, select = Sfx.Select, confirm = Sfx.Click,
                       purchase = Sfx.RewardReveal, equip = Sfx.MatchSparkle, legendaryEquip = Sfx.MagicWand, mythicEquip = Sfx.ChestOpen,
                       invalid = Sfx.BoosterDenied, replay = Sfx.MatchSparkle, complete = Sfx.VictoryJingle;
        }

        public enum ActionState { Equip, Equipped, Buy, NotEnough }
        public enum Filter { All, Owned, Locked }

        [Header("Wiring")]
        [SerializeField] private CosmeticCatalog catalog;
        [SerializeField] private UIPopup popup;
        [SerializeField] private Button homeButton;
        [SerializeField] private GameFlowController flow;
        [SerializeField] private ShopController shop;
        [SerializeField] private AudioManager audioManager;
        [SerializeField] private CosmeticPurchasePopup purchasePopup;
        [SerializeField] private ProfileNameEditPopup namePopup;

        [Header("Preview")]
        [SerializeField] private ProfileAvatarWidget preview;
        [SerializeField] private Button previewButton;
        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private Button editNameButton;
        [SerializeField] private TextMeshProUGUI rankLabel;
        [SerializeField] private TextMeshProUGUI levelLabel;
        [SerializeField] private TextMeshProUGUI coinsLabel;

        [Header("Tabs / progress / filters / grid")]
        [SerializeField] private Button avatarTab;
        [SerializeField] private Button frameTab;
        [SerializeField] private Image avatarTabBg, frameTabBg;
        [SerializeField] private Sprite tabActive, tabInactive;
        [SerializeField] private TextMeshProUGUI progressLabel;
        [SerializeField] private Image progressFill;
        [SerializeField] private TextMeshProUGUI rewardLabel;
        [SerializeField] private Button[] filterButtons = new Button[3];
        [SerializeField] private Image[] filterBgs = new Image[3];
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private RectTransform gridContent;
        [SerializeField] private CosmeticItemView cardTemplate;

        [Header("Footer")]
        [SerializeField] private Image footerRarity;
        [SerializeField] private TextMeshProUGUI footerRarityLabel;
        [SerializeField] private GameObject footerAnimated;
        [SerializeField] private TextMeshProUGUI footerName;
        [SerializeField] private TextMeshProUGUI footerDesc;
        [SerializeField] private GameObject footerPriceRow;
        [SerializeField] private TextMeshProUGUI footerPrice;
        [SerializeField] private Button actionButton;
        [SerializeField] private Image actionBg;
        [SerializeField] private TextMeshProUGUI actionLabel;
        [SerializeField] private RectTransform actionCoin;
        [SerializeField] private Sprite btnGold, btnGreen, btnMuted;
        [SerializeField] private RectTransform toast;
        [SerializeField] private TextMeshProUGUI toastLabel;

        [SerializeField] private ProfileAudio sounds = new ProfileAudio();

        readonly List<CosmeticItemView> _cards = new List<CosmeticItemView>();
        CosmeticType _tab = CosmeticType.Avatar;
        Filter _filter = Filter.All;
        string _previewAvatar, _previewFrame, _selAvatar, _selFrame;
        Sequence _toastSeq;
        Tween _tabTween, _progressTween;

        public bool IsOpen => popup != null && popup.IsOpen;
        public CosmeticType Tab => _tab;
        public Filter CurrentFilter => _filter;
        public ActionState Action { get; private set; }
        public string SelectedId => _tab == CosmeticType.Avatar ? _selAvatar : _selFrame;
        public ProfileAvatarWidget Preview => preview;
        public IReadOnlyList<CosmeticItemView> Cards => _cards;
        public string ProgressText => progressLabel != null ? progressLabel.text : "";
        public string NameText => nameLabel != null ? nameLabel.text : "";
        public string RankText => rankLabel != null ? rankLabel.text : "";
        public string FooterDescText => footerDesc != null ? footerDesc.text : "";
        public string ActionText => actionLabel != null ? actionLabel.text : "";
        public CosmeticPurchasePopup PurchasePopup => purchasePopup;
        public ProfileNameEditPopup NamePopup => namePopup;

        void Awake()
        {
            if (catalog != null) ProfileService.Configure(catalog);
            // readability: cream Nunito labels instead of small lavender captions (same as the Typography rules), no "Animated" word
            Restyle(rankLabel, "BodyCream"); Restyle(progressLabel, "BodyCream"); Restyle(rewardLabel, "HintCaption"); Restyle(footerDesc, "HintCaption");
            if (footerPriceRow != null) foreach (var l in footerPriceRow.GetComponentsInChildren<TMP_Text>(true)) if (l.name == "PF_Required") Restyle(l, "HintCaption");
            if (footerAnimated != null) { var w = footerAnimated.transform.Find("PF_AnimTag"); if (w != null) w.gameObject.SetActive(false); }
            if (avatarTab != null) avatarTab.onClick.AddListener(() => SelectTab(CosmeticType.Avatar, true));
            if (frameTab != null) frameTab.onClick.AddListener(() => SelectTab(CosmeticType.Frame, true));
            for (int i = 0; i < filterButtons.Length; i++)
            {
                var f = (Filter)i;
                if (filterButtons[i] != null) filterButtons[i].onClick.AddListener(() => SetFilter(f, true));
            }
            if (actionButton != null) actionButton.onClick.AddListener(OnAction);
            if (previewButton != null) previewButton.onClick.AddListener(ReplayPreview);
            if (editNameButton != null) editNameButton.onClick.AddListener(() => { Play(sounds.confirm); namePopup?.Open(ProfileService.Current.displayName); });
            if (popup != null) popup.Hiding += () => Play(sounds.close);
            ProfileService.Changed += OnProfileChanged;
            EconomyService.BalanceChanged += OnBalance;
            Loc.Changed += OnLanguage;
        }

        void OnDestroy()
        {
            ProfileService.Changed -= OnProfileChanged;
            EconomyService.BalanceChanged -= OnBalance;
            Loc.Changed -= OnLanguage;
            _toastSeq?.Kill(); _tabTween?.Kill(); _progressTween?.Kill();
        }

        // ================================================================== open / close
        public void Open()
        {
            if (popup == null || popup.IsOpen) return;
            if (flow != null && flow.State != FlowState.Home) return; // Home only (never over a running level)
            if (catalog != null) ProfileService.Configure(catalog);
            BuildGrid();
            var pr = ProfileService.Current;
            _previewAvatar = _selAvatar = pr.equippedAvatar;
            _previewFrame = _selFrame = pr.equippedFrame;
            _filter = Filter.All;
            popup.Show();
            Play(sounds.open);
            if (toast != null) toast.gameObject.SetActive(false);
            SelectTab(CosmeticType.Avatar, false);
            RefreshHeader();
            RefreshPreview(false);
        }

        public void Close() { if (popup != null) popup.Hide(); }

        /// <summary>QA / editor capture: preview a combination and select it in its tab (same as tapping the cards).</summary>
        public void PreviewItems(string avatarId, string frameId, CosmeticType tab)
        {
            if (!string.IsNullOrEmpty(avatarId)) _previewAvatar = _selAvatar = avatarId;
            if (!string.IsNullOrEmpty(frameId)) _previewFrame = _selFrame = frameId;
            SelectTab(tab, false);
            RefreshPreview(false);
        }

        void Update()
        {
            if (!IsOpen) return;
            var kb = Keyboard.current; // Android back arrives as Escape
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;
            if (shop != null && shop.IsOpen) return;              // the shop sits on top: let it own the back press
            if (namePopup != null && namePopup.IsOpen) namePopup.Close();
            else if (purchasePopup != null && purchasePopup.IsOpen) purchasePopup.Close();
            else Close();
        }

        // ================================================================== grid / tabs / filters
        void BuildGrid()
        {
            if (_cards.Count > 0 || cardTemplate == null || gridContent == null || catalog == null) return;
            cardTemplate.gameObject.SetActive(false);
            foreach (CosmeticType t in new[] { CosmeticType.Avatar, CosmeticType.Frame })
                foreach (var d in catalog.OfType(t))
                {
                    var card = Instantiate(cardTemplate, gridContent);
                    card.Clicked += OnCard;
                    _cards.Add(card);
                    card.Bind(d, null);
                }
        }

        public void SelectTab(CosmeticType t, bool animate)
        {
            bool changed = _tab != t;
            _tab = t;
            if (avatarTabBg != null) avatarTabBg.sprite = t == CosmeticType.Avatar ? tabActive : tabInactive;
            if (frameTabBg != null) frameTabBg.sprite = t == CosmeticType.Frame ? tabActive : tabInactive;
            var activeTab = (t == CosmeticType.Avatar ? avatarTab : frameTab)?.transform;
            if (animate && activeTab != null)
            {
                _tabTween?.Kill();
                activeTab.localScale = Vector3.one * 0.94f;
                _tabTween = activeTab.DOScale(1f, 0.18f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
            }
            if (animate && changed) Play(sounds.tab);
            RefreshCards();
            RefreshFooter();
            ScrollToSelected();
        }

        public void SetFilter(Filter f, bool animate)
        {
            if (animate && f != _filter) Play(sounds.tab);
            _filter = f;
            RefreshCards();
            if (scroll != null) { scroll.verticalNormalizedPosition = 1f; scroll.velocity = Vector2.zero; }
        }

        void OnCard(CosmeticItemView card)
        {
            var d = card.Item;
            if (d.type == CosmeticType.Avatar) { _selAvatar = d.id; _previewAvatar = d.id; }
            else { _selFrame = d.id; _previewFrame = d.id; }
            Play(sounds.select);
            foreach (var c in _cards) if (c.Item.type == d.type) c.SetSelected(c == card, true);
            if (ProfileService.IsNew(d.id)) ProfileService.MarkSeen(d.id); // refreshes through Changed
            RefreshPreview(true);
            RefreshFooter();
        }

        bool PassesFilter(CosmeticDefinition d, ProfileSaveData pr) =>
            _filter == Filter.All || (_filter == Filter.Owned) == pr.Owns(d);

        void RefreshCards()
        {
            if (catalog == null) return;
            var pr = ProfileService.Current;
            int coins = EconomyService.Balance;
            var partner = catalog.Find(pr.equippedAvatar);
            string sel = SelectedId;
            foreach (var c in _cards)
            {
                var d = c.Item;
                bool visible = d.type == _tab && PassesFilter(d, pr);
                if (c.gameObject.activeSelf != visible) c.gameObject.SetActive(visible);
                if (d.type == CosmeticType.Frame) c.Bind(d, partner); // frame cards frame the equipped avatar
                c.SetState(pr.Owns(d), pr.Equipped(d.type) == d.id, coins >= d.coinPrice, pr.unseen.Contains(d.id));
                if (d.type == _tab) c.SetSelected(d.id == sel, false);
            }
            for (int i = 0; i < filterBgs.Length; i++)
                if (filterBgs[i] != null) filterBgs[i].color = i == (int)_filter ? ProfileStyle.Gold : ProfileStyle.Secondary;
            int owned = ProfileService.OwnedCount(_tab), total = catalog.Count(_tab);
            if (progressLabel != null)
                progressLabel.text = Loc.T(_tab == CosmeticType.Avatar ? "profile_progress_avatars" : "profile_progress_frames", owned, total);
            if (progressFill != null)
            {
                float target = total > 0 ? owned / (float)total : 0f;
                _progressTween?.Kill();
                if (Application.isPlaying && isActiveAndEnabled) _progressTween = progressFill.DOFillAmount(target, 0.35f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
                else progressFill.fillAmount = target;
            }
            if (rewardLabel != null)
            {
                int reward = _tab == CosmeticType.Avatar ? catalog.avatarCollectionReward : catalog.frameCollectionReward;
                bool claimed = pr.claimedRewards.Contains(ProfileRules.RewardId(_tab));
                rewardLabel.gameObject.SetActive(reward > 0 && !claimed);
                rewardLabel.text = Loc.T("profile_complete_reward", ShopFormat.Group(reward));
            }
        }

        void ScrollToSelected()
        {
            if (scroll == null || gridContent == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridContent);
            int index = 0, i = 0;
            foreach (var c in _cards) { if (!c.gameObject.activeSelf) continue; if (c.Item.id == SelectedId) index = i; i++; }
            var grid = gridContent.GetComponent<GridLayoutGroup>();
            int cols = grid != null && grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount ? grid.constraintCount : 3;
            int rows = Mathf.Max(1, Mathf.CeilToInt(i / (float)cols));
            int row = index / cols;
            float view = ((RectTransform)scroll.transform).rect.height, content = gridContent.rect.height;
            if (content <= view + 1f) { scroll.verticalNormalizedPosition = 1f; return; }
            float rowH = content / rows;
            float top = Mathf.Clamp(row * rowH - rowH * 0.5f, 0f, content - view);
            scroll.verticalNormalizedPosition = 1f - top / (content - view);
            scroll.velocity = Vector2.zero;
        }

        // ================================================================== preview / header / footer
        void RefreshPreview(bool punch)
        {
            if (preview == null || catalog == null) return;
            preview.Show(catalog.Find(_previewAvatar) ?? catalog.DefaultOf(CosmeticType.Avatar), catalog.Find(_previewFrame) ?? catalog.DefaultOf(CosmeticType.Frame));
            if (punch) Punch(preview.transform, 0.95f);
        }

        /// <summary>Tap on the big portrait: replays the reveal of whatever animates (both parts if both do).</summary>
        public void ReplayPreview()
        {
            if (preview == null) return;
            bool a = preview.Avatar != null && preview.Avatar.animation.animated, f = preview.Frame != null && preview.Frame.animation.animated;
            if (a || !f) preview.PlayReveal(CosmeticType.Avatar);
            if (f) preview.PlayReveal(CosmeticType.Frame);
            Punch(preview.transform, 0.92f);
            Play(sounds.replay);
        }

        static void Punch(Transform t, float from)
        {
            t.DOKill(true);
            t.localScale = Vector3.one * from;
            t.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(t.gameObject);
        }

        void RefreshHeader()
        {
            var pr = ProfileService.Current;
            if (nameLabel != null)
            {
                nameLabel.richText = false;
                nameLabel.text = pr.displayName;
                // the pencil follows the name (no separate "Edit Name" caption)
                if (editNameButton != null)
                {
                    var rt = nameLabel.rectTransform;
                    float w = Mathf.Min(nameLabel.GetPreferredValues(pr.displayName).x, rt.rect.width);
                    var e = (RectTransform)editNameButton.transform;
                    e.anchoredPosition = new Vector2(rt.anchoredPosition.x + w + e.rect.width * 0.5f + 14f, e.anchoredPosition.y);
                }
            }
            if (rankLabel != null) rankLabel.text = Loc.T("profile_rank_" + ProfileService.Rank());
            if (levelLabel != null) levelLabel.text = Loc.T("profile_level", ProgressRules.LevelToPlay(PlayerProgressService.Load()));
            if (coinsLabel != null) coinsLabel.text = ShopFormat.Group(EconomyService.Balance);
        }

        void RefreshFooter()
        {
            var d = catalog != null ? catalog.Find(SelectedId) : null;
            if (d == null) return;
            var pr = ProfileService.Current;
            bool owned = pr.Owns(d), equipped = pr.Equipped(d.type) == d.id;
            int coins = EconomyService.Balance;
            Action = owned ? (equipped ? ActionState.Equipped : ActionState.Equip) : coins >= d.coinPrice ? ActionState.Buy : ActionState.NotEnough;
            var rc = ProfileStyle.RarityColor(d.rarity);
            if (footerRarity != null) footerRarity.color = rc;
            if (footerRarityLabel != null) { footerRarityLabel.text = Loc.T(ProfileStyle.RarityKey(d.rarity)).ToUpperInvariant(); footerRarityLabel.color = ProfileStyle.TextOn(rc); }
            if (footerAnimated != null) footerAnimated.SetActive(d.animation != null && d.animation.animated);
            if (footerName != null) footerName.text = Loc.T(d.nameKey);
            if (footerPriceRow != null) footerPriceRow.SetActive(Action == ActionState.NotEnough);
            if (footerPrice != null) footerPrice.text = ShopFormat.Group(d.coinPrice);
            if (footerDesc != null)
            {
                bool missing = Action == ActionState.NotEnough;
                footerDesc.text = missing ? Loc.T("profile_missing", ShopFormat.Group(d.coinPrice - coins)) : Loc.T(d.descriptionKey);
                footerDesc.color = missing ? new Color(1f, 0.62f, 0.64f) : ProfileStyle.Cream;
            }
            if (actionLabel != null)
                actionLabel.text = Action switch
                {
                    ActionState.Equip => Loc.T("profile_equip"),
                    ActionState.Equipped => Loc.T("profile_equipped"),
                    ActionState.Buy => ShopFormat.Group(d.coinPrice),
                    _ => Loc.T("profile_get_more_coins"),
                };
            if (actionCoin != null)
            {
                actionCoin.gameObject.SetActive(Action == ActionState.Buy);
                if (Action == ActionState.Buy && actionLabel != null) // coin sits just left of the centred price
                    actionCoin.anchoredPosition = new Vector2(-actionLabel.GetPreferredValues(actionLabel.text).x * 0.5f - actionCoin.rect.width * 0.5f - 6f, actionCoin.anchoredPosition.y);
            }
            if (actionBg != null) actionBg.sprite = Action switch { ActionState.Buy => btnGreen, ActionState.Equipped => btnMuted, _ => btnGold };
            if (actionButton != null) actionButton.interactable = Action != ActionState.Equipped;
        }

        // ================================================================== actions
        void OnAction()
        {
            var d = catalog != null ? catalog.Find(SelectedId) : null;
            if (d == null) return;
            switch (Action)
            {
                case ActionState.Equip: DoEquip(d); break;
                case ActionState.Buy:
                    Play(sounds.confirm);
                    var partner = d.type == CosmeticType.Avatar ? catalog.Find(_previewFrame) : catalog.Find(_previewAvatar);
                    purchasePopup?.Open(d, partner, EconomyService.Balance, () => DoPurchase(d), OpenCoinShop);
                    break;
                case ActionState.NotEnough:
                    Play(sounds.confirm);
                    OpenCoinShop();
                    break;
            }
        }

        /// <summary>Confirmed purchase (popup Buy). Coins are debited and the item owned in one save, then the premium reveal plays.</summary>
        public CosmeticResult DoPurchase(CosmeticDefinition d)
        {
            var r = ProfileService.Purchase(d.id);
            if (r == CosmeticResult.Ok)
            {
                int bonus = ProfileService.LastCollectionReward;
                Play(bonus > 0 ? sounds.complete : sounds.purchase);
                Haptics.Play(Haptics.Strength.Medium);
                if (d.type == CosmeticType.Avatar) { _previewAvatar = _selAvatar = d.id; } else { _previewFrame = _selFrame = d.id; }
                RefreshPreview(false);
                preview?.PlayReveal(d.type, true);
                if (bonus > 0) ShowToast(Loc.T("profile_collection_complete", ShopFormat.Group(bonus)), ProfileStyle.Gold);
                else ShowToast(Loc.T("profile_purchase_success"), ProfileStyle.Green);
            }
            else
            {
                Play(sounds.invalid);
                ShowToast(Loc.T(r == CosmeticResult.NotEnoughCoins ? "profile_not_enough" : "profile_purchase_failed"), ProfileStyle.Red);
            }
            RefreshAll();
            return r;
        }

        public CosmeticResult DoEquip(CosmeticDefinition d)
        {
            var r = ProfileService.Equip(d.id);
            if (r != CosmeticResult.Ok) { Play(sounds.invalid); RefreshAll(); return r; }
            Play(d.rarity == CosmeticRarity.Mythic ? sounds.mythicEquip : d.rarity == CosmeticRarity.Legendary ? sounds.legendaryEquip : sounds.equip);
            if (d.rarity >= CosmeticRarity.Legendary) Haptics.Play(Haptics.Strength.Light);
            if (d.type == CosmeticType.Avatar) _previewAvatar = d.id; else _previewFrame = d.id;
            RefreshAll();
            preview?.PlayReveal(d.type, d.rarity >= CosmeticRarity.Rare);
            return r;
        }

        void OpenCoinShop()
        {
            if (shop == null) return;
            shop.Open(ShopCategory.Coins); // the profile stays open (and keeps its preview) under the shop
        }

        void ShowToast(string text, Color tint)
        {
            if (toast == null) return;
            _toastSeq?.Kill();
            toast.gameObject.SetActive(true);
            if (toastLabel != null) toastLabel.text = text;
            var img = toast.GetComponent<Image>();
            if (img != null) img.color = tint;
            var cg = toast.GetComponent<CanvasGroup>();
            if (cg == null) cg = toast.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            toast.localScale = Vector3.one * 0.8f;
            _toastSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(cg.DOFade(1f, 0.15f)).Join(toast.DOScale(1f, 0.3f).SetEase(Ease.OutBack))
                .AppendInterval(1.6f)
                .Append(cg.DOFade(0f, 0.3f))
                .OnComplete(() => toast.gameObject.SetActive(false));
        }

        // ================================================================== reactive refresh
        void RefreshAll()
        {
            if (!IsOpen) return;
            RefreshHeader();
            RefreshCards();
            RefreshFooter();
        }

        void OnProfileChanged() => RefreshAll();
        void OnBalance(int _) => RefreshAll();
        void OnLanguage() => RefreshAll();

        void Play(Sfx s) { if (audioManager != null) audioManager.Play(s); }

        static void Restyle(TMP_Text t, string style) { var tag = t != null ? t.GetComponent<UITypography>() : null; if (tag != null) tag.Restyle(style); }
    }
}

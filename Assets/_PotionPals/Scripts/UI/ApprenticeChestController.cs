using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>Presentation states of the phase completion reward screen (no reward logic lives in any of them).</summary>
    public enum PhaseRewardState { Hidden, Entrance, Idle, Anticipation, Opening, RewardFlying, ChestDissolving, Summary, Completed }

    /// <summary>
    /// Phase completion reward screen (the Apprentice Chest at the end of phase 1).
    /// Tap the chest → the claim is COMMITTED first (one atomic save, idempotent by reward id) → anticipation → the chest
    /// opens → every reward (title badge first, then the boosters) is summoned from INSIDE the chest and flies on its own
    /// curved path to its slot in the middle of the screen → the chest dissolves into magic dust and is gone → final
    /// summary (title, reward cards, "collected" line, CONTINUE). The animation only presents what the save already holds:
    /// killing the app, skipping or closing mid-animation can never lose or duplicate the reward.
    /// Unscaled time, pooled visuals (no GameObject created or destroyed after the first show).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class ApprenticeChestController : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [Tooltip("Legacy header banner (kept inactive).")]
        [SerializeField] private RectTransform titleRoot;
        [SerializeField] private RectTransform chest;
        [SerializeField] private Image chestImage;
        [SerializeField] private Sprite closedSprite;
        [SerializeField] private Sprite openSprite;
        [SerializeField] private Image chestGlow;
        [SerializeField] private Image flash;
        [SerializeField] private Button chestButton;
        [SerializeField] private TextMeshProUGUI prompt;
        [Tooltip("Legacy reward panel / items / badge (kept inactive: the summary below replaces them).")]
        [SerializeField] private CanvasGroup rewardsGroup;
        [SerializeField] private RectTransform[] rewardItems = new RectTransform[0];
        [SerializeField] private RectTransform badge;
        [SerializeField] private RectTransform continueRoot;
        [SerializeField] private Button continueButton;
        [SerializeField] private ParticleSystem confetti;
        [SerializeField] private AudioManager audioManager;

        [Header("Header")]
        [SerializeField] private TextMeshProUGUI phaseLabel;
        [SerializeField] private TextMeshProUGUI heading;
        [SerializeField] private TextMeshProUGUI phaseName;
        [SerializeField, Min(1)] private int phaseNumber = 1;

        [Header("Chest staging")]
        [Tooltip("Inside the open chest: every reward is summoned from here.")]
        [SerializeField] private RectTransform rewardSpawnPoint;
        [SerializeField] private Image chestInnerGlow;

        [Header("Title")]
        [SerializeField] private RectTransform titleBadge;
        [SerializeField] private Image titleBadgeIcon;
        [SerializeField] private Image titleHalo;
        [SerializeField] private Image titleRing;
        [SerializeField] private TextMeshProUGUI newTitleLabel;
        [SerializeField] private TextMeshProUGUI titleName;
        [SerializeField] private TextMeshProUGUI titleDescription;

        [Header("Rewards")]
        [SerializeField] private TextMeshProUGUI rewardsLabel;
        [SerializeField] private RectTransform cardsRow;
        [SerializeField] private RewardCardView cardPrefab;
        [SerializeField] private float cardSpacing = 290f;
        [SerializeField] private int cardsPerRow = 3;
        [SerializeField] private TextMeshProUGUI collectedLabel;
        [Tooltip("Undo, Shuffle, Magic Match icons (BoosterType order).")]
        [SerializeField] private Sprite[] boosterIcons = new Sprite[3];
        [SerializeField] private TextMeshProUGUI continueLabel;

        [Header("Presentation")]
        [Tooltip("Flying rewards (above everything, never masked).")]
        [SerializeField] private RectTransform flyLayer;
        [SerializeField] private RectTransform fxLayer;
        [SerializeField] private Sprite sparkleSprite;
        [SerializeField] private Material sparkleMaterial;
        [SerializeField] private Button skipButton;
        [SerializeField] private float flightDuration = 0.7f;
        [SerializeField] private float launchStagger = 0.17f;

        /// <summary>Commits the reward. Must return true only once per reward id (already claimed → false).</summary>
        public Func<bool> ClaimHandler { get; set; }
        public event Action Continue;

        public bool IsVisible { get; private set; }
        public bool Opened { get; private set; }
        public int ClaimAttempts { get; private set; }
        public PhaseRewardState State { get; private set; } = PhaseRewardState.Hidden;
        public Button ChestButton => chestButton;
        public Button ContinueButton => continueButton;
        public bool ChestGone => chest != null && !chest.gameObject.activeSelf;
        public bool HasTitle => _hasTitle;
        public int RewardCount => _rewards.Count;
        public IReadOnlyList<RewardCardView> Cards => _cards;
        public int ActiveFlyers { get { int n = 0; foreach (var f in _flyers) if (f != null && f.gameObject.activeSelf) n++; return n; } }
        public int ActiveSparkles { get { int n = 0; foreach (var s in _sparkles) if (s != null && s.gameObject.activeSelf) n++; return n; } }

        private struct Reward { public Sprite icon; public int amount; public string name; }
        private readonly List<Reward> _rewards = new List<Reward>(6);
        private readonly List<RewardCardView> _cards = new List<RewardCardView>(6);
        private readonly List<Image> _flyers = new List<Image>(8);
        private readonly List<Image> _sparkles = new List<Image>(48);
        private readonly List<Tween> _loops = new List<Tween>(8);
        private int _nextSparkle;
        private bool _hasTitle, _prepared, _continued;

        private Sequence _seq;
        private Vector2 _chestPos;
        private Vector3 _chestScale = Vector3.one;

        private const int FlyerPool = 8, SparklePool = 48;
        private static readonly Color Gold = new Color(1f, 0.84f, 0.42f, 1f), Lilac = new Color(0.82f, 0.62f, 1f, 1f), Cream = new Color(1f, 0.95f, 0.82f, 1f);

        private void Awake()
        {
            if (group == null) group = GetComponent<CanvasGroup>();
            _chestPos = chest.anchoredPosition;
            chestButton.onClick.AddListener(Open);
            continueButton.onClick.AddListener(() =>
            {
                if (!Opened || _continued) return; // the reward was committed on the chest tap: CONTINUE never skips it
                _continued = true;
                if (State != PhaseRewardState.Completed) FinishPresentation();
                audioManager?.Play(Sfx.Click);
                Continue?.Invoke();
            });
            if (skipButton != null) skipButton.onClick.AddListener(() => { if (Opened) Skip(); });
        }

        private void OnDisable() { KillAll(); ReleaseVisuals(); }

        // ================================================================== show / open
        public void Show(bool alreadyClaimed)
        {
            Prepare();
            IsVisible = true;
            _continued = false;
            Opened = false;
            gameObject.SetActive(true);
            KillAll(); ReleaseVisuals();
            BuildRewards();
            LayoutCards();
            ApplyTexts();

            group.alpha = 0f; group.blocksRaycasts = true; group.interactable = true;
            if (titleRoot != null) titleRoot.gameObject.SetActive(false);
            if (rewardsGroup != null) rewardsGroup.gameObject.SetActive(false);
            if (badge != null) badge.gameObject.SetActive(false);

            chest.gameObject.SetActive(true);
            chestImage.sprite = closedSprite;
            SetAlpha(chestImage, 1f);
            chest.localScale = Vector3.zero; chest.localRotation = Quaternion.identity; chest.anchoredPosition = _chestPos;
            if (chestGlow != null) { chestGlow.gameObject.SetActive(true); SetAlpha(chestGlow, 0f); }
            if (chestInnerGlow != null) SetAlpha(chestInnerGlow, 0f);
            flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, 0f);
            prompt.alpha = 0f;
            chestButton.interactable = true;
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            SetTextAlpha(0f, phaseLabel, heading, phaseName, newTitleLabel, titleName, titleDescription, rewardsLabel, collectedLabel);
            if (titleBadge != null) { titleBadge.gameObject.SetActive(_hasTitle); titleBadge.localScale = Vector3.zero; }
            if (titleHalo != null) SetAlpha(titleHalo, 0f);
            if (titleRing != null) SetAlpha(titleRing, 0f);
            foreach (var c in _cards) c.Conceal();
            continueRoot.localScale = Vector3.zero;

            State = PhaseRewardState.Entrance;
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(group.DOFade(1f, 0.3f))                                                               // background fade in
                .Insert(0.08f, FadeText(phaseLabel, 0.25f)).Insert(0.08f, Pop(phaseLabel?.rectTransform, 0.8f, 0.3f))
                .Insert(0.16f, FadeText(heading, 0.25f)).Insert(0.16f, Pop(heading?.rectTransform, 0.7f, 0.35f))
                .Insert(0.26f, FadeText(phaseName, 0.25f))
                .Insert(0.22f, chest.DOScale(1f, 0.55f).SetEase(Ease.OutBack, 1.35f))                         // gentle overshoot
                .InsertCallback(0.22f, () => audioManager?.Play(Sfx.Popup, 0.7f))
                .Insert(0.3f, chestGlow != null ? chestGlow.DOFade(0.55f, 0.5f) : Empty())                       // light under the chest
                .InsertCallback(0.6f, () => Burst(WorldOf(chest), 8, 220f, Gold, 0.55f))                      // golden sparkles
                .Insert(0.75f, FadeText(prompt, 0.3f))
                .OnComplete(() =>
                {
                    State = PhaseRewardState.Idle;
                    StartChestIdle();
                    if (alreadyClaimed) Open(); // resumed after the claim was saved: just show what was received
                });
        }

        /// <summary>Tap on the chest (double taps and repeated callbacks are ignored).</summary>
        public void Open()
        {
            if (Opened || !IsVisible) return;
            Opened = true;
            chestButton.interactable = false;
            ClaimAttempts++;
            ClaimHandler?.Invoke(); // commit before any animation (idempotent: false when already claimed)
            BuildRewards();         // present exactly what the save now holds
            LayoutCards();
            ApplyTexts();
            if (skipButton != null) skipButton.gameObject.SetActive(true);

            KillAll();
            chest.localScale = Vector3.one; chest.anchoredPosition = _chestPos;
            var chestWorld = WorldOf(chest);
            float t = 0f;
            State = PhaseRewardState.Anticipation;
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            // --- anticipation (0.3 s): wobble, squash, the rim and the glow charge up, energy gathers into the chest
            _seq.Insert(t, DOTween.To(() => prompt.alpha, a => prompt.alpha = a, 0f, 0.15f))
                .Insert(t, chest.DOShakeRotation(0.3f, new Vector3(0f, 0f, 7f), 18, 0f))
                .Insert(t, chest.DOScale(new Vector3(1.07f, 0.93f, 1f), 0.3f).SetEase(Ease.InQuad))
                .Insert(t, chestGlow != null ? chestGlow.DOFade(1f, 0.3f) : Empty())
                .InsertCallback(t, () => { audioManager?.Play(Sfx.ChestCharge); Converge(chestWorld, 8, 300f); });
            t += 0.3f;
            // --- opening (0.45 s): lid open (Closed → Open sprite under a short golden flash), recoil, inner light, stars rise
            _seq.InsertCallback(t, () =>
                {
                    State = PhaseRewardState.Opening;
                    chestImage.sprite = openSprite;
                    chest.localRotation = Quaternion.identity;
                    audioManager?.Play(Sfx.ChestOpen);
                    Haptics.Play(Haptics.Strength.Medium);
                    if (confetti != null) { confetti.Clear(true); confetti.Play(true); }
                    Burst(WorldOf(rewardSpawnPoint), 12, 360f, Gold, 0.75f, upward: true);
                })
                .Insert(t, flash.DOFade(0.55f, 0.06f)).Insert(t + 0.06f, flash.DOFade(0f, 0.35f))
                .Insert(t, chest.DOScale(new Vector3(0.94f, 1.1f, 1f), 0.12f).SetEase(Ease.OutQuad))
                .Insert(t + 0.12f, chest.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f))
                .Insert(t, chestInnerGlow != null ? chestInnerGlow.DOFade(1f, 0.2f) : Empty())
                .Insert(t, chestInnerGlow != null ? chestInnerGlow.rectTransform.DOScale(1.15f, 0.45f).From(0.6f).SetEase(Ease.OutBack) : Empty());
            t += 0.3f;
            // --- rewards are summoned from inside the chest, one after another, each on its own curve
            _seq.InsertCallback(t, () => State = PhaseRewardState.RewardFlying);
            int slot = 0;
            if (_hasTitle) { int s = slot; _seq.InsertCallback(t, () => Launch(-1, s)); slot++; }
            for (int i = 0; i < _rewards.Count; i++) { int idx = i, s = slot; _seq.InsertCallback(t + slot * launchStagger, () => Launch(idx, s)); slot++; }
            float lastLaunch = t + Mathf.Max(0, slot - 1) * launchStagger;
            // --- chest dissolve once everything has left it (rewards keep flying meanwhile)
            float d = lastLaunch + 0.18f;
            _seq.InsertCallback(d, () => { State = PhaseRewardState.ChestDissolving; audioManager?.Play(Sfx.Smoke, 0.6f); })
                .Insert(d, chestInnerGlow != null ? chestInnerGlow.DOFade(0f, 0.25f) : Empty())
                .Insert(d, chest.DOAnchorPosY(_chestPos.y + 24f, 0.45f).SetEase(Ease.OutSine))
                .Insert(d + 0.1f, chest.DOScale(0.78f, 0.35f).SetEase(Ease.InQuad))
                .Insert(d + 0.1f, chestImage.DOFade(0f, 0.35f))
                .Insert(d + 0.1f, chestGlow != null ? chestGlow.DOFade(0f, 0.35f) : Empty())
                .InsertCallback(d + 0.15f, () => { var w = WorldOf(chest); Burst(w, 10, 280f, Gold, 0.7f); Burst(w, 8, 340f, Lilac, 0.8f); })
                .InsertCallback(d + 0.47f, HideChest);
            // --- summary: labels, collected line, CONTINUE
            float s0 = Mathf.Max(d + 0.5f, lastLaunch + flightDuration + 0.05f);
            _seq.InsertCallback(s0, () => State = PhaseRewardState.Summary)
                .Insert(s0, FadeText(rewardsLabel, 0.3f))
                .Insert(s0 + 0.15f, collectedLabel != null && collectedLabel.gameObject.activeSelf ? FadeText(collectedLabel, 0.3f) : Empty())
                .Insert(s0 + 0.2f, continueRoot.DOScale(1f, 0.35f).SetEase(Ease.OutBack, 2f))
                .OnComplete(() => { State = PhaseRewardState.Completed; if (skipButton != null) skipButton.gameObject.SetActive(false); StartSummaryIdle(); });
        }

        /// <summary>Fast-forward: the final summary at once (the reward was committed on the tap; nothing is granted here).</summary>
        public void Skip()
        {
            if (!IsVisible) return;
            if (!Opened) { if (_seq != null && _seq.IsActive()) _seq.Complete(true); return; }
            if (State == PhaseRewardState.Completed) return;
            FinishPresentation();
        }

        public void Hide()
        {
            if (!IsVisible) return;
            IsVisible = false;
            KillAll(); ReleaseVisuals();
            State = PhaseRewardState.Hidden;
            group.interactable = false;
            group.DOFade(0f, 0.25f).SetUpdate(true).SetLink(gameObject).OnComplete(() => gameObject.SetActive(false));
        }

        public void HideImmediate()
        {
            KillAll(); ReleaseVisuals();
            IsVisible = false;
            State = PhaseRewardState.Hidden;
            gameObject.SetActive(false);
        }

        // ================================================================== rewards (from the save, never invented)
        private void BuildRewards()
        {
            _rewards.Clear();
            var p = PlayerProgressService.Load();
            foreach (var t in BoosterLogic.All)
            {
                int i = (int)t;
                _rewards.Add(new Reward
                {
                    icon = boosterIcons != null && i >= 0 && i < boosterIcons.Length ? boosterIcons[i] : null,
                    amount = ProgressRules.ApprenticeRewardCharges,
                    name = Loc.T(t == BoosterType.Undo ? "booster_undo" : t == BoosterType.Shuffle ? "booster_shuffle" : "reward_name_magic"),
                });
            }
            // the chest's title: the Apprentice Wizard badge (granted by this very claim)
            _hasTitle = titleBadge != null && (p.apprenticeBadgeUnlocked || !p.HasClaimed(ProgressRules.ApprenticeRewardId));
            if (collectedLabel != null) collectedLabel.gameObject.SetActive(p.HasClaimed(ProgressRules.ApprenticeRewardId));
        }

        private void ApplyTexts()
        {
            SetText(phaseLabel, Loc.T("phase_completed"));
            SetText(heading, Loc.T("phase_rewards"));
            SetText(phaseName, Loc.T("phase_n", phaseNumber));
            SetText(prompt, Loc.T("phase_chest_tap"));
            SetText(newTitleLabel, Loc.T("title_new"));
            SetText(titleName, Loc.T("title_apprentice"));
            SetText(titleDescription, Loc.T("title_apprentice_desc"));
            SetText(rewardsLabel, Loc.T("rewards_yours"));
            SetText(collectedLabel, Loc.T("rewards_collected"));
            SetText(continueLabel, Loc.T("btn_continue"));
        }

        /// <summary>One card per reward, centred: a single row of up to <see cref="cardsPerRow"/>, more rows below.</summary>
        private void LayoutCards()
        {
            if (cardPrefab == null || cardsRow == null) return;
            while (_cards.Count < _rewards.Count)
            {
                var c = Instantiate(cardPrefab, cardsRow);
                c.name = "PhaseRewardCard_" + _cards.Count;
                _cards.Add(c);
            }
            int perRow = Mathf.Max(1, cardsPerRow), rows = Mathf.Max(1, Mathf.CeilToInt(_rewards.Count / (float)perRow));
            float rowH = cardPrefab.Rect.rect.height + 30f;
            for (int i = 0; i < _cards.Count; i++)
            {
                var c = _cards[i];
                bool on = i < _rewards.Count;
                c.gameObject.SetActive(on);
                if (!on) continue;
                int row = i / perRow, inRow = Mathf.Min(perRow, _rewards.Count - row * perRow), col = i % perRow;
                c.Rect.anchorMin = c.Rect.anchorMax = new Vector2(0.5f, 0.5f);
                c.Rect.anchoredPosition = new Vector2((col - (inRow - 1) * 0.5f) * cardSpacing, ((rows - 1) * 0.5f - row) * rowH);
                c.Set(_rewards[i].icon, _rewards[i].amount, _rewards[i].name);
            }
        }

        // ================================================================== reward flight
        /// <summary>Summons reward <paramref name="index"/> (-1 = the title badge) from inside the chest to its slot.</summary>
        private void Launch(int index, int order)
        {
            var flyer = NextFlyer();
            if (flyer == null) return;
            bool title = index < 0;
            RectTransform target = title ? titleBadge : _cards[index].IconRect;
            if (target == null) return;
            flyer.sprite = title ? (titleBadgeIcon != null ? titleBadgeIcon.sprite : null) : _rewards[index].icon;
            flyer.preserveAspect = true;
            var rt = flyer.rectTransform;
            var size = title ? titleBadge.rect.size : target.rect.size;
            rt.sizeDelta = size;
            flyer.gameObject.SetActive(true);
            rt.SetAsLastSibling();

            Vector3 p0 = WorldOf(rewardSpawnPoint), p2 = WorldOf(target);
            // its own arc: alternating sides, higher for the title; the control point sits above the chest's mouth
            float side = title ? 0f : ((order % 2 == 0 ? -1f : 1f) * (140f + 40f * (order / 2)));
            var up = flyLayer.TransformVector(new Vector3(side, title ? 620f : 480f, 0f));
            Vector3 p1 = Vector3.Lerp(p0, p2, 0.35f) + up;
            rt.position = p0;
            rt.localScale = Vector3.one * 0.3f;
            float spin = title ? 0f : (order % 2 == 0 ? -22f : 22f);
            rt.localRotation = Quaternion.Euler(0f, 0f, spin);
            float lastTrail = 0f;
            float duration = title ? flightDuration + 0.1f : flightDuration;
            audioManager?.Play(Sfx.MatchSparkle, 0.55f, 0.05f * order);

            var fly = DOTween.To(() => 0f, u =>
                {
                    float a = 1f - u;
                    rt.position = a * a * p0 + 2f * a * u * p1 + u * u * p2;   // quadratic Bézier
                    if (u - lastTrail >= 0.06f && u < 0.93f) { lastTrail = u; Trail(rt.position, title); } // by progress: same trail at any frame rate
                }, 1f, duration).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
            var seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Join(fly)
                .Join(rt.DOScale(1.12f, duration * 0.8f).SetEase(Ease.OutQuad))
                .Join(rt.DOLocalRotate(Vector3.zero, duration).SetEase(Ease.OutQuad))
                .Append(rt.DOScale(1f, 0.14f).SetEase(Ease.OutBack, 2f))                           // overshoot, settle
                .OnComplete(() => Arrive(index, order, flyer));
            _loops.Add(seq);
        }

        private void Arrive(int index, int order, Image flyer)
        {
            if (flyer != null) flyer.gameObject.SetActive(false); // the slot takes over: never two copies of one icon
            if (index < 0) { RevealTitle(true); return; }
            if (index >= _cards.Count) return;
            var card = _cards[index];
            card.Reveal(true);
            Burst(WorldOf(card.IconRect), 6, 120f, Gold, 0.45f);
            audioManager?.Play(Sfx.RewardReveal, 0.7f, 0.06f * order); // rising pitch: a sense of progression
            Haptics.Play(Haptics.Strength.Light);
        }

        private void RevealTitle(bool animate)
        {
            if (!_hasTitle || titleBadge == null) return;
            titleBadge.gameObject.SetActive(true);
            if (!animate)
            {
                titleBadge.localScale = Vector3.one;
                if (titleHalo != null) SetAlpha(titleHalo, 0.75f);
                if (titleRing != null) { SetAlpha(titleRing, 0f); titleRing.rectTransform.localScale = Vector3.one; }
                SetTextAlpha(1f, newTitleLabel, titleName, titleDescription);
                return;
            }
            var s = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(titleBadge.DOScale(1f, 0.4f).From(0.55f).SetEase(Ease.OutBack, 2f))
                .Join(titleHalo != null ? titleHalo.DOFade(0.75f, 0.35f) : Empty())
                .Join(titleRing != null ? titleRing.DOFade(0.9f, 0.12f) : Empty())
                .Join(titleRing != null ? titleRing.rectTransform.DOScale(1.6f, 0.6f).From(0.6f).SetEase(Ease.OutCubic) : Empty())
                .Insert(0.25f, titleRing != null ? titleRing.DOFade(0f, 0.4f) : Empty())
                .Insert(0.15f, FadeText(newTitleLabel, 0.3f))
                .Insert(0.15f, Pop(newTitleLabel?.rectTransform, 0.85f, 0.3f))
                .Insert(0.3f, FadeText(titleName, 0.3f))
                .Insert(0.45f, FadeText(titleDescription, 0.3f));
            _loops.Add(s);
            Burst(WorldOf(titleBadge), 12, 300f, Gold, 0.8f);
            Burst(WorldOf(titleBadge), 6, 220f, Lilac, 0.7f);
            audioManager?.Play(Sfx.BoosterUnlock, 0.8f);
            Haptics.Play(Haptics.Strength.Medium);
        }

        private void HideChest()
        {
            chest.gameObject.SetActive(false); // gone for good: no faded ghost, it never sat in a layout group
            if (chestGlow != null) chestGlow.gameObject.SetActive(false);
        }

        /// <summary>Final state at once (skip, early CONTINUE): chest gone, title + every card shown, nothing in flight.</summary>
        private void FinishPresentation()
        {
            KillAll(); ReleaseVisuals();
            HideChest();
            prompt.alpha = 0f;
            flash.color = new Color(flash.color.r, flash.color.g, flash.color.b, 0f);
            SetTextAlpha(1f, phaseLabel, heading, phaseName, rewardsLabel);
            if (phaseLabel != null) phaseLabel.rectTransform.localScale = Vector3.one;
            if (heading != null) heading.rectTransform.localScale = Vector3.one;
            if (collectedLabel != null && collectedLabel.gameObject.activeSelf) collectedLabel.alpha = 1f;
            group.alpha = 1f;
            RevealTitle(false);
            for (int i = 0; i < _rewards.Count && i < _cards.Count; i++) _cards[i].Reveal(false);
            continueRoot.localScale = Vector3.one;
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            State = PhaseRewardState.Completed;
            StartSummaryIdle();
        }

        // ================================================================== idle loops
        private void StartChestIdle()
        {
            _loops.Add(chest.DOAnchorPosY(_chestPos.y + 12f, 1.3f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
            if (chestGlow != null) _loops.Add(chestGlow.DOFade(0.85f, 1.3f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
            _loops.Add(DOVirtual.DelayedCall(0.45f, () => Ambient(WorldOf(chest), 230f)).SetLoops(-1).SetUpdate(true).SetLink(gameObject));
        }

        private void StartSummaryIdle()
        {
            if (_hasTitle && titleHalo != null)
                _loops.Add(titleHalo.DOFade(0.45f, 1.4f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
            if (_hasTitle && titleHalo != null)
                _loops.Add(titleHalo.rectTransform.DOLocalRotate(new Vector3(0f, 0f, -360f), 14f, RotateMode.FastBeyond360).SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true).SetLink(gameObject));
            for (int i = 0; i < _rewards.Count && i < _cards.Count; i++) { var tw = _cards[i].Shine(0.3f * i); if (tw != null) _loops.Add(tw); }
            _loops.Add(continueRoot.DOScale(1.04f, 0.85f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
            if (_hasTitle) _loops.Add(DOVirtual.DelayedCall(0.8f, () => Ambient(WorldOf(titleBadge), 200f)).SetLoops(-1).SetUpdate(true).SetLink(gameObject));
        }

        // ================================================================== pooled visuals
        private void Prepare()
        {
            if (_prepared) return;
            _prepared = true;
            if (flyLayer != null)
                for (int i = 0; i < FlyerPool; i++) _flyers.Add(NewImage("Flyer_" + i, flyLayer, null));
            if (fxLayer != null)
                for (int i = 0; i < SparklePool; i++) _sparkles.Add(NewImage("Sparkle_" + i, fxLayer, sparkleMaterial));
        }

        private static Image NewImage(string name, RectTransform parent, Material m)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            if (m != null) img.material = m;
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            go.SetActive(false);
            return img;
        }

        private Image NextFlyer() { foreach (var f in _flyers) if (!f.gameObject.activeSelf) return f; return null; }

        private Image NextSparkle()
        {
            if (_sparkles.Count == 0) return null;
            var s = _sparkles[_nextSparkle];
            _nextSparkle = (_nextSparkle + 1) % _sparkles.Count;
            s.rectTransform.DOKill();
            s.DOKill();
            return s;
        }

        private void Spark(Vector3 world, Vector3 toWorld, float size, Color c, float life)
        {
            var s = NextSparkle();
            if (s == null) return;
            s.sprite = sparkleSprite;
            var rt = s.rectTransform;
            rt.sizeDelta = new Vector2(size, size);
            rt.position = world;
            rt.localScale = Vector3.one * 0.4f;
            rt.localRotation = Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 90f));
            s.color = c;
            s.gameObject.SetActive(true);
            rt.DOMove(toWorld, life).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(s.gameObject);
            rt.DOScale(1f, life * 0.35f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(s.gameObject);
            s.DOFade(0f, life * 0.6f).SetDelay(life * 0.4f).SetUpdate(true).SetLink(s.gameObject)
                .OnComplete(() => s.gameObject.SetActive(false));
        }

        private void Burst(Vector3 world, int n, float radius, Color c, float life, bool upward = false)
        {
            for (int i = 0; i < n; i++)
            {
                float ang = upward ? Mathf.Lerp(25f, 155f, (i + UnityEngine.Random.value * 0.6f) / n) : (360f * i / n + UnityEngine.Random.Range(-12f, 12f));
                float r = radius * UnityEngine.Random.Range(0.55f, 1f);
                var off = fxLayer != null ? fxLayer.TransformVector(new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad) * r, Mathf.Sin(ang * Mathf.Deg2Rad) * r, 0f)) : Vector3.zero;
                Spark(world, world + off, UnityEngine.Random.Range(26f, 46f), i % 3 == 0 ? Cream : c, life);
            }
        }

        private void Converge(Vector3 world, int n, float radius)
        {
            for (int i = 0; i < n; i++)
            {
                float ang = 360f * i / n;
                var off = fxLayer != null ? fxLayer.TransformVector(new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad) * radius, Mathf.Sin(ang * Mathf.Deg2Rad) * radius, 0f)) : Vector3.zero;
                Spark(world + off, world, 34f, i % 2 == 0 ? Gold : Lilac, 0.3f);
            }
        }

        private void Trail(Vector3 world, bool title)
        {
            var jitter = fxLayer != null ? fxLayer.TransformVector(new Vector3(UnityEngine.Random.Range(-14f, 14f), UnityEngine.Random.Range(-24f, -6f), 0f)) : Vector3.zero;
            Spark(world, world + jitter, title ? 34f : 26f, UnityEngine.Random.value < 0.5f ? Gold : Lilac, 0.45f);
        }

        private void Ambient(Vector3 world, float radius)
        {
            float ang = UnityEngine.Random.Range(0f, 360f), r = radius * UnityEngine.Random.Range(0.6f, 1f);
            var from = world + (fxLayer != null ? fxLayer.TransformVector(new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad) * r, Mathf.Sin(ang * Mathf.Deg2Rad) * r, 0f)) : Vector3.zero);
            var to = from + (fxLayer != null ? fxLayer.TransformVector(new Vector3(0f, 40f, 0f)) : Vector3.zero);
            Spark(from, to, UnityEngine.Random.Range(20f, 32f), UnityEngine.Random.value < 0.6f ? Gold : Cream, 1.1f);
        }

        private void ReleaseVisuals()
        {
            foreach (var f in _flyers) if (f != null) { f.rectTransform.DOKill(); f.gameObject.SetActive(false); }
            foreach (var s in _sparkles) if (s != null) { s.rectTransform.DOKill(); s.DOKill(); s.gameObject.SetActive(false); }
            if (confetti != null) confetti.Clear(true);
        }

        private void KillAll()
        {
            _seq?.Kill();
            foreach (var l in _loops) l?.Kill();
            _loops.Clear();
            if (chest != null) chest.DOKill();
            if (chestGlow != null) chestGlow.DOKill();
            if (chestInnerGlow != null) { chestInnerGlow.DOKill(); chestInnerGlow.rectTransform.DOKill(); }
            if (chestImage != null) chestImage.DOKill();
            if (titleBadge != null) titleBadge.DOKill();
            if (titleHalo != null) { titleHalo.DOKill(); titleHalo.rectTransform.DOKill(); }
            if (titleRing != null) { titleRing.DOKill(); titleRing.rectTransform.DOKill(); }
            if (continueRoot != null) continueRoot.DOKill();
            foreach (var c in _cards) if (c != null) c.Kill();
        }

        // ================================================================== helpers
        private Vector3 WorldOf(RectTransform rt) => rt != null ? rt.TransformPoint(rt.rect.center) : transform.position;
        private static void SetAlpha(Graphic g, float a) { if (g == null) return; var c = g.color; c.a = a; g.color = c; }
        private static void SetText(TextMeshProUGUI t, string s) { if (t != null) t.text = UIText.Normalize(s); }
        private static void SetTextAlpha(float a, params TextMeshProUGUI[] texts) { foreach (var t in texts) if (t != null) t.alpha = a; }
        private static Tween FadeText(TextMeshProUGUI t, float d) => t == null ? Empty() : DOTween.To(() => t.alpha, a => t.alpha = a, 1f, d);
        private static Tween Pop(RectTransform rt, float from, float d) => rt == null ? Empty() : rt.DOScale(1f, d).From(from).SetEase(Ease.OutBack, 1.8f);
        /// <summary>Stand-in for an optional tween (Sequence.Insert / Join refuse null).</summary>
        private static Tween Empty() => DOTween.Sequence();
    }
}

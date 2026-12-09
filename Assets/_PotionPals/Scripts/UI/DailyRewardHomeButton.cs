using System;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Daily gift on Home. Available: red "!" badge, FREE tag, gentle bob + glow (attention, not spam).
    /// Claimed: HH:mm:ss to the next reward day, computed from the real clock every visible second (not Time.deltaTime).
    /// Auto-opens the panel once per reward day, only on Home after its transition, with no other modal on screen and
    /// never during the tutorial or a level.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyRewardHomeButton : MonoBehaviour
    {
        [SerializeField] private DailyRewardConfig config;
        [SerializeField] private DailyRewardPanel panel;
        [SerializeField] private GameFlowController flow;
        [SerializeField] private CanvasGroup homeScreen;
        [SerializeField] private Button button;
        [SerializeField] private CanvasGroup visual;
        [SerializeField] private RectTransform giftIcon;
        [SerializeField] private Image glow;
        [SerializeField] private GameObject badge;
        [SerializeField] private GameObject freeTag;
        [SerializeField] private TextMeshProUGUI freeLabel;
        [SerializeField] private GameObject timerTag;
        [SerializeField] private TextMeshProUGUI timerLabel;
        [Tooltip("Screens that must not be covered by an auto-opened panel (victory, reward chest …).")]
        [SerializeField] private GameObject[] blockers = new GameObject[0];
        [Tooltip("Popups that block the auto-open while open.")]
        [SerializeField] private UIPopup[] modals = new UIPopup[0];

        public DailyRewardStatus Status { get; private set; } = DailyRewardStatus.Locked;
        public bool Visible => visual != null && visual.alpha > 0.5f;
        public bool BadgeVisible => badge != null && badge.activeSelf;
        public bool TimerVisible => timerTag != null && timerTag.activeSelf;
        public string TimerText => timerLabel != null ? timerLabel.text : "";

        /// <summary>Reward day already auto-opened this session (re-entering Home never re-pops it).</summary>
        private static long s_AutoOpenedDay = long.MinValue;
        private long _second = -1;
        private bool _armed;
        private float _armAt;
        private bool _attention;
        private Vector2 _giftHome;      // built position of the gift (centred on the pedestal); the bob plays around it

        private void Awake()
        {
            if (giftIcon != null) _giftHome = giftIcon.anchoredPosition;
            if (button != null) button.onClick.AddListener(() => { if (panel != null) panel.Open(); });
            DailyRewardService.Changed += Refresh;
            Loc.Changed += Refresh;
            if (flow != null) flow.StateChanged += OnFlowState;
        }

        private void OnDestroy()
        {
            DailyRewardService.Changed -= Refresh;
            Loc.Changed -= Refresh;
            if (flow != null) flow.StateChanged -= OnFlowState;
            StopAttention();
        }

        private void OnEnable() { Refresh(); Arm(); }
        private void OnDisable() => StopAttention();

        private void OnApplicationFocus(bool focus) { if (focus) Resume(); }
        private void OnApplicationPause(bool paused) { if (!paused) Resume(); }

        private void Resume()
        {
            if (!isActiveAndEnabled) return;
            DailyRewardService.Observe();
            Refresh();
            Arm();
        }

        private void OnFlowState(FlowState s)
        {
            if (s != FlowState.Home) return;
            Refresh();
            Arm();
        }

        private void Arm(float delay = -1f)
        {
            _armed = true;
            _armAt = Time.unscaledTime + (delay >= 0f ? delay : config != null ? config.autoOpenDelay : 1f);
        }

        private void Update()
        {
            long sec = DailyRewardService.Now.Ticks / TimeSpan.TicksPerSecond;
            if (sec != _second) { _second = sec; Tick(); }
            if (_armed && Time.unscaledTime >= _armAt) TryAutoOpen();
        }

        private void Tick()
        {
            if (config == null) return;
            var s = DailyRewardService.GetStatus(config);
            if (s != Status) { Refresh(); return; } // midnight passed: badge back, countdown gone
            if (timerTag != null && timerTag.activeSelf && timerLabel != null)
                timerLabel.text = DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(DailyRewardService.Now, config.resetUtcOffsetMinutes));
        }

        public void Refresh()
        {
            if (config == null) return;
            var p = PlayerProgressService.Load();
            Status = DailyRewardRules.Status(p, config, DailyRewardService.Now);
            bool unlocked = Status != DailyRewardStatus.Locked;
            if (visual != null) { visual.alpha = unlocked ? 1f : 0f; visual.blocksRaycasts = unlocked; visual.interactable = unlocked; }
            bool ready = unlocked && (Status == DailyRewardStatus.Available || p.dailyRewards.pendingReveal);
            if (badge != null) badge.SetActive(ready);
            if (freeTag != null) freeTag.SetActive(ready);
            if (freeLabel != null) freeLabel.text = Loc.T("daily_free");
            if (timerTag != null) timerTag.SetActive(unlocked && !ready);
            if (timerTag != null && timerTag.activeSelf && timerLabel != null)
                timerLabel.text = DailyRewardRules.FormatCountdown(DailyRewardRules.TimeUntilReset(DailyRewardService.Now, config.resetUtcOffsetMinutes));
            if (ready) StartAttention(); else StopAttention();
        }

        private void StartAttention()
        {
            if (_attention || giftIcon == null || !isActiveAndEnabled) return;
            _attention = true;
            giftIcon.DOKill(true);
            giftIcon.anchoredPosition = _giftHome + new Vector2(0f, -5f);
            giftIcon.DOAnchorPosY(_giftHome.y + 5f, 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
            giftIcon.DOLocalRotate(new Vector3(0f, 0f, 4f), 1.3f).From(new Vector3(0f, 0f, -4f)).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
            if (glow != null)
            {
                glow.DOKill();
                glow.color = new Color(1f, 0.82f, 0.45f, 0.35f);
                glow.DOFade(0.75f, 1.1f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
            }
        }

        private void StopAttention()
        {
            _attention = false;
            if (giftIcon != null) { giftIcon.DOKill(); giftIcon.anchoredPosition = _giftHome; giftIcon.localRotation = Quaternion.identity; }
            if (glow != null) { glow.DOKill(); glow.color = new Color(1f, 0.82f, 0.45f, 0.18f); } // faint ambient glow only
        }

        /// <summary>Opens the panel by itself when it is safe; otherwise re-checks a moment later while the player stays on Home.</summary>
        private void TryAutoOpen()
        {
            _armed = false;
            if (config == null || panel == null || !config.autoOpen || panel.IsOpen) return;
            var p = PlayerProgressService.Load();
            var status = DailyRewardRules.Status(p, config, DailyRewardService.Now);
            if (status != DailyRewardStatus.Available && !p.dailyRewards.pendingReveal) return;
            long today = DailyRewardRules.DayKey(DailyRewardService.Now, config.resetUtcOffsetMinutes);
            if (s_AutoOpenedDay == today) return;
            if (flow != null && flow.State != FlowState.Home) return;           // never during a level (re-armed on Home)
            if (!HomeReady()) { Arm(1f); return; }                              // transition / tutorial / another modal: wait
            s_AutoOpenedDay = today;
            if (!p.dailyRewards.introduced) DailyRewardService.MarkIntroduced();
            panel.Open();
        }

        private bool HomeReady()
        {
            if (homeScreen != null && (!homeScreen.gameObject.activeInHierarchy || homeScreen.alpha < 0.99f || !homeScreen.interactable)) return false;
            foreach (var b in blockers) if (b != null && b.activeInHierarchy) return false;
            foreach (var m in modals) if (m != null && m.IsOpen) return false;
            return true;
        }

#if UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_AutoOpenedDay = long.MinValue;
#endif
        /// <summary>Tests / QA: allow the auto-open again this session.</summary>
        public static void ResetAutoOpenMemory() => s_AutoOpenedDay = long.MinValue;
    }
}

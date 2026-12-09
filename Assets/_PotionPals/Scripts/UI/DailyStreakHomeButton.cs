using System;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Daily Magic Streak entry on Home: glowing potion on a purple-gold pedestal, a flame counter with the current streak, a red
    /// badge while a chest waits (or an unseen increase), and the countdown to the next streak day once today is done (real clock,
    /// every visible second). Hidden until the feature unlocks. Auto-opens the popup after a counted victory / earned chest, only on
    /// Home, after Daily Magic Rewards had its turn, never over another popup, a result screen or during a level.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyStreakHomeButton : MonoBehaviour
    {
        [SerializeField] private DailyStreakConfig config;
        [SerializeField] private DailyStreakPopupController popup;
        [SerializeField] private GameFlowController flow;
        [SerializeField] private CanvasGroup homeScreen;
        [SerializeField] private Button button;
        [SerializeField] private CanvasGroup visual;
        [SerializeField] private RectTransform icon;
        [SerializeField] private Image glow;
        [SerializeField] private GameObject badge;
        [SerializeField] private TextMeshProUGUI counter;
        [SerializeField] private GameObject timerTag;
        [SerializeField] private TextMeshProUGUI timerLabel;
        [Tooltip("Screens that must not be covered by an auto-opened popup (victory, reward chest …).")]
        [SerializeField] private GameObject[] blockers = new GameObject[0];
        [Tooltip("Popups that block the auto-open while open (Daily Magic Rewards, Settings, Shop …).")]
        [SerializeField] private UIPopup[] modals = new UIPopup[0];

        /// <summary>Tests / QA: gameplay fixtures turn the auto-open off so it never covers what they tap.</summary>
        public static bool AutoOpenEnabled = true;

        public bool Unlocked { get; private set; }
        public bool Visible => visual != null && visual.alpha > 0.5f;
        public bool BadgeVisible => badge != null && badge.activeSelf;
        public bool TimerVisible => timerTag != null && timerTag.activeSelf;
        public string TimerText => timerLabel != null ? timerLabel.text : "";
        public string CounterText => counter != null ? counter.text : "";

        /// <summary>The attention signature (eligible days + claims) already auto-opened this session.</summary>
        private static string s_AutoOpened = "";
        private long _second = -1;
        private bool _armed, _attention, _todayDone;
        private float _armAt;
        private Vector2 _iconHome;

        private void Awake()
        {
            if (icon != null) _iconHome = icon.anchoredPosition;
            if (button != null) button.onClick.AddListener(() => { if (popup != null) popup.Open(); });
            DailyStreakService.Changed += Refresh;
            Loc.Changed += Refresh;
            if (flow != null) flow.StateChanged += OnFlowState;
        }

        private void OnDestroy()
        {
            DailyStreakService.Changed -= Refresh;
            Loc.Changed -= Refresh;
            if (flow != null) flow.StateChanged -= OnFlowState;
            StopAttention();
        }

        private void OnEnable() { Refresh(); Arm(); }
        private void OnDisable() => StopAttention();
        private void OnApplicationFocus(bool focus) { if (focus && isActiveAndEnabled) { DailyStreakService.Sync(config); Refresh(); Arm(); } }

        private void OnFlowState(FlowState s)
        {
            if (s != FlowState.Home) return;
            Refresh();
            Arm();
        }

        private void Arm(float delay = -1f)
        {
            _armed = true;
            _armAt = Time.unscaledTime + (delay >= 0f ? delay : config != null ? config.autoOpenDelay : 1.6f);
        }

        private void Update()
        {
            long sec = DailyStreakService.Now.Ticks / TimeSpan.TicksPerSecond;
            if (sec != _second) { _second = sec; Tick(); }
            if (_armed && Time.unscaledTime >= _armAt) TryAutoOpen();
        }

        private void Tick()
        {
            if (config == null || !Unlocked) return;
            var p = PlayerProgressService.Load();
            var now = DailyStreakService.Now;
            if (DailyStreakRules.TodayDone(p, config, now) != _todayDone) { Refresh(); return; } // midnight: countdown off, counter re-evaluated
            if (timerTag != null && timerTag.activeSelf && timerLabel != null)
                timerLabel.text = DailyRewardRules.FormatCountdown(DailyStreakRules.TimeUntilReset(now, config));
        }

        public void Refresh()
        {
            if (config == null) return;
            var p = PlayerProgressService.Load();
            var now = DailyStreakService.Now;
            Unlocked = DailyStreakRules.IsUnlocked(p, config);
            if (visual != null) { visual.alpha = Unlocked ? 1f : 0f; visual.blocksRaycasts = Unlocked; visual.interactable = Unlocked; }
            if (button != null) button.interactable = Unlocked;
            _todayDone = DailyStreakRules.TodayDone(p, config, now);
            bool ready = Unlocked && DailyStreakRules.NeedsAttention(p, config);
            if (badge != null) badge.SetActive(ready);
            if (counter != null) counter.text = DailyStreakRules.EffectiveStreak(p, config, now).ToString();
            if (timerTag != null) timerTag.SetActive(Unlocked && _todayDone && !ready);
            if (timerTag != null && timerTag.activeSelf && timerLabel != null)
                timerLabel.text = DailyRewardRules.FormatCountdown(DailyStreakRules.TimeUntilReset(now, config));
            if (Unlocked && (ready || !_todayDone)) StartAttention(ready); else StopAttention();
        }

        private void StartAttention(bool strong)
        {
            if (icon == null || !isActiveAndEnabled) return;
            if (_attention) return;
            _attention = true;
            icon.DOKill(true);
            icon.anchoredPosition = _iconHome + new Vector2(0f, -4f);
            icon.DOAnchorPosY(_iconHome.y + 4f, strong ? 0.8f : 1.3f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
            if (glow != null)
            {
                glow.DOKill();
                glow.color = new Color(0.85f, 0.6f, 1f, 0.3f);
                glow.DOFade(strong ? 0.8f : 0.5f, 1.1f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject);
            }
        }

        private void StopAttention()
        {
            _attention = false;
            if (icon != null) { icon.DOKill(); icon.anchoredPosition = _iconHome; }
            if (glow != null) { glow.DOKill(); glow.color = new Color(0.85f, 0.6f, 1f, 0.22f); }
        }

        private void TryAutoOpen()
        {
            _armed = false;
            if (!AutoOpenEnabled || config == null || popup == null || !config.autoOpen || popup.IsOpen) return;
            var p = PlayerProgressService.Load();
            if (!DailyStreakRules.NeedsAttention(p, config)) return;
            string sig = p.streak.totalEligibleDays + ":" + p.streak.totalClaims + ":" + p.streak.pending.Count;
            if (s_AutoOpened == sig) return;                                      // once per new event, never nagging
            if (flow != null && flow.State != FlowState.Home) return;             // re-armed when Home comes back
            if (!HomeReady()) { Arm(1f); return; }                                // transition / another popup: wait
            s_AutoOpened = sig;
            popup.Open();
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
        private static void ResetStatics() { s_AutoOpened = ""; AutoOpenEnabled = true; }
#endif
        /// <summary>Tests / QA: allow the auto-open again this session.</summary>
        public static void ResetAutoOpenMemory() => s_AutoOpened = "";
    }
}

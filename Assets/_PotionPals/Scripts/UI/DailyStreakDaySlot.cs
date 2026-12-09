using System;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    public enum StreakSlotState { Locked, Current, Completed, Claimable, Claimed }

    /// <summary>
    /// One day of the 7-day streak track: a rune node (progress days) or a chest (milestones), the localized "Day n" label, a green
    /// check once completed and a golden indicator on today's slot. Future days stay visible but muted. Chest slots are tappable
    /// (reward tooltip). The final day is drawn larger.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyStreakDaySlot : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private RectTransform visual;
        [SerializeField] private Image node;
        [SerializeField] private Image glow;
        [SerializeField] private Image rune;
        [SerializeField] private Image chest;
        [SerializeField] private Image check;
        [SerializeField] private RectTransform todayIndicator;
        [SerializeField] private TextMeshProUGUI label;
        [Header("Sprites")]
        [SerializeField] private Sprite nodeLocked;
        [SerializeField] private Sprite nodeCurrent;
        [SerializeField] private Sprite nodeCompleted;
        [SerializeField] private Sprite nodeLegendary;

        static readonly Color Muted = new Color(0.62f, 0.56f, 0.74f, 0.78f);

        public int Day { get; private set; }
        public bool IsMilestone { get; private set; }
        public bool IsFinal { get; private set; }
        public StreakSlotState State { get; private set; }
        public bool Today => todayIndicator != null && todayIndicator.gameObject.activeSelf;
        public bool CheckVisible => check != null && check.gameObject.activeSelf;
        public RectTransform ChestRect => chest != null ? chest.rectTransform : (RectTransform)transform;
        public Button Button => button;
        public string LabelText => label != null ? label.text : "";
        public event Action<DailyStreakDaySlot> Tapped;

        private StreakDayDefinition _def;
        private Tween _todayTween, _chestTween;

        private void Awake() { if (button != null) button.onClick.AddListener(() => Tapped?.Invoke(this)); }
        private void OnDisable() => KillLoops();

        /// <summary>Layout for a cycle day: chest art + tint for milestones, rune otherwise.</summary>
        public void Setup(int day, StreakDayDefinition def, bool isFinal)
        {
            Day = day; _def = def; IsFinal = isFinal;
            IsMilestone = def != null && def.IsMilestone;
            if (chest != null)
            {
                chest.gameObject.SetActive(IsMilestone);
                if (IsMilestone) { chest.sprite = def.chestSprite; chest.preserveAspect = true; }
            }
            if (rune != null) rune.gameObject.SetActive(!IsMilestone);
            if (button != null) button.interactable = IsMilestone;
            RefreshLabel();
        }

        public void RefreshLabel() { if (label != null) label.text = Loc.T("streak_day", Day); }

        public void SetState(StreakSlotState s, bool today)
        {
            State = s;
            bool done = s == StreakSlotState.Completed || s == StreakSlotState.Claimed || s == StreakSlotState.Claimable;
            if (node != null)
                node.sprite = s == StreakSlotState.Current ? nodeCurrent
                            : done ? nodeCompleted
                            : IsFinal && nodeLegendary != null ? nodeLegendary : nodeLocked;
            var tint = s == StreakSlotState.Locked ? Muted : Color.white;
            if (chest != null && _def != null) chest.color = s == StreakSlotState.Claimed ? _def.chestTint * new Color(0.7f, 0.7f, 0.7f, 0.85f) : s == StreakSlotState.Locked ? _def.chestTint * Muted : _def.chestTint;
            if (rune != null) rune.color = s == StreakSlotState.Locked ? new Color(0.7f, 0.62f, 0.85f, 0.55f) : done ? new Color(0.72f, 1f, 0.86f, 1f) : new Color(1f, 0.9f, 0.6f, 1f);
            if (label != null) label.alpha = s == StreakSlotState.Locked ? 0.72f : 1f;
            if (glow != null)
            {
                glow.gameObject.SetActive(s == StreakSlotState.Current || s == StreakSlotState.Claimable || today);
                glow.color = s == StreakSlotState.Claimable ? new Color(1f, 0.78f, 0.35f, 0.75f) : new Color(1f, 0.86f, 0.45f, 0.55f);
            }
            if (check != null) check.gameObject.SetActive(done && s != StreakSlotState.Claimable);
            if (node != null) node.color = tint.a < 1f ? new Color(1f, 1f, 1f, 0.9f) : Color.white;
            KillLoops();
            if (todayIndicator != null)
            {
                todayIndicator.gameObject.SetActive(today);
                if (today && isActiveAndEnabled)
                {
                    var basePos = todayIndicator.anchoredPosition;
                    _todayTween = todayIndicator.DOAnchorPosY(basePos.y + 8f, 0.55f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject)
                        .OnKill(() => { if (todayIndicator != null) todayIndicator.anchoredPosition = basePos; });
                }
            }
            if (s == StreakSlotState.Claimable && chest != null && isActiveAndEnabled)
                _chestTween = chest.rectTransform.DOPunchRotation(new Vector3(0f, 0f, 8f), 0.7f, 6, 0.5f).SetDelay(0.6f).SetLoops(-1, LoopType.Restart).SetUpdate(true).SetLink(gameObject)
                    .OnKill(() => { if (chest != null) chest.rectTransform.localRotation = Quaternion.identity; });
        }

        /// <summary>The node lights up (streak increased): glow flash, punch, check pops in.</summary>
        public void PlayLight(float delay)
        {
            if (visual == null) return;
            visual.DOKill(true);
            visual.DOPunchScale(Vector3.one * 0.28f, 0.45f, 6, 0.6f).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
            if (glow != null)
            {
                glow.gameObject.SetActive(true);
                var c = glow.color;
                glow.DOKill();
                glow.color = new Color(c.r, c.g, c.b, 1f);
                glow.DOFade(Mathf.Min(c.a, 0.55f), 0.6f).SetDelay(delay + 0.1f).SetUpdate(true).SetLink(gameObject);
            }
            PopCheck(delay + 0.2f);
        }

        public void PopCheck(float delay)
        {
            if (check == null || !check.gameObject.activeSelf) return;
            var rt = check.rectTransform;
            rt.DOKill();
            rt.localScale = Vector3.zero;
            rt.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2.4f).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>Legendary celebration ripple along the track.</summary>
        public void Celebrate(float delay)
        {
            if (visual == null) return;
            visual.DOPunchScale(Vector3.one * 0.2f, 0.5f, 5, 0.6f).SetDelay(delay).SetUpdate(true).SetLink(gameObject);
        }

        public void KillLoops()
        {
            _todayTween?.Kill(); _todayTween = null;
            _chestTween?.Kill(); _chestTween = null;
        }
    }
}

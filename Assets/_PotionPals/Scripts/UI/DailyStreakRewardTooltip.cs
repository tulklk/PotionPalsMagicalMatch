using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Small bubble above a chest slot listing the exact reward of that day (chest name + one row per item, icon and amount).
    /// Closes on any tap (full-screen catcher), after a few seconds, or when the popup refreshes. Never grants anything.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyStreakRewardTooltip : MonoBehaviour
    {
        [SerializeField] private RectTransform bubble;
        [SerializeField] private RectTransform tail;
        [SerializeField] private Button catcher;
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private TextMeshProUGUI dayLabel;
        [SerializeField] private Image[] icons = new Image[0];
        [SerializeField] private TextMeshProUGUI[] amounts = new TextMeshProUGUI[0];
        [SerializeField] private float autoHide = 3.2f;
        [SerializeField] private Vector2 margin = new Vector2(24f, 24f);

        public bool IsShown => gameObject.activeSelf;
        public int Day { get; private set; }
        public string TitleText => title != null ? title.text : "";
        public int RowsShown { get; private set; }

        private Tween _hide;

        private void Awake() { if (catcher != null) catcher.onClick.AddListener(Hide); }
        private void OnDisable() { _hide?.Kill(); if (bubble != null) bubble.DOKill(); }

        public void Show(int day, StreakDayDefinition def, RectTransform anchor, Sprite coin, Sprite undo, Sprite shuffle, Sprite magic)
        {
            if (def == null || !def.IsMilestone || bubble == null) return;
            Day = day;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            if (title != null) title.text = Loc.T(def.nameKey);
            if (dayLabel != null) dayLabel.text = Loc.T("streak_day", day);
            var items = def.reward.items;
            RowsShown = 0;
            for (int i = 0; i < icons.Length; i++)
            {
                bool on = i < items.Count;
                icons[i].transform.parent.gameObject.SetActive(on);
                if (!on) continue;
                var it = items[i];
                icons[i].sprite = it.kind switch { RewardKind.Undo => undo, RewardKind.Shuffle => shuffle, RewardKind.MagicMatch => magic, _ => coin };
                amounts[i].text = "×" + it.amount + "  " + Loc.T(KindKey(it.kind));
                RowsShown++;
            }
            // height follows the rows; positioned above the chest, kept inside the popup
            bubble.sizeDelta = new Vector2(bubble.sizeDelta.x, 150f + RowsShown * 76f);
            var parent = (RectTransform)bubble.parent;
            Vector2 local = parent.InverseTransformPoint(anchor.position);
            float half = bubble.sizeDelta.x * 0.5f, x = Mathf.Clamp(local.x, parent.rect.xMin + half + margin.x, parent.rect.xMax - half - margin.x);
            float y = local.y + anchor.rect.height * 0.5f * anchor.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y) + 26f + bubble.sizeDelta.y * 0.5f;
            y = Mathf.Min(y, parent.rect.yMax - bubble.sizeDelta.y * 0.5f - margin.y);
            bubble.anchoredPosition = new Vector2(x, y);
            if (tail != null) tail.anchoredPosition = new Vector2(Mathf.Clamp(local.x - x, -half + 40f, half - 40f), tail.anchoredPosition.y);
            bubble.DOKill();
            bubble.localScale = Vector3.one * 0.6f;
            bubble.DOScale(1f, 0.22f).SetEase(Ease.OutBack, 2f).SetUpdate(true).SetLink(gameObject);
            _hide?.Kill();
            _hide = DOVirtual.DelayedCall(autoHide, Hide).SetUpdate(true).SetLink(gameObject);
        }

        public void Hide()
        {
            _hide?.Kill();
            if (bubble != null) bubble.DOKill();
            gameObject.SetActive(false);
        }

        public static string KindKey(RewardKind k) => k switch
        {
            RewardKind.Undo => "booster_undo", RewardKind.Shuffle => "booster_shuffle", RewardKind.MagicMatch => "booster_magic", _ => "coins",
        };
    }
}

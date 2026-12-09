using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>One revealed reward (icon + "×amount") — a bundle shows several cards side by side.</summary>
    [DisallowMultipleComponent]
    public sealed class DailyRewardCardView : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private Image glow;
        [SerializeField] private TextMeshProUGUI amount;

        public RectTransform Rect => (RectTransform)transform;
        public Image Icon => icon;
        public TextMeshProUGUI Amount => amount;

        public void Set(Sprite sprite, int value, Color glowColor)
        {
            if (icon != null) icon.sprite = sprite;
            if (glow != null) glow.color = glowColor;
            if (amount != null) amount.text = "×" + Core.ShopFormat.Group(value); // ×3,000 (EN) / ×3.000 (VI)
        }
    }
}

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Small shop message (Not Enough Coins, Out of a booster, Demo purchase, Locked, Purchase complete): title, body, icon and an
    /// optional action button (e.g. "Get Coins" → Coins tab, "Shop" → Boosters tab). One instance, reused.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopMessagePopup : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private TextMeshProUGUI body;
        [SerializeField] private Image icon;
        [SerializeField] private Button actionButton;
        [SerializeField] private TextMeshProUGUI actionLabel;

        private Action _action;
        public bool IsOpen => popup != null && popup.IsOpen;
        public string Title => title != null ? title.text : "";
        public UIPopup Popup => popup;

        private void Awake()
        {
            if (actionButton != null) actionButton.onClick.AddListener(() =>
            {
                var a = _action;
                _action = null;
                popup.Hide();
                a?.Invoke();
            });
        }

        public void Show(string titleText, string bodyText, Sprite iconSprite, string actionText = null, Action action = null)
        {
            popup.Show(); // activates the object (Awake) before the content is set
            title.text = titleText;
            body.text = bodyText;
            if (icon != null) { icon.gameObject.SetActive(iconSprite != null); icon.sprite = iconSprite; }
            _action = action;
            if (actionButton != null) actionButton.gameObject.SetActive(action != null);
            if (actionLabel != null) actionLabel.text = actionText ?? "";
        }

        public void Hide() { if (popup != null) popup.Hide(); }
    }
}

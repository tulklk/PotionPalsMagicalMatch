using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Shop buy button (PF_Shop_PurchaseButton): emerald when available, grey when not; optional coin icon for coin prices and a
    /// small DEMO tag on real-money prices while no store is connected.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PurchaseButtonView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image body;
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private Image coinIcon;
        [SerializeField] private GameObject demoTag;
        [SerializeField] private TextMeshProUGUI demoLabel;
        [SerializeField] private Sprite normalSprite;
        [SerializeField] private Sprite disabledSprite;
        [SerializeField] private Sprite pressedSprite;

        public event Action Clicked;
        public string Text => label != null ? label.text : "";
        public bool Interactable => button != null && button.interactable;
        public bool DemoVisible => demoTag != null && demoTag.activeSelf;
        public Button Button => button;

        private void Awake() { if (button != null) button.onClick.AddListener(() => Clicked?.Invoke()); }

        /// <param name="enabledLook">Emerald (true) or grey (false). A grey button can stay tappable to explain why (e.g. not enough coins).</param>
        public void Set(string text, bool showCoin, bool enabledLook, bool tappable, string demo = null)
        {
            if (label != null) { label.text = text; label.margin = showCoin ? new Vector4(58f, 0f, 0f, 0f) : Vector4.zero; } // room for the coin icon
            if (coinIcon != null) coinIcon.gameObject.SetActive(showCoin);
            if (body != null) body.sprite = enabledLook ? normalSprite : disabledSprite;
            if (button != null && pressedSprite != null && button.transition == Selectable.Transition.SpriteSwap)
            {
                var st = button.spriteState;
                st.pressedSprite = enabledLook ? pressedSprite : disabledSprite; // a grey (unaffordable) button never flashes green
                st.selectedSprite = null;
                st.disabledSprite = disabledSprite;
                button.spriteState = st;
            }
            if (button != null) button.interactable = tappable;
            if (demoTag != null) demoTag.SetActive(false); // prices are shown on their own: no DEMO tag
            if (demoLabel != null) demoLabel.text = demo ?? "";
        }
    }
}

using System;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>Category tab: gold with a soft glow and dark text when selected, deep purple with cream text otherwise.</summary>
    [DisallowMultipleComponent]
    public sealed class ShopTabView : MonoBehaviour
    {
        [SerializeField] private ShopCategory category;
        [SerializeField] private Button button;
        [SerializeField] private Image background;
        [SerializeField] private Image glow;
        [SerializeField] private TextMeshProUGUI label;
        [SerializeField] private Sprite selectedSprite, normalSprite;
        [SerializeField] private Color selectedText = new Color(0.36f, 0.18f, 0.06f, 1f);
        [SerializeField] private Color normalText = new Color(1f, 0.94f, 0.84f, 1f);

        public ShopCategory Category => category;
        public bool Selected { get; private set; }
        public Button Button => button;
        public event Action<ShopCategory> Clicked;

        private void Awake() { if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(category)); }

        public void SetSelected(bool on, bool animate)
        {
            Selected = on;
            if (background != null) background.sprite = on ? selectedSprite : normalSprite;
            if (label != null) label.color = on ? selectedText : normalText;
            if (glow != null)
            {
                glow.DOKill();
                glow.gameObject.SetActive(on);
                if (on && animate) { var c = glow.color; c.a = 0f; glow.color = c; glow.DOFade(0.55f, 0.25f).SetUpdate(true).SetLink(gameObject); }
            }
            if (on && animate) ShopAnim.Punch(transform, 0.08f);
        }
    }
}

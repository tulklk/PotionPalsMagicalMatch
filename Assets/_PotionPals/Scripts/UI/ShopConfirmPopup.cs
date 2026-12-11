using System;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Purchase confirmation: artwork, name, reward list, price, Confirm / Cancel / Close. Mock store purchases carry a clear
    /// "Demo purchase — no real payment" line (never a store-like payment sheet). Confirm locks at the first tap; while the
    /// provider works the popup shows a spinner and cannot be dismissed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopConfirmPopup : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private Image artwork;
        [SerializeField] private TextMeshProUGUI productName;
        [SerializeField] private DailyRewardCardView[] rewards = new DailyRewardCardView[0];
        [SerializeField] private RectTransform rewardRow;
        [SerializeField] private TextMeshProUGUI price;
        [SerializeField] private Image priceCoin;
        [SerializeField] private TextMeshProUGUI demoNotice;
        [SerializeField] private Button confirmButton;
        [SerializeField] private TextMeshProUGUI confirmLabel;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private GameObject processing;
        [SerializeField] private RectTransform spinner;
        [SerializeField] private TextMeshProUGUI processingLabel;
        [SerializeField] private Sprite coinIcon, undoIcon, shuffleIcon, magicIcon;

        private Action _onConfirm, _onCancel;
        private bool _confirmed;
        private Tween _spin;

        public bool IsOpen => popup != null && popup.IsOpen;
        public bool Processing => processing != null && processing.activeSelf;
        public bool DemoVisible => demoNotice != null && demoNotice.gameObject.activeSelf;
        public Button ConfirmButton => confirmButton;
        public Button CancelButton => cancelButton;
        public UIPopup Popup => popup;

        private void Awake()
        {
            confirmButton.onClick.AddListener(() =>
            {
                if (_confirmed) return; // double tap: one purchase
                _confirmed = true;
                confirmButton.interactable = false;
                _onConfirm?.Invoke();
            });
            cancelButton.onClick.AddListener(Cancel);
            if (popup != null) popup.Hiding += () => { if (!_confirmed) { var c = _onCancel; _onCancel = null; c?.Invoke(); } };
        }

        public void Show(ShopProductDefinition d, string priceText, bool coinPrice, bool demo, Action onConfirm, Action onCancel)
        {
            popup.Show();
            _onConfirm = onConfirm; _onCancel = onCancel; _confirmed = false;
            artwork.sprite = d.artwork; artwork.enabled = d.artwork != null; // (its object stays hidden: the reward cards show the item)
            productName.text = Loc.T(d.nameKey);
            int n = d.rewards.Count;
            for (int i = 0; i < rewards.Length; i++)
            {
                bool on = i < n;
                rewards[i].gameObject.SetActive(on);
                if (on) rewards[i].Set(IconFor(d.rewards[i].kind), d.rewards[i].amount, new Color(1f, 0.82f, 0.45f, 0.45f));
            }
            if (rewardRow != null) rewardRow.localScale = Vector3.one * (n <= 1 ? 1.25f : n == 2 ? 1.1f : 1f);
            price.text = priceText;
            if (priceCoin != null) priceCoin.gameObject.SetActive(coinPrice);
            price.margin = coinPrice ? new Vector4(70f, 0f, 0f, 0f) : Vector4.zero;
            demoNotice.gameObject.SetActive(false); // no "demo" wording on the confirmation
            demoNotice.text = Loc.T("shop_demo_notice");
            confirmLabel.text = Loc.T("shop_confirm");
            SetProcessing(false, null);
        }

        public void SetProcessing(bool on, string label)
        {
            processing.SetActive(on);
            if (processingLabel != null) processingLabel.text = label ?? Loc.T("shop_processing");
            confirmButton.interactable = !on && !_confirmed;
            cancelButton.interactable = !on;
            if (closeButton != null) closeButton.interactable = !on;
            _spin?.Kill();
            if (on && spinner != null)
                _spin = spinner.DOLocalRotate(new Vector3(0f, 0f, -360f), 0.9f, RotateMode.FastBeyond360).SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>Close after a finished transaction (no cancel callback).</summary>
        public void Close()
        {
            _confirmed = true;
            SetProcessing(false, null);
            popup.Hide();
        }

        private void Cancel()
        {
            if (Processing) return;
            popup.Hide(); // Hiding → onCancel
        }

        private Sprite IconFor(RewardKind k) => k switch { RewardKind.Undo => undoIcon, RewardKind.Shuffle => shuffleIcon, RewardKind.MagicMatch => magicIcon, _ => coinIcon };

        private void OnDisable() => _spin?.Kill();
    }
}

using System.Globalization;
using DG.Tweening;
using PotionPals.Core;
using TMPro;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// Coin balance on Home. Displays <see cref="EconomyService.Balance"/> only (never its own copy as truth): a change counts up
    /// smoothly; a reward animation can <see cref="Defer"/> the count until its flying coins arrive, and any interruption
    /// (popup closed, app paused) snaps back to the real balance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoinHudView : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI amountText;
        [SerializeField] private RectTransform icon;
        [SerializeField] private RectTransform body;
        [Tooltip("Nested canvas: raised above the popup layer while a reward flies into the HUD.")]
        [SerializeField] private Canvas raiseCanvas;

        private int _shown;
        private bool _deferred;
        private Tween _count;

        public RectTransform Icon => icon;
        public int Shown => _shown;

        private void OnEnable()
        {
            EconomyService.BalanceChanged += OnBalance;
            SyncNow();
        }

        private void OnDisable()
        {
            EconomyService.BalanceChanged -= OnBalance;
            _count?.Kill();
            body?.DOKill(true);
        }

        private void OnApplicationPause(bool paused) { if (paused) SyncNow(); }

        private void OnBalance(int balance) { if (!_deferred) CountTo(balance, 0.45f); }

        /// <summary>Hold the displayed value (the balance is already saved) until <see cref="Release"/>.</summary>
        public void Defer() => _deferred = true;

        public void Release(float duration)
        {
            _deferred = false;
            CountTo(EconomyService.Balance, duration);
        }

        public void SyncNow()
        {
            _deferred = false;
            _count?.Kill();
            _shown = EconomyService.Balance;
            Render();
        }

        public void Punch()
        {
            if (body == null) return;
            body.DOKill(true);
            body.DOPunchScale(Vector3.one * 0.14f, 0.28f, 6, 0.6f).SetUpdate(true).SetLink(gameObject);
        }

        private CanvasGroup _hideGroup;
        /// <summary>Hidden while a full-screen panel is open (e.g. the Daily Magic Streak).</summary>
        public bool Hidden { get; private set; }

        /// <summary>Fades the whole coin bar out / back in (no layout change, no balance change).</summary>
        public void SetHidden(bool hidden)
        {
            if (_hideGroup == null)
            {
                _hideGroup = GetComponent<CanvasGroup>();
                if (_hideGroup == null) _hideGroup = gameObject.AddComponent<CanvasGroup>();
            }
            Hidden = hidden;
            _hideGroup.DOKill();
            _hideGroup.blocksRaycasts = !hidden;
            if (!isActiveAndEnabled) { _hideGroup.alpha = hidden ? 0f : 1f; return; }
            _hideGroup.DOFade(hidden ? 0f : 1f, 0.2f).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>Draw the HUD above <paramref name="above"/> (e.g. the popup layer) so coins visibly land in it.</summary>
        public void SetRaised(bool on, Canvas above)
        {
            if (raiseCanvas == null) return;
            raiseCanvas.overrideSorting = on;
            if (on && above != null)
            {
                raiseCanvas.sortingLayerID = above.sortingLayerID;
                raiseCanvas.sortingOrder = above.sortingOrder + 2;
            }
        }

        private void CountTo(int value, float duration)
        {
            _count?.Kill();
            if (duration <= 0f || !isActiveAndEnabled) { _shown = value; Render(); return; }
            int from = _shown;
            _count = DOTween.To(() => from, x => { from = x; _shown = x; Render(); }, value, duration)
                            .SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
        }

        private void Render()
        {
            if (amountText != null) amountText.text = _shown.ToString("N0", CultureInfo.InvariantCulture);
        }
    }
}

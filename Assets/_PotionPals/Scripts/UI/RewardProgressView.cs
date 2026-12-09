using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// PF_RewardProgress: 4 segments (Reward_Progress_Slot_Empty + Fill) with the Apprentice Chest at the end.
    /// Shows tutorial levels completed (never replays); only the newly earned segment animates.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RewardProgressView : MonoBehaviour
    {
        [SerializeField] private Image[] fills = new Image[4];
        [SerializeField] private RectTransform chest;
        [SerializeField] private Image chestGlow;
        [SerializeField] private TextMeshProUGUI description;

        public int Shown { get; private set; }
        /// <summary>The Apprentice Chest at the end of the track (anchor of the win panel's reward celebration).</summary>
        public RectTransform Chest => chest;
        private Tween _chestLoop;

        public static string Describe(int completed, int total = 4)
        {
            int left = Mathf.Max(0, total - completed);
            return PotionPals.Core.Loc.Line(left switch
            {
                0 => "Your Apprentice Chest is ready!",
                1 => "Just 1 more level!",
                _ => left + " more levels to your reward!",
            });
        }

        private void OnDisable() => _chestLoop?.Kill();

        public void SetImmediate(int completed)
        {
            Shown = Mathf.Clamp(completed, 0, fills.Length);
            for (int i = 0; i < fills.Length; i++)
            {
                fills[i].gameObject.SetActive(i < Shown);
                fills[i].rectTransform.localScale = Vector3.one;
                fills[i].color = Color.white;
            }
            if (description != null) description.text = Describe(Shown, fills.Length);
            SetChestReady(Shown >= fills.Length, false);
        }

        /// <summary>Earlier segments stay filled; segments (previous, current] fill one after another.</summary>
        public Sequence AnimateTo(int previous, int current)
        {
            previous = Mathf.Clamp(previous, 0, fills.Length);
            current = Mathf.Clamp(current, previous, fills.Length);
            SetImmediate(previous);
            var seq = DOTween.Sequence().SetLink(gameObject);
            for (int i = previous; i < current; i++)
            {
                var f = fills[i];
                seq.AppendCallback(() => { f.gameObject.SetActive(true); f.rectTransform.localScale = new Vector3(0f, 1f, 1f); });
                seq.Append(f.rectTransform.DOScaleX(1f, 0.35f).SetEase(Ease.OutCubic));
                seq.Append(f.rectTransform.DOPunchScale(new Vector3(0.12f, 0.2f, 0f), 0.3f, 6, 0.6f));
            }
            seq.AppendCallback(() =>
            {
                Shown = current;
                if (description != null) description.text = Describe(current, fills.Length);
                if (chest != null) chest.DOPunchScale(Vector3.one * 0.18f, 0.4f, 6, 0.6f).SetLink(gameObject);
                SetChestReady(current >= fills.Length, true);
            });
            return seq;
        }

        private void SetChestReady(bool ready, bool animate)
        {
            _chestLoop?.Kill();
            if (chestGlow != null)
            {
                chestGlow.DOKill();
                var c = chestGlow.color; c.a = ready ? 0.8f : 0.25f; chestGlow.color = c;
                if (ready) chestGlow.DOFade(0.35f, 0.7f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
            }
            if (chest == null) return;
            chest.localScale = Vector3.one;
            if (ready) _chestLoop = chest.DOScale(1.08f, 0.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
        }
    }
}

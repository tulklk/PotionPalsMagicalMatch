using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Audio;
using PotionPals.Core;
using PotionPals.VFX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// "Purchase Successful" reveal (the reward is already saved when this opens): popup → chest bounce → golden glow → rewards
    /// scale in one by one → sparkles / confetti → Wizard Cat cheers → Continue. ≈ 1.2 s, skippable with a tap. Then pooled coin /
    /// booster icons fly to their resource slots, which count up as they land. Every flight matches a granted reward.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopSuccessPopup : MonoBehaviour
    {
        [SerializeField] private UIPopup popup;
        [SerializeField] private RectTransform cat;
        [SerializeField] private RectTransform chest;
        [SerializeField] private Image glow;
        [SerializeField] private TextMeshProUGUI title;
        [SerializeField] private TextMeshProUGUI demoTag;
        [SerializeField] private DailyRewardCardView[] cards = new DailyRewardCardView[0];
        [SerializeField] private RectTransform cardRow;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button skipArea;
        [SerializeField] private Image[] flyers = new Image[0];
        [SerializeField] private Sprite coinIcon, undoIcon, shuffleIcon, magicIcon;
        [SerializeField] private VfxPool pool;
        [SerializeField] private VfxEffect sparkleFx, confettiFx;
        [SerializeField] private AudioManager audioManager;

        public bool IsOpen => popup != null && popup.IsOpen;
        public bool Revealed { get; private set; }
        public int Flights { get; private set; }
        public UIPopup Popup => popup;
        public Button ContinueButton => continueButton;
        public IReadOnlyList<DailyRewardCardView> Cards => cards;

        private Sequence _seq;
        private readonly List<Tween> _flights = new List<Tween>();
        private RewardBundle _reward;
        private Func<RewardKind, RectTransform> _target;
        private Action<RewardKind> _landed;
        private Action _done;

        private void Awake()
        {
            continueButton.onClick.AddListener(Continue);
            if (skipArea != null) skipArea.onClick.AddListener(Skip);
            if (popup != null) popup.Hiding += FinishAll;
        }

        /// <param name="target">Resource slot a reward kind flies to (null = no flight).</param>
        /// <param name="landed">Called when a reward kind reached its slot (count up there).</param>
        public void Show(RewardBundle reward, bool demo, Func<RewardKind, RectTransform> target, Action<RewardKind> landed, Action done)
        {
            popup.Show();
            KillAll();
            _reward = reward; _target = target; _landed = landed; _done = done;
            Revealed = false; Flights = 0;
            title.text = Loc.T("shop_purchase_done");
            demoTag.gameObject.SetActive(demo);
            demoTag.text = Loc.T("shop_demo_notice");
            int n = reward.items.Count;
            if (cardRow != null) cardRow.localScale = Vector3.one * (n <= 1 ? 1.3f : n == 2 ? 1.15f : 1f);
            for (int i = 0; i < cards.Length; i++)
            {
                bool on = i < n;
                cards[i].gameObject.SetActive(on);
                if (!on) continue;
                var it = reward.items[i];
                cards[i].Set(IconFor(it.kind), it.amount, it.kind == RewardKind.Coins ? new Color(1f, 0.82f, 0.4f, 0.6f) : new Color(0.8f, 0.6f, 1f, 0.55f));
                cards[i].Rect.localScale = Vector3.zero;
            }
            continueButton.interactable = false;
            continueButton.transform.localScale = Vector3.zero;
            glow.color = new Color(1f, 0.85f, 0.45f, 0f);
            chest.localScale = Vector3.one * 0.6f;

            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            _seq.Append(chest.DOScale(1.08f, 0.22f).SetEase(Ease.OutBack, 2.4f));                 // 2. chest bounce
            _seq.Append(chest.DOScale(1f, 0.12f).SetEase(Ease.InOutSine));
            _seq.Insert(0.12f, glow.DOFade(0.75f, 0.3f));                                         // 3. golden glow
            _seq.InsertCallback(0.18f, () => Play(Sfx.ChestOpen));
            for (int i = 0; i < n && i < cards.Length; i++)                                       // 4. rewards one by one
            {
                var rt = cards[i].Rect;
                float at = 0.3f + i * 0.1f;
                _seq.Insert(at, rt.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2.2f));
            }
            float fx = 0.32f + n * 0.1f;
            _seq.InsertCallback(fx, () =>                                                          // 5. sparkles + confetti, 6. cat
            {
                Play(Sfx.RewardReveal);
                if (pool != null && sparkleFx != null) pool.Spawn(sparkleFx, chest.position, new Color(1f, 0.86f, 0.5f));
                if (pool != null && confettiFx != null) pool.Spawn(confettiFx, chest.position, new Color(1f, 0.85f, 0.45f));
                Haptics.Play(Haptics.Strength.Medium);
            });
            _seq.Insert(fx, cat.DOPunchScale(Vector3.one * 0.15f, 0.45f, 5, 0.6f));
            _seq.Insert(fx + 0.15f, continueButton.transform.DOScale(1f, 0.28f).SetEase(Ease.OutBack, 2f)); // 7. Continue
            _seq.OnComplete(OnRevealed);
        }

        private void OnRevealed()
        {
            if (Revealed) return;
            Revealed = true;
            continueButton.interactable = true;
            FlyRewards();
        }

        /// <summary>Tap during the reveal: jump to the end (the reward was saved before the popup opened).</summary>
        public void Skip()
        {
            if (Revealed) return;
            _seq?.Complete(true);
            OnRevealed();
        }

        private void FlyRewards()
        {
            if (_reward == null || _target == null) return;
            int f = 0;
            for (int i = 0; i < _reward.items.Count && i < cards.Length; i++)
            {
                var it = _reward.items[i];
                var dest = _target(it.kind);
                if (dest == null) { _landed?.Invoke(it.kind); continue; }
                int count = it.kind == RewardKind.Coins ? Mathf.Clamp(it.amount / 150, 4, 8) : Mathf.Clamp(it.amount, 1, 3);
                var from = cards[i].Icon.rectTransform.position;
                for (int k = 0; k < count && f < flyers.Length; k++, f++)
                {
                    var img = flyers[f];
                    bool last = k == count - 1;
                    var kind = it.kind;
                    img.sprite = IconFor(kind);
                    img.gameObject.SetActive(true);
                    var tr = img.rectTransform;
                    tr.position = from; tr.localScale = Vector3.one * 0.4f; tr.localRotation = Quaternion.identity;
                    var to = dest.position;
                    float dist = Vector3.Distance(from, to);
                    var c1 = from + new Vector3((k % 2 == 0 ? -1f : 1f) * dist * 0.25f, dist * 0.15f, 0f);
                    var c2 = to + new Vector3(0f, -dist * 0.25f, 0f);
                    float delay = i * 0.12f + k * 0.05f, dur = 0.55f;
                    var t = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                        .AppendInterval(delay)
                        .Append(tr.DOScale(1f, 0.12f).SetEase(Ease.OutBack))
                        .Append(Bezier.WorldPath(tr, from, c1, c2, to, dur).SetEase(Ease.InCubic))
                        .Join(tr.DOScale(0.55f, dur).SetEase(Ease.InQuad))
                        .OnComplete(() =>
                        {
                            img.gameObject.SetActive(false);
                            if (last) { _landed?.Invoke(kind); Play(kind == RewardKind.Coins ? Sfx.MatchSparkle : Sfx.BoosterUnlock); }
                        });
                    _flights.Add(t);
                    Flights++;
                }
            }
        }

        private void Continue()
        {
            if (!Revealed) { Skip(); return; }
            popup.Hide();
        }

        /// <summary>Popup closing (Continue, scene change …): every resource ends on its committed value.</summary>
        private void FinishAll()
        {
            KillAll();
            var d = _done; _done = null;
            d?.Invoke();
        }

        private void KillAll()
        {
            _seq?.Kill(); _seq = null;
            foreach (var t in _flights) t?.Kill();
            _flights.Clear();
            foreach (var f in flyers) if (f != null) f.gameObject.SetActive(false);
        }

        private Sprite IconFor(RewardKind k) => k switch { RewardKind.Undo => undoIcon, RewardKind.Shuffle => shuffleIcon, RewardKind.MagicMatch => magicIcon, _ => coinIcon };
        private void Play(Sfx s) { if (audioManager != null) audioManager.Play(s); }
        private void OnDisable() => KillAll();
    }
}

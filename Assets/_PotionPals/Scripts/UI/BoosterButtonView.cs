using System;
using DG.Tweening;
using PotionPals.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    public enum BoosterVisualState { Locked, Available, Disabled, OutOfCharges, Activating }

    /// <summary>
    /// PF_BoosterButton. The icon sprites already contain the round gold-rimmed frame, so no extra base is stacked.
    /// Hierarchy: Highlight, BoosterIcon, DisabledOverlay, CountBadge/CountTMP, LockBadge/LockIcon, UnlockLevelTag/LevelTMP.
    /// Pure view: raises <see cref="Clicked"/>; the bar decides what happens (and consumes charges).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoosterButtonView : MonoBehaviour
    {
        [SerializeField] private BoosterType type = BoosterType.Undo;
        [SerializeField] private Button button;
        [SerializeField] private RectTransform visual;
        [SerializeField] private Image icon;
        [SerializeField] private Image highlight;
        [SerializeField] private Image disabledOverlay;
        [SerializeField] private RectTransform countBadge;
        [SerializeField] private TextMeshProUGUI countText;
        [SerializeField] private RectTransform lockBadge;
        [SerializeField] private RectTransform unlockTag;
        [SerializeField] private TextMeshProUGUI levelText;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private Color lockedTint = new Color(0.66f, 0.62f, 0.74f, 1f); // gently dimmed: the function icon stays readable
        [SerializeField] private Color disabledTint = new Color(0.78f, 0.74f, 0.84f, 1f);

        public event Action<BoosterButtonView> Clicked;
        public BoosterType Type => type;
        public BoosterVisualState State { get; private set; } = BoosterVisualState.Locked;
        public int Count { get; private set; }
        /// <summary>False until the first SetState: the prefab's authored visuals (badge "2", lock) must never survive into play.</summary>
        public bool HasState { get; private set; }
        public bool CountBadgeVisible => countBadge != null && countBadge.gameObject.activeSelf;
        public bool LockVisible => lockBadge != null && lockBadge.gameObject.activeSelf;
        /// <summary>Out of charges: the count badge turns into a green "+" (tap → Magic Shop, Boosters tab).</summary>
        public bool PlusVisible => State == BoosterVisualState.OutOfCharges && CountBadgeVisible;
        [Tooltip("Badge colour of the \"+\" shown when the booster is out of charges.")]
        [SerializeField] private Color plusBadgeTint = new Color(0.3f, 0.82f, 0.38f, 1f);
        private Image _badgeImage;
        private Color _badgeColor;
        private bool _badgeCaptured;
        public RectTransform Visual => visual;
        public Button Button => button;

        private Sequence _seq;
        private Tween _attention;
        private Sequence _hint;
        private TextMeshProUGUI _hintLabel;

        /// <summary>True while the idle hint ("try this booster") is showing on this button.</summary>
        public bool Hinting => _hint != null && _hint.IsActive();
        public string HintText => _hintLabel != null && _hintLabel.gameObject.activeSelf ? _hintLabel.text : null;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            if (highlight != null) highlight.color = WithA(highlight.color, 0f);
        }

        private void OnDisable() { _seq?.Kill(); _attention?.Kill(); HideHint(); }

        public void Configure(BoosterType t, int unlockLevel)
        {
            type = t;
            if (levelText != null) levelText.text = "Lv. " + unlockLevel;
        }

        public void SetState(BoosterVisualState s, int count)
        {
            State = s;
            HasState = true;
            Count = count;
            bool locked = s == BoosterVisualState.Locked;
            bool plus = s == BoosterVisualState.OutOfCharges;
            if (countText != null) countText.text = plus ? "+" : count.ToString();
            if (countBadge != null)
            {
                countBadge.gameObject.SetActive(!locked);
                if (!_badgeCaptured) { _badgeCaptured = true; _badgeImage = countBadge.GetComponent<Image>(); if (_badgeImage != null) _badgeColor = _badgeImage.color; }
                if (_badgeImage != null) _badgeImage.color = plus ? plusBadgeTint : _badgeColor; // green "+": buy more in the shop
            }
            if (lockBadge != null) lockBadge.gameObject.SetActive(locked);
            if (unlockTag != null) unlockTag.gameObject.SetActive(locked);
            if (nameText != null) nameText.gameObject.SetActive(!locked);
            icon.color = s switch
            {
                BoosterVisualState.Locked => lockedTint,
                BoosterVisualState.OutOfCharges => lockedTint,
                BoosterVisualState.Disabled => disabledTint,
                _ => Color.white,
            };
            if (disabledOverlay != null) disabledOverlay.enabled = s == BoosterVisualState.OutOfCharges;
            // locked / empty buttons still receive taps (gentle "no" feedback), the bar filters them
            if (button != null) button.interactable = true;
            if (s == BoosterVisualState.Activating) Pulse();
        }

        /// <summary>Tutorial attention loop (highlight breathes) until <see cref="StopAttention"/>.</summary>
        public void Attention()
        {
            _attention?.Kill();
            if (highlight == null) return;
            highlight.color = WithA(highlight.color, 0.25f);
            _attention = highlight.DOFade(0.9f, 0.55f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
        }

        public void StopAttention()
        {
            _attention?.Kill();
            if (highlight != null) highlight.DOFade(0f, 0.2f).SetLink(gameObject);
        }

        /// <summary>
        /// Idle hint: the highlight breathes, the button gives a little hop every ~1.7 s and a short label floats above it
        /// ("Try me!"). Pure presentation; <see cref="HideHint"/> (or a tap) ends it.
        /// </summary>
        public void ShowHint(string text)
        {
            HideHint();
            Attention();
            if (nameText != null)
            {
                if (_hintLabel == null)
                {
                    // a copy of the button's own label (same font / outline material), without its localisation driver
                    _hintLabel = Instantiate(nameText, transform);
                    _hintLabel.name = "HintLabel";
                    foreach (var c in _hintLabel.GetComponents<MonoBehaviour>()) if (!(c is TMP_Text)) Destroy(c);
                    _hintLabel.raycastTarget = false;
                    var rt = _hintLabel.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0f);
                    rt.sizeDelta = new Vector2(360f, 64f);
                    _hintLabel.textWrappingMode = TextWrappingModes.NoWrap;
                    _hintLabel.overflowMode = TextOverflowModes.Overflow;
                    _hintLabel.alignment = TextAlignmentOptions.Bottom;
                }
                _hintLabel.text = text;
                _hintLabel.gameObject.SetActive(true);
                _hintLabel.transform.SetAsLastSibling();
                var lr = _hintLabel.rectTransform;
                float top = visual != null ? visual.anchoredPosition.y + visual.rect.height * 0.5f : 80f;
                lr.anchoredPosition = new Vector2(0f, top + 14f);
                lr.localScale = Vector3.zero;
                lr.DOKill();
                lr.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2.5f).SetLink(gameObject);
            }
            _hint = DOTween.Sequence().SetLink(gameObject).SetLoops(-1)
                .AppendInterval(0.35f)
                .Append(visual.DOPunchScale(Vector3.one * 0.12f, 0.45f, 5, 0.6f))
                .AppendInterval(1.25f);
            if (_hintLabel != null && _hintLabel.gameObject.activeSelf)
            {
                var lr = _hintLabel.rectTransform; float y = lr.anchoredPosition.y;
                _hint.Insert(0f, lr.DOAnchorPosY(y + 10f, 1f).SetEase(Ease.InOutSine).SetLoops(2, LoopType.Yoyo));
            }
        }

        public void HideHint()
        {
            bool was = _hint != null;
            _hint?.Kill(); _hint = null;
            if (_hintLabel != null && _hintLabel.gameObject.activeSelf)
            {
                _hintLabel.rectTransform.DOKill();
                _hintLabel.gameObject.SetActive(false);
            }
            if (was)
            {
                if (visual != null) visual.localScale = Vector3.one;
                StopAttention();
            }
        }

        /// <summary>Booster charge (Shuffle): punch, the icon turns once, a golden glow flares and fades.</summary>
        public void PlayCharge(float duration)
        {
            if (visual != null) { visual.DOKill(true); visual.DOPunchScale(Vector3.one * 0.14f, Mathf.Max(0.2f, duration + 0.1f), 6, 0.6f).SetUpdate(true).SetLink(gameObject); }
            if (icon != null)
            {
                var irt = icon.rectTransform;
                irt.DOKill(true);
                irt.localRotation = Quaternion.identity;
                irt.DOLocalRotate(new Vector3(0f, 0f, -360f), Mathf.Max(0.3f, duration * 2.2f), RotateMode.FastBeyond360).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(gameObject);
            }
            if (highlight != null)
            {
                highlight.DOKill();
                var c = highlight.color; c.a = 0f; highlight.color = c;
                DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                    .Append(highlight.DOFade(0.9f, duration * 0.6f))
                    .Append(highlight.DOFade(0f, 0.45f));
            }
        }

        public void Pulse()
        {
            visual.DOKill(true);
            visual.DOPunchScale(Vector3.one * 0.14f, 0.35f, 6, 0.6f).SetLink(gameObject);
        }

        /// <summary>Refused tap (locked / empty / nothing to do): small shake, no charge used.</summary>
        public void Deny()
        {
            visual.DOKill(true);
            visual.DOShakeAnchorPos(0.3f, new Vector2(9f, 0f), 18, 0f).SetLink(gameObject);
            if (lockBadge != null && lockBadge.gameObject.activeSelf)
                lockBadge.DOPunchRotation(new Vector3(0, 0, 18f), 0.35f, 8, 0.5f).SetLink(gameObject);
        }

        /// <summary>Unlock reveal: lock shakes → fades out → icon brightens with a gold burst → count badge pops in.</summary>
        public Sequence PlayUnlock(int count, Action onBurst = null, Action onDone = null)
        {
            _seq?.Kill();
            SetState(BoosterVisualState.Locked, count);
            var lockImgs = lockBadge != null ? lockBadge.GetComponentsInChildren<Image>(true) : new Image[0]; // badge + lock icon
            _seq = DOTween.Sequence().SetLink(gameObject);
            if (lockBadge != null)
            {
                _seq.Append(lockBadge.DOShakeRotation(0.5f, new Vector3(0, 0, 24f), 16, 0f));
                _seq.Append(lockBadge.DOScale(1.3f, 0.18f).SetEase(Ease.OutQuad));
                foreach (var li in lockImgs) _seq.Join(li.DOFade(0f, 0.18f));
                if (unlockTag != null) _seq.Join(unlockTag.DOScale(0f, 0.2f).SetEase(Ease.InBack));
            }
            _seq.AppendCallback(() =>
            {
                onBurst?.Invoke();
                if (lockBadge != null) { lockBadge.gameObject.SetActive(false); lockBadge.localScale = Vector3.one; foreach (var li in lockImgs) li.color = WithA(li.color, 1f); }
                if (unlockTag != null) { unlockTag.gameObject.SetActive(false); unlockTag.localScale = Vector3.one; }
                if (countBadge != null) { countBadge.gameObject.SetActive(true); countBadge.localScale = Vector3.zero; }
                if (nameText != null) { nameText.gameObject.SetActive(true); nameText.transform.localScale = Vector3.zero; nameText.transform.DOScale(1f, 0.35f).SetEase(Ease.OutBack, 2.5f).SetLink(gameObject); }
                if (highlight != null) highlight.color = WithA(highlight.color, 1f);
            });
            _seq.Append(icon.DOColor(Color.white, 0.35f));
            _seq.Join(visual.DOPunchScale(Vector3.one * 0.22f, 0.5f, 6, 0.5f));
            if (highlight != null) _seq.Join(highlight.DOFade(0f, 0.6f));
            if (countBadge != null) _seq.Insert(_seq.Duration() - 0.3f, countBadge.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 3f));
            var self = _seq;
            bool done = false;
            self.OnComplete(() =>
            {
                done = true;
                SetState(count > 0 ? BoosterVisualState.Available : BoosterVisualState.OutOfCharges, count);
                onDone?.Invoke();
            });
            self.OnKill(() => { if (!done) onDone?.Invoke(); }); // an interrupted reveal never leaves the bar stuck
            return _seq;
        }

        /// <summary>Jumps to the end of the unlock reveal (its completion callback still runs once).</summary>
        public void CompleteUnlock()
        {
            if (_seq != null && _seq.IsActive()) _seq.Complete(true);
        }

        private static Color WithA(Color c, float a) { c.a = a; return c; }
    }
}

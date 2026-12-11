using System;
using DG.Tweening;
using PotionPals.Core;
using PotionPals.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.LastChance
{
    /// <summary>
    /// PF_LastChancePanel (UI only, no game rules). Full-screen dark purple veil over the frozen board, header (Home, level,
    /// LAST CHANCE!), the magical countdown (gold rim, lavender radial progress shrinking every frame, turning rune ring, a gold
    /// star riding the progress head), the character slot (PF_CryingWizardCat), real level progress (tiles cleared), the
    /// gold REVIVE button and the "Restarting in Ns" hint. All tweens run on unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LastChanceView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image overlay;
        [SerializeField] private Image vignette;
        [SerializeField] private Image ambientGlow;
        [Tooltip("Dark gradients over the gameplay header / booster bar (their labels never show through).")]
        [SerializeField] private Image topShade;
        [SerializeField] private Image bottomShade;
        [SerializeField, Range(0f, 1f)] private float overlayAlpha = 0.92f;
        [Tooltip("Gameplay HUD behind the panel (level plate, booster bar): faded out while the panel is open, so nothing reads twice.")]
        [SerializeField] private CanvasGroup[] hideWhileOpen = Array.Empty<CanvasGroup>();

        [Header("Header")]
        [SerializeField] private RectTransform header;
        [SerializeField] private Button homeButton;
        [SerializeField] private TextMeshProUGUI levelText;
        [SerializeField] private TextMeshProUGUI titleText;

        [Header("Countdown")]
        [SerializeField] private RectTransform countdownRoot;
        [SerializeField] private Image radialProgress;
        [SerializeField] private RectTransform runeRing;
        [SerializeField] private RectTransform orbitStar;
        [SerializeField] private Image countdownGlow;
        [SerializeField] private TextMeshProUGUI countdownText;
        [SerializeField] private TextMeshProUGUI taglineText;
        [SerializeField] private float orbitRadius = 128f;
        [SerializeField] private Color progressCalm = new Color(0.78f, 0.64f, 1f, 1f);
        [SerializeField] private Color progressWarm = new Color(1f, 0.72f, 0.36f, 1f);

        [Header("Character")]
        [SerializeField] private RectTransform characterSection;
        [SerializeField] private RectTransform characterSlot;
        [Tooltip("Character height in reference px (PF_CryingWizardCat at scale 1, incl. hat and puddle).")]
        [SerializeField] private float characterHeight = 500f;
        [SerializeField] private float characterMaxScale = 1.5f;

        [Header("Progress")]
        [SerializeField] private RectTransform progressRoot;
        [SerializeField] private TextMeshProUGUI progressLabel;
        [SerializeField] private TextMeshProUGUI progressText;
        [SerializeField] private Image progressFill;

        [Header("Actions")]
        [SerializeField] private RectTransform actionRoot;
        [SerializeField] private Button reviveButton;
        [SerializeField] private TextMeshProUGUI reviveText;
        [SerializeField] private TextMeshProUGUI costText;
        [SerializeField] private Image reviveIcon;
        [SerializeField] private Image reviveGlow;
        [SerializeField] private TextMeshProUGUI restartHint;
        [SerializeField] private TextMeshProUGUI noticeText;

        public event Action ReviveClicked;
        public event Action HomeClicked;

        public RectTransform CharacterSlot => characterSlot;
        public Button ReviveButton => reviveButton;
        public Button HomeButton => homeButton;
        public bool IsVisible => gameObject.activeSelf;
        public string CountdownString => countdownText != null ? countdownText.text : "";
        public string ProgressString => progressText != null ? progressText.text : "";
        public string ReviveString => reviveText != null ? reviveText.text : "";
        public string RestartString => restartHint != null ? restartHint.text : "";
        public float RadialFill => radialProgress != null ? radialProgress.fillAmount : 0f;
        public bool ReviveInteractable => reviveButton != null && reviveButton.interactable;
        /// <summary>The CTA restarts right away (no revive possible this time).</summary>
        public bool RetryMode { get; private set; }

        private Sequence _seq, _idle, _notice;
        private float[] _hudAlpha;
        private bool _hudHidden;
        private int _shownSeconds = -1;
        private float _runeAngle;
        private bool _wired;

        private void Awake() => Wire();

        private void Wire()
        {
            if (_wired) return;
            _wired = true;
            if (reviveButton != null) reviveButton.onClick.AddListener(() => ReviveClicked?.Invoke());
            if (homeButton != null) homeButton.onClick.AddListener(() => HomeClicked?.Invoke());
        }

        private void OnDisable() { _seq?.Kill(); _idle?.Kill(); _notice?.Kill(); }

        /// <summary>Texts and button mode for this defeat. <paramref name="mode"/> null = revive unavailable → TRY AGAIN.</summary>
        public void Prepare(int level, int cleared, int total, ReviveMode? mode, int cost, float seconds)
        {
            Wire();
            if (levelText != null) levelText.text = UIText.Normalize(Loc.T("level_n", level));
            if (titleText != null) titleText.text = UIText.Normalize(Loc.T("lc_title"));
            if (taglineText != null) taglineText.text = Loc.T("lc_tagline");
            if (progressLabel != null) progressLabel.text = UIText.Normalize(Loc.T("lc_tiles_cleared"));
            if (progressText != null) progressText.text = cleared + " / " + total;
            SetProgress(total > 0 ? Mathf.Clamp01(cleared / (float)total) : 0f);
            RetryMode = mode == null;
            if (reviveText != null)
                reviveText.text = UIText.Normalize(Loc.T(mode switch { null => "lc_retry_now", ReviveMode.Free => "lc_free_revive", _ => "lc_revive" }));
            if (costText != null)
            {
                costText.text = mode switch
                {
                    ReviveMode.Coins => Loc.T("lc_revive_coins", cost),
                    ReviveMode.RewardedAd => UIText.Normalize(Loc.T("lc_watch_ad")),
                    _ => "",
                };
                costText.gameObject.SetActive(!string.IsNullOrEmpty(costText.text));
            }
            if (noticeText != null) { noticeText.text = RetryMode ? Loc.T("lc_unavailable") : ""; noticeText.alpha = RetryMode ? 1f : 0f; }
            _shownSeconds = -1;
            SetCountdown(1f, Mathf.CeilToInt(seconds), false);
        }

        /// <summary>Rounded bar: the fill keeps its pill caps (width, not a cropped fill), hidden at 0.</summary>
        public void SetProgress(float f)
        {
            if (progressFill == null) return;
            var rt = progressFill.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(Mathf.Clamp01(f), 1f);
            progressFill.enabled = f > 0.001f;
        }

        public float ProgressFill => progressFill != null && progressFill.enabled ? progressFill.rectTransform.anchorMax.x : 0f;

        private void HideHud(bool hide, float duration)
        {
            if (hideWhileOpen == null || hide == _hudHidden) return;
            if (hide)
            {
                _hudAlpha = new float[hideWhileOpen.Length];
                for (int i = 0; i < hideWhileOpen.Length; i++) if (hideWhileOpen[i] != null) _hudAlpha[i] = hideWhileOpen[i].alpha;
            }
            _hudHidden = hide;
            for (int i = 0; i < hideWhileOpen.Length; i++)
            {
                var cg = hideWhileOpen[i];
                if (cg == null) continue;
                float to = hide ? 0f : (_hudAlpha != null && i < _hudAlpha.Length ? _hudAlpha[i] : 1f);
                cg.DOKill();
                if (duration <= 0f) cg.alpha = to; else cg.DOFade(to, duration).SetUpdate(true).SetLink(cg.gameObject);
            }
        }

        // ------------------------------------------------------------------ show / hide
        /// <summary>Soft entrance: veil fades in over the frozen board, header / countdown / button pop in staggered.</summary>
        public float Show(float duration)
        {
            Wire();
            _seq?.Kill(); _idle?.Kill();
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            FitCharacter();
            group.alpha = 1f;
            group.blocksRaycasts = true; // gameplay behind is blocked from the first frame
            group.interactable = true;
            SetReviveInteractable(false);
            SetOverlay(0f);
            foreach (var rt in Parts()) if (rt != null) { rt.localScale = Vector3.one; var cg = Cg(rt); cg.alpha = 0f; }
            if (characterSlot != null) { characterSlot.DOKill(); characterSlot.anchoredPosition = Vector2.zero; }
            float d = Mathf.Max(0.2f, duration);
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Join(DOTween.To(() => overlay.color.a, SetOverlay, overlayAlpha, d * 0.8f).SetEase(Ease.OutQuad));
            int i = 0;
            foreach (var rt in Parts())
            {
                if (rt == null) continue;
                float at = d * 0.18f + i++ * 0.06f;
                rt.localScale = Vector3.one * 0.86f;
                _seq.Insert(at, Cg(rt).DOFade(1f, 0.22f));
                _seq.Insert(at, rt.DOScale(1f, 0.32f).SetEase(Ease.OutBack, 1.8f));
            }
            HideHud(true, d * 0.6f);
            StartIdle();
            // the countdown may only start once the REVIVE button has fully popped in (never a faded button at "5")
            float lastIn = d * 0.18f + (i - 1) * 0.06f + 0.32f;
            return Mathf.Max(d, lastIn + 0.02f);
        }

        private RectTransform[] Parts() => new[] { header, countdownRoot, progressRoot, actionRoot };

        private static CanvasGroup Cg(RectTransform rt)
        {
            var cg = rt.GetComponent<CanvasGroup>();
            return cg != null ? cg : rt.gameObject.AddComponent<CanvasGroup>();
        }

        private void StartIdle()
        {
            _idle?.Kill();
            _idle = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).SetLoops(-1);
            if (reviveGlow != null)
            {
                var c = reviveGlow.color; c.a = 0.25f; reviveGlow.color = c;
                _idle.Join(reviveGlow.DOFade(0.65f, 0.9f).SetEase(Ease.InOutSine).SetLoops(2, LoopType.Yoyo));
            }
            if (countdownGlow != null)
            {
                var c = countdownGlow.color; c.a = 0.35f; countdownGlow.color = c;
                _idle.Join(countdownGlow.DOFade(0.7f, 0.9f).SetEase(Ease.InOutSine).SetLoops(2, LoopType.Yoyo));
            }
            if (_idle.Duration() <= 0f) _idle.AppendInterval(1f);
        }

        /// <summary>Fits PF_CryingWizardCat between the countdown block and the progress card (any aspect ratio).</summary>
        public void FitCharacter()
        {
            if (characterSection == null || characterSlot == null) return;
            Canvas.ForceUpdateCanvases();
            float h = characterSection.rect.height, w = characterSection.rect.width;
            float s = Mathf.Min(characterMaxScale, h / Mathf.Max(1f, characterHeight), w * 0.6f / 410f);
            characterSlot.localScale = Vector3.one * Mathf.Max(0.3f, s);
        }

        public float PlayExit(float duration)
        {
            _seq?.Kill(); _idle?.Kill();
            group.blocksRaycasts = false; // play resumes under the fading veil
            group.interactable = false;
            HideHud(false, duration);
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(group.DOFade(0f, Mathf.Max(0.05f, duration)).SetEase(Ease.InQuad));
            return duration;
        }

        /// <summary>Revive confirmed: the decision UI folds away, the veil thins so the tray → board spell stays readable.</summary>
        public void PlayReviveOutro(float overlayTo, float duration)
        {
            _seq?.Kill(); _idle?.Kill();
            SetReviveInteractable(false);
            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            foreach (var rt in new[] { header, countdownRoot, progressRoot, actionRoot })
            {
                if (rt == null) continue;
                _seq.Join(Cg(rt).DOFade(0f, duration * 0.8f));
                _seq.Join(rt.DOScale(0.9f, duration).SetEase(Ease.InBack));
            }
        }

        /// <summary>
        /// The spell is cast: the veil thins and the cat glides down and shrinks a little so the tray → board flights stay
        /// readable (the character never covers the whole board while tiles return).
        /// </summary>
        public void PlayCastLayout(float overlayTo, float duration)
        {
            var seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            seq.Join(DOTween.To(() => overlay.color.a, SetOverlay, overlayTo, duration).SetEase(Ease.InOutSine));
            if (characterSlot != null && characterSection != null)
            {
                // down and to the side, a little smaller: the board stays readable and the booster bar is never covered
                var to = new Vector2(-characterSection.rect.width * 0.27f, -characterSection.rect.height * 0.2f);
                seq.Join(characterSlot.DOAnchorPos(to, duration).SetEase(Ease.InOutCubic));
                seq.Join(characterSlot.DOScale(characterSlot.localScale * 0.64f, duration).SetEase(Ease.InOutCubic));
            }
        }

        public void HideImmediate()
        {
            _seq?.Kill(); _idle?.Kill(); _notice?.Kill();
            if (group != null) { group.alpha = 0f; group.blocksRaycasts = false; }
            HideHud(false, 0f);
            gameObject.SetActive(false);
        }

        private void SetOverlay(float a)
        {
            if (overlay != null) { var c = overlay.color; c.a = a; overlay.color = c; }
            float k = overlayAlpha > 0f ? a / overlayAlpha : 0f;
            if (vignette != null) { var c = vignette.color; c.a = 0.85f * k; vignette.color = c; }
            if (ambientGlow != null) { var c = ambientGlow.color; c.a = 0.2f * k; ambientGlow.color = c; }
            if (topShade != null) { var c = topShade.color; c.a = 0.95f * k; topShade.color = c; }
            if (bottomShade != null) { var c = bottomShade.color; c.a = 0.9f * k; bottomShade.color = c; }
        }

        // ------------------------------------------------------------------ countdown
        public void SetCountdown(float fraction, int seconds, bool warm)
        {
            if (radialProgress != null)
            {
                radialProgress.fillAmount = Mathf.Clamp01(fraction);
                radialProgress.color = Color.Lerp(radialProgress.color, warm ? progressWarm : progressCalm, 0.12f);
            }
            if (orbitStar != null)
            {
                // the star rides the head of the shrinking arc (fill origin top, clockwise)
                float ang = (90f - 360f * Mathf.Clamp01(fraction)) * Mathf.Deg2Rad;
                orbitStar.anchoredPosition = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * orbitRadius;
                orbitStar.localRotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * 90f);
            }
            if (runeRing != null)
            {
                _runeAngle -= Time.unscaledDeltaTime * 18f;
                runeRing.localRotation = Quaternion.Euler(0f, 0f, _runeAngle);
            }
            seconds = Mathf.Max(0, seconds);
            if (seconds != _shownSeconds)
            {
                _shownSeconds = seconds;
                if (countdownText != null) countdownText.text = seconds.ToString();
                if (restartHint != null) restartHint.text = Loc.T("lc_restarting", seconds);
            }
        }

        public void PunchNumber()
        {
            if (countdownText == null) return;
            var rt = countdownText.rectTransform;
            rt.DOKill(true);
            rt.localScale = Vector3.one;
            rt.DOPunchScale(Vector3.one * 0.11f, 0.3f, 5, 0.6f).SetUpdate(true).SetLink(gameObject);
        }

        public void SetReviveInteractable(bool on)
        {
            if (reviveButton == null) return;
            reviveButton.interactable = on;
            var fb = reviveButton.GetComponent<UIButtonFeedback>();
            if (fb != null) fb.enabled = on;
        }

        public void ShowNotice(string text, float hold = 1.6f)
        {
            if (noticeText == null) return;
            _notice?.Kill();
            noticeText.text = text;
            noticeText.alpha = 0f;
            _notice = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(DOTween.To(() => noticeText.alpha, a => noticeText.alpha = a, 1f, 0.2f))
                .AppendInterval(hold)
                .Append(DOTween.To(() => noticeText.alpha, a => noticeText.alpha = a, 0f, 0.3f));
        }
    }
}

using System;
using System.Collections;
using DG.Tweening;
using PotionPals.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Loading
{
    /// <summary>
    /// Presentation of SCN_Loading: opening sequence (overlapping, never delays loading), looping cinematic motion
    /// (flying cat, moon glow, cloud parallax, logo shine, sparkle bursts), progress bar, rotating tips, error panel
    /// and exit transition. All tweens are linked to this object and killed with the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoadingScreenView : MonoBehaviour
    {
        [Header("Layers")]
        [SerializeField] private CanvasGroup background;
        [SerializeField] private RectTransform moon;
        [SerializeField] private Image moonGlow;
        [SerializeField] private RectTransform cloudBack1, cloudBack2, cloudFront1, cloudFront2;

        [Header("Wizard cat (entrance on root, bob on float, tilt/breath on visual)")]
        [SerializeField] private RectTransform catRoot;
        [SerializeField] private RectTransform catFloat;
        [SerializeField] private RectTransform catVisual;
        [SerializeField] private ParticleSystem sparkleBurst;
        [SerializeField] private float bobHeight = 22f;
        [SerializeField] private float tiltDegrees = 4.5f;
        [Tooltip("Parent of the floating potion / ingredient icons (they bob via UIIdleMotion; this adds a gentle sway).")]
        [SerializeField] private RectTransform floatingIcons;

        [Header("UI")]
        [SerializeField] private CanvasGroup tipGroup;
        [SerializeField] private TextMeshProUGUI tip;
        [SerializeField] private RectTransform logo;
        [SerializeField] private RectTransform logoShine;
        [SerializeField] private CanvasGroup progressGroup;
        [SerializeField] private UIProgressBar progressBar;
        [SerializeField] private TextMeshProUGUI status;
        [SerializeField] private TextMeshProUGUI percentage;
        [SerializeField] private ScreenTransition transition;

        [Header("Error")]
        [SerializeField] private UIPopup errorPopup;
        [SerializeField] private TextMeshProUGUI errorMessage;
        [SerializeField] private Button retryButton;

        public static readonly string[] Tips =
        {
            "A little magic awaits...",
            "Every great wizard starts with a little magic.",
            "Match three ingredients to brew your potion!",
            "Keep your tray from getting too full!",
            "Wonderful potions await you.",
        };

        public event Action RetryRequested;
        public string CurrentTip => tip != null ? tip.text : null;

        private int _tipIndex;
        private Vector2 _catHome;
        private int _lastPercent = -1;

        private void Awake()
        {
            if (retryButton != null) retryButton.onClick.AddListener(() => RetryRequested?.Invoke());
            _tipIndex = UnityEngine.Random.Range(0, Tips.Length);
            if (tip != null) tip.text = Tips[_tipIndex];
            SetProgress(0f);
        }

        private void Start()
        {
            PlayOpening();
            StartLoops();
        }

        private void OnDestroy() => DOTween.Kill(this);

        // ------------------------------------------------------------------ opening (≈ 1 s, overlapping)
        private void PlayOpening()
        {
            _catHome = catRoot.anchoredPosition;
            background.alpha = 0f;
            catRoot.anchoredPosition = _catHome + new Vector2(-1100f, 140f);
            catRoot.localRotation = Quaternion.Euler(0, 0, 10f);
            logo.localScale = Vector3.one * 0.9f;
            var logoGroup = logo.GetComponent<CanvasGroup>();
            if (logoGroup != null) logoGroup.alpha = 0f;
            progressGroup.alpha = 0f;
            tipGroup.alpha = 0f;
            var glowColor = moonGlow.color; float glowA = glowColor.a; glowColor.a = 0f; moonGlow.color = glowColor;

            var s = DOTween.Sequence().SetTarget(this).SetLink(gameObject)
                .Append(background.DOFade(1f, 0.35f))
                .Insert(0.15f, moonGlow.DOFade(glowA, 0.8f))
                .Insert(0.15f, moon.DOScale(1f, 0.8f).From(0.92f).SetEase(Ease.OutCubic))
                .Insert(0.2f, catRoot.DOAnchorPos(_catHome, 0.95f).SetEase(Ease.OutCubic))
                .Insert(0.2f, catRoot.DOLocalRotate(Vector3.zero, 1.0f).SetEase(Ease.OutBack))
                .Insert(0.45f, logo.DOScale(1f, 0.55f).SetEase(Ease.OutBack, 1.6f))
                .Insert(0.55f, progressGroup.DOFade(1f, 0.35f))
                .Insert(0.6f, tipGroup.DOFade(1f, 0.4f));
            if (logoGroup != null) s.Insert(0.45f, logoGroup.DOFade(1f, 0.35f));
        }

        // ------------------------------------------------------------------ cinematic loops
        private void StartLoops()
        {
            // flying: gentle bob, tilt and breath on separate transforms / periods so it never looks mechanical
            catFloat.DOAnchorPosY(catFloat.anchoredPosition.y + bobHeight, 1.25f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(this).SetLink(gameObject);
            catVisual.localRotation = Quaternion.Euler(0, 0, -tiltDegrees);
            catVisual.DOLocalRotate(new Vector3(0, 0, tiltDegrees), 1.45f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(this).SetLink(gameObject);
            catVisual.DOScale(1.015f, 1.3f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(this).SetLink(gameObject);

            // moon glow: slow breathing (scale + opacity), never a flicker
            moonGlow.rectTransform.DOScale(1.08f, 2.2f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(this).SetLink(gameObject);
            DOTween.Sequence().SetTarget(this).SetLink(gameObject).AppendInterval(1f)
                .Append(moonGlow.DOFade(moonGlow.color.a * 0.7f + 0.15f, 2.4f).SetEase(Ease.InOutSine)).SetLoops(-1, LoopType.Yoyo);

            // cloud parallax: back slow, front faster (ping-pong, opposite directions for depth)
            Drift(cloudBack1, 36f, 9f); Drift(cloudBack2, -30f, 10.5f);
            Drift(cloudFront1, -70f, 6.5f); Drift(cloudFront2, 64f, 7.2f);

            // logo shine sweep every ~4.5 s (masked by the logo's own alpha)
            if (logoShine != null)
            {
                float w = ((RectTransform)logoShine.parent).rect.width;
                logoShine.anchoredPosition = new Vector2(-w, 0f);
                DOTween.Sequence().SetTarget(this).SetLink(gameObject).AppendInterval(1.6f)
                    .Append(logoShine.DOAnchorPosX(w, 0.9f).From(new Vector2(-w, 0f)).SetEase(Ease.InOutQuad))
                    .AppendInterval(3.6f).SetLoops(-1);
            }

            // floating potions / ingredients: slow sway on top of their bob, each with its own period and phase
            if (floatingIcons != null)
                for (int i = 0; i < floatingIcons.childCount; i++)
                {
                    var icon = (RectTransform)floatingIcons.GetChild(i);
                    float deg = 7f + i * 1.5f;
                    icon.localRotation = Quaternion.Euler(0, 0, -deg);
                    icon.DOLocalRotate(new Vector3(0, 0, deg), 2.3f + i * 0.45f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo)
                        .SetDelay(i * 0.35f).SetTarget(this).SetLink(gameObject);
                }

            // occasional sparkle burst off the broom (random gap 1.8–3.4 s)
            if (sparkleBurst != null) ScheduleBurst();

            // tips rotate only if loading lasts (never a reason to wait)
            DOTween.Sequence().SetTarget(this).SetLink(gameObject).AppendInterval(3.8f).AppendCallback(NextTip).SetLoops(-1);
        }

        private void Drift(RectTransform rt, float distance, float period)
        {
            if (rt == null) return;
            rt.DOAnchorPosX(rt.anchoredPosition.x + distance, period).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(this).SetLink(gameObject);
        }

        private void ScheduleBurst()
        {
            DOVirtual.DelayedCall(UnityEngine.Random.Range(1.8f, 3.4f), () =>
            {
                if (sparkleBurst == null) return;
                sparkleBurst.Emit(UnityEngine.Random.Range(5, 9));
                ScheduleBurst();
            }).SetTarget(this).SetLink(gameObject);
        }

        private void NextTip()
        {
            if (tip == null) return;
            _tipIndex = (_tipIndex + 1) % Tips.Length;
            DOTween.Sequence().SetTarget(this).SetLink(gameObject)
                .Append(tipGroup.DOFade(0f, 0.25f))
                .AppendCallback(() => tip.text = Tips[_tipIndex])
                .Append(tipGroup.DOFade(1f, 0.35f));
        }

        // ------------------------------------------------------------------ progress / status
        public void SetProgress(float value)
        {
            if (progressBar != null) progressBar.SetValue(value);
            int pct = Mathf.Clamp(Mathf.FloorToInt(value * 100f + 0.0001f), 0, 100);
            if (pct != _lastPercent && percentage != null) { _lastPercent = pct; percentage.text = pct + "%"; }
        }

        public void SetStatus(string text) { if (status != null) status.text = text; }

        // ------------------------------------------------------------------ error
        public void ShowError(string message)
        {
            if (errorMessage != null) errorMessage.text = message;
            if (errorPopup != null) errorPopup.Show();
        }

        public void HideError() { if (errorPopup != null && errorPopup.IsOpen) errorPopup.Hide(); }

        // ------------------------------------------------------------------ exit
        public IEnumerator PlayExit()
        {
            if (sparkleBurst != null) sparkleBurst.Emit(16); // magic sparkle as the cat zooms off into the transition
            var cat = catRoot.DOAnchorPos(catRoot.anchoredPosition + new Vector2(1200f, 220f), 0.55f).SetEase(Ease.InCubic).SetTarget(this).SetLink(gameObject);
            if (transition != null)
            {
                var cover = transition.Cover(0.45f);
                yield return cover.WaitForCompletion();
            }
            else yield return cat.WaitForCompletion();
        }
    }
}

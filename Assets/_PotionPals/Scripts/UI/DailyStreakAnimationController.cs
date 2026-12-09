using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using PotionPals.WizardCat;

namespace PotionPals.UI
{
    public enum StreakCatMood { Idle, Happy, Excited, Celebrate }

    /// <summary>
    /// Presentation of the Daily Magic Streak diorama (DOTween only, unscaled time, killed with the object): Wizard Cat breathing +
    /// blinking (the closed-eye "happy" art), cauldron bubbling and glowing, steam rising, crystals pulsing, a spell cast towards the
    /// cauldron, and the milestone chest (appear, shake, open, legendary celebration). It never touches progress or rewards.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DailyStreakAnimationController : MonoBehaviour
    {
        [Header("Wizard Cat")]
        [SerializeField] private Image cat;
        [SerializeField] private Sprite catIdle, catBlink, catHappy, catExcited, catCelebrate;
        [Header("Cooking animation (sprite sheet frames, played on the cat image)")]
        [Tooltip("When set, the Wizard Cat stirs the cauldron frame by frame (the sheet already contains the cauldron).")]
        [SerializeField] private Sprite[] cookingFrames = new Sprite[0];
        [SerializeField, Min(1f)] private float cookingFps = 12f;
        [Tooltip("Hidden while the cooking animation plays (the separate cauldron and its steam).")]
        [SerializeField] private GameObject[] hideWhenCooking = new GameObject[0];
        [Header("Cauldron")]
        [SerializeField] private RectTransform liquid;
        [SerializeField] private Image cauldronGlow;
        [SerializeField] private Image[] steam = new Image[0];
        [SerializeField] private Image[] crystalGlows = new Image[0];
        [SerializeField] private RectTransform spellOrb;
        [Header("Rigged Wizard Cat (preferred)")]
        [Tooltip("The brewing Wizard Cat: streak / treasure / reward / legendary moments are played by its animator.")]
        [SerializeField] private WizardCatAnimator wizardCat;
        [Header("Chest")]
        [SerializeField] private RectTransform chestRoot;
        [SerializeField] private Image chest;
        [SerializeField] private Image chestGlow;
        [SerializeField] private RectTransform chestRays;

        public StreakCatMood Mood { get; private set; }
        public bool Cooking => cat != null && cookingFrames != null && cookingFrames.Length > 0;
        public int CookingFrame { get; private set; }
        private float _frameClock;
        public bool ChestVisible => chestRoot != null && chestRoot.gameObject.activeSelf;
        public Image Chest => chest;
        public RectTransform ChestRect => chest != null ? chest.rectTransform : chestRoot;

        private readonly List<Tween> _loops = new List<Tween>();
        private Tween _blink;
        private Sequence _chestSeq;
        private Vector2 _catHome, _chestHome;
        private bool _homesCached;

        private void CacheHomes()
        {
            if (_homesCached) return;
            _homesCached = true;
            if (cat != null) _catHome = cat.rectTransform.anchoredPosition;
            if (chestRoot != null) _chestHome = chestRoot.anchoredPosition;
        }

        private void OnEnable()
        {
            CacheHomes();
            if (Cooking)
            {
                foreach (var g in hideWhenCooking) if (g != null) g.SetActive(false);
                _frameClock = 0f; _tempo = 1f;
                ShowFrame(0);
            }
            StartIdle();
        }

        private void Awake() { if (Cooking) ShowFrame(0); }

        private Image _blend;           // the next frame, faded in over the current one (smooth in-betweens, seamless loop)
        private float _tempo = 1f;      // eased towards the mood's speed, never a sudden jump

        /// <summary>
        /// Cooking loop on unscaled time (also runs while the game is paused): a continuous position through the frames, the
        /// next frame cross-faded over the current one, the tempo eased when the mood changes, long hitches clamped.
        /// </summary>
        private void Update()
        {
            if (!Cooking) return;
            EnsureBlend();
            float target = Mood switch { StreakCatMood.Happy => 1.2f, StreakCatMood.Excited => 1.35f, StreakCatMood.Celebrate => 1.5f, _ => 1f };
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _tempo = Mathf.MoveTowards(_tempo, target, dt * 0.8f);
            _frameClock = Mathf.Repeat(_frameClock + dt * cookingFps * _tempo, cookingFrames.Length);
            int i = Mathf.FloorToInt(_frameClock) % cookingFrames.Length;
            ShowFrame(i, _frameClock - Mathf.Floor(_frameClock));
        }

        private void ShowFrame(int i, float blend = 0f)
        {
            CookingFrame = i;
            var f = cookingFrames[i];
            if (f != null && cat.sprite != f) cat.sprite = f;
            if (_blend == null) return;
            var next = cookingFrames[(i + 1) % cookingFrames.Length];
            if (next != null && _blend.sprite != next) _blend.sprite = next;
            _blend.color = new Color(1f, 1f, 1f, blend * blend * (3f - 2f * blend)); // smoothstep fade of the next pose
        }

        /// <summary>Runtime-only overlay (DontSave outside Play mode): same box as the cat, drawn on top of it.</summary>
        private void EnsureBlend()
        {
            if (_blend != null) return;
            var go = new GameObject("CookingBlend", typeof(RectTransform)) { layer = cat.gameObject.layer };
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            var rt = (RectTransform)go.transform;
            rt.SetParent(cat.rectTransform, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            _blend = go.AddComponent<Image>();
            _blend.raycastTarget = false;
            _blend.preserveAspect = cat.preserveAspect;
            _blend.material = cat.material;
            _blend.color = new Color(1f, 1f, 1f, 0f);
        }
        private void OnDisable() => StopAll();

        // ------------------------------------------------------------------ ambient loops
        public void StartIdle()
        {
            StopLoops();
            if (cat != null)
            {
                var rt = cat.rectTransform;
                rt.localScale = Vector3.one;
                _loops.Add(rt.DOScale(new Vector3(1.015f, 0.985f, 1f), 1.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject)); // breathing
                ScheduleBlink();
            }
            if (liquid != null)
            {
                liquid.localScale = Vector3.one;
                _loops.Add(liquid.DOScale(new Vector3(1.04f, 0.92f, 1f), 0.8f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject)); // bubbling
            }
            if (cauldronGlow != null)
                _loops.Add(cauldronGlow.DOFade(0.85f, 1.4f).From(0.4f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
            for (int i = 0; i < steam.Length; i++)
            {
                var s = steam[i];
                if (s == null) continue;
                var rt = s.rectTransform;
                var home = rt.anchoredPosition;
                float dur = 2.6f + i * 0.45f, delay = i * 0.9f;
                var seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).SetLoops(-1, LoopType.Restart).SetDelay(delay)
                    .OnKill(() => { if (rt != null) { rt.anchoredPosition = home; rt.localScale = Vector3.one; } });
                seq.AppendCallback(() => { rt.anchoredPosition = home; rt.localScale = Vector3.one * 0.6f; s.color = new Color(1f, 1f, 1f, 0f); });
                seq.Append(rt.DOAnchorPos(home + new Vector2((i % 2 == 0 ? -1f : 1f) * 18f, 130f), dur).SetEase(Ease.OutSine));
                seq.Join(rt.DOScale(1.35f, dur));
                seq.Join(s.DOFade(0.55f, dur * 0.3f));
                seq.Insert(dur * 0.45f, s.DOFade(0f, dur * 0.55f));
                _loops.Add(seq);
            }
            for (int i = 0; i < crystalGlows.Length; i++)
                if (crystalGlows[i] != null)
                    _loops.Add(crystalGlows[i].DOFade(0.9f, 1.3f + i * 0.35f).From(0.3f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject));
        }

        private void ScheduleBlink()
        {
            _blink?.Kill();
            if (cat == null || catBlink == null || Cooking) return;
            _blink = DOVirtual.DelayedCall(Random.Range(2.6f, 4.4f), () =>
            {
                if (Mood != StreakCatMood.Idle) { ScheduleBlink(); return; }
                cat.sprite = catBlink;
                _blink = DOVirtual.DelayedCall(0.14f, () => { if (Mood == StreakCatMood.Idle) cat.sprite = catIdle; ScheduleBlink(); }).SetUpdate(true).SetLink(gameObject);
            }).SetUpdate(true).SetLink(gameObject);
        }

        public void SetMood(StreakCatMood mood)
        {
            Mood = mood;
            if (cat == null || Cooking) return; // the sheet carries the expressions; the mood only changes its tempo
            cat.sprite = mood switch
            {
                StreakCatMood.Happy => catHappy, StreakCatMood.Excited => catExcited, StreakCatMood.Celebrate => catCelebrate != null ? catCelebrate : catExcited,
                _ => catIdle,
            };
        }

        // ------------------------------------------------------------------ moments
        /// <summary>The cat casts a spell: hop, an orb of light flies into the cauldron, the brew flares.</summary>
        public WizardCatAnimator WizardCat => wizardCat;

        public float CastSpell()
        {
            CacheHomes();
            if (wizardCat != null) { wizardCat.PlayStreakIncreased(); return 1.2f; }  // the real progression event, never the data
            SetMood(StreakCatMood.Happy);
            if (Cooking)
            {
                cat.rectTransform.DOKill(true);
                cat.rectTransform.DOPunchScale(new Vector3(0.06f, 0.06f, 0f), 0.5f, 4, 0.5f).SetUpdate(true).SetLink(gameObject).OnComplete(StartIdle);
                Flare();
                return 0.5f;
            }
            if (cat != null)
            {
                var rt = cat.rectTransform;
                rt.DOKill(true);
                rt.anchoredPosition = _catHome;
                rt.DOPunchAnchorPos(new Vector2(0f, 26f), 0.5f, 4, 0.5f).SetUpdate(true).SetLink(gameObject);
                rt.DOPunchRotation(new Vector3(0f, 0f, -6f), 0.5f, 4, 0.5f).SetUpdate(true).SetLink(gameObject)
                  .OnComplete(StartIdle);
            }
            if (spellOrb != null && cat != null && liquid != null)
            {
                spellOrb.gameObject.SetActive(true);
                spellOrb.DOKill();
                spellOrb.position = cat.rectTransform.position;
                spellOrb.localScale = Vector3.one * 0.4f;
                DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                    .Append(spellOrb.DOScale(1f, 0.15f))
                    .Append(spellOrb.DOJump(liquid.position, 120f * spellOrb.parent.lossyScale.y, 1, 0.45f).SetEase(Ease.InQuad)) // arc of ~120 UI px
                    .Append(spellOrb.DOScale(0f, 0.12f))
                    .OnComplete(() => { spellOrb.gameObject.SetActive(false); Flare(); });
            }
            else Flare();
            return 0.75f;
        }

        public void Flare()
        {
            if (cauldronGlow != null)
            {
                cauldronGlow.DOKill();
                cauldronGlow.color = new Color(cauldronGlow.color.r, cauldronGlow.color.g, cauldronGlow.color.b, 1f);
                cauldronGlow.rectTransform.DOPunchScale(Vector3.one * 0.25f, 0.5f, 4, 0.5f).SetUpdate(true).SetLink(gameObject);
                cauldronGlow.DOFade(0.6f, 0.8f).SetDelay(0.2f).SetUpdate(true).SetLink(gameObject)
                    .OnComplete(() => _loops.Add(cauldronGlow.DOFade(0.85f, 1.4f).From(0.4f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetLink(gameObject)));
            }
        }

        /// <summary>Shows the milestone chest on the platform (rising from the cauldron's light when animated).</summary>
        public void ShowChest(Sprite sprite, Color tint, bool animate, float duration = 0.55f, float scale = 1f)
        {
            if (wizardCat != null && animate) wizardCat.PlayTreasureDiscovered();
            if (chestRoot == null || chest == null) return;
            CacheHomes();
            _chestSeq?.Kill();
            chestRoot.gameObject.SetActive(true);
            chest.sprite = sprite; chest.color = tint; chest.preserveAspect = true;
            chest.rectTransform.localRotation = Quaternion.identity;
            chestRoot.anchoredPosition = _chestHome;
            if (chestGlow != null) chestGlow.color = new Color(1f, 0.82f, 0.4f, 0.55f);
            if (chestRays != null) chestRays.gameObject.SetActive(scale > 1.05f);
            if (!animate) { chestRoot.localScale = Vector3.one * scale; StartChestIdle(); return; }
            chestRoot.localScale = Vector3.zero;
            _chestSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(chestRoot.DOScale(scale, duration).SetEase(Ease.OutBack, 1.8f))
                .Join(chestRoot.DOAnchorPos(_chestHome, duration).From(_chestHome + new Vector2(-90f, -40f)).SetEase(Ease.OutCubic))
                .OnComplete(StartChestIdle);
        }

        private void StartChestIdle()
        {
            if (chestRoot == null) return;
            _chestSeq?.Kill();
            _chestSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject).SetLoops(-1, LoopType.Yoyo)
                .Append(chestRoot.DOAnchorPosY(_chestHome.y + 10f, 1.1f).SetEase(Ease.InOutSine));
            if (chestRays != null && chestRays.gameObject.activeSelf)
                _loops.Add(chestRays.DOLocalRotate(new Vector3(0f, 0f, -360f), 12f, RotateMode.FastBeyond360).SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true).SetLink(gameObject));
        }

        public void HideChest()
        {
            _chestSeq?.Kill();
            if (chestRoot != null) chestRoot.gameObject.SetActive(false);
        }

        /// <summary>Anticipation shake + growing glow. Returns its duration.</summary>
        public float ShakeChest(float duration)
        {
            if (chestRoot == null || chest == null) return 0f;
            _chestSeq?.Kill();
            chestRoot.anchoredPosition = _chestHome;
            chest.rectTransform.DOPunchRotation(new Vector3(0f, 0f, 12f), duration, 10, 0.6f).SetUpdate(true).SetLink(gameObject);
            if (chestGlow != null)
            {
                chestGlow.DOFade(1f, duration).SetUpdate(true).SetLink(gameObject);
                chestGlow.rectTransform.DOScale(1.35f, duration).SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
            }
            return duration;
        }

        /// <summary>The chest bursts open (open art when provided) and fades away to reveal the rewards.</summary>
        public void OpenChest(Sprite openSprite, float duration)
        {
            if (wizardCat != null) wizardCat.PlayRewardClaimed();
            if (chestRoot == null || chest == null) return;
            if (openSprite != null) chest.sprite = openSprite;
            chestRoot.DOPunchScale(new Vector3(0.22f, -0.16f, 0f), duration, 5, 0.6f).SetUpdate(true).SetLink(gameObject);
            if (chestGlow != null)
            {
                chestGlow.DOKill();
                chestGlow.DOFade(0f, duration * 2f).SetDelay(duration).SetUpdate(true).SetLink(gameObject);
                chestGlow.rectTransform.DOScale(1f, duration * 2f).SetDelay(duration).SetUpdate(true).SetLink(gameObject);
            }
            chest.DOFade(0.35f, duration * 2f).SetDelay(duration * 1.5f).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>Legendary chest / completed cycle: the cat celebrates and the whole diorama pulses.</summary>
        public void Celebrate()
        {
            if (wizardCat != null) wizardCat.PlayLegendaryCelebration();
            SetMood(StreakCatMood.Celebrate);
            if (cat != null) cat.rectTransform.DOPunchScale(Vector3.one * 0.16f, 0.6f, 5, 0.6f).SetUpdate(true).SetLink(gameObject);
            Flare();
            foreach (var g in crystalGlows) if (g != null) g.rectTransform.DOPunchScale(Vector3.one * 0.3f, 0.6f, 4, 0.5f).SetUpdate(true).SetLink(gameObject);
        }

        // ------------------------------------------------------------------ cleanup
        private void StopLoops()
        {
            foreach (var t in _loops) t?.Kill();
            _loops.Clear();
            _blink?.Kill();
            if (cat != null) cat.rectTransform.localScale = Vector3.one;
            if (liquid != null) liquid.localScale = Vector3.one;
        }

        public void StopAll()
        {
            StopLoops();
            _chestSeq?.Kill();
            if (cat != null) { cat.rectTransform.DOKill(); if (_homesCached) cat.rectTransform.anchoredPosition = _catHome; cat.rectTransform.localRotation = Quaternion.identity; }
            if (chest != null) { chest.DOKill(); chest.rectTransform.DOKill(); chest.rectTransform.localRotation = Quaternion.identity; }
            if (chestRoot != null) { chestRoot.DOKill(); if (_homesCached) chestRoot.anchoredPosition = _chestHome; }
            if (chestGlow != null) { chestGlow.DOKill(); chestGlow.rectTransform.DOKill(); chestGlow.rectTransform.localScale = Vector3.one; }
            if (chestRays != null) chestRays.DOKill();
            if (spellOrb != null) { spellOrb.DOKill(); spellOrb.gameObject.SetActive(false); }
            if (cauldronGlow != null) { cauldronGlow.DOKill(); cauldronGlow.rectTransform.DOKill(); cauldronGlow.rectTransform.localScale = Vector3.one; }
            foreach (var g in crystalGlows) if (g != null) { g.DOKill(); g.rectTransform.DOKill(); g.rectTransform.localScale = Vector3.one; }
        }
    }
}

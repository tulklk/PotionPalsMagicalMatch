using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// Wizard Cat narrator + speech bubble. Fade + slight scale in; optional typewriter that never blocks: the first tap
    /// on the bubble reveals the whole line, the next tap (tap-to-continue steps) raises <see cref="ContinueRequested"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialDialogueView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform root;
        [SerializeField] private Image mascot;
        [SerializeField] private Sprite pointing, happy, worried, celebrate;
        [SerializeField] private RectTransform bubble;
        [SerializeField] private TextMeshProUGUI text;
        [SerializeField] private TextMeshProUGUI continueHint;
        [Tooltip("Pill behind \"Tap to continue\" (parent of the hint text): it carries the hint's position and gentle breathing.")]
        [SerializeField] private Image continuePill;
        [Tooltip("Draw the pill's plate (dark fill + rim) behind the hint. Off: only the \"Tap to continue\" text shows.")]
        [SerializeField] private bool showContinuePlate = false;
        [SerializeField] private Button bubbleButton;
        [SerializeField] private float charsPerSecond = 60f;
        [Tooltip("Where the dialogue sits (an empty, non-interactive zone such as the cauldron area).")]
        [SerializeField] private RectTransform anchor;
        [Tooltip("Words / phrases tinted in the dialogue (first match, case-insensitive) so the lesson's key idea stands out.")]
        [SerializeField] private string[] keywords =
        {
            "three matching", "top tiles", "hidden ingredients", "Undo", "Shuffle", "shuffle", "magic wand", "wand",
            "tray", "Magic Combo", "back to back", "three", "matching",
            // Vietnamese narrator lines (same lesson words)
            "ba nguyên liệu giống nhau", "nguyên liệu ẩn", "Hoàn tác", "xáo trộn", "Đũa phép", "đũa phép", "khay", "Combo Phép Thuật",
        };
        [SerializeField] private Color keywordColor = new Color(0.18f, 0.6f, 0.27f, 1f);
        [SerializeField] private float mascotBob = 9f;

        public event Action ContinueRequested;
        public bool Visible { get; private set; }
        public bool FullyShown => text.maxVisibleCharacters >= _length;
        /// <summary>The line as authored (without the keyword colour tags).</summary>
        public string CurrentText => _plain;
        public TutorialExpression Expression { get; private set; }

        private bool _tapToContinue;
        private float _shown;
        private int _length;
        private Sequence _seq;
        private Tween _idle, _bob;
        private string _plain = "";
        private Vector2 _mascotHome;
        private bool _mascotHomeSet;

        private void Awake()
        {
            group.alpha = 0f;
            group.blocksRaycasts = false;
            bubbleButton.onClick.AddListener(OnBubbleTapped);
        }

        private void OnDisable() { _seq?.Kill(); _idle?.Kill(); _bob?.Kill(); }

        private bool _placed;
        private float _scale = 1f;
        public RectTransform Root => root;

        /// <summary>Position (dialogue parent space) and scale chosen by the tutorial for the free area of this level.</summary>
        public void PlaceAt(Vector2 localPosition, float scale)
        {
            _placed = true;
            _scale = scale;
            root.localPosition = new Vector3(localPosition.x, localPosition.y, root.localPosition.z);
        }

        public void Show(string line, TutorialExpression expression, bool tapToContinue)
        {
            Visible = true;
            gameObject.SetActive(true);
            if (!_placed && anchor != null) root.position = new Vector3(anchor.position.x, anchor.position.y, root.position.z);
            Expression = expression;
            mascot.sprite = expression switch
            {
                TutorialExpression.Happy => happy != null ? happy : pointing,
                TutorialExpression.Worried => worried != null ? worried : pointing,
                TutorialExpression.Celebrate => celebrate != null ? celebrate : pointing,
                _ => pointing,
            };
            _plain = PotionPals.UI.UIText.Normalize(PotionPals.Core.Loc.Line(line)); // authored English → current language; NFC glyphs
            text.text = Highlight(_plain);
            text.ForceMeshUpdate();
            _length = text.textInfo.characterCount;
            _shown = 0f;
            text.maxVisibleCharacters = 0;
            _tapToContinue = tapToContinue;
            if (continueHint != null) { continueHint.gameObject.SetActive(tapToContinue); continueHint.alpha = 0f; }
            if (continuePill != null)
            {
                continuePill.DOKill(); continuePill.rectTransform.DOKill();
                continuePill.gameObject.SetActive(tapToContinue);
                continuePill.enabled = showContinuePlate; // text only: no plate / rim behind "Tap to continue"
                var pc = continuePill.color; pc.a = 0f; continuePill.color = pc; continuePill.rectTransform.localScale = Vector3.one;
            }

            _seq?.Kill(); _idle?.Kill(); _bob?.Kill();
            group.blocksRaycasts = true;
            root.localScale = Vector3.one * (0.9f * _scale);
            mascot.rectTransform.localRotation = Quaternion.identity;
            _seq = DOTween.Sequence().SetLink(gameObject)
                .Append(group.DOFade(1f, 0.22f))
                .Join(root.DOScale(_scale, 0.32f).SetEase(Ease.OutBack, 2f))
                .Join(mascot.rectTransform.DOPunchRotation(new Vector3(0, 0, 6f), 0.4f, 6, 0.5f));
            _idle = mascot.rectTransform.DOScale(new Vector3(0.985f, 1.02f, 1f), 0.9f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
            // gentle hover of the narrator (separate from the breath so the two never sync)
            if (!_mascotHomeSet) { _mascotHome = mascot.rectTransform.anchoredPosition; _mascotHomeSet = true; }
            mascot.rectTransform.anchoredPosition = _mascotHome;
            _bob = mascot.rectTransform.DOAnchorPosY(_mascotHome.y + mascotBob, 1.15f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
        }

        /// <summary>Tints the lesson's key words (first occurrence of each, longest phrases first, never nested).</summary>
        private string Highlight(string line)
        {
            if (string.IsNullOrEmpty(line) || keywords == null || keywords.Length == 0) return line;
            var spans = new List<(int start, int end)>();
            foreach (var k in keywords)
            {
                if (string.IsNullOrEmpty(k) || spans.Count >= 2) continue;
                int i = line.IndexOf(k, StringComparison.OrdinalIgnoreCase);
                if (i < 0) continue;
                int e = i + k.Length;
                bool wordStart = i == 0 || !char.IsLetter(line[i - 1]), wordEnd = e >= line.Length || !char.IsLetter(line[e]);
                if (!wordStart || !wordEnd) continue;
                bool overlaps = false;
                foreach (var s in spans) if (i < s.end && e > s.start) { overlaps = true; break; }
                if (!overlaps) spans.Add((i, e));
            }
            if (spans.Count == 0) return line;
            spans.Sort((a, b) => a.start.CompareTo(b.start));
            var hex = ColorUtility.ToHtmlStringRGB(keywordColor);
            var sb = new System.Text.StringBuilder(line.Length + 40);
            int at = 0;
            foreach (var s in spans)
            {
                sb.Append(line, at, s.start - at).Append("<color=#").Append(hex).Append('>').Append(line, s.start, s.end - s.start).Append("</color>");
                at = s.end;
            }
            sb.Append(line, at, line.Length - at);
            return sb.ToString();
        }

        public void Hide()
        {
            if (!Visible) return;
            Visible = false;
            _seq?.Kill(); _idle?.Kill(); _bob?.Kill();
            group.blocksRaycasts = false;
            if (!gameObject.activeInHierarchy) { group.alpha = 0f; return; }
            _seq = DOTween.Sequence().SetLink(gameObject).Append(group.DOFade(0f, 0.18f)).Join(root.DOScale(0.94f * _scale, 0.18f));
        }

        public void HideImmediate()
        {
            Visible = false;
            _seq?.Kill(); _idle?.Kill(); _bob?.Kill();
            group.alpha = 0f;
            group.blocksRaycasts = false;
        }

        /// <summary>Reveals the full line immediately (no waiting just to read).</summary>
        public void RevealAll()
        {
            _shown = _length;
            text.maxVisibleCharacters = _length;
            if (continueHint != null && _tapToContinue) { continueHint.DOFade(1f, 0.2f).SetLink(gameObject); ShowPill(); }
        }

        /// <summary>Same as a tap on the bubble (QA / automated tests).</summary>
        public void Tap() => OnBubbleTapped();

        private void OnBubbleTapped()
        {
            if (!Visible) return;
            if (!FullyShown) { RevealAll(); return; }
            if (_tapToContinue) ContinueRequested?.Invoke();
        }

        private void Update()
        {
            if (!Visible || FullyShown) return;
            _shown += Time.unscaledDeltaTime * charsPerSecond;
            text.maxVisibleCharacters = Mathf.Min(_length, Mathf.FloorToInt(_shown));
            if (FullyShown && continueHint != null && _tapToContinue)
            { continueHint.DOFade(1f, 0.25f).SetLink(gameObject); ShowPill(); }
        }

        private void ShowPill()
        {
            if (continuePill == null || !continuePill.gameObject.activeSelf) return;
            continuePill.DOKill(); continuePill.rectTransform.DOKill();
            continuePill.DOFade(1f, 0.25f).SetLink(gameObject);
            continuePill.rectTransform.localScale = Vector3.one;
            continuePill.rectTransform.DOScale(1.06f, 0.7f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetDelay(0.25f).SetLink(gameObject);
        }
    }
}

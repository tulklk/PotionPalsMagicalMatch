using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Tutorial
{
    /// <summary>
    /// PF_TutorialOverlay root: DimOverlay (functional cut-out) + TargetHighlightRoot (decorative Tutorial_Spotlight beam and
    /// pulsing ring, both kept in the prefab but never shown). Follows its targets every frame through world-space corners, so it stays correct for any
    /// aspect ratio, board scale or moving target (no hard-coded positions).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialOverlayView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private SpotlightDimGraphic dim;
        [SerializeField] private RectTransform highlightRoot;
        [SerializeField] private Image spotlight;
        [SerializeField] private Image ring;
        [SerializeField] private float padding = 16f;
        [Tooltip("Linear-space blending: 0.82 reads as roughly a 55 % darkening on screen.")]
        [SerializeField] private float dimAlpha = 0.82f;
        [Tooltip("Only this band (the board) is darkened; HUD, tray and boosters stay bright. Input shielding stays full-screen.")]
        [SerializeField] private RectTransform dimArea;
        [SerializeField] private float dimEdgeSoftness = 48f;

        public SpotlightMode Mode { get; private set; }
        public bool Visible { get; private set; }
        public SpotlightDimGraphic Dim => dim;
        public IReadOnlyList<RectTransform> Targets => _targets;
        /// <summary>Union of the targets in the overlay's local space (last frame).</summary>
        public Rect TargetRect { get; private set; }

        private readonly List<RectTransform> _targets = new List<RectTransform>();
        private readonly Vector3[] _corners = new Vector3[4];
        private Tween _ringLoop;
        private Tween _fade;

        private void Awake()
        {
            group.alpha = 0f;
            group.blocksRaycasts = false;
            highlightRoot.gameObject.SetActive(false);
        }

        private void OnDisable() { _ringLoop?.Kill(); _fade?.Kill(); ReleaseLifted(); }

        // ------------------------------------------------------------------ lifted targets
        private struct Lifted { public Canvas canvas; public GraphicRaycaster raycaster; public bool addedCanvas, addedRaycaster, prevOverride; public int prevLayer, prevOrder; }
        private readonly List<Lifted> _lifted = new List<Lifted>();
        private Canvas _ownCanvas;
        public int LiftedCount => _lifted.Count;

        /// <summary>
        /// Only what the player is guided to tap is bright: each item gets a temporary nested Canvas sorted just above the dim
        /// (plus a raycaster so taps reach it); the dim itself is drawn solid, without a lit cut-out region.
        /// </summary>
        public void SetLifted(IList<RectTransform> items)
        {
            ReleaseLifted();
            if (items == null) return;
            if (_ownCanvas == null) _ownCanvas = dim != null ? dim.canvas : GetComponentInParent<Canvas>();
            int layer = _ownCanvas != null ? _ownCanvas.sortingLayerID : 0, order = (_ownCanvas != null ? _ownCanvas.sortingOrder : 0) + 1;
            for (int idx = 0; idx < items.Count; idx++)
            {
                var it = items[idx];
                if (it == null) continue;
                var l = new Lifted { canvas = it.GetComponent<Canvas>() };
                l.addedCanvas = l.canvas == null;
                // the lifted item keeps the vertex streams its parent canvas provides: tiles feed the dissolve shader through
                // TexCoord1–3 (UIDissolveEffect), and without them a lifted tile's icon is cut down to a corner
                var parentCanvas = it.parent != null ? it.parent.GetComponentInParent<Canvas>() : null;
                if (l.addedCanvas) l.canvas = it.gameObject.AddComponent<Canvas>();
                if (parentCanvas != null) l.canvas.additionalShaderChannels |= parentCanvas.rootCanvas.additionalShaderChannels | parentCanvas.additionalShaderChannels;
                else { l.prevOverride = l.canvas.overrideSorting; l.prevLayer = l.canvas.sortingLayerID; l.prevOrder = l.canvas.sortingOrder; }
                // later items draw above earlier ones (e.g. the tray first, then its tile layer on top); capped below the hand / narrator
                l.canvas.overrideSorting = true; l.canvas.sortingLayerID = layer; l.canvas.sortingOrder = Mathf.Min(order + idx, order + 6);
                l.raycaster = it.GetComponent<GraphicRaycaster>();
                l.addedRaycaster = l.raycaster == null;
                if (l.addedRaycaster) l.raycaster = it.gameObject.AddComponent<GraphicRaycaster>();
                _lifted.Add(l);
            }
        }

        public void ReleaseLifted()
        {
            foreach (var l in _lifted)
            {
                if (l.canvas == null) continue; // the view was destroyed (e.g. matched) together with its canvas
                if (l.addedRaycaster && l.raycaster != null) DestroyImmediate(l.raycaster);
                if (l.addedCanvas) DestroyImmediate(l.canvas);
                else { l.canvas.overrideSorting = l.prevOverride; l.canvas.sortingLayerID = l.prevLayer; l.canvas.sortingOrder = l.prevOrder; }
            }
            _lifted.Clear();
        }

        public void Show(SpotlightMode mode, IList<RectTransform> targets, bool blockInput)
        {
            Mode = mode;
            _targets.Clear();
            if (targets != null) foreach (var t in targets) if (t != null) _targets.Add(t);
            if (mode == SpotlightMode.None) { Hide(); return; }

            Visible = true;
            gameObject.SetActive(true);
            dim.BlocksInput = blockInput;
            dim.DrawHole = false; // no lit region: the target itself is lifted above the dim (SetLifted)
            group.blocksRaycasts = blockInput;
            var c = dim.color; c.a = blockInput ? dimAlpha : dimAlpha * 0.5f; dim.color = c; // contextual tips only soften the scene
            bool spot = mode == SpotlightMode.Spotlight && _targets.Count > 0;
            if (!spot) dim.ClearHole();
            highlightRoot.gameObject.SetActive(spot);
            _fade?.Kill();
            _fade = group.DOFade(1f, 0.25f).SetUpdate(true).SetLink(gameObject);
            _ringLoop?.Kill();
            HideDecorations(); // pulsing ring + Tutorial_Spotlight ellipse removed by request (dim cut-out + hand are enough)
            LateUpdate();
        }

        private void HideDecorations()
        {
            if (ring != null && ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
            if (spotlight != null && spotlight.gameObject.activeSelf) spotlight.gameObject.SetActive(false);
        }

        /// <summary>Target list changed (e.g. one of two tiles was collected).</summary>
        public void SetTargets(IList<RectTransform> targets)
        {
            _targets.Clear();
            if (targets != null) foreach (var t in targets) if (t != null) _targets.Add(t);
            if (_targets.Count == 0) { dim.ClearHole(); highlightRoot.gameObject.SetActive(false); }
        }

        public void Hide()
        {
            Visible = false;
            _targets.Clear();
            ReleaseLifted();
            _ringLoop?.Kill();
            dim.BlocksInput = false;
            group.blocksRaycasts = false;
            _fade?.Kill();
            if (!gameObject.activeInHierarchy) { group.alpha = 0f; return; }
            _fade = group.DOFade(0f, 0.2f).SetUpdate(true).SetLink(gameObject).OnComplete(() =>
            {
                dim.ClearHole();
                highlightRoot.gameObject.SetActive(false);
            });
        }

        public void HideImmediate()
        {
            Visible = false;
            _targets.Clear();
            ReleaseLifted();
            _ringLoop?.Kill(); _fade?.Kill();
            dim.BlocksInput = false;
            group.blocksRaycasts = false;
            group.alpha = 0f;
            dim.ClearHole();
            highlightRoot.gameObject.SetActive(false);
        }

        /// <summary>
        /// Limits the dim's drawing to the board band (full width, soft top/bottom edges) so HUD, tray and boosters stay
        /// bright. Purely visual: raycasts are filtered by <see cref="SpotlightDimGraphic.IsRaycastLocationValid"/>, which
        /// still covers the whole screen.
        /// </summary>
        private void UpdateDimBand()
        {
            if (dimArea == null || dim == null) return;
            var self = (RectTransform)dim.transform;
            dimArea.GetWorldCorners(_corners);
            float y0 = self.InverseTransformPoint(_corners[0]).y, y1 = self.InverseTransformPoint(_corners[1]).y;
            float half = dimEdgeSoftness * 0.5f;
            dim.SetBand(Mathf.Min(y0, y1) - half, Mathf.Max(y0, y1) + half, dimEdgeSoftness);
        }

        private void LateUpdate()
        {
            if (Visible) UpdateDimBand();
            if (!Visible || Mode != SpotlightMode.Spotlight || _targets.Count == 0) return;
            var self = (RectTransform)dim.transform;
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            int used = 0;
            foreach (var t in _targets)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                t.GetWorldCorners(_corners);
                for (int i = 0; i < 4; i++)
                {
                    var p = self.InverseTransformPoint(_corners[i]);
                    xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
                    yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
                }
                used++;
            }
            if (used == 0) return;
            var rect = Rect.MinMaxRect(xMin - padding, yMin - padding, xMax + padding, yMax + padding);
            TargetRect = rect;
            dim.SetHole(rect);

            // decorative beam: the ellipse of Tutorial_Spotlight sits under the target, the cone rises behind it
            highlightRoot.localPosition = self.localPosition + (Vector3)rect.center; // dim and highlight share the overlay root
            highlightRoot.sizeDelta = rect.size;
            float w = Mathf.Clamp(rect.width * 1.55f, 220f, 560f); // wide multi-tile targets keep a tile-sized beam
            spotlight.rectTransform.sizeDelta = new Vector2(w, w);
            spotlight.rectTransform.anchoredPosition = new Vector2(0f, -rect.height * 0.5f + w * 0.28f);
        }
    }
}

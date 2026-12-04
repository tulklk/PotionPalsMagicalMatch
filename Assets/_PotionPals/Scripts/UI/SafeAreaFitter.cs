using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// Fits this RectTransform to Screen.safeArea (notch / camera cutout / rounded corners).
    /// Put HUD, buttons and any interactive UI under this object; full-bleed backgrounds stay outside it.
    /// Works with Device Simulator in Play Mode. Allocation-free per frame (only compares cached values).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        [SerializeField] private bool applyLeft = true;
        [SerializeField] private bool applyRight = true;
        [SerializeField] private bool applyTop = true;
        [SerializeField] private bool applyBottom = true;

        private RectTransform _rect;
        private Rect _lastSafeArea;
        private Vector2Int _lastScreenSize;

        private void OnEnable()
        {
            _rect = (RectTransform)transform;
            Apply(force: true);
        }

        private void Update() => Apply(force: false);

        public void Apply(bool force)
        {
            var safe = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (!force && safe == _lastSafeArea && size == _lastScreenSize) return;
            if (size.x <= 0 || size.y <= 0) return;

            _lastSafeArea = safe;
            _lastScreenSize = size;

            var min = new Vector2(applyLeft ? safe.xMin / size.x : 0f, applyBottom ? safe.yMin / size.y : 0f);
            var max = new Vector2(applyRight ? safe.xMax / size.x : 1f, applyTop ? safe.yMax / size.y : 1f);

            _rect.anchorMin = min;
            _rect.anchorMax = max;
            _rect.offsetMin = Vector2.zero;
            _rect.offsetMax = Vector2.zero;
        }
    }
}

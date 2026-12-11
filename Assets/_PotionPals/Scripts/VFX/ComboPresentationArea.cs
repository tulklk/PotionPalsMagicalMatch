using UnityEngine;

namespace PotionPals.VFX
{
    /// <summary>
    /// Screen_Gameplay/ComboVfxArea: the part of the gameplay screen where combo spells may draw — from just under the tray down to
    /// just above the booster bar (anchored to both, so it follows every aspect ratio / safe area). <see cref="Anchor"/> is where the
    /// spell plays (just under the combo text). <see cref="Apply"/> publishes the area to the particle shader (global clip rect with a
    /// soft edge), so clipped layers fade out before the tray, level label, coins, settings or boosters. No per-frame work.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class ComboPresentationArea : MonoBehaviour
    {
        [Tooltip("Where combo spells play (a child of this area).")]
        [SerializeField] private RectTransform anchor;
        [Tooltip("Soft fade at the edges of the area, in canvas units.")]
        [SerializeField] private float feather = 70f;

        private static readonly int ClipId = Shader.PropertyToID("_PP_VfxClip");
        private static readonly int FeatherId = Shader.PropertyToID("_PP_VfxClipFeather");
        private readonly Vector3[] _corners = new Vector3[4];

        public RectTransform Anchor => anchor;
        public Vector3 AnchorPosition => anchor != null ? anchor.position : transform.position;
        /// <summary>World-space area (x, y min / max) from the last <see cref="Apply"/>.</summary>
        public Rect WorldRect { get; private set; }

        /// <summary>Recomputes the area from the current layout and sends it to the shader (call before spawning a clipped effect).</summary>
        public void Apply()
        {
            var rt = (RectTransform)transform;
            rt.GetWorldCorners(_corners);
            var r = Rect.MinMaxRect(_corners[0].x, _corners[0].y, _corners[2].x, _corners[2].y);
            WorldRect = r;
            Shader.SetGlobalVector(ClipId, new Vector4(r.xMin, r.yMin, r.xMax, r.yMax));
            Shader.SetGlobalFloat(FeatherId, feather * rt.lossyScale.y);
        }

        private void OnDisable() => Shader.SetGlobalVector(ClipId, Vector4.zero); // no stale area after a scene change
    }
}

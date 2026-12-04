using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.Presentation
{
    /// <summary>One of the 7 tray slots (PF_TraySlot). Tiles are parented to <see cref="Anchor"/> in Phase 2.</summary>
    [DisallowMultipleComponent]
    public sealed class TraySlotView : MonoBehaviour
    {
        [SerializeField] private Image frame;
        [SerializeField] private RectTransform anchor;
        [SerializeField] private Sprite emptySprite;
        [SerializeField] private Sprite filledSprite;

        public RectTransform Anchor => anchor;

        public void SetFilled(bool filled)
        {
            if (frame != null) frame.sprite = filled && filledSprite != null ? filledSprite : emptySprite;
        }
    }
}

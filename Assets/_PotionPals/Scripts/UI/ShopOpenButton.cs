using PotionPals.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>Opens the Magic Shop on a given tab (Home shop button, coin "+" button, gameplay HUD button).</summary>
    [DisallowMultipleComponent]
    public sealed class ShopOpenButton : MonoBehaviour
    {
        [SerializeField] private ShopController shop;
        [SerializeField] private ShopCategory tab = ShopCategory.Bundles;
        [SerializeField] private Button button;

        public Button Button => button;

        private void Awake() { if (button != null) button.onClick.AddListener(() => { if (shop != null) shop.Open(tab); }); }
    }
}

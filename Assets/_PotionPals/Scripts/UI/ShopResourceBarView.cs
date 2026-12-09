using System.Collections.Generic;
using PotionPals.Core;
using PotionPals.Gameplay;
using UnityEngine;

namespace PotionPals.UI
{
    /// <summary>
    /// Coins / Undo / Shuffle / Magic Match from the real save, refreshed after every persisted change (event, no polling).
    /// A reward animation can hold a resource at its old value until its flying icons land, then count it up; any interruption
    /// releases everything to the committed values.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopResourceBarView : MonoBehaviour
    {
        [SerializeField] private ShopResourceItemView[] items = new ShopResourceItemView[0];

        private readonly HashSet<RewardKind> _held = new HashSet<RewardKind>();

        public ShopResourceItemView Item(RewardKind k)
        {
            foreach (var i in items) if (i != null && i.Kind == k) return i;
            return null;
        }

        private void OnEnable()
        {
            PlayerProgressService.Saved += OnSaved;
            Refresh(PlayerProgressService.Load(), false);
        }

        private void OnDisable()
        {
            PlayerProgressService.Saved -= OnSaved;
            _held.Clear();
        }

        private void OnSaved(PlayerProgressData p) => Refresh(p, true);

        public static int ValueOf(PlayerProgressData p, RewardKind k) => k switch
        {
            RewardKind.Undo => p.Charges(BoosterType.Undo),
            RewardKind.Shuffle => p.Charges(BoosterType.Shuffle),
            RewardKind.MagicMatch => p.Charges(BoosterType.MagicMatch),
            _ => p.coins,
        };

        public void Refresh(PlayerProgressData p, bool animate)
        {
            foreach (var i in items)
            {
                if (i == null || _held.Contains(i.Kind)) continue;
                i.Show(ValueOf(p, i.Kind), animate);
            }
        }

        /// <summary>Keep these resources at their displayed value (the save is already committed) until <see cref="Release"/>.</summary>
        public void Hold(IEnumerable<RewardKind> kinds) { foreach (var k in kinds) _held.Add(k); }

        /// <summary>The flying reward arrived: count up to the committed value and pulse.</summary>
        public void Release(RewardKind k, float duration)
        {
            _held.Remove(k);
            var item = Item(k);
            if (item == null) return;
            item.CountTo(ValueOf(PlayerProgressService.Load(), k), duration);
            item.Pulse();
        }

        public void ReleaseAll()
        {
            _held.Clear();
            Refresh(PlayerProgressService.Load(), false);
        }
    }
}

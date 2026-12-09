// Small Magic Shop widgets. Each MonoBehaviour lives in its own file (Unity serialization); this file holds plain helpers only.
using DG.Tweening;
using UnityEngine;

namespace PotionPals.UI
{
    internal static class ShopAnim
    {
        public static void Punch(Transform t, float amount = 0.12f)
        {
            if (t == null) return;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * amount, 0.3f, 6, 0.6f).SetUpdate(true).SetLink(t.gameObject);
        }
    }
}

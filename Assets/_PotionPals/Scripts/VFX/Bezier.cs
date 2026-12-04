using DG.Tweening;
using UnityEngine;

namespace PotionPals.VFX
{
    public static class Bezier
    {
        public static Vector3 Cubic(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        public static Vector3 CubicTangent(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float u = 1f - t;
            return 3f * u * u * (b - a) + 6f * u * t * (c - b) + 3f * t * t * (d - c);
        }

        /// <summary>Tweens a RectTransform's anchoredPosition along a cubic curve (positions in the same parent space).</summary>
        public static Tween AnchoredPath(RectTransform rt, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float duration)
        {
            float t = 0f;
            return DOTween.To(() => t, x => { t = x; rt.anchoredPosition = Cubic(a, b, c, d, x); }, 1f, duration).SetTarget(rt);
        }

        /// <summary>Tweens a Transform's world position along a cubic curve.</summary>
        public static Tween WorldPath(Transform tr, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float duration)
        {
            float t = 0f;
            return DOTween.To(() => t, x => { t = x; tr.position = Cubic(a, b, c, d, x); }, 1f, duration).SetTarget(tr);
        }
    }
}

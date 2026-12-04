using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Core;
using PotionPals.VFX;
using UnityEngine;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Visual tray: 7 slot anchors + the tile views currently in the tray, in the same order as the GameSession tray.
    /// Signature motion: lift → cubic Bézier flight (tilt + shrink) → touchdown squash; match: anticipation → converge
    /// → burst → shader dissolve → close the gap. Every method returns a Sequence the GameFlowController can cancel.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrayController : MonoBehaviour
    {
        [SerializeField] private RectTransform[] slots = new RectTransform[0];
        [Tooltip("Layer above the board where flying / tray tiles live (its own canvas, above trail VFX).")]
        [SerializeField] private RectTransform tileLayer;
        [SerializeField] private float trayTileSize = 124f;

        private readonly Dictionary<int, TileView> _tiles = new Dictionary<int, TileView>();
        public int Count => _tiles.Count;
        public int Capacity => slots.Length;
        public IReadOnlyDictionary<int, TileView> Tiles => _tiles;
        public RectTransform TileLayer => tileLayer;

        /// <summary>Slot centre in tileLayer space — computed from world positions, so it is correct for any aspect ratio.</summary>
        public Vector2 SlotPosition(int index)
        {
            var world = slots[Mathf.Clamp(index, 0, slots.Length - 1)].position;
            return (Vector2)tileLayer.InverseTransformPoint(world);
        }

        public Vector3 SlotWorldPosition(int index) => slots[Mathf.Clamp(index, 0, slots.Length - 1)].position;

        public Sequence AnimateInsert(TileView view, int[] orderAfterInsert, MotionSettings m)
        {
            _tiles[view.TileId] = view;
            var rt = (RectTransform)view.transform;
            rt.SetParent(tileLayer, true);            // worldPositionStays: no visual jump
            rt.SetAsLastSibling();
            view.SetInteractable(false);
            view.SetHighlighted(true);
            float scale = trayTileSize / rt.sizeDelta.x;

            int index = Array.IndexOf(orderAfterInsert, view.TileId);
            Vector2 start = rt.anchoredPosition;
            Vector2 lifted = start + new Vector2(0f, m.selectLift);
            Vector2 target = SlotPosition(index);
            float dx = target.x - lifted.x;
            Vector2 c1 = lifted + new Vector2(dx * 0.12f, m.flyArc);
            Vector2 c2 = target + new Vector2(-dx * 0.08f, m.flyArc * 1.25f);
            float tilt = -Mathf.Clamp(dx / 500f, -1f, 1f) * m.flyTilt;

            var seq = DOTween.Sequence();
            // anticipation: lift + pop
            seq.Append(rt.DOAnchorPos(lifted, m.selectDuration).SetEase(Ease.OutQuad));
            seq.Join(view.Body.DOScale(1.12f, m.selectDuration).SetEase(Ease.OutBack));
            // make room in the tray while the tile flies
            for (int i = 0; i < orderAfterInsert.Length; i++)
            {
                if (orderAfterInsert[i] == view.TileId || !_tiles.TryGetValue(orderAfterInsert[i], out var other)) continue;
                seq.Insert(m.selectDuration, ((RectTransform)other.transform).DOAnchorPos(SlotPosition(i), m.trayReorder).SetEase(m.trayReorderEase));
            }
            // flight
            float flightStart = m.selectDuration;
            seq.Insert(flightStart, Bezier.AnchoredPath(rt, lifted, c1, c2, target, m.flyDuration).SetEase(m.flyEase));
            float tr = 0f;
            seq.Insert(flightStart, DOTween.To(() => tr, x => { tr = x; rt.localRotation = Quaternion.Euler(0, 0, tilt * Mathf.Sin(x * Mathf.PI)); }, 1f, m.flyDuration));
            seq.Insert(flightStart, rt.DOScale(scale, m.flyDuration).SetEase(Ease.InOutQuad));
            seq.Insert(flightStart, view.Body.DOScale(1f, m.flyDuration));
            if (view.Shadow != null) seq.Insert(flightStart, view.Shadow.DOFade(0.25f, m.flyDuration));
            // touchdown: squash/stretch runs on its own so input can resume immediately
            seq.AppendCallback(() =>
            {
                rt.localRotation = Quaternion.identity;
                view.SetHighlighted(false);
                view.Body.DOKill();
                view.Body.localScale = new Vector3(1.2f, 0.78f, 1f);
                view.Body.DOScale(Vector3.one, m.landingDuration * 2.5f).SetEase(Ease.OutElastic, 1.05f, 0.35f).SetLink(view.gameObject);
            });
            return seq;
        }

        /// <summary>Anticipation pop → converge to the middle tile → onPop(world centre) → shader dissolve → close the gap.</summary>
        public Sequence AnimateMatch(int[] matchedIds, int[] orderAfterResolve, MotionSettings m, Action<Vector3> onPop = null)
        {
            var seq = DOTween.Sequence();
            var matched = new List<TileView>();
            foreach (var id in matchedIds)
                if (_tiles.TryGetValue(id, out var v)) { matched.Add(v); _tiles.Remove(id); }
            if (matched.Count == 0) { seq.Append(Reorder(orderAfterResolve, m)); return seq; }

            matched.Sort((a, b) => ((RectTransform)a.transform).anchoredPosition.x.CompareTo(((RectTransform)b.transform).anchoredPosition.x));
            var middle = matched[matched.Count / 2];
            Vector2 mid = ((RectTransform)middle.transform).anchoredPosition + new Vector2(0f, 16f);

            foreach (var v in matched)
            {
                var rt = (RectTransform)v.transform;
                v.Body.DOKill(true);
                seq.Join(v.Body.DOScale(1.16f, m.matchPop).SetEase(Ease.OutQuad));
                seq.Join(rt.DOAnchorPosY(rt.anchoredPosition.y + 16f, m.matchPop).SetEase(Ease.OutQuad));
            }
            foreach (var v in matched)
            {
                var rt = (RectTransform)v.transform;
                if (v == middle) continue;
                var toward = Vector2.Lerp(rt.anchoredPosition + new Vector2(0, 16f), mid, 0.55f);
                seq.Insert(m.matchPop, rt.DOAnchorPos(toward, m.matchConverge).SetEase(Ease.InBack, 2f));
            }
            seq.AppendCallback(() => onPop?.Invoke(middle != null ? middle.transform.position : transform.position));
            foreach (var v in matched)
            {
                var edge = v.Definition != null ? v.Definition.themeColor : Color.white; // LDR hue × edge intensity (no white clipping)
                seq.Join(v.DissolveOut(m.matchDissolve, edge));
                seq.Join(v.Body.DOScale(1.02f, m.matchDissolve).SetEase(Ease.OutQuad));
                if (v.Shadow != null) seq.Join(v.Shadow.DOFade(0f, m.matchDissolve * 0.6f));
            }
            seq.AppendCallback(() => { foreach (var v in matched) if (v != null) { v.KillTweens(); Destroy(v.gameObject); } });
            seq.Append(Reorder(orderAfterResolve, m));
            return seq;
        }

        public Sequence Reorder(int[] order, MotionSettings m)
        {
            var seq = DOTween.Sequence();
            for (int i = 0; i < order.Length; i++)
                if (_tiles.TryGetValue(order[i], out var t))
                    seq.Join(((RectTransform)t.transform).DOAnchorPos(SlotPosition(i), m.trayReorder).SetEase(m.trayReorderEase));
            return seq;
        }

        public void Clear()
        {
            foreach (var v in _tiles.Values)
            {
                if (v == null) continue;
                v.KillTweens();
                Destroy(v.gameObject);
            }
            _tiles.Clear();
        }
    }
}

using System;
using System.Collections.Generic;
using DG.Tweening;
using PotionPals.Core;
using PotionPals.VFX;
using UnityEngine;

namespace PotionPals.Presentation
{
    /// <summary>
    /// Visual tray: 7 slot anchors + the tile views currently in the tray, laid out live from the GameSession tray order
    /// (matched tiles keep their slots until they burst, so picks may overlap).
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
        [Tooltip("Tray tiles sit this much off the slot centre (up = poke over the tray rim, like a raised piece).")]
        [SerializeField] private Vector2 trayTileOffset = Vector2.zero;
        [SerializeField] private float landingWobble = 7f;
        [Header("Slot band (raised-piece look)")]
        [Tooltip("Vertical centre of the slot row inside the tray (0 = equal padding above and below).")]
        [SerializeField] private float slotCenterY = 0f;
        [Tooltip("Slot height (slightly shorter than wide): the tile face covers it completely and still pokes over the top rim.")]
        [SerializeField] private float slotHeight = 124f;

        private void Awake()
        {
            foreach (var s in slots)
            {
                if (s == null) continue;
                s.anchoredPosition = new Vector2(s.anchoredPosition.x, slotCenterY);
                s.sizeDelta = new Vector2(s.sizeDelta.x, slotHeight);
            }
        }

        private readonly Dictionary<int, TileView> _tiles = new Dictionary<int, TileView>();
        [Tooltip("Match: delay between the left, middle and right tile bursting (one after another).")]
        [SerializeField] private float matchStagger = 0.14f;

        // ---- live layout: picks can overlap (the player may keep tapping while earlier tiles still fly / burst)
        private readonly List<int> _order = new List<int>();                          // session tray order (left → right), bursting tiles excluded
        private readonly Dictionary<int, int> _held = new Dictionary<int, int>();     // matched tiles waiting to burst → the slot they keep
        private readonly Dictionary<int, int> _slotOf = new Dictionary<int, int>();
        private readonly HashSet<int> _flying = new HashSet<int>();
        private readonly Dictionary<int, Tween> _slide = new Dictionary<int, Tween>();
        private readonly Dictionary<int, float> _landAt = new Dictionary<int, float>();
        private float _lastLandAt;
        private float _reorderDuration = 0.2f;
        private Ease _reorderEase = Ease.OutQuad;

        public int Count => _tiles.Count;
        public int Capacity => slots.Length;
        public IReadOnlyDictionary<int, TileView> Tiles => _tiles;
        public RectTransform TileLayer => tileLayer;
        /// <summary>Slots in use right now, including matched tiles that have not burst yet.</summary>
        public int VisualCount => _order.Count + _held.Count;
        /// <summary>True while a tile is still flying in or a matched group is still bursting.</summary>
        public bool IsAnimating => _flying.Count > 0 || _held.Count > 0;

        /// <summary>Slot centre in tileLayer space — computed from world positions, so it is correct for any aspect ratio.</summary>
        public Vector2 SlotPosition(int index)
        {
            var world = slots[Mathf.Clamp(index, 0, slots.Length - 1)].position;
            return (Vector2)tileLayer.InverseTransformPoint(world) + trayTileOffset;
        }

        public Vector3 SlotWorldPosition(int index) => slots[Mathf.Clamp(index, 0, slots.Length - 1)].position;

        /// <summary>Slot a tray tile occupies (or flies to) right now.</summary>
        public int SlotIndexOf(int tileId) => _slotOf.TryGetValue(tileId, out var s) ? s : 0;

        private void SetOrder(int[] order)
        {
            _order.Clear();
            if (order != null) _order.AddRange(order);
            Assign();
        }

        /// <summary>Bursting tiles keep their slots; everything else fills the free slots in session order.</summary>
        private void Assign()
        {
            _slotOf.Clear();
            var taken = new HashSet<int>(_held.Values);
            foreach (var kv in _held) _slotOf[kv.Key] = kv.Value;
            int next = 0;
            foreach (var id in _order)
            {
                if (_held.ContainsKey(id)) continue;
                while (taken.Contains(next)) next++;
                _slotOf[id] = next++;
            }
        }

        /// <summary>Slides every landed tile to its current slot (flying tiles steer themselves, bursting ones stay put).</summary>
        private void Relayout()
        {
            foreach (var id in _order)
            {
                if (_flying.Contains(id) || !_tiles.TryGetValue(id, out var v) || v == null) continue;
                var rt = (RectTransform)v.transform;
                var to = SlotPosition(SlotIndexOf(id));
                if (_slide.TryGetValue(id, out var old) && old != null && old.IsActive()) old.Kill();
                _slide.Remove(id);
                if ((rt.anchoredPosition - to).sqrMagnitude < 0.01f) continue;
                _slide[id] = rt.DOAnchorPos(to, _reorderDuration).SetEase(_reorderEase).SetLink(v.gameObject);
            }
        }

        /// <summary>
        /// Press (0.95) → lift (1.08) → curved Bézier flight with a soft tilt that settles to 0, scaling board size → tray size
        /// (duration scales with distance, ≈ 0.2–0.35 s) → squash / stretch touchdown exactly on the slot.
        /// The flight steers to the tile's <i>current</i> slot every frame, so later taps can reshuffle the tray mid-flight.
        /// </summary>
        /// <summary>Magic Booster flight: the tile levitates (no press), then flies a wide curve fanned out to one side.</summary>
        public sealed class MagicFlight
        {
            [Tooltip("-1 left curve, 0 middle, +1 right curve.")]
            public float side;
            [Tooltip("Levitation lift as a fraction of the tile height.")]
            public float lift = 0.12f;
            public float levitate = 0.15f;
            public float fly = 0.45f;
            [Tooltip("Lean while levitating / flying (degrees), settling to 0 on touchdown.")]
            public float tilt = 5f;
        }

        public Sequence AnimateInsert(TileView view, int[] orderAfterInsert, MotionSettings m, MagicFlight magic = null)
        {
            bool mg = magic != null;
            int id = view.TileId;
            _reorderDuration = m.trayReorder; _reorderEase = m.trayReorderEase;
            _tiles[id] = view;
            _flying.Add(id);
            SetOrder(orderAfterInsert);
            var rt = (RectTransform)view.transform;
            rt.SetParent(tileLayer, true);            // worldPositionStays: no visual jump
            rt.SetAsLastSibling();
            view.SetInteractable(false);
            view.SetHighlighted(false);                // no glow frame: the tile flies as it looks on the board
            float scale = trayTileSize / rt.sizeDelta.x;

            Vector2 start = rt.anchoredPosition;
            Vector2 lifted = start + new Vector2(0f, mg ? magic.lift * rt.rect.height : m.selectLift);
            Vector2 target = SlotPosition(SlotIndexOf(id));
            float dx = target.x - lifted.x, dy = target.y - lifted.y;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            // tray above the board: a modest hop over the slot; tray below: the classic high arc
            float arc = dy > 0f ? Mathf.Min(m.flyArc * 0.55f, 60f + dist * 0.12f) : m.flyArc;
            Vector2 c1 = lifted + new Vector2(dx * 0.15f, dy > 0f ? dy * 0.45f + arc : arc);
            Vector2 c2off = new Vector2(-dx * 0.1f, arc);
            if (mg) { c1 += new Vector2(magic.side * 190f, 60f); c2off += new Vector2(magic.side * 130f, 30f); } // three distinct magic curves
            // a lively but readable lean: 8–15° toward the slot, settling back to exactly 0° on touchdown
            float tilt = -Mathf.Sign(dx) * Mathf.Lerp(8f, Mathf.Clamp(m.flyTilt, 8f, 15f), Mathf.Clamp01(Mathf.Abs(dx) / 500f));
            float fly = mg ? magic.fly : Mathf.Clamp(0.24f + dist / 4000f, 0.25f, 0.35f);        // 0.25–0.35 s: snappy, played hundreds of times
            if (mg) tilt = (magic.side != 0f ? -Mathf.Sign(magic.side) : 1f) * magic.tilt;     // a gentle lean outwards
            const float press = 0.06f;                                                            // tap feedback 0.05–0.08 s

            var seq = DOTween.Sequence();
            float liftDur = mg ? magic.levitate : m.selectDuration;
            if (!mg) seq.Append(view.Body.DOScale(0.95f, press).SetEase(Ease.OutQuad));            // press (a magic pick is not pressed)
            seq.Append(rt.DOAnchorPos(lifted, liftDur).SetEase(mg ? Ease.OutSine : Ease.OutQuad));  // lift / levitate
            seq.Join(view.Body.DOScale(mg ? 1.05f : 1.12f, liftDur).SetEase(mg ? Ease.OutSine : Ease.OutBack, 2f)); // pop
            if (mg) seq.Join(rt.DOLocalRotate(new Vector3(0f, 0f, tilt * 0.6f), liftDur).SetEase(Ease.OutSine));
            float flightStart = (mg ? 0f : press) + liftDur;
            seq.InsertCallback(flightStart, Relayout);                                             // make room while the tile flies
            float p = 0f;
            seq.Insert(flightStart, DOTween.To(() => p, x =>
            {
                p = x;
                var to = SlotPosition(SlotIndexOf(id));                                            // live target
                rt.anchoredPosition = Bezier.Cubic(lifted, c1, to + c2off, to, x);
            }, 1f, fly).SetEase(mg ? Ease.InOutSine : m.flyEase).SetTarget(rt));
            float tr = 0f;
            seq.Insert(flightStart, DOTween.To(() => tr, x =>
            {
                tr = x;
                float z = mg ? tilt * 0.6f * (1f - x) + tilt * 0.4f * Mathf.Sin(x * Mathf.PI) : tilt * Mathf.Sin(x * Mathf.PI);
                rt.localRotation = Quaternion.Euler(0, 0, z);
            }, 1f, fly));
            seq.Insert(flightStart, rt.DOScale(scale, fly).SetEase(Ease.InOutQuad));
            seq.Insert(flightStart, view.Body.DOScale(1f, fly));
            if (view.Shadow != null) seq.Insert(flightStart, view.Shadow.DOFade(0.25f, fly));
            // touchdown: squash/stretch runs on its own so input can resume immediately
            seq.AppendCallback(() =>
            {
                _flying.Remove(id);
                if (view == null) return;
                rt.localRotation = Quaternion.identity;
                rt.anchoredPosition = SlotPosition(SlotIndexOf(id)); // exact slot, no drift
                view.SetHighlighted(false);
                view.Body.DOKill();
                view.Body.localScale = Vector3.one;
                view.Body.localRotation = Quaternion.identity;
                // touchdown 1.0 → 0.92 → 1.05 → 1.0 in ≈ 0.13 s (uniform: the tile never looks the wrong size in its slot)
                DOTween.Sequence().SetLink(view.gameObject).SetTarget(view.Body)
                    .Append(view.Body.DOScale(0.92f, 0.035f).SetEase(Ease.OutQuad))
                    .Append(view.Body.DOScale(1.05f, 0.055f).SetEase(Ease.OutQuad))
                    .Append(view.Body.DOScale(1f, 0.04f).SetEase(Ease.InOutQuad));
                // gentle side-to-side wobble as it settles in the slot (damped, purely cosmetic)
                if (landingWobble > 0f) view.Body.DOPunchRotation(new Vector3(0f, 0f, landingWobble), 0.55f, 5, 0.55f).SetLink(view.gameObject);
            });
            _lastLandAt = Time.time + seq.Duration();
            _landAt[id] = _lastLandAt;
            return seq;
        }

        /// <summary>
        /// Match: once the third tile has landed (and its partners, if the player tapped fast), the group bursts <b>left → right</b>,
        /// one tile after another: no swelling — each tile flashes its cracks for a split second and shatters (onShatter with that
        /// single tile). The matched tiles keep their slots until then; onPop (progress / cauldron / combo) fires with the last burst,
        /// then the tray closes the gap. Gameplay state was already committed by the rules; nothing here can block it.
        /// </summary>
        public Sequence AnimateMatch(int[] matchedIds, int[] orderAfterResolve, MotionSettings m, Action<Vector3> onPop = null,
                                     Action<IReadOnlyList<TileView>> onShatter = null)
        {
            _reorderDuration = m.trayReorder; _reorderEase = m.trayReorderEase;
            var seq = DOTween.Sequence();
            var matched = new List<TileView>();
            float wait = 0f;
            foreach (var id in matchedIds)
            {
                if (!_tiles.TryGetValue(id, out var v)) continue;
                matched.Add(v);
                _tiles.Remove(id);
                _held[id] = SlotIndexOf(id);
                if (_landAt.TryGetValue(id, out var la)) wait = Mathf.Max(wait, la - _lastLandAt);
            }
            SetOrder(orderAfterResolve);
            if (matched.Count == 0) { seq.AppendCallback(Relayout); seq.AppendInterval(m.trayReorder + 0.05f); return seq; }

            // a partner tapped just before may still be in the air: burst only once all three sit in the tray
            float offset = Mathf.Max(0f, wait);
            // left → right by tray slot
            var held = new Dictionary<TileView, int>();
            foreach (var v in matched) held[v] = _held.TryGetValue(v.TileId, out var s) ? s : int.MaxValue;
            matched.Sort((a, b) => held[a].CompareTo(held[b]));

            // no swelling: each tile flashes its cracks for a split second and bursts straight away (left → right)
            const float crack = 0.06f;
            const float burstAt = crack;                     // time from a tile's own start to its burst
            float lastBurst = 0f;
            for (int i = 0; i < matched.Count; i++)
            {
                var v = matched[i];
                var body = v.Body;
                float t0 = offset + i * matchStagger;
                // stop the landing squash / wobble when this tile bursts (it breaks at its resting size)
                seq.InsertCallback(t0, () =>
                {
                    if (body == null) return;
                    body.DOKill(false); body.localRotation = Quaternion.identity; body.localScale = Vector3.one;
                    body.DOScale(1.06f, crack).SetEase(Ease.OutQuad); // light anticipation punch while the cracks flash, then it bursts
                });
                seq.Insert(t0, v.ShowCrack(crack));
                float burst = t0 + burstAt;
                lastBurst = Mathf.Max(lastBurst, burst);
                bool isLast = i == matched.Count - 1;
                var single = new List<TileView> { v };
                seq.InsertCallback(burst, () =>
                {
                    if (v == null) return;
                    if (isLast) onPop?.Invoke(v.transform.position);  // progress / cauldron energy / combo with the final burst
                    onShatter?.Invoke(single);
                    v.KillTweens(); Destroy(v.gameObject);
                });
            }
            if (seq.Duration() < lastBurst + 0.01f) seq.AppendInterval(lastBurst + 0.01f - seq.Duration());
            var ids = (int[])matchedIds.Clone();
            seq.AppendCallback(() =>
            {
                foreach (var id in ids) { _held.Remove(id); _landAt.Remove(id); _slotOf.Remove(id); }
                Assign();
                Relayout();                                   // close the gap
            });
            seq.AppendInterval(m.trayReorder + 0.05f); // outlast the slide tweens: the move counts as settled only once the tray rests
            return seq;
        }


        /// <summary>
        /// Undo: the tile leaves the tray (bookkeeping) and flies back along a reversed arc to <paramref name="boardWorld"/>,
        /// regaining its board size. It stays in the tray tile layer during the flight (drawn above the tray frame).
        /// </summary>
        /// <param name="magic">Last Chance revive: a lift, a wide arc with smooth acceleration / deceleration and a gentle tilt
        /// (no full spin). Undo keeps the default flight.</param>
        public Sequence AnimateReturn(int tileId, Vector3 boardWorld, float boardTileSize, MotionSettings m, bool magic = false)
        {
            var seq = DOTween.Sequence();
            if (!_tiles.TryGetValue(tileId, out var view)) return seq;
            _tiles.Remove(tileId);
            _order.Remove(tileId);
            _flying.Remove(tileId);
            _landAt.Remove(tileId);
            if (_slide.TryGetValue(tileId, out var sl) && sl != null && sl.IsActive()) sl.Kill();
            _slide.Remove(tileId);
            Assign();
            var rt = (RectTransform)view.transform;
            rt.DOKill(); view.Body.DOKill(true);
            Vector2 start = rt.anchoredPosition;
            Vector2 target = tileLayer.InverseTransformPoint(boardWorld);
            float dx = target.x - start.x;
            Vector2 c1 = start + new Vector2(dx * 0.1f, m.flyArc * 1.1f);
            Vector2 c2 = target + new Vector2(-dx * 0.1f, m.flyArc * 0.8f);
            float scale = boardTileSize / rt.sizeDelta.x;
            float dur = m.flyDuration * 1.25f;
            if (magic)
            {
                dur = m.flyDuration * 1.35f;
                float side = dx >= 0f ? 1f : -1f;
                var a1 = start + new Vector2(-side * 40f, m.flyArc * 0.55f);
                var a2 = target + new Vector2(side * 55f, m.flyArc * 0.8f); // a soft arc that stays on screen
                seq.Append(view.Body.DOScale(1.12f, 0.1f).SetEase(Ease.OutQuad));          // lifted by the spell
                seq.Append(Bezier.AnchoredPath(rt, start, a1, a2, target, dur).SetEase(Ease.InOutCubic));
                seq.Join(rt.DOScale(scale, dur).SetEase(Ease.InOutQuad));
                seq.Join(view.Body.DOScale(1f, dur).SetEase(Ease.InQuad));
                float tt = 0f;
                seq.Join(DOTween.To(() => tt, x => { tt = x; rt.localRotation = Quaternion.Euler(0, 0, side * 9f * Mathf.Sin(Mathf.PI * x)); }, 1f, dur).SetEase(Ease.Linear));
                if (view.Shadow != null) seq.Join(view.Shadow.DOFade(1f, dur));
                return seq;
            }
            seq.Append(view.Body.DOScale(1.15f, 0.08f).SetEase(Ease.OutQuad));
            seq.Append(Bezier.AnchoredPath(rt, start, c1, c2, target, dur).SetEase(Ease.InOutSine));
            seq.Join(rt.DOScale(scale, dur).SetEase(Ease.InOutQuad));
            seq.Join(view.Body.DOScale(1f, dur));
            float tr = 0f;
            seq.Join(DOTween.To(() => tr, x => { tr = x; rt.localRotation = Quaternion.Euler(0, 0, -360f * x); }, 1f, dur).SetEase(Ease.InOutSine));
            if (view.Shadow != null) seq.Join(view.Shadow.DOFade(1f, dur));
            return seq;
        }

        public TileView Peek(int tileId) => _tiles.TryGetValue(tileId, out var v) ? v : null;

        /// <summary>Adopts the session order and slides every landed tile to its slot.</summary>
        public Sequence Reorder(int[] order, MotionSettings m)
        {
            _reorderDuration = m.trayReorder; _reorderEase = m.trayReorderEase;
            SetOrder(order);
            var seq = DOTween.Sequence();
            seq.AppendCallback(Relayout);
            seq.AppendInterval(m.trayReorder + 0.05f); // outlast the slide tweens: the move counts as settled only once the tray rests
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
            _order.Clear(); _held.Clear(); _slotOf.Clear(); _flying.Clear(); _landAt.Clear();
            foreach (var t in _slide.Values) if (t != null && t.IsActive()) t.Kill();
            _slide.Clear();
        }
    }
}

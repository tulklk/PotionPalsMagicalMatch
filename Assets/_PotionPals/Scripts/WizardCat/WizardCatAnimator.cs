using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.WizardCat
{
    public enum CatAction
    {
        IdleBrewing, AddIngredients, PourPotion, Hardworking, WipeSweat, InspectPotion, MagicCasting,
        StreakIncreased, TreasureDiscovered, RewardClaimed, LegendaryCelebration,
    }

    public enum CatIngredient { Herbs, Berries, Mushroom, Crystal, Potion }

    /// <summary>
    /// The Wizard Cat's animation state machine (code-driven, time-based, allocation-free per frame).
    /// <list type="bullet">
    /// <item>Every action is a set of keyframed channels (smoothstep between keys = slow in / slow out, with anticipation,
    /// overshoot and follow-through authored in the keys) plus timed events (splash, magic circle, star…).</item>
    /// <item>Transitions cross-fade the two evaluated poses (0.2–0.35 s); discrete channels (face, arm pose) switch half-way.</item>
    /// <item>The stirring phase is integrated globally, so blending actions never makes the paw or the stick jump.</item>
    /// <item>A secondary layer (breathing, blinking, tail sway, hat / cape follow-through springs, island float, bubbling
    /// potion, crystal glow) is added on top; one writer (<see cref="WizardCatRig.Apply"/>) touches each property once.</item>
    /// <item>Idle: brewing loop + weighted random actions with random pauses. Events (streak, treasure, reward, legendary)
    /// pre-empt random actions; a lower-priority event waits in a one-slot queue.</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WizardCatAnimator : MonoBehaviour
    {
        [SerializeField] private WizardCatRig rig;
        [SerializeField] private WizardCatVfx vfx;
        [Header("Ingredients (held sprite + the prop it is taken from)")]
        [SerializeField] private Sprite[] ingredientSprites = new Sprite[5];
        [SerializeField] private Image[] ingredientProps = new Image[5];
        [Header("Random idle")]
        [SerializeField] private bool randomIdle = true;
        [SerializeField] private Vector2 idlePause = new Vector2(3.5f, 7.5f);
        [Tooltip("Weights: AddIngredients, PourPotion, Hardworking, WipeSweat, InspectPotion, MagicCasting, keep brewing.")]
        [SerializeField] private float[] weights = { 24f, 10f, 16f, 10f, 22f, 8f, 18f };
        [SerializeField] private int seed = 0;

        public CatAction Current { get; private set; } = CatAction.IdleBrewing;
        public CatAction? Queued => _queued;
        public float CurrentTime => _t;
        public CatExpression Face { get; private set; }
        public float StirPhase => _stir;
        public WizardCatRig Rig => rig;
        public WizardCatVfx Vfx => vfx;
        public CatIngredient Ingredient => _ingredient;
        public bool HoldingItem => _hold == HoldState.Held;
        public int ActionsPlayed { get; private set; }

        // ---- state
        CatAction _prev; float _t, _tPrev, _fade = 1f, _fadeDur = 0.3f;
        CatAction? _queued;
        float _stir, _time, _nextRandom, _blinkT, _nextBlink = 2.5f, _liquidT;
        int _liquidFrame;
        float _hatLag, _hatVel, _capeLag, _capeVel;
        CatIngredient _ingredient;
        CatAction _lastRandom = CatAction.IdleBrewing;
        System.Random _rng;
        enum HoldState { None, Held, Falling }
        HoldState _hold; float _fallT; Vector2 _fallFrom;

        private void Awake()
        {
            _rng = new System.Random(seed != 0 ? seed : System.Environment.TickCount);
            if (rig != null) rig.CacheRest();
        }

        private void OnEnable()
        {
            Current = _prev = CatAction.IdleBrewing; _t = _tPrev = 0f; _fade = 1f; _queued = null;
            _nextRandom = Random(idlePause.x, idlePause.y);
            _hold = HoldState.None; ShowItem(false);
            for (int i = 0; i < ingredientProps.Length; i++) if (ingredientProps[i] != null) ingredientProps[i].enabled = true;
        }

        private void OnDisable() { if (vfx != null) vfx.Clear(); }

        /// <summary>Editor previews / tests outside Play mode: the same setup as Awake + OnEnable.</summary>
        public void InitForPreview(int previewSeed = 1)
        {
            seed = previewSeed; Awake();
            if (vfx != null) vfx.Prepare();
            OnEnable();
        }

        float Random(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        // ================================================================== public API (events)
        public void PlayStreakIncreased() => Request(CatAction.StreakIncreased);
        public void PlayTreasureDiscovered() => Request(CatAction.TreasureDiscovered);
        public void PlayRewardClaimed() => Request(CatAction.RewardClaimed);
        public void PlayLegendaryCelebration() => Request(CatAction.LegendaryCelebration);

        static int Priority(CatAction a) => a switch
        {
            CatAction.LegendaryCelebration => 4, CatAction.RewardClaimed => 3, CatAction.TreasureDiscovered => 2, CatAction.StreakIncreased => 1, _ => 0,
        };

        /// <summary>
        /// Events pre-empt idle / random actions. While an event plays, the automatic ones (streak, treasure) wait their turn in a
        /// one-slot queue (streak first, then treasure), and nothing cuts a higher-priority event; the player's own actions (reward
        /// claimed, legendary) answer at once.
        /// </summary>
        public void Request(CatAction a)
        {
            int p = Priority(a), c = Priority(Current);
            if (Current == a && _t < Duration(a) * 0.5f) return;              // already celebrating this
            if (c > 0 && (p < 3 || p < c))
            {
                if (_queued == null || Priority(_queued.Value) <= p) _queued = a;
                return;
            }
            Play(a, p > 0 ? 0.2f : 0.3f);
        }

        /// <summary>Starts an action (cross-fading from the current pose).</summary>
        public void Play(CatAction a, float fade = 0.3f)
        {
            if (a == CatAction.AddIngredients) _ingredient = (CatIngredient)_rng.Next(0, 4);
            if (a == CatAction.PourPotion) _ingredient = CatIngredient.Potion;
            if (_hold != HoldState.None && a != CatAction.AddIngredients && a != CatAction.PourPotion) DropHeldInstantly();
            _prev = Current; _tPrev = _t;
            Current = a; _t = 0f; _fade = 0f; _fadeDur = Mathf.Max(0.01f, fade);
            ActionsPlayed++;
        }

        public void PlayIngredient(CatIngredient ing)
        {
            Play(ing == CatIngredient.Potion ? CatAction.PourPotion : CatAction.AddIngredients);
            _ingredient = ing;
        }

        public static float Duration(CatAction a) => a switch
        {
            CatAction.IdleBrewing => 6f, CatAction.AddIngredients => 3.2f, CatAction.PourPotion => 3.4f, CatAction.Hardworking => 4f,
            CatAction.WipeSweat => 2.7f, CatAction.InspectPotion => 2.3f, CatAction.MagicCasting => 3f, CatAction.StreakIncreased => 2.4f,
            CatAction.TreasureDiscovered => 3f, CatAction.RewardClaimed => 2.2f, _ => 4.6f,
        };

        // ================================================================== frame
        private void Update() => Step(Mathf.Min(Time.unscaledDeltaTime, 0.1f));

        /// <summary>Advances the whole character by <paramref name="dt"/> (tests / editor previews call it directly).</summary>
        public void Step(float dt)
        {
            if (rig == null) return;
            _time += dt;
            float before = _t;
            _t += dt; _tPrev += dt;
            if (_fade < 1f) _fade = Mathf.Min(1f, _fade + dt / _fadeDur);
            FireEvents(Current, before, _t);

            float dur = Duration(Current);
            if (Current == CatAction.IdleBrewing)
            {
                if (_t >= dur) _t -= dur;                                   // seamless loop (the keys end where they start)
                if (_queued.HasValue) { var q = _queued.Value; _queued = null; Play(q, 0.2f); }
                else if (randomIdle && _time >= _nextRandom && _fade >= 1f) PickRandom();
            }
            else if (_t >= dur)
            {
                if (_queued.HasValue) { var q = _queued.Value; _queued = null; Play(q, 0.2f); }
                else Play(CatAction.IdleBrewing, 0.35f);                     // ReturnToIdle
                _nextRandom = _time + Random(idlePause.x, idlePause.y);
            }

            // ---- pose: current, cross-faded from the previous action
            var pose = Evaluate(Current, Current == CatAction.IdleBrewing ? Mathf.Repeat(_t, 6f) : _t);
            if (_fade < 1f)
            {
                var from = Evaluate(_prev, _prev == CatAction.IdleBrewing ? Mathf.Repeat(_tPrev, 6f) : Mathf.Min(_tPrev, Duration(_prev)));
                float w = _fade * _fade * (3f - 2f * _fade);
                pose = CatPose.Lerp(from, pose, w);
            }

            // ---- secondary layer
            _stir += Mathf.PI * 2f * pose.stirSpeed * dt;
            if (_stir > 1000f) _stir -= Mathf.PI * 2f * 150f;
            float stirSway = pose.stirAmount * pose.grip;
            pose.bodyLean += Mathf.Cos(_stir) * 2.2f * stirSway;
            pose.headTilt += Mathf.Sin(_stir + 0.6f) * 1.8f * stirSway + Mathf.Sin(_time * Mathf.PI * 2f / 4.1f) * 1.2f;
            float breath = Mathf.Sin(_time * Mathf.PI * 2f / 3.2f) * 0.012f;
            float tail = Mathf.Sin(_time * Mathf.PI * 2f * 0.38f * pose.tailSpeed) * 10f + Mathf.Sin(_time * Mathf.PI * 2f * 0.9f) * 3f + pose.bodyLean * 0.5f;
            Spring(ref _hatLag, ref _hatVel, (pose.headTilt + pose.bodyLean) * 0.3f + Mathf.Sin(_time * Mathf.PI * 2f / 2.3f) * 1.2f + pose.bodyY * 0.1f, 70f, 0.45f, dt); // small: the head is inside the hat
            Spring(ref _capeLag, ref _capeVel, -pose.bodyLean * 1.1f + Mathf.Sin(_time * Mathf.PI * 2f / 2.9f) * 1.2f - pose.bodyY * 0.15f, 45f, 0.5f, dt);
            float floatY = Mathf.Sin(_time * Mathf.PI * 2f / 3.8f) * 5f;
            Face = Blink(pose, dt);
            rig.Apply(pose, _stir, floatY, breath, tail, _hatLag, _capeLag, Face);
            Liquid(pose, dt);
            UpdateItem(dt);
            if (vfx != null) vfx.Tick(dt, pose.bubbleRate, pose.steamRate, pose.sparkleRate);
        }

        /// <summary>Critically-damped-ish spring (follow-through); shared with the Victory cat.</summary>
        public static void Spring(ref float x, ref float v, float target, float k, float damping, float dt)
        {
            float c = 2f * Mathf.Sqrt(k) * damping;
            v += (k * (target - x) - c * v) * dt;
            x += v * dt;
        }

        CatExpression Blink(in CatPose p, float dt)
        {
            bool canBlink = !p.eyesLocked && p.expression != CatExpression.EyesClosed && p.expression != CatExpression.Joy
                            && p.expression != CatExpression.Content && p.expression != CatExpression.WinkLeft && p.expression != CatExpression.WinkRight;
            _blinkT += dt;
            if (_blinkT >= _nextBlink)
            {
                float u = _blinkT - _nextBlink;
                if (u >= 0.2f) { _blinkT = 0f; _nextBlink = Random(2.4f, 5f); }
                else if (canBlink) return u < 0.05f || u >= 0.14f ? CatExpression.EyesHalf : CatExpression.EyesClosed;
            }
            return p.expression;
        }

        void Liquid(in CatPose p, float dt)
        {
            var frames = rig.liquidFrames;
            if (rig.liquid != null && frames != null && frames.Length > 0)
            {
                _liquidT += dt;
                float step = p.bubbleRate > 6f ? 0.2f : 0.34f; // two near-identical surface frames: a slow shimmer, the bubbles are VFX
                if (_liquidT >= step)
                {
                    _liquidT = 0f;
                    _liquidFrame = (_liquidFrame + 1) % frames.Length;
                    if (frames[_liquidFrame] != null) rig.liquid.sprite = frames[_liquidFrame];
                }
            }
            if (rig.liquidGlow != null) rig.liquidGlow.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(_time * 3.1f) * 0.04f + p.liquidGlow * 0.1f);
            var glows = rig.crystalGlows;
            for (int i = 0; i < glows.Length; i++)
                if (glows[i] != null) { var c = glows[i].color; c.a = 0.35f + 0.3f * Mathf.Sin(_time * (1.3f + i * 0.4f) + i); glows[i].color = c; }
        }

        void PickRandom()
        {
            float total = 0f; for (int i = 0; i < weights.Length; i++) total += Mathf.Max(0f, weights[i]);
            _nextRandom = _time + Random(idlePause.x, idlePause.y);
            if (total <= 0f) return;
            for (int guard = 0; guard < 4; guard++)
            {
                float r = Random(0f, total); int k = 0;
                for (; k < weights.Length - 1; k++) { r -= Mathf.Max(0f, weights[k]); if (r <= 0f) break; }
                if (k >= 6) return; // keep brewing
                var a = k switch { 0 => CatAction.AddIngredients, 1 => CatAction.PourPotion, 2 => CatAction.Hardworking, 3 => CatAction.WipeSweat, 4 => CatAction.InspectPotion, _ => CatAction.MagicCasting };
                if (a == _lastRandom) continue;                               // never the same action twice in a row
                _lastRandom = a;
                Play(a, 0.3f);
                return;
            }
        }

        // ================================================================== held ingredient
        void ShowItem(bool on) { if (rig != null && rig.heldItemImage != null) rig.heldItemImage.enabled = on; }

        void PickItem()
        {
            if (rig == null || rig.heldItem == null) return;
            int i = (int)_ingredient;
            if (rig.heldItemImage != null && i < ingredientSprites.Length) rig.heldItemImage.sprite = ingredientSprites[i];
            if (_ingredient == CatIngredient.Potion && i < ingredientProps.Length && ingredientProps[i] != null) ingredientProps[i].enabled = false; // the bottle leaves the shelf
            _hold = HoldState.Held;
            rig.heldItem.localScale = Vector3.one * 0.4f;
            rig.heldItem.localRotation = Quaternion.identity;
            ShowItem(true);
        }

        void ReleaseItem()
        {
            if (_hold != HoldState.Held || rig.heldItem == null) return;
            _hold = HoldState.Falling; _fallT = 0f; _fallFrom = rig.heldItem.anchoredPosition;
        }

        void ReturnItem()
        {
            // the potion bottle goes back to the shelf
            _hold = HoldState.None; ShowItem(false);
            int i = (int)_ingredient;
            if (i < ingredientProps.Length && ingredientProps[i] != null) ingredientProps[i].enabled = true;
        }

        void DropHeldInstantly() { _hold = HoldState.None; ShowItem(false); for (int i = 0; i < ingredientProps.Length; i++) if (ingredientProps[i] != null) ingredientProps[i].enabled = true; }

        void UpdateItem(float dt)
        {
            if (rig == null || rig.heldItem == null) return;
            if (_hold == HoldState.Held)
            {
                rig.heldItem.anchoredPosition = rig.HeldItemTarget();
                float s = rig.heldItem.localScale.x;
                if (s < 1f) rig.heldItem.localScale = Vector3.one * Mathf.Min(1f, s + dt * 5f); // grows into the paw, never pops
                if (Current == CatAction.PourPotion)
                {
                    // magic: the bottle floats from the paw to just above the potion, tips over, pours and floats back
                    var over = rig.LiquidPoint((RectTransform)rig.heldItem.parent) + new Vector2(-14f, 74f);
                    float f = K(_t, PourFloat);
                    rig.heldItem.anchoredPosition = Vector2.Lerp(rig.HeldItemTarget(), over, f) + new Vector2(0f, Mathf.Sin(f * Mathf.PI) * 26f);
                    rig.heldItem.localRotation = Quaternion.Euler(0f, 0f, -K(_t, PourTilt));
                }
            }
            else if (_hold == HoldState.Falling)
            {
                _fallT += dt;
                float u = Mathf.Clamp01(_fallT / 0.4f);
                var target = rig.LiquidPoint((RectTransform)rig.heldItem.parent);
                var ctrl = (_fallFrom + target) * 0.5f + new Vector2(0f, 90f);              // a toss: up, then down into the potion
                rig.heldItem.anchoredPosition = Vector2.Lerp(Vector2.Lerp(_fallFrom, ctrl, u), Vector2.Lerp(ctrl, target, u), u);
                rig.heldItem.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, u * u);
                rig.heldItem.localRotation = Quaternion.Euler(0f, 0f, -u * 200f);
                if (u >= 1f) { _hold = HoldState.None; ShowItem(false); }   // sinks into the potion (drawn under its surface)
            }
        }

        // ================================================================== events
        void FireEvents(CatAction a, float t0, float t1)
        {
            bool At(float te) => t0 < te && t1 >= te;
            switch (a)
            {
                case CatAction.AddIngredients:
                    if (At(1.05f)) PickItem();
                    if (At(1.85f)) ReleaseItem();                     // tossed: an arc into the potion (0.4 s)
                    if (At(2.25f) && vfx != null) vfx.Splash();
                    break;
                case CatAction.PourPotion:
                    if (At(1.05f)) PickItem();
                    if (At(1.55f) && vfx != null) vfx.SparkleBurst(5, rig.HeldItemTarget());
                    if (At(2.0f) && vfx != null) vfx.Drops(5);
                    if (At(2.3f) && vfx != null) vfx.Splash();
                    if (At(2.95f)) ReturnItem();                      // back on the books
                    break;
                case CatAction.WipeSweat:
                    if (At(0.6f) && vfx != null) vfx.Sweat();
                    break;
                case CatAction.MagicCasting:
                    if (At(0.6f) && vfx != null) vfx.MagicCircle(false, 1.6f);
                    if (At(0.8f) && vfx != null) vfx.OrbitStars(6, 1.4f);
                    if (At(1.75f) && vfx != null) { vfx.Burst(); vfx.SparkleBurst(12); vfx.Ring(); }
                    break;
                case CatAction.StreakIncreased:
                    if (At(0.15f) && vfx != null) vfx.Ring();
                    if (At(0.4f) && vfx != null) vfx.StreakStar();
                    if (At(0.9f) && vfx != null) vfx.SparkleBurst(8);
                    break;
                case CatAction.TreasureDiscovered:
                    if (At(0.5f) && vfx != null) vfx.MagicCircle(true, 1.4f, 0.8f);
                    if (At(1.0f) && vfx != null) vfx.Burst(true);
                    if (At(1.8f) && vfx != null) vfx.SparkleBurst(10);
                    break;
                case CatAction.RewardClaimed:
                    if (At(0.2f) && vfx != null) vfx.SparkleBurst(10);
                    if (At(0.9f) && vfx != null) vfx.SparkleBurst(6);
                    break;
                case CatAction.LegendaryCelebration:
                    if (At(0.3f) && vfx != null) vfx.MagicCircle(false, 2.4f, 1.5f);
                    if (At(0.6f) && vfx != null) vfx.OrbitStars(8, 3f);
                    if (At(1.5f) && vfx != null) vfx.LightBeam();
                    if (At(1.6f) && vfx != null) { vfx.Burst(); vfx.Ring(); }
                    if (At(1.7f) && vfx != null) vfx.SparkleBurst(16);
                    if (At(2.6f) && vfx != null) vfx.SparkleBurst(12);
                    break;
            }
        }

        // ================================================================== keyframed channels
        /// <summary>Key interpolation: pairs (time, value), smoothstep between keys (slow in / slow out), clamped at the ends.</summary>
        public static float K(float t, float[] k)
        {
            if (t <= k[0]) return k[1];
            for (int i = 2; i < k.Length; i += 2)
            {
                if (t > k[i]) continue;
                float u = (t - k[i - 2]) / Mathf.Max(0.0001f, k[i] - k[i - 2]);
                u = u * u * (3f - 2f * u);
                return Mathf.Lerp(k[i - 1], k[i + 1], u);
            }
            return k[k.Length - 1];
        }

        static bool In(float t, float a, float b) => t >= a && t < b;

        // idle (6 s, every channel ends on its start value → seamless loop)
        static readonly float[] IdleHeadTilt = { 0, 0, 1.5f, -3, 3.5f, 2.5f, 4.6f, 4, 6, 0 };
        static readonly float[] IdleHeadY = { 0, 0, 1.5f, 1, 3.5f, -4, 4.6f, 1.5f, 6, 0 };
        static readonly float[] IdleGlow = { 0, 0.32f, 3, 0.45f, 6, 0.32f };
        // add ingredient
        static readonly float[] AddStir = { 0, 1, 0.35f, 0, 2.4f, 0, 3.0f, 1 };
        static readonly float[] AddHeadTilt = { 0, 0, 0.5f, 7, 1.1f, 4, 1.7f, -3, 2.4f, -2, 3.2f, 0 };
        static readonly float[] AddHeadX = { 0, 0, 0.5f, -6, 1.1f, -4, 1.7f, 0, 3.2f, 0 };
        static readonly float[] AddHeadY = { 0, 0, 0.5f, -3, 1.7f, 1, 2.3f, -2, 3.2f, 0 };
        // left arm: Elbow (rest) → Reach (0.35–1.55: to the ingredients on the books, grab at 1.05, lift) → Raised (toss) → Elbow
        static readonly float[] AddArmL = { 0, 0, 0.35f, -15, 0.8f, -5, 1.05f, 3, 1.2f, 0, 1.55f, -22, 1.56f, -6, 1.85f, -40, 2.05f, -46, 2.3f, 0, 3.2f, 0 };
        static readonly float[] AddArmLReach = { 0, 1, 1.0f, 1.12f, 1.7f, 1.06f, 2.2f, 1, 3.2f, 1 };
        static readonly float[] AddGlow = { 0, 0.32f, 2.2f, 0.32f, 2.35f, 0.95f, 3.2f, 0.32f };
        static readonly float[] AddBubbles = { 0, 2.5f, 2.2f, 2.5f, 2.35f, 9, 3.2f, 2.5f };
        static readonly float[] PourTilt = { 0, 0, 1.8f, 0, 2.0f, 70, 2.35f, 70, 2.55f, 0 };
        static readonly float[] PourFloat = { 0, 0, 1.5f, 0, 1.85f, 1, 2.5f, 1, 2.85f, 0 };       // the bottle levitates over the cauldron
        static readonly float[] PourArmL = { 0, 0, 0.35f, -15, 0.8f, -5, 1.05f, 3, 1.3f, -20, 1.5f, -30, 2.6f, -30, 2.9f, 3, 3.1f, -5, 3.4f, 0 };
        // hardworking
        static readonly float[] HardStirSpeed = { 0, 0.5f, 0.4f, 0.42f, 2.4f, 1.7f, 3.0f, 1.6f, 3.6f, 0.45f, 4f, 0.5f };
        static readonly float[] HardLean = { 0, 0, 0.5f, -2, 2.4f, 6, 3.0f, 6, 3.6f, -1, 4f, 0 };
        static readonly float[] HardHeadY = { 0, 0, 2.4f, -5, 3.0f, -5, 3.6f, 1, 4f, 0 };
        static readonly float[] HardHeadTilt = { 0, 0, 1f, 2, 2.4f, -2, 3.0f, 2, 4f, 0 };
        static readonly float[] HardSquash = { 0, 0, 3.2f, 0, 3.5f, -0.035f, 3.8f, 0.02f, 4f, 0 };
        static readonly float[] HardBubbles = { 0, 2.5f, 2.4f, 10, 3.0f, 10, 3.8f, 2.5f };
        static readonly float[] HardSteam = { 0, 0.5f, 2.6f, 2.2f, 3.6f, 0.5f };
        static readonly float[] HardTail = { 0, 1, 2.4f, 2.2f, 3.4f, 1 };
        static readonly float[] HardGlow = { 0, 0.32f, 2.4f, 0.75f, 3.6f, 0.32f };
        // wipe sweat
        static readonly float[] WipeStir = { 0, 1, 0.3f, 0, 2.0f, 0, 2.6f, 1 };
        static readonly float[] WipeArmL = { 0, 0, 0.35f, -20, 0.7f, 0, 0.9f, 9, 1.1f, -6, 1.3f, 9, 1.5f, -4, 1.75f, 0, 1.95f, -20, 2.3f, 0 };
        static readonly float[] WipeHeadTilt = { 0, 0, 0.7f, -5, 1.6f, -3, 2.2f, 2, 2.7f, 0 };
        static readonly float[] WipeSquash = { 0, 0, 1.5f, 0, 1.7f, -0.035f, 2.0f, 0.02f, 2.2f, 0 };
        // inspect
        static readonly float[] InspStir = { 0, 1, 0.3f, 0.25f, 1.8f, 0.25f, 2.3f, 1 };
        static readonly float[] InspStirSpeed = { 0, 0.5f, 0.3f, 0.25f, 1.8f, 0.25f, 2.3f, 0.5f };
        static readonly float[] InspHeadY = { 0, 0, 0.4f, -8, 1.6f, -7, 2.0f, 0, 2.3f, 0 };
        static readonly float[] InspHeadTilt = { 0, 0, 0.4f, 9, 1.0f, 12, 1.6f, 6, 2.3f, 0 };
        static readonly float[] InspLean = { 0, 0, 0.4f, 4, 1.6f, 4, 2.3f, 0 };
        // casting
        static readonly float[] CastStir = { 0, 1, 0.3f, 0, 2.6f, 0, 3.0f, 1 };
        static readonly float[] CastGrip = { 0, 1, 0.35f, 1, 0.45f, 0, 2.45f, 0, 2.55f, 1 };
        static readonly float[] CastArmL = { 0, 0, 0.45f, -30, 0.8f, 0, 1.3f, 5, 1.7f, 8, 2.0f, -4, 2.45f, -30, 2.8f, 0 };
        static readonly float[] CastArmR = { 0, 0, 0.45f, 30, 0.8f, 0, 1.3f, -5, 1.7f, -8, 2.0f, 4, 2.45f, 30, 2.8f, 0 };
        static readonly float[] CastGlow = { 0, 0.32f, 0.6f, 0.4f, 1.7f, 1, 2.0f, 0.8f, 3f, 0.32f };
        static readonly float[] CastBodyY = { 0, 0, 1.6f, 0, 1.75f, -6, 1.9f, 10, 2.1f, 0 };
        static readonly float[] CastSquash = { 0, 0, 1.6f, 0, 1.75f, 0.05f, 1.9f, -0.06f, 2.1f, 0 };
        static readonly float[] CastSparkle = { 0, 0.6f, 0.8f, 3, 1.8f, 3, 2.4f, 0.6f };
        // streak increased
        static readonly float[] StreakGrip = { 0, 1, 0.25f, 1, 0.35f, 0, 1.9f, 0, 2.0f, 1 };
        static readonly float[] StreakStir = { 0, 1, 0.2f, 0, 2.0f, 0, 2.4f, 1 };
        static readonly float[] StreakGlow = { 0, 0.32f, 0.2f, 1, 0.6f, 0.6f, 2.4f, 0.32f };
        static readonly float[] StreakBodyY = { 0, 0, 0.7f, 0, 0.8f, -5, 0.95f, 12, 1.15f, 0, 1.25f, -2, 1.35f, 0 };
        static readonly float[] StreakSquash = { 0, 0, 0.7f, 0, 0.8f, 0.05f, 0.95f, -0.05f, 1.15f, 0 };
        static readonly float[] StreakArmL = { 0, 0, 0.35f, -30, 0.75f, 0, 1.1f, 10, 1.45f, -6, 1.9f, -30, 2.2f, 0 };
        static readonly float[] StreakArmR = { 0, 0, 0.35f, 30, 0.75f, 0, 1.1f, -10, 1.45f, 6, 1.9f, 30, 2.2f, 0 };
        // treasure
        static readonly float[] TreasGrip = { 0, 1, 0.3f, 1, 0.4f, 0, 2.6f, 0, 2.7f, 1 };
        static readonly float[] TreasStir = { 0, 1, 0.3f, 0, 2.7f, 0, 3f, 1 };
        static readonly float[] TreasHeadY = { 0, 0, 0.4f, -6, 1.0f, -5, 1.2f, 3, 1.7f, 0 };
        static readonly float[] TreasGlow = { 0, 0.32f, 0.3f, 0.9f, 1.0f, 0.7f, 3f, 0.32f };
        static readonly float[] TreasArmL = { 0, 0, 0.4f, -25, 1.0f, -12, 1.6f, -14, 1.75f, -30, 2.0f, 6, 2.3f, -4, 2.6f, -25, 2.9f, 0 };
        static readonly float[] TreasArmR = { 0, 0, 1.6f, 30, 2.0f, -6, 2.3f, 4, 2.6f, 30, 2.9f, 0 };
        static readonly float[] TreasBodyY = { 0, 0, 1.7f, 0, 1.8f, -5, 1.95f, 10, 2.15f, 0 };
        // reward
        static readonly float[] RewGrip = { 0, 1, 0.1f, 0, 1.9f, 0, 2.0f, 1 };
        static readonly float[] RewStir = { 0, 1, 0.1f, 0, 1.9f, 0, 2.2f, 1 };
        static readonly float[] RewBodyY = { 0, 0, 0.15f, -4, 0.3f, 10, 0.5f, 0, 0.65f, -3, 0.8f, 8, 1.0f, 0 };
        static readonly float[] RewSquash = { 0, 0, 0.15f, 0.05f, 0.3f, -0.05f, 0.5f, 0, 0.65f, 0.04f, 0.8f, -0.04f, 1.0f, 0 };
        static readonly float[] RewArmL = { 0, -30, 0.3f, 4, 0.55f, -8, 0.8f, 6, 1.1f, -6, 1.9f, -30, 2.2f, 0 };
        static readonly float[] RewArmR = { 0, 30, 0.3f, -4, 0.55f, 8, 0.8f, -6, 1.1f, 6, 1.9f, 30, 2.2f, 0 };
        // legendary
        static readonly float[] LegGrip = { 0, 1, 0.25f, 0, 4.1f, 0, 4.25f, 1 };
        static readonly float[] LegStir = { 0, 1, 0.2f, 0, 4.2f, 0, 4.6f, 1 };
        static readonly float[] LegArmL = { 0, 0, 0.3f, -30, 0.7f, 0, 1.4f, 8, 1.6f, -4, 2.0f, 8, 2.6f, -6, 3.2f, 8, 3.9f, -30, 4.3f, 0 };
        static readonly float[] LegArmR = { 0, 0, 0.3f, 30, 0.7f, 0, 1.4f, -8, 1.6f, 4, 2.0f, -8, 2.6f, 6, 3.2f, -8, 3.9f, 30, 4.3f, 0 };
        static readonly float[] LegBodyY = { 0, 0, 1.9f, 0, 2.0f, -6, 2.15f, 14, 2.4f, 0, 2.5f, -5, 2.65f, 12, 2.9f, 0 };
        static readonly float[] LegSquash = { 0, 0, 1.9f, 0, 2.0f, 0.06f, 2.15f, -0.06f, 2.4f, 0, 2.5f, 0.05f, 2.65f, -0.05f, 2.9f, 0 };
        static readonly float[] LegGlow = { 0, 0.32f, 0.6f, 0.6f, 1.5f, 1, 3.6f, 0.8f, 4.6f, 0.32f };
        static readonly float[] LegSparkle = { 0, 0.6f, 1.6f, 4, 3.6f, 4, 4.6f, 0.6f };

        /// <summary>The pose of an action at time <paramref name="t"/> (pure: no state, no allocation). Public for tests / previews.</summary>
        public static CatPose Evaluate(CatAction a, float t)
        {
            var p = CatPose.Rest;
            p.armLPose = ArmPose.Elbow; p.armRPose = ArmPose.Reach;
            switch (a)
            {
                case CatAction.IdleBrewing:
                    p.headTilt = K(t, IdleHeadTilt); p.headY = K(t, IdleHeadY); p.liquidGlow = K(t, IdleGlow);
                    p.expression = In(t, 1.5f, 3.5f) ? CatExpression.Focused : In(t, 3.5f, 4.6f) ? CatExpression.Curious : CatExpression.Smile;
                    break;

                case CatAction.AddIngredients:
                case CatAction.PourPotion:
                {
                    bool pour = a == CatAction.PourPotion;
                    p.stirAmount = K(t, AddStir); p.headTilt = K(t, AddHeadTilt); p.headX = K(t, AddHeadX); p.headY = K(t, AddHeadY);
                    p.armLPose = pour ? (In(t, 0.35f, 3.1f) ? ArmPose.Reach : ArmPose.Elbow)
                                      : (t < 0.35f || t >= 2.3f ? ArmPose.Elbow : t < 1.55f ? ArmPose.Reach : ArmPose.Raised);
                    p.armLAngle = K(t, pour ? PourArmL : AddArmL); p.armLReach = K(t, AddArmLReach);
                    p.liquidGlow = K(t, AddGlow); p.bubbleRate = K(t, AddBubbles);
                    p.expression = t < 0.35f ? CatExpression.Smile : t < 1.05f ? CatExpression.Curious : t < 1.95f ? CatExpression.Joy
                                 : t < 2.4f ? CatExpression.Surprised : CatExpression.Content;
                    if (pour) p.expression = t < 0.35f ? CatExpression.Smile : t < 1.05f ? CatExpression.Curious : t < 2.4f ? CatExpression.Focused : CatExpression.Content;
                    break;
                }

                case CatAction.Hardworking:
                    p.stirSpeed = K(t, HardStirSpeed); p.bodyLean = K(t, HardLean); p.headY = K(t, HardHeadY); p.headTilt = K(t, HardHeadTilt);
                    p.bodySquash = K(t, HardSquash); p.bubbleRate = K(t, HardBubbles); p.steamRate = K(t, HardSteam); p.tailSpeed = K(t, HardTail);
                    p.liquidGlow = K(t, HardGlow);
                    p.expression = t < 0.4f ? CatExpression.Smile : t < 3.0f ? CatExpression.Determined : CatExpression.Content;
                    break;

                case CatAction.WipeSweat:
                    p.stirAmount = K(t, WipeStir); p.headTilt = K(t, WipeHeadTilt); p.bodySquash = K(t, WipeSquash);
                    p.armLPose = In(t, 0.35f, 1.95f) ? ArmPose.Raised : ArmPose.Elbow; p.armLAngle = K(t, WipeArmL);
                    p.eyesLocked = In(t, 0.4f, 1.6f);
                    p.expression = t < 0.4f ? CatExpression.Smile : t < 0.7f ? CatExpression.EyesHalf : t < 1.6f ? CatExpression.EyesClosed : CatExpression.Content;
                    break;

                case CatAction.InspectPotion:
                    p.stirAmount = K(t, InspStir); p.stirSpeed = K(t, InspStirSpeed); p.headY = K(t, InspHeadY); p.headTilt = K(t, InspHeadTilt); p.bodyLean = K(t, InspLean);
                    p.eyesLocked = In(t, 1.0f, 1.32f);
                    p.expression = t < 0.3f ? CatExpression.Smile : t < 1.0f ? CatExpression.Curious : t < 1.12f ? CatExpression.EyesHalf
                                 : t < 1.22f ? CatExpression.EyesClosed : t < 1.32f ? CatExpression.EyesHalf : t < 1.7f ? CatExpression.Surprised : CatExpression.Smile;
                    break;

                case CatAction.MagicCasting:
                    p.stirAmount = K(t, CastStir); p.grip = K(t, CastGrip); p.liquidGlow = K(t, CastGlow); p.bodyY = K(t, CastBodyY); p.bodySquash = K(t, CastSquash);
                    p.sparkleRate = K(t, CastSparkle);
                    p.armLPose = In(t, 0.45f, 2.45f) ? ArmPose.Raised : ArmPose.Elbow; p.armRPose = In(t, 0.45f, 2.45f) ? ArmPose.Raised : ArmPose.Reach;
                    p.armLAngle = K(t, CastArmL); p.armRAngle = K(t, CastArmR);
                    p.eyesLocked = In(t, 0.4f, 1.75f);
                    p.expression = t < 0.4f ? CatExpression.Smile : t < 1.75f ? CatExpression.EyesClosed : CatExpression.Joy;
                    break;

                case CatAction.StreakIncreased:
                    p.grip = K(t, StreakGrip); p.stirAmount = K(t, StreakStir); p.liquidGlow = K(t, StreakGlow); p.bodyY = K(t, StreakBodyY); p.bodySquash = K(t, StreakSquash);
                    p.armLPose = In(t, 0.35f, 1.9f) ? ArmPose.Raised : ArmPose.Elbow; p.armRPose = In(t, 0.35f, 1.9f) ? ArmPose.Raised : ArmPose.Reach;
                    p.armLAngle = K(t, StreakArmL); p.armRAngle = K(t, StreakArmR); p.sparkleRate = 1.5f;
                    p.expression = t < 0.25f ? CatExpression.Smile : t < 0.75f ? CatExpression.Surprised : CatExpression.Joy;
                    break;

                case CatAction.TreasureDiscovered:
                    p.grip = K(t, TreasGrip); p.stirAmount = K(t, TreasStir); p.headY = K(t, TreasHeadY); p.liquidGlow = K(t, TreasGlow); p.bodyY = K(t, TreasBodyY);
                    p.armLPose = In(t, 0.4f, 2.6f) ? ArmPose.Raised : ArmPose.Elbow; p.armRPose = In(t, 1.6f, 2.6f) ? ArmPose.Raised : ArmPose.Reach;
                    p.armLAngle = K(t, TreasArmL); p.armRAngle = K(t, TreasArmR); p.sparkleRate = 1.2f;
                    p.expression = t < 0.3f ? CatExpression.Smile : t < 1.0f ? CatExpression.Curious : t < 1.7f ? CatExpression.Surprised : CatExpression.Joy;
                    break;

                case CatAction.RewardClaimed:
                    p.grip = K(t, RewGrip); p.stirAmount = K(t, RewStir); p.bodyY = K(t, RewBodyY); p.bodySquash = K(t, RewSquash);
                    p.armLPose = In(t, 0.05f, 1.9f) ? ArmPose.Raised : ArmPose.Elbow; p.armRPose = In(t, 0.05f, 1.9f) ? ArmPose.Raised : ArmPose.Reach;
                    p.armLAngle = K(t, RewArmL); p.armRAngle = K(t, RewArmR); p.sparkleRate = 2f;
                    p.expression = t < 1.9f ? CatExpression.Joy : CatExpression.Content;
                    break;

                default: // LegendaryCelebration
                    p.grip = K(t, LegGrip); p.stirAmount = K(t, LegStir); p.bodyY = K(t, LegBodyY); p.bodySquash = K(t, LegSquash); p.liquidGlow = K(t, LegGlow);
                    p.sparkleRate = K(t, LegSparkle);
                    p.armLPose = In(t, 0.3f, 3.9f) ? ArmPose.Raised : ArmPose.Elbow; p.armRPose = In(t, 0.3f, 3.9f) ? ArmPose.Raised : ArmPose.Reach;
                    p.armLAngle = K(t, LegArmL); p.armRAngle = K(t, LegArmR);
                    p.eyesLocked = In(t, 0.3f, 1.6f);
                    p.expression = t < 0.3f ? CatExpression.Smile : t < 1.6f ? CatExpression.EyesClosed : t < 4.0f ? CatExpression.Joy : CatExpression.Content;
                    break;
            }
            return p;
        }
    }
}

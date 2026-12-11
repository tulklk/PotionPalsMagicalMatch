using System;
using UnityEngine;
using UnityEngine.U2D.Animation;

namespace PotionPals.LastChance
{
    /// <summary>
    /// Facial expression presets for the crying wizard cat. Every face part is one SpriteRenderer + SpriteResolver
    /// (SL_CryingWizardCat categories): a preset swaps labels in place, so there are never two mouths or two pairs of eyes.
    /// <list type="bullet">
    /// <item>Muzzles carry their own mouth (nose + mouth drawn together), so the crying / sobbing / happy mouths sit inside
    /// the face instead of floating over it. The separate mouth layer stays available but presets leave it empty.</item>
    /// <item>Left and right brows are independent (split halves of the brow art): each preset gives them a lift and a tilt
    /// (positive = inner ends up = sad / worried), eased every frame so the face never snaps.</item>
    /// <item>Eye and muzzle swaps cross-fade through a ghost layer (~0.1 s); blush eases to the preset's strength.</item>
    /// </list>
    /// The master alpha (character fade) multiplies everything this component draws.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1)]
    public sealed class CryingCatExpressionController : MonoBehaviour
    {
        public const string Eyes = "Eyes", Brows = "Eyebrows", BrowLeft = "Brow_Left", BrowRight = "Brow_Right", Mouth = "Mouth", Muzzle = "Muzzle", ArmLeft = "Arm_Left", ArmRight = "Arm_Right";

        [Serializable]
        public sealed class Preset
        {
            public string name;
            public string eyes, brows, muzzle, mouth;
            [Tooltip("Brow lift (character units, + = up).")] public float browLift;
            [Tooltip("Brow tilt in degrees (+ = inner ends up: sad / worried).")] public float browTilt;
            [Range(0f, 1f)] public float blush = 0.6f;
        }

        [SerializeField] private SpriteResolver eyes;
        [SerializeField] private SpriteResolver browLeft;
        [SerializeField] private SpriteResolver browRight;
        [SerializeField] private SpriteResolver muzzle;
        [SerializeField] private SpriteResolver mouth;
        [SerializeField] private SpriteResolver armLeft;
        [SerializeField] private SpriteResolver armRight;
        [SerializeField] private SpriteRenderer blush;
        [SerializeField] private SpriteRenderer eyesGhost;
        [SerializeField] private SpriteRenderer muzzleGhost;
        [SerializeField] private float crossFade = 0.1f;
        [SerializeField] private float browSpeed = 14f;
        [SerializeField] private Preset[] presets = DefaultPresets();

        public string Current { get; private set; } = "";
        public string ArmLeftLabel { get; private set; } = "";
        public string ArmRightLabel { get; private set; } = "";
        public int PresetCount => presets != null ? presets.Length : 0;
        /// <summary>Character fade (set by CryingWizardCatController).</summary>
        public float MasterAlpha { get => _master; set { _master = Mathf.Clamp01(value); ApplyAlpha(); } }

        private float _master = 1f, _eyesGhostA, _muzzleGhostA, _blushA = 0.6f, _blushTarget = 0.6f;
        private float _browLift, _browTilt, _liftTarget, _tiltTarget;
        private Vector3 _browLRest, _browRRest;
        private bool _cached;

        public static Preset[] DefaultPresets() => new[]
        {
            P("Neutral", "Eyes_Open", "Soft", "Neutral", 0f, 0f, 0.45f),
            P("Surprised", "Eyes_Open_Alt", "Soft", "Surprised", 0.07f, 4f, 0.35f),
            P("Sad", "Eyes_Sad", "Worried", "Sad", 0.02f, 8f, 0.5f),
            P("WateryEyes", "Eyes_Crying", "Worried", "Trembling", 0.03f, 12f, 0.55f),
            P("Crying", "Eyes_Closed_Crying", "Worried", "Sobbing", 0f, 14f, 0.6f),
            P("HeavyCrying", "Eyes_Squeezed", "Worried", "Crying", 0.03f, 18f, 0.65f),
            P("Trembling", "Eyes_Watery_Closed", "Worried", "Trembling", 0f, 12f, 0.55f),
            P("Blink", "Eyes_Watery_Closed", "Worried", "Sad", 0.01f, 9f, 0.5f),
            P("Hopeful", "Eyes_Open", "Soft", "Surprised", 0.06f, 6f, 0.5f),
            P("Wipe", "Eyes_Closed_Soft", "Worried", "Trembling", 0.01f, 8f, 0.55f),
            P("Relieved", "Eyes_Closed_Soft", "Soft", "Smile", 0.03f, 0f, 0.55f),
            P("Happy", "Eyes_Open_Alt", "Soft", "Happy", 0.07f, -5f, 0.6f),
        };

        private static Preset P(string n, string e, string b, string mz, float lift, float tilt, float blush) =>
            new Preset { name = n, eyes = e, brows = b, muzzle = mz, mouth = "", browLift = lift, browTilt = tilt, blush = blush };

        private void Awake() => Cache();

        private void Cache()
        {
            if (_cached) return;
            _cached = true;
            if (browLeft != null) _browLRest = browLeft.transform.localPosition;
            if (browRight != null) _browRRest = browRight.transform.localPosition;
            if (eyesGhost != null) eyesGhost.enabled = false;
            if (muzzleGhost != null) muzzleGhost.enabled = false;
        }

        public bool HasPreset(string name) => Find(name) != null;

        /// <summary>Applies a preset. <paramref name="instant"/> skips the eased transition (first frame of the panel).</summary>
        public bool SetExpression(string name, bool instant = false)
        {
            Cache();
            var p = Find(name);
            if (p == null) return false;
            Swap(eyes, Eyes, p.eyes, eyesGhost, ref _eyesGhostA, instant);
            Swap(muzzle, Muzzle, p.muzzle, muzzleGhost, ref _muzzleGhostA, instant);
            Apply(mouth, Mouth, p.mouth);
            Apply(browLeft, BrowLeft, p.brows);
            Apply(browRight, BrowRight, p.brows);
            _liftTarget = p.browLift; _tiltTarget = p.browTilt; _blushTarget = p.blush;
            if (instant) { _browLift = _liftTarget; _browTilt = _tiltTarget; _blushA = _blushTarget; }
            Current = p.name;
            Step(0f);
            return true;
        }

        public void SetArm(bool right, string label)
        {
            if (right) { Apply(armRight, ArmRight, label); ArmRightLabel = label; }
            else { Apply(armLeft, ArmLeft, label); ArmLeftLabel = label; }
        }

        /// <summary>The sprite label shown by a layer (tests / QA). Brows report the left brow.</summary>
        public string LabelOf(string category)
        {
            var r = category switch
            {
                Eyes => eyes, Brows => browLeft, BrowLeft => browLeft, BrowRight => browRight, Muzzle => muzzle, Mouth => mouth,
                ArmLeft => armLeft, ArmRight => armRight, _ => null,
            };
            if (r == null) return null;
            var sr = r.GetComponent<SpriteRenderer>();
            return sr != null && sr.enabled ? r.GetLabel() : "";
        }

        /// <summary>Renderers whose alpha this component owns (the character fade skips them).</summary>
        public bool Owns(Renderer r) =>
            r != null && (Is(r, eyes) || Is(r, muzzle) || Is(r, browLeft) || Is(r, browRight) || r == blush || r == eyesGhost || r == muzzleGhost);

        private static bool Is(Renderer r, SpriteResolver s) => s != null && r.gameObject == s.gameObject;

        private void LateUpdate() => Step(Time.unscaledDeltaTime);

        /// <summary>Eases brows / blush and fades the swap ghosts (public for the editor preview).</summary>
        public void Step(float dt)
        {
            Cache();
            float k = dt <= 0f ? 0f : 1f - Mathf.Exp(-browSpeed * dt);
            _browLift = Mathf.Lerp(_browLift, _liftTarget, k);
            _browTilt = Mathf.Lerp(_browTilt, _tiltTarget, k);
            _blushA = Mathf.Lerp(_blushA, _blushTarget, k);
            if (browLeft != null)
            {
                browLeft.transform.localPosition = _browLRest + new Vector3(0.012f * _browTilt / 15f, _browLift, 0f);
                browLeft.transform.localRotation = Quaternion.Euler(0f, 0f, _browTilt);
            }
            if (browRight != null)
            {
                browRight.transform.localPosition = _browRRest + new Vector3(-0.012f * _browTilt / 15f, _browLift, 0f);
                browRight.transform.localRotation = Quaternion.Euler(0f, 0f, -_browTilt);
            }
            float fade = crossFade > 0f ? dt / crossFade : 1f;
            _eyesGhostA = Mathf.Max(0f, _eyesGhostA - fade);
            _muzzleGhostA = Mathf.Max(0f, _muzzleGhostA - fade);
            ApplyAlpha();
        }

        private void ApplyAlpha()
        {
            SetA(eyes != null ? eyes.GetComponent<SpriteRenderer>() : null, 1f);
            SetA(muzzle != null ? muzzle.GetComponent<SpriteRenderer>() : null, 1f);
            SetA(browLeft != null ? browLeft.GetComponent<SpriteRenderer>() : null, 1f);
            SetA(browRight != null ? browRight.GetComponent<SpriteRenderer>() : null, 1f);
            SetA(blush, _blushA);
            Ghost(eyesGhost, _eyesGhostA);
            Ghost(muzzleGhost, _muzzleGhostA);
        }

        private void Ghost(SpriteRenderer g, float a)
        {
            if (g == null) return;
            g.enabled = a > 0.001f && g.sprite != null;
            SetA(g, a);
        }

        private void SetA(SpriteRenderer r, float a)
        {
            if (r == null) return;
            var c = r.color; c.a = a * _master; r.color = c;
        }

        private Preset Find(string name)
        {
            if (presets == null || string.IsNullOrEmpty(name)) return null;
            foreach (var p in presets) if (p != null && p.name == name) return p;
            return null;
        }

        /// <summary>Swap with a short cross-fade: the old sprite fades out on the ghost layer above the new one.</summary>
        private static void Swap(SpriteResolver r, string category, string label, SpriteRenderer ghost, ref float ghostA, bool instant)
        {
            if (r == null) return;
            var sr = r.GetComponent<SpriteRenderer>();
            bool changed = sr != null && sr.enabled && r.GetLabel() != label;
            if (changed && !instant && ghost != null && sr.sprite != null)
            {
                ghost.sprite = sr.sprite;
                ghost.flipX = sr.flipX;
                ghostA = 1f;
            }
            Apply(r, category, label);
        }

        private static void Apply(SpriteResolver r, string category, string label)
        {
            if (r == null) return;
            var sr = r.GetComponent<SpriteRenderer>();
            if (string.IsNullOrEmpty(label)) { if (sr != null) sr.enabled = false; return; }
            if (sr != null) sr.enabled = true;
            if (r.GetLabel() != label || r.GetCategory() != category) r.SetCategoryAndLabel(category, label);
            r.ResolveSpriteToSpriteRenderer(); // swap this frame (no one-frame mix of old / new face)
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.WizardCat
{
    /// <summary>Whole-face expressions (each is a complete, aligned head sprite: the ears are part of the head art).</summary>
    public enum CatExpression { Neutral, WinkLeft, Joy, WinkRight, Smile, Focused, Determined, Curious, Content, Surprised, EyesHalf, EyesClosed }

    /// <summary>Arm pose sprites (the source arms are complete poses, not separate upper / lower arm pieces).</summary>
    public enum ArmPose { Reach, Elbow, Raised }

    /// <summary>One evaluated pose: deltas from the rest pose built in the prefab. Pure data, no allocation.</summary>
    [Serializable]
    public struct CatPose
    {
        public float bodyLean, bodyY, bodySquash, headTilt, headY, headX;
        public float armLAngle, armLReach, armRAngle, armRReach;
        public ArmPose armLPose, armRPose;
        public float stirAmount, stirSpeed, grip;
        public float liquidGlow, bubbleRate, steamRate, sparkleRate, tailSpeed;
        public CatExpression expression;
        public bool eyesLocked;

        public static CatPose Rest => new CatPose { armLReach = 1f, armRReach = 1f, grip = 1f, stirAmount = 1f, stirSpeed = 0.5f, liquidGlow = 0.35f, bubbleRate = 2.5f, steamRate = 0.5f, sparkleRate = 0.5f, tailSpeed = 1f };

        /// <summary>Linear blend (discrete fields switch at the half-way point).</summary>
        public static CatPose Lerp(in CatPose a, in CatPose b, float t)
        {
            var p = new CatPose
            {
                bodyLean = Mathf.Lerp(a.bodyLean, b.bodyLean, t), bodyY = Mathf.Lerp(a.bodyY, b.bodyY, t), bodySquash = Mathf.Lerp(a.bodySquash, b.bodySquash, t),
                headTilt = Mathf.Lerp(a.headTilt, b.headTilt, t), headY = Mathf.Lerp(a.headY, b.headY, t), headX = Mathf.Lerp(a.headX, b.headX, t),
                armLAngle = Mathf.Lerp(a.armLAngle, b.armLAngle, t), armLReach = Mathf.Lerp(a.armLReach, b.armLReach, t),
                armRAngle = Mathf.Lerp(a.armRAngle, b.armRAngle, t), armRReach = Mathf.Lerp(a.armRReach, b.armRReach, t),
                stirAmount = Mathf.Lerp(a.stirAmount, b.stirAmount, t), stirSpeed = Mathf.Lerp(a.stirSpeed, b.stirSpeed, t), grip = Mathf.Lerp(a.grip, b.grip, t),
                liquidGlow = Mathf.Lerp(a.liquidGlow, b.liquidGlow, t), bubbleRate = Mathf.Lerp(a.bubbleRate, b.bubbleRate, t),
                steamRate = Mathf.Lerp(a.steamRate, b.steamRate, t), sparkleRate = Mathf.Lerp(a.sparkleRate, b.sparkleRate, t), tailSpeed = Mathf.Lerp(a.tailSpeed, b.tailSpeed, t),
            };
            bool second = t >= 0.5f;
            p.armLPose = second ? b.armLPose : a.armLPose; p.armRPose = second ? b.armRPose : a.armRPose;
            p.expression = second ? b.expression : a.expression; p.eyesLocked = second ? b.eyesLocked : a.eyesLocked;
            return p;
        }
    }

    /// <summary>
    /// The Wizard Cat's joints (RectTransforms whose pivots sit on the natural joints) and the layers that must be drawn in
    /// front of / inside the cauldron. <see cref="Apply"/> is the single writer of every animated property, once per frame.
    /// Both arms live in the body: the stirring arm under the front cape, the resting arm on the cape, its paw curled toward the
    /// cauldron like the stirring paw. A raised arm moves in front of the head, then returns to its own layer.
    /// Layers in other branches of the hierarchy (stick and held ingredient between the cauldron body and the potion surface)
    /// follow the paw anchors, so the paw never slips off the stick.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WizardCatRig : MonoBehaviour
    {
        [Header("Bones (back layer: behind the cauldron)")]
        public RectTransform stage;
        public RectTransform body;
        public RectTransform head;
        public RectTransform hat;
        public RectTransform tail;
        public RectTransform capeBack;
        public RectTransform capeFront;
        public RectTransform armL;
        public RectTransform pawL;
        public RectTransform shoulderR;
        [Header("Stirring arm + followers (stick, held ingredient)")]
        public RectTransform armR;
        public RectTransform pawR;
        public RectTransform stick;
        public RectTransform stickGrip;
        public RectTransform heldItem;
        [Header("Images")]
        public Image headImage;
        public Image armLImage;
        public Image armRImage;
        public Image heldItemImage;
        public Image liquid;
        public Image liquidGlow;
        public Image[] crystalGlows = new Image[0];
        [Header("Sprites")]
        public Sprite[] expressions = new Sprite[12];
        public Sprite[] armLPoses = new Sprite[3];
        public Sprite[] armRPoses = new Sprite[3];
        public Sprite[] liquidFrames = new Sprite[0];
        [Tooltip("Pivot (normalised) of each arm pose: the shoulder / sleeve opening, so a swap keeps the arm attached.")]
        public Vector2[] armLPivots = new Vector2[3];
        public Vector2[] armRPivots = new Vector2[3];
        [Tooltip("Paw point (normalised) of each arm pose: the held ingredient / stick follow it.")]
        public Vector2[] armLPaws = new Vector2[3];
        public Vector2[] armRPaws = new Vector2[3];
        [Tooltip("UI units per sprite pixel of the arms (every pose keeps the same pixel density).")]
        public float armLUnitsPerPixel = 1f, armRUnitsPerPixel = 1f;
        [Tooltip("Extra rotation (degrees) of each arm pose on top of the rest rotation (Reach, Elbow, Raised): e.g. a raised arm angled out beside the head instead of across the face.")]
        public float[] armLPoseAngles = new float[3];
        public float[] armRPoseAngles = new float[3];
        [Tooltip("Mirror the left arm in this pose (Reach, Elbow, Raised): it reaches left to the books mirrored, but rests unmirrored, paw toward the cauldron. Empty = keep the built mirroring.")]
        public bool[] armLPoseMirrored = new bool[0];
        [Tooltip("Largest hat follow-through angle (degrees): the hat sways on the head but never slides over the eyes.")]
        public float hatLagLimit = 5f;
        [Header("Stirring")]
        [Tooltip("Paw circle in the potion (UI units, x radius / y radius).")]
        public Vector2 stirRadius = new Vector2(16f, 6f);

        // rest pose
        Vector2 _stage0, _body0, _head0, _armR0, _stick0;
        Quaternion _hat0, _tail0, _capeB0, _capeF0, _armL0, _armRrot0, _stick0r;
        Vector3 _bodyScale0, _capeFScale0;
        Vector2 _pawRRest; // paw rest position in armR parent space
        Transform _armLNext, _armRNext; // the sibling each arm is drawn just before at rest (its own layer)
        bool _cached;

        public bool Ready => _cached;

        public void CacheRest()
        {
            if (_cached || body == null) return;
            _cached = true;
            _stage0 = stage != null ? stage.anchoredPosition : Vector2.zero;
            _body0 = body.anchoredPosition; _bodyScale0 = body.localScale;
            _head0 = head != null ? head.anchoredPosition : Vector2.zero;
            _hat0 = hat != null ? hat.localRotation : Quaternion.identity;
            _tail0 = tail != null ? tail.localRotation : Quaternion.identity;
            _capeB0 = capeBack != null ? capeBack.localRotation : Quaternion.identity;
            _capeF0 = capeFront != null ? capeFront.localRotation : Quaternion.identity;
            _capeFScale0 = capeFront != null ? capeFront.localScale : Vector3.one;
            _armL0 = armL != null ? armL.localRotation : Quaternion.identity;
            _armR0 = armR != null ? armR.anchoredPosition : Vector2.zero;
            _armRrot0 = armR != null ? armR.localRotation : Quaternion.identity;
            _stick0 = stick != null ? stick.anchoredPosition : Vector2.zero;
            _stick0r = stick != null ? stick.localRotation : Quaternion.identity;
            if (armR != null && pawR != null) _pawRRest = ParentPoint(armR, pawR.position);
            _armLNext = NextSibling(armL); _armRNext = NextSibling(armR);
        }

        static Vector2 ParentPoint(RectTransform t, Vector3 world) => ((RectTransform)t.parent).InverseTransformPoint(world);

        /// <summary>Writes the evaluated pose + the secondary motion (follow-through angles in degrees) to the joints.</summary>
        public void Apply(in CatPose p, float stirPhase, float floatY, float breath, float tailAngle, float hatLag, float capeLag, CatExpression face)
        {
            if (!_cached) CacheRest();
            if (body == null) return;
            if (stage != null) stage.anchoredPosition = _stage0 + new Vector2(0f, floatY);
            body.anchoredPosition = _body0 + new Vector2(0f, p.bodyY);
            body.localRotation = Quaternion.Euler(0f, 0f, -p.bodyLean);
            float sq = p.bodySquash, br = breath;
            body.localScale = new Vector3(_bodyScale0.x * (1f + sq * 0.6f - br * 0.4f), _bodyScale0.y * (1f - sq + br), 1f);
            if (head != null)
            {
                head.anchoredPosition = _head0 + new Vector2(p.headX, p.headY);
                head.localRotation = Quaternion.Euler(0f, 0f, -p.headTilt);
            }
            if (hat != null) hat.localRotation = _hat0 * Quaternion.Euler(0f, 0f, -Mathf.Clamp(hatLag, -hatLagLimit, hatLagLimit));
            if (tail != null) tail.localRotation = _tail0 * Quaternion.Euler(0f, 0f, tailAngle);
            if (capeBack != null) capeBack.localRotation = _capeB0 * Quaternion.Euler(0f, 0f, capeLag);
            if (capeFront != null) { capeFront.localRotation = _capeF0 * Quaternion.Euler(0f, 0f, capeLag * 0.4f); capeFront.localScale = new Vector3(_capeFScale0.x, _capeFScale0.y * (1f + br * 0.5f), 1f); }
            if (headImage != null && expressions != null && (int)face < expressions.Length && expressions[(int)face] != null && headImage.sprite != expressions[(int)face])
                headImage.sprite = expressions[(int)face];

            // ---- left arm (behind the cauldron): pose sprite + angle about the shoulder
            if (armL != null)
            {
                if (SwapArm(armLImage, armL, armLPoses, armLPivots, p.armLPose, armLUnitsPerPixel)) { PlacePaw(armL, pawL, armLPaws, p.armLPose); Layer(armL, _armLNext, p.armLPose); }
                armL.localRotation = _armL0 * Quaternion.Euler(0f, 0f, PoseAngle(armLPoseAngles, p.armLPose) + p.armLAngle);
                int li = (int)p.armLPose;
                float mirror = armLPoseMirrored != null && li < armLPoseMirrored.Length ? (armLPoseMirrored[li] ? -1f : 1f) : Mathf.Sign(armL.localScale.x);
                armL.localScale = new Vector3(mirror * p.armLReach, p.armLReach, 1f);
            }

            // ---- right (stirring) arm on the shoulder anchor of the body
            if (armR != null && shoulderR != null)
            {
                armR.anchoredPosition = ParentPoint(armR, shoulderR.position);
                if (SwapArm(armRImage, armR, armRPoses, armRPivots, p.armRPose, armRUnitsPerPixel)) { PlacePaw(armR, pawR, armRPaws, p.armRPose); Layer(armR, _armRNext, p.armRPose); }
                float bodyAngle = armR.parent == body ? 0f : -p.bodyLean; // inside the body it already leans with it
                if (p.armRPose == ArmPose.Reach && p.grip > 0.001f)
                {
                    // stirring: the paw follows a small ellipse in the potion (two-joint-free IK: aim + reach of the pose)
                    var target = _pawRRest + new Vector2(Mathf.Cos(stirPhase) * stirRadius.x, Mathf.Sin(stirPhase) * stirRadius.y) * p.stirAmount;
                    var restDir = _pawRRest - _armR0;
                    var toTarget = target - armR.anchoredPosition;
                    float aim = Vector2.SignedAngle(restDir, toTarget);
                    float reach = Mathf.Clamp(toTarget.magnitude / Mathf.Max(1f, restDir.magnitude), 0.82f, 1.18f);
                    armR.localRotation = _armRrot0 * Quaternion.Euler(0f, 0f, aim + p.armRAngle);
                    armR.localScale = new Vector3(Mathf.Sign(armR.localScale.x) * Mathf.Lerp(1f, reach, p.grip), Mathf.Lerp(1f, reach, p.grip) * p.armRReach, 1f);
                }
                else
                {
                    armR.localRotation = _armRrot0 * Quaternion.Euler(0f, 0f, PoseAngle(armRPoseAngles, p.armRPose) + bodyAngle + p.armRAngle);
                    armR.localScale = new Vector3(Mathf.Sign(armR.localScale.x) * p.armRReach, p.armRReach, 1f);
                }
            }

            // ---- the stick stays in the paw while gripped; released, it rests upright in the potion
            if (stick != null)
            {
                if (p.grip >= 0.5f && pawR != null && stickGrip != null)
                {
                    stick.anchoredPosition = ParentPoint(stick, pawR.position); // the stick's pivot is its grip point
                    float lean = Mathf.Clamp((stick.anchoredPosition.x - _stick0.x) * 0.9f, -14f, 14f);
                    stick.localRotation = _stick0r * Quaternion.Euler(0f, 0f, -lean);
                }
                else
                {
                    stick.anchoredPosition = Vector2.Lerp(stick.anchoredPosition, _stick0, 0.25f);
                    stick.localRotation = Quaternion.Slerp(stick.localRotation, _stick0r, 0.25f);
                }
            }

            if (liquidGlow != null) liquidGlow.color = new Color(liquidGlow.color.r, liquidGlow.color.g, liquidGlow.color.b, Mathf.Clamp01(p.liquidGlow));
        }

        /// <summary>Pose swap: sprite, rect at the same pixel density, pivot on the shoulder of that pose (stays attached).</summary>
        static bool SwapArm(Image img, RectTransform arm, Sprite[] poses, Vector2[] pivots, ArmPose pose, float unitsPerPixel)
        {
            if (img == null || poses == null) return false;
            int i = (int)pose;
            if (i >= poses.Length || poses[i] == null || img.sprite == poses[i]) return false;
            img.sprite = poses[i];
            var r = poses[i].rect;
            arm.sizeDelta = new Vector2(r.width, r.height) * unitsPerPixel;
            if (pivots != null && i < pivots.Length) arm.pivot = pivots[i];
            return true;
        }

        static float PoseAngle(float[] angles, ArmPose pose) => angles != null && (int)pose < angles.Length ? angles[(int)pose] : 0f;

        static Transform NextSibling(Transform t) => t != null && t.parent != null && t.GetSiblingIndex() + 1 < t.parent.childCount ? t.parent.GetChild(t.GetSiblingIndex() + 1) : null;

        /// <summary>
        /// Draw order of an arm: at rest it is drawn just before the sibling that followed it in the prefab (the stirring arm
        /// under the front cape, the resting arm before the head); a raised arm (cheering, casting, wiping the forehead) is drawn
        /// last, in front of the head. Only called when the pose changes, so the hierarchy is not touched every frame.
        /// </summary>
        static void Layer(RectTransform arm, Transform next, ArmPose pose)
        {
            if (arm == null || next == null || arm.parent != next.parent) return;
            if (pose == ArmPose.Raised) arm.SetAsLastSibling();
            else if (arm.GetSiblingIndex() > next.GetSiblingIndex()) arm.SetSiblingIndex(next.GetSiblingIndex());
        }

        /// <summary>Moves the paw anchor to the paw of the current pose (sprite space; a mirrored arm mirrors it through its scale).</summary>
        static void PlacePaw(RectTransform arm, RectTransform paw, Vector2[] paws, ArmPose pose)
        {
            int i = (int)pose;
            if (paw == null || paws == null || i >= paws.Length) return;
            paw.localPosition = new Vector3((paws[i].x - arm.pivot.x) * arm.sizeDelta.x, (paws[i].y - arm.pivot.y) * arm.sizeDelta.y, 0f);
        }

        /// <summary>Where the held ingredient sits while in the paw (UI point in the held item's parent space).</summary>
        public Vector2 HeldItemTarget() => heldItem != null && pawL != null ? ParentPoint(heldItem, pawL.position) : Vector2.zero;
        public Vector2 LiquidPoint(RectTransform space) => liquid != null ? (Vector2)((RectTransform)space).InverseTransformPoint(liquid.rectTransform.position) : Vector2.zero;
    }
}

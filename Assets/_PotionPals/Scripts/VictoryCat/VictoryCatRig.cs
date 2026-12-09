using System;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.VictoryCat
{
    /// <summary>Complete face expressions of the victory cat (each head sprite already has its eyes, mouth and ears).</summary>
    public enum VictoryFace { Happy, Laugh, Content, LaughBig, Smile, ClosedSmile, EyesHalf, StarEyes, Neutral, ClosedEyes, Surprised, Focused }

    /// <summary>One evaluated pose: offsets from the rest pose built in the prefab. Pure data, no allocation.</summary>
    [Serializable]
    public struct VictoryPose
    {
        /// <summary>Hop (UI units), squash (+ squash / − stretch), body lean and head tilt (degrees), head offset.</summary>
        public float hop, squash, lean, headTilt, headX, headY;
        /// <summary>Arms: outward swing about the shoulder (degrees, + = paw swings out / down, − = paw lifts up / in).</summary>
        public float armLOut, armROut;
        /// <summary>Arms lifted along the body (UI units): a raised paw goes up beside the head, never in front of / behind it.</summary>
        public float armLLift, armRLift;
        /// <summary>Paw wiggle / wave (degrees about the paw centre).</summary>
        public float pawL, pawR;
        /// <summary>0 = laurels folded in, 1 = open (overshoot above 1).</summary>
        public float laurelOpen;
        /// <summary>Golden rays / halo intensity (1 = normal).</summary>
        public float rays;
        /// <summary>Head scale offset (0 = rest): a small pop that sells an expression change.</summary>
        public float headPop;
        public VictoryFace face;
        /// <summary>The face is part of the motion (no blink over it).</summary>
        public bool eyesLocked;

        public static VictoryPose Rest => new VictoryPose { laurelOpen = 1f, rays = 1f, face = VictoryFace.Happy };

        public static VictoryPose Lerp(in VictoryPose a, in VictoryPose b, float t)
        {
            var p = new VictoryPose
            {
                hop = Mathf.Lerp(a.hop, b.hop, t), squash = Mathf.Lerp(a.squash, b.squash, t), lean = Mathf.Lerp(a.lean, b.lean, t),
                headTilt = Mathf.Lerp(a.headTilt, b.headTilt, t), headX = Mathf.Lerp(a.headX, b.headX, t), headY = Mathf.Lerp(a.headY, b.headY, t),
                armLOut = Mathf.Lerp(a.armLOut, b.armLOut, t), armROut = Mathf.Lerp(a.armROut, b.armROut, t),
                armLLift = Mathf.Lerp(a.armLLift, b.armLLift, t), armRLift = Mathf.Lerp(a.armRLift, b.armRLift, t),
                pawL = Mathf.Lerp(a.pawL, b.pawL, t), pawR = Mathf.Lerp(a.pawR, b.pawR, t),
                laurelOpen = Mathf.Lerp(a.laurelOpen, b.laurelOpen, t), rays = Mathf.Lerp(a.rays, b.rays, t),
                headPop = Mathf.Lerp(a.headPop, b.headPop, t),
            };
            bool second = t >= 0.5f;
            p.face = second ? b.face : a.face; p.eyesLocked = second ? b.eyesLocked : a.eyesLocked;
            return p;
        }
    }

    /// <summary>
    /// The victory Wizard Cat's joints: RectTransforms whose pivots sit on the natural joints (hips, neck / chin, shoulders,
    /// paw centres, tail base, hat brim, laurel stems). <see cref="Apply"/> is the single writer of every animated property,
    /// once per frame (the animator evaluates the action, the secondary layer adds springs / breathing on top).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VictoryCatRig : MonoBehaviour
    {
        [Header("Bones")]
        public RectTransform stage;
        public RectTransform catRoot;
        public RectTransform body;
        public RectTransform head;
        public RectTransform hat;
        public RectTransform tail;
        public RectTransform cape;
        public RectTransform armL;
        public RectTransform armR;
        public RectTransform pawL;
        public RectTransform pawR;
        public RectTransform laurelL;
        public RectTransform laurelR;
        [Header("Images")]
        public Image faceImage;
        public Image halo;
        [Tooltip("Golden rays of the win panel (optional, owned by the scene): their alpha follows the intensity channel.")]
        public Image rays;
        [Tooltip("Banner of the win panel (optional, owned by the scene): gentle sway only (its entrance is the panel's).")]
        public RectTransform banner;
        [Header("Faces (VictoryFace order)")]
        public Sprite[] faces = new Sprite[12];

        Vector2 _root0, _body0, _head0, _armLPos0, _armRPos0;
        Vector3 _bodyScale0, _capeScale0, _laurelScale0, _headScale0 = Vector3.one;
        Quaternion _hat0, _tail0, _cape0, _armL0, _armR0, _pawL0, _pawR0, _laurelL0, _laurelR0, _banner0;
        float _raysAlpha0 = 1f, _haloAlpha0 = 1f;
        bool _cached;

        public bool Ready => _cached;

        public void CacheRest()
        {
            if (_cached || body == null) return;
            _cached = true;
            _root0 = catRoot != null ? catRoot.anchoredPosition : Vector2.zero;
            _body0 = body.anchoredPosition; _bodyScale0 = body.localScale;
            _head0 = head != null ? head.anchoredPosition : Vector2.zero; _headScale0 = head != null ? head.localScale : Vector3.one;
            _hat0 = Rot(hat); _tail0 = Rot(tail); _cape0 = Rot(cape); _capeScale0 = cape != null ? cape.localScale : Vector3.one;
            _armL0 = Rot(armL); _armR0 = Rot(armR); _pawL0 = Rot(pawL); _pawR0 = Rot(pawR);
            _armLPos0 = armL != null ? armL.anchoredPosition : Vector2.zero; _armRPos0 = armR != null ? armR.anchoredPosition : Vector2.zero;
            _laurelL0 = Rot(laurelL); _laurelR0 = Rot(laurelR); _laurelScale0 = laurelL != null ? laurelL.localScale : Vector3.one;
            _banner0 = Rot(banner);
            if (rays != null) _raysAlpha0 = rays.color.a;
            if (halo != null) _haloAlpha0 = halo.color.a;
        }

        static Quaternion Rot(Transform t) => t != null ? t.localRotation : Quaternion.identity;

        /// <summary>
        /// Writes the pose + the secondary motion (degrees / UI units) to the joints. Called once per frame by the animator.
        /// </summary>
        public void Apply(in VictoryPose p, VictoryFace face, float breath, float hatLag, float capeLag, float tailAngle, float laurelSway, float bannerSway, float haloPulse)
        {
            if (!_cached) CacheRest();
            if (body == null) return;
            if (catRoot != null) catRoot.anchoredPosition = _root0 + new Vector2(0f, p.hop);
            body.anchoredPosition = _body0;
            body.localRotation = Quaternion.Euler(0f, 0f, -p.lean);
            float sq = p.squash;
            body.localScale = new Vector3(_bodyScale0.x * (1f + sq * 0.6f - breath * 0.4f), _bodyScale0.y * (1f - sq + breath), 1f);
            if (head != null)
            {
                head.anchoredPosition = _head0 + new Vector2(p.headX, p.headY);
                head.localRotation = Quaternion.Euler(0f, 0f, -p.headTilt);
                head.localScale = _headScale0 * (1f + p.headPop);
            }
            if (hat != null) hat.localRotation = _hat0 * Quaternion.Euler(0f, 0f, -hatLag);
            if (tail != null) tail.localRotation = _tail0 * Quaternion.Euler(0f, 0f, tailAngle);
            if (cape != null)
            {
                cape.localRotation = _cape0 * Quaternion.Euler(0f, 0f, capeLag);
                cape.localScale = new Vector3(_capeScale0.x, _capeScale0.y * (1f + breath * 0.5f), 1f);
            }
            // the left arm's paw sits up-left of its shoulder: counter-clockwise swings it out; the right arm mirrors it
            if (armL != null) { armL.localRotation = _armL0 * Quaternion.Euler(0f, 0f, p.armLOut); armL.anchoredPosition = _armLPos0 + new Vector2(0f, p.armLLift); }
            if (armR != null) { armR.localRotation = _armR0 * Quaternion.Euler(0f, 0f, -p.armROut); armR.anchoredPosition = _armRPos0 + new Vector2(0f, p.armRLift); }
            if (pawL != null) pawL.localRotation = _pawL0 * Quaternion.Euler(0f, 0f, p.pawL);
            if (pawR != null) pawR.localRotation = _pawR0 * Quaternion.Euler(0f, 0f, -p.pawR);
            // laurels fold in towards the cat when closed and open out with a little overshoot, then sway on their own
            float open = p.laurelOpen;
            float fold = (1f - Mathf.Clamp01(open)) * 38f;
            float s = Mathf.Max(0.001f, Mathf.Min(open, 1f) * 0.85f + 0.15f) * (open > 1f ? 1f + (open - 1f) * 0.6f : 1f);
            if (laurelL != null) { laurelL.localRotation = _laurelL0 * Quaternion.Euler(0f, 0f, -fold + laurelSway); laurelL.localScale = _laurelScale0 * s; }
            if (laurelR != null) { laurelR.localRotation = _laurelR0 * Quaternion.Euler(0f, 0f, fold - laurelSway * 0.85f); laurelR.localScale = _laurelScale0 * s; }
            if (banner != null) banner.localRotation = _banner0 * Quaternion.Euler(0f, 0f, bannerSway);
            if (rays != null) { var c = rays.color; c.a = Mathf.Clamp01(_raysAlpha0 * Mathf.Clamp(p.rays, 0f, 1.6f)); rays.color = c; }
            if (halo != null)
            {
                var c = halo.color; c.a = Mathf.Clamp01(_haloAlpha0 * Mathf.Clamp(p.rays, 0f, 1.6f) * (0.75f + 0.25f * haloPulse)); halo.color = c;
                halo.rectTransform.localScale = Vector3.one * (0.96f + 0.08f * haloPulse + 0.12f * Mathf.Max(0f, p.rays - 1f));
            }
            int f = (int)face;
            if (faceImage != null && faces != null && f < faces.Length && faces[f] != null && faceImage.sprite != faces[f]) faceImage.sprite = faces[f];
        }

        /// <summary>A world point of a bone (VFX anchors: paws, head, chest).</summary>
        public Vector3 PawLPosition => pawL != null ? pawL.position : transform.position;
        public Vector3 PawRPosition => pawR != null ? pawR.position : transform.position;
        public Vector3 HeadPosition => head != null ? head.TransformPoint(new Vector3(0f, head.rect.height * 0.45f, 0f)) : transform.position;
        public Vector3 HatTopPosition => hat != null ? hat.TransformPoint(new Vector3(0f, hat.rect.height * 0.55f, 0f)) : HeadPosition;
    }
}

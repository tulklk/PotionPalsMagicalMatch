using System;
using UnityEngine;

namespace PotionPals.LastChance
{
    /// <summary>
    /// Procedural follow-through on leaf bones the Animator never keys (hat tip + dangling star, tail middle / tip, cape hems):
    /// each bone is a damped spring around its rest rotation driven by its parent's angular velocity and sideways motion
    /// (overlapping action), plus a slow idle sway with its own phase (asymmetric timing). Runs in LateUpdate after the
    /// Animator and before the Sprite Skin deformation (execution order 10), on unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(0)]
    public sealed class CryingCatSecondaryMotion : MonoBehaviour
    {
        [Serializable]
        public sealed class SwayBone
        {
            public Transform bone;
            [Tooltip("Idle sway amplitude in degrees.")] public float idleAmplitude = 3f;
            [Tooltip("Idle sway frequency in Hz.")] public float idleFrequency = 0.6f;
            public float phase;
            [Tooltip("How strongly the parent's rotation speed drags this bone (follow-through).")] public float inertia = 0.06f;
            [Tooltip("How strongly the parent's sideways speed swings it (degrees per unit/s).")] public float drag = 6f;
            public float stiffness = 70f;
            public float damping = 9f;
            public float maxAngle = 14f;

            [NonSerialized] public Quaternion rest;
            [NonSerialized] public float angle, velocity, lastParentAngle;
            [NonSerialized] public Vector3 lastParentPos;
            [NonSerialized] public bool primed;
        }

        [SerializeField] private SwayBone[] bones = Array.Empty<SwayBone>();
        [Tooltip("Overall strength (0 = rest pose).")]
        [SerializeField, Range(0f, 2f)] private float intensity = 1f;

        public float Intensity { get => intensity; set => intensity = Mathf.Max(0f, value); }
        public int BoneCount => bones.Length;
        private float _time;

        private void Awake()
        {
            foreach (var b in bones) if (b.bone != null) b.rest = b.bone.localRotation;
        }

        private void OnEnable() => ResetMotion();

        public void ResetMotion()
        {
            _time = 0f;
            foreach (var b in bones)
            {
                if (b.bone == null) continue;
                b.angle = b.velocity = 0f;
                b.primed = false;
                b.bone.localRotation = b.rest;
            }
        }

        /// <summary>Advance by an explicit step (editor preview).</summary>
        public void Step(float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 1f / 20f);
            if (dt <= 0f) return;
            _time += dt;
            foreach (var b in bones)
            {
                if (b.bone == null) continue;
                if (b.rest.w == 0f && b.rest.x == 0f && b.rest.y == 0f && b.rest.z == 0f) b.rest = b.bone.localRotation;
                var parent = b.bone.parent;
                float pa = parent != null ? parent.eulerAngles.z : 0f;
                Vector3 pp = parent != null ? parent.position : Vector3.zero;
                float scale = parent != null ? Mathf.Max(1e-4f, parent.lossyScale.x) : 1f;
                if (!b.primed) { b.lastParentAngle = pa; b.lastParentPos = pp; b.primed = true; }
                float w = Mathf.DeltaAngle(b.lastParentAngle, pa) / dt;          // deg/s
                float vx = (pp.x - b.lastParentPos.x) / scale / dt;                // local units/s
                b.lastParentAngle = pa; b.lastParentPos = pp;

                float idle = b.idleAmplitude * Mathf.Sin((_time * b.idleFrequency + b.phase) * Mathf.PI * 2f);
                float target = (idle - w * b.inertia - vx * b.drag) * intensity;
                b.velocity += (b.stiffness * (target - b.angle) - b.damping * b.velocity) * dt;
                b.angle = Mathf.Clamp(b.angle + b.velocity * dt, -b.maxAngle, b.maxAngle);
                b.bone.localRotation = b.rest * Quaternion.Euler(0f, 0f, b.angle);
            }
        }

        private void LateUpdate() => Step(Time.unscaledDeltaTime);
    }
}

using UnityEngine;

namespace PotionPals.LastChance
{
    /// <summary>
    /// One flowing tear stream as a dynamic tapered mesh ribbon (no static image). The top follows the eye anchor every frame
    /// (head motion), the bottom stays on the ground point, the path is a cubic Bézier that gushes outward and falls,
    /// the width breathes with the flow and wobbles slightly. The water texture scrolls down in the TearStream shader
    /// (two cross-faded samples, seamless) with a travelling highlight. When crying stops the stream detaches from the eye and
    /// drains to the ground instead of vanishing in one frame. Arrays are preallocated: no allocation per frame.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [DefaultExecutionOrder(5)]
    public sealed class TearStreamRibbon : MonoBehaviour
    {
        [SerializeField] private Transform source;
        [Tooltip("Ground contact in this transform's local space.")]
        [SerializeField] private Vector2 ground = new Vector2(-1.1f, 0.05f);
        [Tooltip("-1 = streams out to the left, +1 = to the right.")]
        [SerializeField] private float side = -1f;
        [SerializeField] private float outward = 0.8f;
        [SerializeField] private float fallHeight = 1.0f;
        [SerializeField, Range(6, 40)] private int segments = 22;
        [SerializeField] private float widthTop = 0.1f;
        [SerializeField] private float widthBody = 0.38f;
        [SerializeField] private float widthBottom = 0.46f;
        [SerializeField] private float wobble = 0.012f;
        [Tooltip("Texture repeats once per this many units of stream length.")]
        [SerializeField] private float textureLength = 1.1f;
        [SerializeField] private float flowSpeed = 1.25f;
        [Header("Living water")]
        [Tooltip("Sideways S-wave travelling down the stream (units).")]
        [SerializeField] private float meander = 0.05f;
        [SerializeField] private float meanderWaves = 1.6f;
        [SerializeField] private float meanderSpeed = 1.6f;
        [Tooltip("Width pulses travelling down (gulps of water), relative.")]
        [SerializeField] private float pulse = 0.16f;
        [Tooltip("Offsets this stream's motion so both sides never move in lockstep.")]
        [SerializeField] private float phase;

        public Transform Source { get => source; set => source = value; }
        public Vector2 Ground { get => ground; set => ground = value; }
        /// <summary>0 = no water, 1 = normal crying, &gt;1 = sobbing burst.</summary>
        public float Flow { get; set; }
        /// <summary>How far the water has reached down from the eye (0..1).</summary>
        public float Reach { get; private set; }
        /// <summary>How far the top has detached from the eye while draining (0..1).</summary>
        public float Detach { get; private set; }
        public float Alpha { get; set; } = 1f;
        public bool Visible => Reach - Detach > 0.01f;

        private Mesh _mesh;
        private Vector3[] _verts;
        private Vector2[] _uv;
        private Color32[] _cols;
        private int[] _tris;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _mpb;
        private float _time;
        private static readonly int FlowTimeId = Shader.PropertyToID("_FlowTime");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

        private void Awake() => Ensure();

        private void Ensure()
        {
            if (_mesh != null) return;
            _renderer = GetComponent<MeshRenderer>();
            _mpb = new MaterialPropertyBlock();
            _mesh = new Mesh { name = "TearStream" };
            _mesh.MarkDynamic();
            int n = (segments + 1) * 2;
            _verts = new Vector3[n]; _uv = new Vector2[n]; _cols = new Color32[n];
            _tris = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2, t = i * 6;
                _tris[t] = a; _tris[t + 1] = a + 2; _tris[t + 2] = a + 1;
                _tris[t + 3] = a + 1; _tris[t + 4] = a + 2; _tris[t + 5] = a + 3;
            }
            _mesh.vertices = _verts; _mesh.uv = _uv; _mesh.colors32 = _cols; _mesh.triangles = _tris;
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        public void ResetStream() { Reach = 0f; Detach = 0f; Flow = 0f; _time = 0f; }

        private void OnDestroy() { if (_mesh != null) Destroy(_mesh); }

        // stepped by CryingCatTearVfxController (one owner, after the Animator and the head motion)

        public void Step(float dt)
        {
            Ensure();
            _time += dt * flowSpeed * Mathf.Lerp(0.6f, 1.25f, Mathf.Clamp01(Flow));
            // water reaches down from the eye (~0.3 s) / drains: the top lets go and falls to the ground
            if (Flow > 0.04f)
            {
                if (Detach > 0f && Reach >= 1f) { Detach = 0f; Reach = 0.08f; } // a new gush after a full drain starts at the eye
                Reach = Mathf.MoveTowards(Reach, 1f, dt * 3.4f);
                Detach = Mathf.MoveTowards(Detach, 0f, dt * 4f);
            }
            else if (Reach > 0f)
            {
                Detach = Mathf.MoveTowards(Detach, 1f, dt * 2.6f);
                if (Detach >= 1f) { Reach = 0f; Detach = 0f; }
            }
            Rebuild();
            _renderer.GetPropertyBlock(_mpb);
            _mpb.SetFloat(FlowTimeId, _time);
            _mpb.SetFloat(AlphaId, Alpha);
            _renderer.SetPropertyBlock(_mpb);
        }

        private void Rebuild()
        {
            Vector2 p0 = source != null ? (Vector2)transform.InverseTransformPoint(source.position) : Vector2.zero;
            Vector2 p3 = ground;
            Vector2 p1 = p0 + new Vector2(side * outward, 0.06f);
            Vector2 p2 = p3 + new Vector2(side * 0.04f, fallHeight);
            float t0 = Mathf.Clamp01(Detach), t1 = Mathf.Clamp01(Reach);
            bool show = t1 - t0 > 0.005f && Alpha > 0.001f;
            float flow = Mathf.Clamp(Flow, 0f, 1.6f);
            float len = 0f;
            Vector2 prev = Bez(p0, p1, p2, p3, t0);
            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float t = Mathf.Lerp(t0, t1, u);
                Vector2 p = Bez(p0, p1, p2, p3, t);
                Vector2 d = BezD(p0, p1, p2, p3, t);
                if (d.sqrMagnitude < 1e-8f) d = Vector2.down;
                Vector2 n = new Vector2(-d.y, d.x).normalized;
                len += (p - prev).magnitude; prev = p;
                // a soft S-wave rides down the stream (none at the eye, none where it lands)
                float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t)) * Mathf.Clamp01(flow);
                p += n * (meander * env * Mathf.Sin((t * meanderWaves - _time * meanderSpeed * 0.25f + phase) * 6.2832f));
                // tapered profile: thin at the eye, full body, slightly wider where it lands; breathes with the flow
                float w = t < 0.22f ? Mathf.Lerp(widthTop, widthBody, Smooth(t / 0.22f)) : Mathf.Lerp(widthBody, widthBottom, Smooth((t - 0.22f) / 0.78f));
                w *= Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(flow)) * (1f + 0.18f * Mathf.Max(0f, flow - 1f));
                w += wobble * Mathf.Sin(_time * 7.3f + t * 11f + phase * 3f) * Mathf.Clamp01(flow);
                w *= 1f + pulse * Mathf.Sin((t * 2.3f - _time * 0.9f + phase) * 6.2832f) * Mathf.Clamp01(flow); // gulps travel down
                if (!show) w = 0f;
                int a = i * 2;
                _verts[a] = p - n * (w * 0.5f);
                _verts[a + 1] = p + n * (w * 0.5f);
                float v = len / Mathf.Max(0.05f, textureLength);
                _uv[a] = new Vector2(0f, v); _uv[a + 1] = new Vector2(1f, v);
                // soft ends: fade in at the eye (or at the detached top), fade where it meets the puddle
                float top = Smooth(Mathf.Clamp01(u / 0.12f));
                float bottom = t1 >= 0.999f ? 1f - 0.35f * Smooth(Mathf.Clamp01((t - 0.9f) / 0.1f)) : Smooth(Mathf.Clamp01((1f - u) / 0.1f));
                byte alpha = (byte)(255f * Mathf.Clamp01(top * bottom));
                _cols[a] = _cols[a + 1] = new Color32(255, 255, 255, alpha);
            }
            _mesh.vertices = _verts;
            _mesh.uv = _uv;
            _mesh.colors32 = _cols;
            _mesh.RecalculateBounds();
        }

        /// <summary>World position on the stream (0 = eye, 1 = ground), for droplets.</summary>
        public Vector3 PointWorld(float t)
        {
            Vector2 p0 = source != null ? (Vector2)transform.InverseTransformPoint(source.position) : Vector2.zero;
            Vector2 p3 = ground;
            Vector2 p1 = p0 + new Vector2(side * outward, 0.06f);
            Vector2 p2 = p3 + new Vector2(side * 0.04f, fallHeight);
            return transform.TransformPoint(Bez(p0, p1, p2, p3, Mathf.Clamp01(t)));
        }

        public Vector3 GroundWorld => transform.TransformPoint(ground);

        /// <summary>World point on the stream's edge (side -1 / +1) at t, for droplets breaking off the water.</summary>
        public Vector3 EdgePointWorld(float t, float edge)
        {
            Ensure();
            int i = Mathf.Clamp(Mathf.RoundToInt(Mathf.InverseLerp(Detach, Reach, t) * segments), 0, segments);
            var v = _verts[i * 2 + (edge > 0f ? 1 : 0)];
            return transform.TransformPoint(v);
        }
        public float Side => side;

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        private static Vector2 Bez(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        private static Vector2 BezD(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            float u = 1f - t;
            return 3f * u * u * (b - a) + 6f * u * t * (c - b) + 3f * t * t * (d - c);
        }
    }
}

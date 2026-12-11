using System;
using UnityEngine;
using UnityEngine.Sprites;

namespace PotionPals.VFX
{
    /// <summary>
    /// One tile breaking into shards (PF_TileShatter). Shards are UI graphics simulated by a tiny integrator in Update
    /// (velocity, gravity, spin, shrink, fade) — no Rigidbody, no Collider, no per-frame allocation or mesh rebuild.
    /// Cosmetic only: gameplay never waits for it. Returned to <see cref="TileFragmentPool"/> when every shard has faded.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TileShatterEffect : MonoBehaviour
    {
        [SerializeField] private RectTransform[] shards = new RectTransform[0];
        [SerializeField] private TileFragmentGraphic[] baseGraphics = new TileFragmentGraphic[0];
        [SerializeField] private TileFragmentGraphic[] iconGraphics = new TileFragmentGraphic[0];

        public int Capacity => shards.Length;
        public int ActiveShards { get; private set; }
        public bool Playing => ActiveShards > 0;
        internal TileFragmentPool Pool;

        private Vector2[] _vel = new Vector2[0];
        private float[] _spin = new float[0], _life = new float[0], _endScale = new float[0], _s0 = new float[0];
        private float _age, _gravity, _scale0 = 1f, _fadeStart = 0.55f;
        private System.Random _rng = new System.Random(7);

        private void EnsureArrays()
        {
            if (_vel.Length == shards.Length) return;
            _vel = new Vector2[shards.Length]; _spin = new float[shards.Length]; _life = new float[shards.Length]; _endScale = new float[shards.Length]; _s0 = new float[shards.Length];
        }

        private float R(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        /// <param name="tileSize">Tile rect size in this effect's local pixels.</param>
        /// <param name="power">1 = normal, &gt;1 = combo / final match (faster, bigger spread).</param>
        /// <param name="pieces">Pieces for this tile (the combo tier's count, quality-scaled): fracture cells first, then small chips.
        /// &lt;= 0 = the fracture cells only.</param>
        public void Play(ShatterProfile profile, Sprite baseSprite, Sprite iconSprite, float tileSize, float power, Color rimTint, int pieces = 0)
        {
            EnsureArrays();
            var set = profile.For(ShatterProfile.Quality);
            int cells = Mathf.Min(set.fragments.Length, shards.Length);
            int total = pieces > 0 ? Mathf.Min(shards.Length, profile.PiecesFor(ShatterProfile.Quality, pieces)) : cells;
            if (cells == 0) total = 0;
            int n = Mathf.Min(cells, total);  // a plain match may use fewer cells than the template has: pick them at random
            int skip = cells - n;
            if (!profile.iconOnShards) iconSprite = null; // plain ceramic debris; the ingredient bursts into its own particles
            var baseTex = baseSprite != null ? baseSprite.texture : null;
            var iconTex = iconSprite != null ? iconSprite.texture : null;
            var baseUV = baseSprite != null ? DataUtility.GetOuterUV(baseSprite) : new Vector4(0, 0, 1, 1);
            var iconUV = iconSprite != null ? DataUtility.GetOuterUV(iconSprite) : Vector4.zero;
            bool shared = iconTex != null && iconTex == baseTex; // packed in the same atlas → one graphic per shard
            var rim = Color.Lerp(profile.rimColor, rimTint, 0.25f);
            _gravity = profile.gravity;
            _scale0 = profile.shardScale > 0f ? profile.shardScale : 1f;
            _fadeStart = profile.fadeStart;
            _age = 0f;
            ActiveShards = total;
            for (int i = 0; i < shards.Length; i++)
            {
                bool on = i < total;
                shards[i].gameObject.SetActive(on);
                if (!on) continue;
                bool chip = i >= n;
                var f = set.fragments[chip ? _rng.Next(cells) : (i + (skip > 0 ? _rng.Next(skip + 1) : 0)) % cells];
                baseGraphics[i].SetShard(f, tileSize, baseTex, true, baseUV, shared, iconUV, profile.iconRect, true, rim, profile.lightEdge, profile.darkEdge, profile.rimScale);
                bool separateIcon = !shared && iconTex != null && f.iconPoly != null && f.iconPoly.Length >= 3;
                iconGraphics[i].gameObject.SetActive(separateIcon);
                if (separateIcon)
                    iconGraphics[i].SetShard(f, tileSize, iconTex, false, baseUV, true, iconUV, profile.iconRect, false, rim, profile.lightEdge, profile.darkEdge, 1f);
                var from = f.centroid - new Vector2(0.5f, 0.5f);
                if (chip) from += new Vector2(R(-0.12f, 0.12f), R(-0.12f, 0.12f)); // chips start scattered over the face
                // a chip is drawn around its cell's centroid, so it is a small copy of that piece
                _s0[i] = _scale0 * (chip ? R(profile.chipScale.x, profile.chipScale.y) : 1f);
                shards[i].anchoredPosition = from * tileSize;
                shards[i].localRotation = Quaternion.Euler(0f, 0f, chip ? R(0f, 360f) : 0f);
                shards[i].localScale = Vector3.one * _s0[i];
                // every direction (outward from the shard's place in the tile + a random swirl), never a one-sided spray
                var dir = from.sqrMagnitude > 1e-4f ? from.normalized : new Vector2(R(-1f, 1f), R(-1f, 1f)).normalized;
                dir = (dir + new Vector2(R(-0.45f, 0.45f), R(-0.45f, 0.45f))).normalized;
                float boost = chip ? profile.chipSpeedBoost : 1f;
                _vel[i] = dir * R(profile.speed.x, profile.speed.y) * power * boost + Vector2.up * profile.upwardBias * power * (chip ? R(0.8f, 1.5f) : 1f);
                _spin[i] = R(-profile.spin, profile.spin) * power * (chip ? 1.6f : 1f);
                _life[i] = R(profile.lifetime.x, profile.lifetime.y) * (chip ? R(0.85f, 1.1f) : 1f);
                _endScale[i] = R(profile.endScale.x, profile.endScale.y);
                baseGraphics[i].canvasRenderer.SetAlpha(1f);
                iconGraphics[i].canvasRenderer.SetAlpha(1f);
            }
            gameObject.SetActive(true);
        }

        private void Update() => Step(Time.deltaTime);

        /// <summary>Advances the simulation (Update; also callable directly for previews / tests).</summary>
        public void Step(float dt)
        {
            if (ActiveShards <= 0) return;
            _age += dt;
            int alive = 0;
            for (int i = 0; i < shards.Length; i++)
            {
                var s = shards[i];
                if (!s.gameObject.activeSelf) continue;
                float t = _age / _life[i];
                if (t >= 1f) { s.gameObject.SetActive(false); continue; }
                alive++;
                _vel[i].y -= _gravity * dt;
                s.anchoredPosition += _vel[i] * dt;
                s.localRotation = Quaternion.Euler(0f, 0f, s.localEulerAngles.z + _spin[i] * dt);
                float fade = t < _fadeStart ? 1f : 1f - (t - _fadeStart) / (1f - _fadeStart);
                s.localScale = Vector3.one * (_s0[i] * Mathf.Lerp(1f, _endScale[i], t * t));
                baseGraphics[i].canvasRenderer.SetAlpha(fade);
                iconGraphics[i].canvasRenderer.SetAlpha(fade);
            }
            ActiveShards = alive;
            if (alive == 0) Release();
        }

        /// <summary>Immediate cleanup (Replay / Home / scene change).</summary>
        public void Release()
        {
            ActiveShards = 0;
            foreach (var s in shards) if (s != null) s.gameObject.SetActive(false);
            if (Pool != null) Pool.Return(this); else gameObject.SetActive(false);
        }
    }
}

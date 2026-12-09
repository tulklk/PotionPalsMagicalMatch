using PotionPals.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PotionPals.UI
{
    /// <summary>
    /// Avatar + frame portrait (Home button, profile preview, collection cards, purchase popup). The avatar sits behind the
    /// frame: the WHOLE avatar tile is contain-fitted into the frame's measured transparent window
    /// (<see cref="CosmeticDefinition.contentRect"/>) — never cropped — with only its rim tucked under the border; a dimmed
    /// stretched copy fills the window beside it, and a RectMask2D (window + bleed) keeps everything inside the frame.
    /// Animations come from <see cref="CosmeticAnimationController"/> (Static = none, Lite = Home, Full = preview).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ProfileAvatarWidget : MonoBehaviour
    {
        [SerializeField] private CosmeticCatalog catalog;
        [SerializeField] private CosmeticDisplayMode mode = CosmeticDisplayMode.Static;
        [Tooltip("Shows the equipped avatar / frame and refreshes on ProfileService.Changed (Home button).")]
        [SerializeField] private bool followEquipped;
        [Tooltip("Normalized margin around the frame window that the avatar extends under the border.")]
        [SerializeField, Range(0f, 0.1f)] private float bleed = 0.05f;
        [Tooltip("Inside a frame the WHOLE avatar tile is fitted into the window; only this thin margin (fraction of the window) slides under the border so the tile rim hides and the hat / ears stay visible.")]
        [SerializeField, Range(0f, 0.06f)] private float tuck = 0.025f;
        [Tooltip("Tint of the stretched avatar copy that fills the window beside the tile when a frame window is wider than the avatar.")]
        [SerializeField] private Color backdropTint = new Color(0.58f, 0.53f, 0.68f, 1f);

        [Header("Layers")]
        [SerializeField] private RectTransform backFx;
        [SerializeField] private RectTransform portrait;
        [SerializeField] private AspectRatioFitter artBox;
        [SerializeField] private Image avatar;
        [SerializeField] private Image avatarShimmer;
        [SerializeField] private Image avatarSweep;
        [SerializeField] private RectTransform frameRoot;
        [SerializeField] private Image frame;
        [SerializeField] private Image frameShimmer;
        [SerializeField] private Image frameSweep;
        [SerializeField] private RectTransform frontFx;

        CosmeticAnimationController _avatarFx, _frameFx;
        CosmeticDefinition _avatarDef, _frameDef;
        bool _editorPreview;

        /// <summary>Editor capture / tests: allow the animation layers outside Play mode (pooled quads are DontSave).</summary>
        public void EnableEditorPreview() => _editorPreview = true;

        public CosmeticDefinition Avatar => _avatarDef;
        public CosmeticDefinition Frame => _frameDef;
        public CosmeticDisplayMode Mode => mode;
        public bool Animating => (_avatarFx != null && _avatarFx.Animating) || (_frameFx != null && _frameFx.Animating);
        public int ActiveFxElements => (_avatarFx?.ActiveElements ?? 0) + (_frameFx?.ActiveElements ?? 0);
        public Image AvatarImage => avatar;
        public Image FrameImage => frame;
        public RectTransform Portrait => portrait;

        void Awake() => EnsureControllers();

        void EnsureControllers()
        {
            var rt = (RectTransform)transform;
            EnsureShape();
            if (_avatarFx == null && backFx != null && frontFx != null)
                _avatarFx = _shape != null
                    // animated avatars: fx, shimmer, sweep and the moving character all live inside the avatar-shaped mask
                    ? new CosmeticAnimationController(rt, _avatarSpace, _avatarSpace, avatar.rectTransform, avatarShimmer, avatarSweep, _avatarSpace, false, _avatarSpace)
                    : new CosmeticAnimationController(rt, backFx, frontFx, null, avatarShimmer, avatarSweep, portrait, false);
            if (_frameFx == null && backFx != null && frontFx != null)
                _frameFx = new CosmeticAnimationController(rt, backFx, frontFx, frameRoot, frameShimmer, frameSweep, frameRoot, true);
        }

        RectTransform _shape, _avatarSpace;
        Image _shapeImg, _character, _rim;

        /// <summary>
        /// Animated widgets (Lite / Full) clip the avatar to its own silhouette: a static copy of the avatar sprite is the mask
        /// (invisible), the visible art moves inside it and the avatar fx are children of it — nothing leaves the avatar shape.
        /// Built at runtime (or in an editor preview, DontSave); grid cards stay static and never pay for a stencil mask.
        /// </summary>
        void EnsureShape()
        {
            if (_shape != null || avatar == null || mode == CosmeticDisplayMode.Static || (!Application.isPlaying && !_editorPreview)) return;
            var parent = (RectTransform)avatar.rectTransform.parent;
            var go = new GameObject("AvatarShape", typeof(RectTransform)) { layer = parent.gameObject.layer };
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            _shape = (RectTransform)go.transform;
            _shape.SetParent(parent, false);
            _shape.SetSiblingIndex(avatar.transform.GetSiblingIndex());
            _shapeImg = go.AddComponent<Image>();
            _shapeImg.raycastTarget = false;
            go.AddComponent<Mask>().showMaskGraphic = false;
            var art = avatar.rectTransform;
            art.SetParent(_shape, false);
            art.anchorMin = Vector2.zero; art.anchorMax = Vector2.one; art.pivot = new Vector2(0.5f, 0.5f);
            art.offsetMin = art.offsetMax = Vector2.zero;
            // layered avatars: the tile (plate) stays in the art image, the character moves on top of it, the rim covers its cut edge
            _character = Layer("Character", parent.gameObject.layer, new Vector2(0.5f, 0.1f)); // pivot at the feet
            _rim = Layer("Rim", parent.gameObject.layer, new Vector2(0.5f, 0.5f));
            var fxGo = new GameObject("AvatarFx", typeof(RectTransform)) { layer = parent.gameObject.layer };
            if (!Application.isPlaying) fxGo.hideFlags = HideFlags.DontSave;
            _avatarSpace = (RectTransform)fxGo.transform;
            _avatarSpace.SetParent(_shape, false);
            if (avatarSweep != null) avatarSweep.rectTransform.SetParent(_avatarSpace, false);
            if (_avatarFx != null) { _avatarFx.Dispose(); _avatarFx = null; } // rebuilt on the new layers
        }

        Image Layer(string name, int layer, Vector2 pivot)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = layer };
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            var t = (RectTransform)go.transform;
            t.SetParent(_shape, false);
            t.anchorMin = Vector2.zero; t.anchorMax = Vector2.one; t.pivot = pivot; t.offsetMin = t.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.raycastTarget = false; img.enabled = false;
            return img;
        }

        /// <summary>
        /// Animated widgets show a layered avatar as plate (static tile) + character (the only moving part) + rim (static, over
        /// the character's cut edge); a flat avatar keeps its single image. The shape mask always uses the original sprite.
        /// </summary>
        void ApplyLayers(CosmeticDefinition d)
        {
            bool layered = _shape != null && _character != null && d != null && d.HasLayers;
            if (_character != null) { _character.enabled = layered; _character.sprite = layered ? d.layerCharacter : null; }
            if (_rim != null) { _rim.enabled = layered; _rim.sprite = layered ? d.layerRim : null; }
            if (layered) avatar.sprite = d.layerPlate;
            if (avatarShimmer != null)
            {
                // the additive shimmer copy follows what moves
                var host = layered ? _character.rectTransform : avatar.rectTransform;
                if (avatarShimmer.rectTransform.parent != host) avatarShimmer.rectTransform.SetParent(host, false);
                avatarShimmer.sprite = layered ? d.layerCharacter : avatar.sprite;
            }
            _avatarFx?.SetMotionTarget(layered ? _character.rectTransform : avatar.rectTransform, layered ? 1f : 1.05f);
        }

        void OnEnable()
        {
            if (followEquipped)
            {
                if (catalog != null) ProfileService.Configure(catalog);
                ProfileService.Changed += ShowEquipped;
                ShowEquipped();
            }
            else if (_avatarDef != null || _frameDef != null) Show(_avatarDef, _frameDef);
        }

        void OnDisable()
        {
            if (followEquipped) ProfileService.Changed -= ShowEquipped;
            _avatarFx?.Stop();
            _frameFx?.Stop();
        }

        void OnDestroy() { _avatarFx?.Dispose(); _frameFx?.Dispose(); }

        void Update()
        {
            if (mode == CosmeticDisplayMode.Static) return;
            float dt = Time.unscaledDeltaTime;
            _avatarFx?.Step(dt);
            _frameFx?.Step(dt);
        }

        public void SetMode(CosmeticDisplayMode m) { if (mode == m) return; mode = m; Show(_avatarDef, _frameDef); }
        public void SetCatalog(CosmeticCatalog c) => catalog = c;

        public void ShowEquipped()
        {
            var c = catalog != null ? catalog : ProfileService.Catalog;
            if (c == null) return;
            var pr = ProfileService.Current;
            Show(c.Find(pr.equippedAvatar) ?? c.DefaultOf(CosmeticType.Avatar), c.Find(pr.equippedFrame) ?? c.DefaultOf(CosmeticType.Frame));
        }

        /// <summary>Lays out and (re)starts the animations. Either part may be null (an avatar card shows no frame).</summary>
        public void Show(CosmeticDefinition avatarDef, CosmeticDefinition frameDef)
        {
            EnsureControllers();
            _avatarDef = avatarDef; _frameDef = frameDef;
            if (frame != null)
            {
                frame.enabled = frameDef != null && frameDef.sprite != null;
                frame.sprite = frameDef != null ? frameDef.sprite : null;
                if (frameShimmer != null) frameShimmer.sprite = frame.sprite;
            }
            // portrait window = the frame's transparent window + bleed (no frame: nearly the whole widget)
            var hole = frameDef != null ? frameDef.contentRect : new Rect(0.02f, 0.02f, 0.96f, 0.96f);
            if (portrait != null)
            {
                float b = frameDef != null ? bleed : 0f;
                portrait.anchorMin = new Vector2(Mathf.Clamp01(hole.xMin - b), Mathf.Clamp01(hole.yMin - b));
                portrait.anchorMax = new Vector2(Mathf.Clamp01(hole.xMax + b), Mathf.Clamp01(hole.yMax + b));
                portrait.offsetMin = portrait.offsetMax = Vector2.zero;
            }
            if (avatar != null)
            {
                avatar.enabled = avatarDef != null && avatarDef.sprite != null;
                avatar.sprite = avatarDef != null ? avatarDef.sprite : null;
                if (avatarShimmer != null) avatarShimmer.sprite = avatar.sprite;
                var art = avatarDef != null && avatarDef.contentRect.width > 0.01f ? avatarDef.contentRect : new Rect(0f, 0f, 1f, 1f);
                var sr = avatar.sprite != null ? avatar.sprite.rect : new Rect(0f, 0f, 1f, 1f);
                float artAspect = art.width * sr.width / Mathf.Max(0.0001f, art.height * sr.height);
                if (artBox != null) artBox.aspectRatio = artAspect;
                LayoutArtBox(hole, frameDef != null, artAspect);
                EnsureBackdrop();
                if (_backdrop != null)
                {
                    // fills the window beside the tile (frame windows are a little wider than the square avatar): the same art,
                    // stretched over the whole window + bleed and dimmed, so no empty strip ever shows at the sides
                    _backdrop.enabled = frameDef != null && avatar.enabled;
                    _backdrop.sprite = avatar.sprite;
                    _backdrop.color = backdropTint;
                    var bt = _backdrop.rectTransform;
                    bt.anchorMin = new Vector2(-art.xMin / art.width, -art.yMin / art.height);
                    bt.anchorMax = new Vector2((1f - art.xMin) / art.width, (1f - art.yMin) / art.height);
                    bt.offsetMin = bt.offsetMax = Vector2.zero;
                }
                // the opaque art rect fills the art box; the transparent margin of the PNG falls outside (clipped)
                var rt = _shape != null ? _shape : avatar.rectTransform;
                if (_shapeImg != null) { _shapeImg.sprite = avatar.sprite; _shapeImg.enabled = avatar.enabled; }
                if (_avatarSpace != null) { _avatarSpace.anchorMin = art.min; _avatarSpace.anchorMax = art.max; _avatarSpace.offsetMin = _avatarSpace.offsetMax = Vector2.zero; }
                rt.anchorMin = new Vector2(-art.xMin / art.width, -art.yMin / art.height);
                rt.anchorMax = new Vector2((1f - art.xMin) / art.width, (1f - art.yMin) / art.height);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                ApplyLayers(avatarDef);
            }
            Restart();
        }

        /// <summary>
        /// Contain-fit: the whole avatar tile (its opaque rect, <paramref name="aspect"/> in pixels) is fitted inside the window,
        /// grown by <see cref="tuck"/> so only the tile's own rim slides under the frame border — the character (hat, ears)
        /// is never cropped. Laid out by hand: the AspectRatioFitter can only fill the whole portrait (window + bleed).
        /// </summary>
        void LayoutArtBox(Rect hole, bool framed, float aspect)
        {
            if (artBox == null || portrait == null) return;
            artBox.enabled = false;
            var box = (RectTransform)artBox.transform;
            var wr = ((RectTransform)transform).rect;
            float W = wr.width > 1f ? wr.width : 1f, H = wr.height > 1f ? wr.height : 1f;
            float pad = framed ? tuck * Mathf.Min(hole.width * W, hole.height * H) : 0f;
            float ew = hole.width * W + 2f * pad, eh = hole.height * H + 2f * pad;
            float cx = hole.center.x * W, cy = hole.center.y * H;
            float tw = ew, th = ew / Mathf.Max(0.01f, aspect);
            if (th > eh) { th = eh; tw = eh * aspect; }
            Vector2 pMin = portrait.anchorMin, pMax = portrait.anchorMax;
            float px = pMin.x * W, py = pMin.y * H, pw = Mathf.Max(1f, (pMax.x - pMin.x) * W), ph = Mathf.Max(1f, (pMax.y - pMin.y) * H);
            box.anchorMin = new Vector2((cx - tw * 0.5f - px) / pw, (cy - th * 0.5f - py) / ph);
            box.anchorMax = new Vector2((cx + tw * 0.5f - px) / pw, (cy + th * 0.5f - py) / ph);
            box.offsetMin = box.offsetMax = Vector2.zero;
        }

        Image _backdrop;

        /// <summary>Runtime / editor-preview only (DontSave): a dimmed, stretched copy of the avatar behind the tile.</summary>
        void EnsureBackdrop()
        {
            if (_backdrop != null || portrait == null || (!Application.isPlaying && !_editorPreview)) return;
            var go = new GameObject("Backdrop", typeof(RectTransform)) { layer = portrait.gameObject.layer };
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            var t = (RectTransform)go.transform;
            t.SetParent(portrait, false);
            t.SetAsFirstSibling();
            _backdrop = go.AddComponent<Image>();
            _backdrop.raycastTarget = false;
        }

        void Restart()
        {
            var fx = (catalog != null ? catalog : ProfileService.Catalog)?.fx;
            var ap = _avatarDef?.animation; var fp = _frameDef?.animation;
            if (!Application.isPlaying && !_editorPreview) { _avatarFx?.Stop(); _frameFx?.Stop(); return; } // builders never spawn fx in the scene
            bool both = ap != null && ap.animated && fp != null && fp.animated;
            // both animate: the heavier one keeps more of its strength, neither drowns the portrait
            float aw = ap?.Weight ?? 0, fw = fp?.Weight ?? 0;
            float aBal = both ? Mathf.Lerp(0.6f, 0.85f, aw / Mathf.Max(1f, aw + fw)) : 1f;
            float fBal = both ? Mathf.Lerp(0.6f, 0.85f, fw / Mathf.Max(1f, aw + fw)) : 1f;
            if (_avatarFx != null) { if (ap != null && isActiveAndEnabled) _avatarFx.Play(ap, fx, mode, aBal); else _avatarFx.Stop(); }
            if (_frameFx != null) { if (fp != null && isActiveAndEnabled) _frameFx.Play(fp, fx, mode, fBal); else _frameFx.Stop(); }
        }

        /// <summary>Equip / purchase reveal of one part (Legendary / Mythic get their premium version from the data).</summary>
        public void PlayReveal(CosmeticType t, bool premium = false)
        {
            var d = t == CosmeticType.Avatar ? _avatarDef : _frameDef;
            var c = t == CosmeticType.Avatar ? _avatarFx : _frameFx;
            if (d == null || c == null || mode == CosmeticDisplayMode.Static) return;
            var style = d.animation != null && d.animation.reveal != CosmeticReveal.None ? d.animation.reveal : CosmeticReveal.Sparkle;
            if (premium && style < CosmeticReveal.Burst) style = CosmeticReveal.Burst; // a purchase always gets the premium reveal
            var a = d.animation != null && d.animation.animated ? d.animation.primary : new Color(1f, 0.85f, 0.45f);
            var b = d.animation != null && d.animation.animated ? d.animation.secondary : Color.white;
            c.PlayReveal(style, a, b);
        }

        /// <summary>Editor previews / tests: advance the animation without Play mode.</summary>
        public void Step(float dt) { _avatarFx?.Step(dt); _frameFx?.Step(dt); }
    }
}

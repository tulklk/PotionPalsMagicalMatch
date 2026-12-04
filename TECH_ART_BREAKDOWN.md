# Tech Art Breakdown – Potion Pals: Magical Match

This document covers what was **built in-house** (shaders, VFX design, motion, tools) and what comes from third-party packs, with the reasoning behind each choice.
Rebuild everything with **Tools → Potion Pals → Rebuild Game Scene + Polish (full)**. Visual checkpoints: **Tools → Potion Pals → QA → Capture Phase 3 Checkpoints**, which writes `Docs/Screenshots/Phase3_*.png`.

## 1. Rendering setup

| Layer (back → front) | What | Why |
|---|---|---|
| `Home_Background` canvas, UI −10 | Generated gradient, glows, shelves | Lets particles sit *between* background and UI |
| `VFX_AmbientMagicDust` particles, UI −5 | Slow motes | Depth behind the board, never on top of tiles |
| Main canvas, UI 0 | Board, HUD, cauldron, mascot | Screen Space–Camera, so post-processing applies |
| Trail particles, UIEffects 0 | Tile trail, sparkles | Behind the flying tile |
| `TrayTiles` canvas, UIEffects 10 | Flying and tray tiles | Tiles render above their own trail |
| Burst particles, UIEffects 20–43 | Select, landing, match, energy, victory | Above the tiles |
| `PopupLayer` canvas, Overlay 0 | Settings, Result | Gameplay VFX never cover popups |
| `TransitionLayer` canvas, Overlay 50 | Magic wipe | Covers everything during screen changes |

Particles live under a `VFXLayer` RectTransform inside the canvas with **scalingMode = Hierarchy**, so every size, speed and shape radius is authored in **canvas pixels** and works at any aspect ratio. World positions come straight from UI elements (`transform.position`), with no screen ↔ world conversion.

**Bloom (VP_PotionPals_Global):** threshold **1.3**, intensity **0.7**, scatter 0.68, warm tint. Color grading is LDR (no tonemapping), so anything above 1 clips. With URP's soft knee, LDR UI (≤ 1.0: white text, cream panels, tile icons) stays below the bloom range. Only content pushed into HDR glows: particle materials (`_Intensity` 1.3–2.4), additive UI glows (2.2) and the dissolve edge (1.4). The screenshots confirm the HUD and text stay sharp during gameplay.

## 2. Custom shaders (hand-written HLSL; Canvas target, so uGUI stencil and RectMask2D are kept)

### `PotionPals/UI/TileDissolve` (`MAT_UI_TileDissolve`)
- Noise-based dissolve with an HDR edge on uGUI images (tile Base, Icon, Shadow).
- **No material instances:** per-tile parameters travel in **vertex streams**, written by `UIDissolveEffect : BaseMeshEffect`:
  - `UV1 = (amount, edgeWidth, edgeIntensity)`
  - `UV2 = edge RGB` (float, so HDR survives)
  - `UV3 = normalized local position`, which gives a stable noise space per tile
- All 24 tiles share **one material**, so batching is kept and nothing leaks. A PlayMode test checks the material count stays stable across Replays.
- The Canvas enables `AdditionalShaderChannels` TexCoord1–3. Without them the shader degrades to UI/Default.
- **Edge formula:**
  - `cut = noise − amount·(1+w) + w`
  - Edge band where `0 < cut < w`
  - Alpha `saturate(cut·22 + 1)`, for a soft burnt rim
- **Parameters:**

| Parameter | Value | Range |
|---|---|---|
| Amount | 0 → 1 (DOTween, 0.3 s, InQuad) | 0–1 |
| Edge Width | 0.2 | 0.01–0.5 |
| Edge Intensity | 1.4 | 0–6 |
| Edge Color | `TileDefinition.themeColor` | |
| Noise Scale | 0.8 | |
| Noise | `T_Noise_FBM`, 256², R8, Repeat | |

- **Tuning history (from the visual QA):**
  - An HDR ×2.2 color at intensity 2.6 clipped to **white**, and high-frequency noise looked like pixel speckles.
  - Changed to theme color × 1.4, a wider edge and lower frequency: the edge keeps the ingredient's hue and only the rim blooms.

### `PotionPals/UI/AdditiveGlow` (`MAT_UI_AdditiveGlow`, `…_HDR`)
- Additive (`Blend One One`), with vertex alpha as brightness and `_Intensity` (1 or 2.2) to push into HDR.
- Applied automatically to the 44 glow and star images: lights now read as **light**, not paint.
- Also used for the cauldron glow, the tray warning and the result rays.

### `PotionPals/UI/MagicTransition` (`MAT_UI_MagicTransition`)
- A full-screen iris closes from the edges, its frontier distorted by noise (`_NoiseAmount` 0.28).
- The frontier burns with an HDR gold edge (`_EdgeColor` (2.2, 1.5, 0.6), `_EdgeWidth` 0.08).
- The covered area is a violet gradient with scrolling sparkle noise.
- `ScreenTransition` owns a **single runtime material instance**, created in Awake and destroyed in OnDestroy, and blocks input while visible. `_Progress` is driven by DOTween: cover 0.38 s (InQuad), reveal 0.45 s (OutQuad).

### `PotionPals/VFX/Particle` (12 `MAT_VFX_*`)
- Unlit URP / 2D Renderer particle and trail shader with premultiplied output, so one shader serves both modes: **additive** (`One One`) and **alpha** (`One OneMinusSrcAlpha`). `_Intensity` provides HDR.
- **Tint goes through the vertex color**, so every effect color shares the same material.
- Lesson from QA: vertex colors are clamped to 1, so HDR tints must not be used. `VfxEffect` normalizes any tint above 1 and the materials supply the HDR.

## 3. VFX prefabs (designed in code by `PotionPalsVfxBuilder`, from raw textures and flipbooks)

| Prefab | Composition (parameters in canvas px) | Source textures |
|---|---|---|
| **TileSelect** | Ring 250 px, 0.3 s (scale 0.45→1.05, fade) + 8 star sparks, radial 340 px/s, shrinking | Generated `T_Ring_Soft`; Kenney `star_06` |
| **TileTrail** | World-space soft dust (75/s, 0.38 s) + spinning stars (24/s) + TrailRenderer (0.22 s, tapered, width 52 px), tinted with the tile color | Kenney `circle_05`, `star_06` |
| **TileLanding** | Purple magic ring flipbook (6×6, 0.5 s, 230 px) + tinted halo + 6 sparks | Almios `hit_spark_magic` |
| **TileUnlock** | Sparkle flipbook (0.65 s) + soft lavender pop, on each tile freed from the top layer | Almios `sparkle_loop_magic` |
| **MatchBurst** | **Central flash** (210 px, 0.16 s) · **soft glow** (400 px) · **expanding ring** (ease-out 0.12→1, 470 px) · HitSpark flipbook (randomly rotated) · **16 color-matched sparks** (720 px/s, drag 0.12, spin) · **28 magic-dust** particles (noise) | Ring, `circle_05`, `star_06`, VFX Basics `HitSpark_White` |
| **EnergyTransfer** | Stable core (40/s overlapping) + energy-ball flipbook + world-space dust and star trail + TrailRenderer. It follows a **cubic Bézier** from the matched tile to the cauldron in 0.55 s | Almios `energy_ball_loop_magic` |
| **CauldronBubbles** | Box emitter at the cauldron mouth, upward velocity, noise wobble, grow-then-pop size curve. Rate 2 → 16/s and color mint → gold follow progress | `circle_05` |
| **CauldronGlow** | UI image with the additive HDR material (behind the sprite) | `circle_05` |
| **AmbientMagicDust** | Prewarmed full-screen box, 7/s, 8 s life, gentle rise and noise, gold/lavender, fade in/out, sorted behind the UI | `circle_05` |
| **VictoryBurst** | Golden star-burst flipbook (640 px) + 3 delayed fireworks flipbooks + ring + glow + 44 confetti stars (drag, falling velocity curve) | Almios `star_burst_gold`, `fireworks_gold` |
| **DefeatSmoke** | 6 cartoon smoke puffs along the tray (staggered start) + ash particles, lavender-grey | Almios `smoke_puff_smoke` |
| **ScreenTransition** | UI prefab running the MagicTransition shader | Generated noise |

**Pooling:** `VfxPool` keeps a per-prefab stack. Instances under the canvas are reused and released by lifetime or `StopAndRelease`. Replay and Home recycle every active effect, and a test checks that the instance count doesn't grow across sessions.

**Generated textures** (procedural, self-made, no third-party): `T_Noise_FBM` (tileable 4-octave value-noise fBm), `T_Ring_Soft`, `T_Rays` (14-ray sunburst for the result).

## 4. Motion design (DOTween Free; timings in `MS_Default`, version 3)

| Moment | Implementation | Timing |
|---|---|---|
| Button press / release | Body squash to 0.92 → OutBack(3) | 0.08 / 0.18 s |
| Popup open / close | Dimmer fade, panel rises 60 px, scale 0.82→1 OutBack(1.7), **content staggered** 0.045 s · close InBack + fade | 0.28 / 0.18 s |
| Screen transition | Magic iris cover → flow swaps screens → reveal | 0.38 + 0.45 s |
| Board spawn | Staggered pop OutBack | 0.38 s, 0.03 s stagger |
| **Tile select** | Lift 18 px + body pop 1.12 OutBack, highlight on | 0.08 s |
| **Flight** | **Cubic Bézier** (`Bezier.AnchoredPath`) with arc 230 px, rising out of the board and dropping into the slot · tilt ±14° · shrink to tray size | 0.32 s, InOutSine |
| **Landing** | Squash (1.2, 0.78) → elastic settle. Runs on its own so input unlocks at touchdown | 0.12 s (+ settle) |
| Tray reorder | Neighbours slide while the tile is still flying | 0.18 s OutCubic |
| **Match** | Anticipation pop 1.16 + lift → outer tiles converge (InBack) → burst → **shader dissolve** → gap closes | 0.08 + 0.1 + 0.3 s ≈ 0.48 s |
| Unlock | Overlay fades + small punch + sparkle | 0.2 s |
| Cauldron gulp | Squash (1.14, 0.88) → elastic + glow flash; glow scale and alpha grow with progress | 0.43 s |
| Result reveal | Icon pop OutBack(2.4) → title punch → message fade → Replay/Home pop (staggered) · victory rays spin · defeat icon droops | 0.18 → 0.65 s |

**Reparenting without a jump:** the tile moves to the `TrayTiles` canvas with `SetParent(layer, worldPositionStays: true)`, both using center anchors. Slot targets are computed **from slot world positions** (`InverseTransformPoint`), so they stay correct at 9:16 and 9:20. A test asserts the landing position is accurate to under 0.5 px with zero rotation.

**Cleanup:** every tween uses `SetLink`. Each session callback checks the flow's **session token**, and Replay or Home kills move sequences, the victory sequence and all pooled effects.

## 5. Cauldron, mascot and warnings (`GameFeedbackController`, event-driven only)

- **Per match:** burst → energy orb flies to the cauldron → on arrival, cauldron gulp, progress-driven glow and bubbles, and a plop sound. The mascot hops happily unless the tray is in danger.
- **Tray at 5 tiles:** soft amber breathing glow. **At 6+:** red fast pulse, a tray nudge, a warning chime, and the mascot becomes *Worried* (lean, cool tint, shiver).
- **8/8:** cauldron *Charge* (anticipation squash + shake + glow) → golden **VictoryBurst** + brew-complete sound + jingle → the mascot *Celebrates* (3 hops + spin) → result panel reveal.
- **Defeat:** red warning → soft smoke along the tray → the mascot looks *Sad* (droop, desaturated) → falling jingle → *Try Again* panel.
- **Mascot assets:** the packs contain **no expression sprites**. All moods are pose animations on the single mandrake sprite, and true expressions are listed as missing art.

## 6. Audio design

- **AudioMixer `AM_PotionPals`:** Master (80%) → **Music** (exposed `MusicVolume`) → BGM (30%) | **SFX** (exposed `SFXVolume`) → UI 45%, Gameplay 70%, Magic 60%, Ambient 15%, Result 80%. The Settings toggles mute the whole Music or SFX group, verified by a test that reads the mixer.
- **AudioManager:** 10-voice SFX pool (per-shot **pitch jitter**: select ±8%, match ±5%, landing ±6%), per-cue cooldown against stacking, BGM **crossfade** Home ↔ Gameplay (0.8 s). BGM never restarts when a popup opens (tested), and music ducks for result stingers.
- **Clip selection by measurement** (`PotionPalsAudioAnalysis`: duration, peak/RMS dBFS, attack, tail, zero-crossing brightness, brightness trend), not by file name:

| Cue | Clip | Measured reason |
|---|---|---|
| Click | softpop `tap_02` | 0.25 s, 1 ms attack, 85 ms tail; Witchy cork was 0.78 s, too long for frequent taps |
| Popup / close | softpop `panel_02` / `panel_01` | 0.36 / 0.5 s; spellbook was 1.9 s · `panel_01` has a falling contour (−0.30) |
| Select | softpop `pop_02` | Instant attack, bright (872 Hz) |
| Landing | softpop `drop_01` | Low thud (196 Hz ZCR) |
| Match | softpop `star_02` + chisper `twinkle-star-sparkle` (+60 ms) | Chime + very bright sparkle (5.3 kHz) at −29 dB RMS, so the layer doesn't mask |
| Energy | witchcraft `magic_sparkle_trail` | **Rising** contour (+0.26) |
| Cauldron | witchcraft `potion_ingredient_drop` | |
| Victory | witchcraft `potion_brew_complete` + Pizzicato **02** | 802 ms swell matches the charge · the only clearly **rising** jingle (+0.51) |
| Defeat | witchcraft `vanish_in_smoke` + Pizzicato **01** | Falling contour (−0.44) |
| BGM | Puzzle Loops `02_quiet_library` (Home), `04_night_lab` (Gameplay); cauldron bubble loop as ambient | Fantasy Song Pack is **not used** (no licence file) |

## 7. Tools written for this project

| Tool | Purpose |
|---|---|
| `PotionPalsVfxBuilder` | Textures, materials and 12 VFX prefabs (idempotent; Rebuild overwrites) |
| `PotionPalsPolishBuilder` | Canvas layering, views, glows, audio, feedback wiring, Bloom tune |
| `PotionPalsAudioAnalysis` | Clip metrics used for selection |
| `PotionPalsAudioSetup` | Mixer authoring (internal editor API via reflection, every step checked) and cue wiring |
| `PotionPalsVisualQA` | Stages states in Edit Mode, freezes VFX with `ParticleSystem.Simulate`, captures with post-processing |

## 8. Known limits

- No expression sprites for the mascot, a flat 128 px cauldron with no liquid layer, and a typographic logo. These are covered with motion, glow and particles, but dedicated art would raise quality.
- Particle overdraw and GPU time are not profiled on a device yet. Effects are short and small, with at most about 45 particles per burst and 90 for ambient dust.
- The screenshots are Edit Mode stagings (simulated particles). The motion itself is verified by PlayMode tests and needs a human look in Play Mode.

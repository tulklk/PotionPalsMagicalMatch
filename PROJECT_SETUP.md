# Potion Pals – Project Setup

This document records the technical baseline. Re-apply it with **Tools → Potion Pals → Apply Project Setup** and check it with **Tools → Potion Pals → Validate Project**.
The source of truth is `Assets/_PotionPals/Scripts/Editor/PotionPalsProjectSetup.cs` (targets in `PotionPalsPaths.cs`).

## Player Settings (Android)

| Setting | Value |
|---|---|
| Product / Version / Code | Potion Pals - Magical Match / 0.1.0 / 1 |
| Package name | com.potionpals.magicalmatch |
| Company name | DefaultCompany (left unchanged; set it to your studio name before release) |
| Orientation | Portrait, Fullscreen Window, Hide Navigation Bar |
| Render Outside Safe Area | On (interactive UI goes under `UIRoot/SafeArea`) |
| Optimized Frame Pacing | On · Resolution Scaling: Disabled |
| Color space | Linear |
| Scripting | IL2CPP, .NET Standard 2.1, ARM64 only |
| API levels | Min 26, Target Automatic |
| GC / Stripping | Incremental GC · Managed stripping Minimal · Strip Engine Code |
| Permissions | Internet Auto · Write Internal |
| Input | Input System Package (New) only |
| Graphics APIs | Auto (Vulkan, OpenGLES3); left unchanged until device testing |
| Texture compression | ASTC (default). Devices without ASTC (very old Mali-400 and Adreno 3xx) are below the min API 26 hardware tier in practice |

## Rendering

- **Graphics → Default Render Pipeline** = `Assets/Settings/UniversalRP.asset`. All quality levels use the same asset, so switching levels can never fall back to Built-in.
- **Quality**: Android default = **Medium**. VSync off, frame rate set by `GameBootstrap` (60). Mipmap limit Full Res, Anisotropic Per Texture, Particle Raycast Budget 64, Async Upload 2 ms / 16 MB / persistent.
- **UniversalRP**: Renderer2D default · HDR on (needed for bloom on HDR colours) · Render Scale 1 · MSAA off · SRP Batcher on · GPU Resident Drawer off · Depth/Opaque textures off · Terrain holes, LOD cross-fade, shadows off · Color grading **LDR**, LUT 32 · lens flares, alpha output and Adaptive Performance off · Render Graph on (no compatibility mode).
- **Renderer2D** (unchanged): Transparency sort Default (Orthographic → sort by Z), 4 template Light Blend Styles (Multiply is the default for Sprite-Lit), HDR emulation scale 1, Light RT scale 0.5, Depth/Stencil on (needed for Sprite Masks), no renderer features, Camera Sorting Layer Texture off. Turn that texture on only when a distortion or refraction shader needs it.
- **Volume** `Assets/_PotionPals/Settings/Volumes/VP_PotionPals_Global.asset`: Bloom (threshold 1, intensity 0.35, scatter 0.6, HQ off), neutral Color Adjustments, Vignette added but **disabled**. No motion blur, DoF, grain, distortion or chromatic aberration.
  Threshold 1 means only HDR colours (>1) bloom. Use HDR colour on VFX and magic materials, and keep UI and tiles at ≤1.

## Sorting layers (back → front)

`Default · Background · Environment · Board · Tiles · Characters · VFX · UI · UIEffects · Overlay`

- Default stays at the bottom, so an unassigned sprite hides behind the background and the mistake is easy to spot.
- Inside **Tiles**, use *Order in Layer* for the two tile layers (e.g. layer 0 → 0–99, layer 1 → 100–199).
- uGUI ordering uses Canvas sorting layer/order **and** hierarchy (sibling index). Sorting layers only order whole Canvases against sprites and particles.
- The Global Light 2D targets **all** sorting layers. It is white with intensity 1, so it adds no colour shift, and Sprite-Lit objects never render black on an unlit layer.

## SCN_Main

```
Main Camera      Orthographic, size 5, (0,0,-10), clip 0.1–100, bg #30204D, HDR/MSAA from pipeline, Post Processing on, AudioListener
Global Light 2D  Global, white, 1, blend style 0
Global Volume    VP_PotionPals_Global
Systems          GameBootstrap (targetFrameRate 60, DOTween init: safe mode, no recycling, capacity 200/50)
Environment
GameplayRoot
UIRoot           Canvas Screen Space-Camera (sorting layer UI, plane distance 5), CanvasScaler 1080×1920 match width (0) PPU 100 — changed in Phase 1 so 9:19.5–9:20 never crops horizontally, GraphicRaycaster
  SafeArea       SafeAreaFitter: put HUD and buttons here; full-bleed backgrounds go outside it
VFXRoot
AudioRoot
EventSystem      InputSystemUIInputModule only
```

`Assets/Scenes/SampleScene.unity` is kept untouched as a backup. It stays in the scene list but is disabled.

Uncovered UI on a Screen Space–Camera canvas is affected by post-processing (bloom). uGUI `Image` does **not** receive 2D lights. If some UI must stay pixel-sharp and unaffected, add a separate Screen Space–Overlay canvas later.

## DOTween

- Modules (Audio, Physics, Physics2D, Sprite, UI) compile into the `DOTween.Modules` asmdef (`Assets/Plugins/Demigiant/DOTween/Modules/DOTween.Modules.asmdef`, equivalent to DOTween's *Create ASMDEF* button). The plugin files were not moved.
- Safe Mode on. Use only free-version APIs (no `DOTweenAnimation`/`DOTweenPath` components, no TMP text tweens).
- **Cleanup rule:** every tween on a scene object uses `.SetLink(gameObject)` (or `LinkBehaviour.KillOnDisable` for pooled objects), or is killed in `OnDisable`/`OnDestroy` with `transform.DOKill()`. PlayMode tests verify both behaviours.

## Assemblies

| asmdef | Purpose |
|---|---|
| `PotionPals.Runtime` | `Assets/_PotionPals/Scripts/**` (except Editor) |
| `PotionPals.Editor` | Setup, validation and test-runner tools |
| `PotionPals.Tests.EditMode` | Settings and SCN_Main validation (76 tests) |
| `PotionPals.Tests.PlayMode` | DOTween smoke tests, bootstrap, safe area (8 tests) |

## Sprite import rules (apply when importing art)

| Group | Settings |
|---|---|
| Tile icons & UI | Sprite (2D and UI) · Single · Alpha Is Transparency · Bilinear · Clamp · **No mipmaps** · Read/Write off · Full Rect for UI/9-slice · Max Size = nearest power of two ≥ source · ASTC 6×6 (tiles/icons), 4×4 for UI with sharp edges or text |
| Backgrounds | Keep source aspect ratio, 2048 max for full-screen portrait, ASTC 6×6 (8×8 only if the softness is acceptable), no mipmaps, no batch down-resizing |
| VFX particle textures | Default texture type (or Sprite for sheet animation) · keep alpha · Clamp · mipmaps **on** for particles that scale down · ASTC 6×6 / 8×8 for soft gradients, 4×4 for crisp shapes |
| Flipbooks | Grid-aligned, ≥ 2 px padding per cell, Clamp, check for bleeding at the lowest mip |

Sprite atlases (`Assets/_PotionPals/Art/SpriteAtlases`): **SA_Tiles, SA_UI, SA_Characters, SA_Props**. Create one only once its real assets exist. Padding 4, tight packing off for UI, rotation off.
Third-party import settings are left untouched until each asset is actually used.

## Performance guidelines

- One owner of the target frame rate (`GameBootstrap`). Never call `Screen.SetResolution` on Android.
- No per-frame logging or allocation in gameplay; cache `WaitForSeconds`, avoid LINQ in hot paths.
- Pool tiles, VFX and floating text when gameplay is built. Keep particle counts low and textures small to limit overdraw.
- Use as few 2D lights as possible (global + a few point lights for cauldron or lanterns) and shared materials (no `.material` instances per tile).
- Do not claim 60 FPS before Profiler captures on a real device.

## Packages: removal candidates (not removed)

| Package | Depended on by | Note |
|---|---|---|
| com.unity.ai.assistant 2.23.0-pre.1 | — | **Hosts the Unity MCP bridge used for this setup.** Remove only if that tooling is no longer needed. Pre-release package |
| com.unity.ai.inference (Sentis) 2.6.1 | — | Not used. Pulls in Burst, App UI and Collections. Adds `SENTIS_ANALYTICS_ENABLED` define |
| com.unity.multiplayer.center 1.0.1 | — | Not used |
| com.unity.visualscripting 1.9.12 | — | Not used |
| com.unity.collab-proxy 2.12.4 | — | Unity Version Control, not needed with Git |
| com.unity.2d.tilemap.extras 6.0.2 | — | Not used |
| com.unity.2d.spriteshape 13.0.0 | — | Not used |
| com.unity.2d.aseprite 3.0.2 | — | Remove only if no `.ase` files will be imported |
| com.unity.2d.tilemap 1.0.0 | psdimporter, aseprite, tilemap.extras | **Keep** (required by PSD Importer) |

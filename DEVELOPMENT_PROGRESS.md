# Development Progress

Short checkpoints so work can resume after a context reset. Rules are in `DEVELOPMENT_RULES.md`.

## Phase 0 – Technical setup ✅ (2026-12-04)
- Player/Graphics/Quality/URP/Renderer2D configured, with SCN_Main, Volume, sorting layers and folders.
- Tools: `PotionPalsProjectSetup` (idempotent), `PotionPalsProjectValidator`, `PotionPalsTestRunner` (results in `Logs/`).
- Open item: Android default quality once flipped to Very Low with no known cause. The validator catches it, so run *Validate Project* after reopening.

## Phase 1 – Asset management & UI foundation ✅ (2026-12-04)
- Asset audit: 18 packs, licences read → `ASSET_INVENTORY.md`, `ASSET_CREDITS.md`.
- Art direction: Hearthbrew painted wood/parchment UI on a deep-violet magic workshop, Fraunces/Andika type, gold logo.
- 8 tiles chosen (`Data/Tiles/TD_01..08`). Mascot: mandrake. Props: cauldron + 6 shelf potions.
- `PotionPalsArtPipeline` (Tools → Potion Pals → Art): import rules for the selected assets only (atlas sources uncompressed), manifest 9-slice, generated background, TMP fonts + 3 material presets, `UITheme`, 4 atlases V2 (SA_Tiles/SA_UI ASTC 4×4, SA_Characters/SA_Props ASTC 6×6).
- `PotionPalsUIBuilder` (Tools → Potion Pals → UI): 8 prefabs (`Prefabs/UI`: Button Primary/Secondary/Icon, Popup_Base, Toggle, ProgressBar; `Prefabs/Gameplay`: Tile, TraySlot) + Home Screen + Settings popup in SCN_Main + `Capture()` checkpoint helper.
- Runtime: `UIButtonFeedback`, `UIPopup`, `UIProgressBar`, `UIIdleMotion`, `HomeScreenController` (entrance sequence, PLAY breathing, `PlayRequested` event), `TileView`, `TraySlotView`, `TileDefinition`, `UITheme`.
- Canvas match changed 0.5 → 0 (match width) so 9:20 never crops horizontally. Logo, title, stage and shelves use fractional anchors.
- Screenshots: `Docs/Screenshots/Phase1_*.png` (1080×1920, 1080×2400, popup, UI kit).
- Tests: EditMode 93/93, PlayMode 12/12, Console 0 errors / 0 warnings (incl. after a clean Android atlas repack).

## Phase 2 – Core gameplay ✅ (2026-12-04)
- Rules (engine-free, `Scripts/Gameplay`): `LevelLayout` (logical-bounds overlap), `GameSession` (select → group → match → win/lose), `LevelSolver` (bitmask DFS + casual/random playouts), `LevelDefinition`, `TileDefinition` (+themeColor, HDR vfxColor).
- Presentation: `BoardController`, `TrayController`, `TileView` (Base/Icon/Shadow/BlockedOverlay/Highlight/FXAnchor). Flow: `GameFlowController` (states, input lock, session token, Phase 3 events), `ResultController`, `SettingsController`, `GameSettings` (PlayerPrefs), `AudioManager`, `MotionSettings`.
- Level 1: seed 4, casual win 43%. Sequences in `QA_REPORT.md`. Design in `GAME_DESIGN.md`.
- Tools: `PotionPalsLevelTool` (Tools → Potion Pals → Level), `PotionPalsGameplayBuilder` (**Tools → Potion Pals → Rebuild Game Scene** = prefabs + Home + Gameplay).
- Tests: EditMode 107/107, PlayMode 21/21, Console clean. Screenshots: `Docs/Screenshots/Phase2_*.png`.
- Notes: renamed the enum to `SessionStatus` (it collided with `UnityEditor.SessionState`). The Settings Vibration toggle was removed (spec: Music + Sound).

## Phase 3 – Technical art & polish ✅ (2026-12-04)
- Shaders: `UI_TileDissolve` (vertex-stream params via `UIDissolveEffect`, one shared material), `UI_AdditiveGlow`, `UI_MagicTransition`, `VFX_Particle`. Details in `TECH_ART_BREAKDOWN.md`.
- 12 VFX prefabs (`Prefabs/VFX`), `VfxPool`, `GameFeedbackController` (event-driven), `CauldronView`, `MascotView`, `TrayWarningView`, `ScreenTransition`. Bézier tile flight and match dissolve live in `TrayController`.
- Canvas layering: background −10, dust −5, UI 0, trails UIEffects 0, TrayTiles 10, bursts 20+, popups Overlay, transition Overlay 50. Bloom threshold 1.3, intensity 0.7.
- Audio: `AM_PotionPals.mixer` (Music/SFX groups, exposed toggles), 18 cues chosen by `PotionPalsAudioAnalysis`, voice pool + pitch jitter, BGM crossfade.
- Tools: **Tools → Potion Pals → Rebuild Game Scene + Polish (full)**, VFX builder, Audio setup, **QA → Capture Phase 3 Checkpoints**.
- Tests: EditMode 107/107, PlayMode 30/30 (9 new: material/VFX leaks, flight accuracy, cauldron/mascot/warning, music, mixer, transition). Console clean.
- Changes to earlier phases: glows removed from SA_Props (now shared with particle materials → standalone compressed); Phase 1 atlas test expects 7. Validator root-canvas detection fixed for nested canvases. MotionSettings v3 timings.

## Production Art Replacement ✅ (2026-12-05)
- New official art `ThirdParty/PotionPals_Production_Assets` (52 PNG): audited with contact sheets and alpha bounds; Character_Props `1–8` renamed with GUIDs kept.
- Tool `PotionPalsProductionArt` (**Tools → Potion Pals → Art → Apply Production Art**): renames, import rules per category (atlased uncompressed; cats/logo/BG/VFX ASTC 4×4–6×6), 9-slice borders, TileDefinitions remapped in place, the 4 atlases set to production art only, button text material. Idempotent (a second run changes nothing).
- Builders updated (`PotionPalsUIBuilder`, `GameplayBuilder`, `PolishBuilder`, `VfxBuilder`, `VisualQA`), so a rebuild never restores old sprites. Mapping: `PA` class in `PotionPalsArtSelection.cs`.
- Home: HomeBG cover, Game_Logo, Wizard Cat behind a layered cauldron (Glow/Base/Liquid), gold PLAY, 2 props. Gameplay: PlayBG, purple LEVEL plate, mint progress, cat + cauldron, PF_Tile on production art, Tray_Frame with 7 slots. Result: WinBG/DefeatBG, Excited/Sad cat, icon buttons, confetti. Settings: Popup_Panel + header ribbon, Toggle_On/Off with icons.
- `MascotView` swaps expression sprites (+ Excited near completion), `TileView` blocked = Tile_Base_Blocked + dimmed icon, `ResultController` swaps backgrounds and plays confetti.
- Tests: EditMode 113/113 (6 new ProductionArtTests), PlayMode 30/30, Console clean. Screenshots: `Docs/Screenshots/PA_Home_*`, `Phase3_*` (re-captured on the new art).

### Next (not started)
- Device profiling (FPS, overdraw, GC per tap), mascot expression art, HD cauldron / illustrated logo, licence proof for 3 packs.

# Asset Credits & Licences

Every third-party or generated asset must be listed here **before** it is committed.
Do not assume a free asset is CC0: record the exact licence and link to it.
Do not commit assets whose licence forbids redistribution in a public repository.

## Code / tools

| Asset | Author | Version | Licence | Source | Notes |
|---|---|---|---|---|---|
| DOTween (free) | Daniele Giardini – Demigiant | 1.3.045 | DOTween licence (free version; redistribution allowed in projects) — verify at source | https://dotween.demigiant.com/license.php | `Assets/Plugins/Demigiant` |
| TextMesh Pro Essential Resources | Unity Technologies | uGUI 2.0.0 | Unity Companion License | Unity package `com.unity.ugui` | `Assets/TextMesh Pro` (includes LiberationSans font, SIL OFL 1.1) |
| Unity packages (URP, Input System, 2D, …) | Unity Technologies | see `Packages/manifest.json` | Unity Companion License | Unity Package Manager | Not stored in repo |

## Art / Audio / VFX

| Asset | Type | Author | Licence | Source URL | Modified? | Location |
|---|---|---|---|---|---|---|
| Cozy Apothecary UI Kit – Hearthbrew (Lite) | UI sprites, icons, cauldron | Brunka Games | Hearthbrew licence: commercial use, **no redistribution as assets** | _(add store URL)_ | No (9-slice from the kit's manifest) | `ThirdParty/cozy-apothecary-ui-kit-hearthbrew-lite-assets` |
| Fraunces | Font | The Fraunces Project Authors (Undercase Type) | SIL OFL 1.1 | https://github.com/undercasetype/Fraunces | TMP SDF asset generated | `…/fonts`, `_PotionPals/Art/Fonts` |
| Andika | Font | SIL International | SIL OFL 1.1 | https://software.sil.org/andika/ | TMP SDF asset generated | `…/fonts`, `_PotionPals/Art/Fonts` |
| 32 Free Fantasy Alchemy Icons | Tile icons, mascot | AssetSmithy | Commercial game use allowed, **no redistribution of raw files** | [AssetSmithy download page](https://assetsmithy.itch.io/32-free-fantasy-alchemy-icons-rpg-potion-ingredient-inventory-sampler) | No | `ThirdParty/32_free_fantasy_alchemy_icons` |
| CE Freebie Potion Pack 01 | Shelf props | _(unknown – verify)_ | ⚠ **No licence file in the pack: verify before submission** | _(add store URL)_ | No (tinted in UI) | `ThirdParty/ce_freebie_potion_pack_01` |
| Particle Pack | Sparkles, glows, bubbles | Kenney | CC0 1.0 | https://kenney.nl | No (tinted in UI) | `ThirdParty/kenney_particle-pack` |
| Light Masks | Ground shadow | Kenney | CC0 1.0 | https://kenney.nl | No | `ThirdParty/kenney_light-masks-1.0` |

| Puzzle Loops Vol.1 – `04_night_lab_loop` | BGM | (pack author, see LICENSE) | CC0 1.0 | _(add store URL)_ | No | `ThirdParty/puzzle-loops-vol1` |
| Witchy UI Sounds – click_02, collect_01, error_01, success_01, cancel_01, menu_01 | SFX | walrussoundqueen | Royalty-free, **no redistribution as standalone files** | _(add store URL)_ | No | `ThirdParty/Witchy_UI_Sounds` |
| Chisper Magic SFX – `sparkle-burst` | SFX | Qvantor (Chisper) | CC0 1.0 | chisper.qvantor.org | No | `ThirdParty/chisper-magic-sound-effects` |

| Almios VFX / Reward Flipbooks Lite – hit_spark_magic, sparkle_loop_magic, energy_ball_loop_magic, smoke_puff_smoke, star_burst_gold, fireworks_gold | Particle flipbooks | Dimension Almios | Free for own projects, **no redistribution** | _(add store URL)_ | Used as particle textures (recoloured / composed) | `ThirdParty/almios-*` |
| VFX 2D Effects Basics – HitSpark_White | Particle flipbook | (pack author) | Commercial use, **no redistribution** | _(add store URL)_ | Tinted per tile | `ThirdParty/VFX_2D_Effects_Basics_v1.1` |
| Softpop UI Sounds – tap_02, toggle_01, panel_01/02, pop_02, drop_01, error_01, star_02, whoosh_01 | SFX | Khurdbeen | CC0 1.0 | _(add store URL)_ | No | `ThirdParty/softpop-ui-sounds-free-1.0.0` |
| Witchcraft & Potions SFX – magic_sparkle_trail, potion_ingredient_drop, potion_brew_complete, vanish_in_smoke, cauldron_bubble_loop | SFX | walrussoundqueen | Royalty-free, **no redistribution as standalone files** | _(add store URL)_ | No | `ThirdParty/Witchcraft_and_Potions_SFX` |
| Kenney Music Jingles – PIZZI01, PIZZI02 | Jingles | Kenney | CC0 1.0 | https://kenney.nl | No | `ThirdParty/kenney_music-jingles` |
| Puzzle Loops – `02_quiet_library_loop` | Home BGM | (pack author) | CC0 1.0 | _(add store URL)_ | No | `ThirdParty/puzzle-loops-vol1` |

Self-made Phase 3: shaders `UI_TileDissolve`, `UI_AdditiveGlow`, `UI_MagicTransition`, `VFX_Particle`; procedural textures `T_Noise_FBM`, `T_Ring_Soft`, `T_Rays`; all VFX prefab designs; AudioMixer.

Imported but **not used yet** (licences checked, details in `ASSET_INVENTORY.md`): Magic VFX Pack (Dolkyns, **no redistribution**); Kenney UI Pack, Fantasy UI Borders, Interface Sounds (CC0); Fantasy Song Pack Vol.1 (**no licence file**).

> ⚠ Several packs forbid redistributing their source files. Keep the repository **private**, or exclude `Assets/ThirdParty/<pack>` from Git and document where to download it, before any public push.

## Self-made and AI-generated content

| Asset | Created with | Author | Notes |
|---|---|---|---|
| `BG_Workshop_Gradient.png` | Generated procedurally by `PotionPalsArtPipeline.GenerateBackground()` (gradient, glow, vignette, dither) | Project | Not AI-generated |
| Logo "Potion Pals" | TextMeshPro typography (Fraunces + material preset) | Project | Placeholder for an illustrated logo |
| Home screen layout, UI prefabs | Built by `PotionPalsUIBuilder` from the assets above | Project | |
| Contact sheets / screenshots | Generated by tooling | Project | `Docs/Screenshots` |

## Potion Pals Production Assets (official art, 2026-12-05)

| Asset | Type | Author / origin | Licence | Notes |
|---|---|---|---|---|
| `ThirdParty/PotionPals_Production_Assets` (52 PNG) | Backgrounds, characters, tiles, UI, VFX textures | Created for Potion Pals **with AI assistance** (AI concept sheets, curated crops, estimated alpha, upscaling) plus procedural textures, as stated in the pack README | Project art. **Not CC0, not fully hand-drawn by the developer**. Check the submission's rules on AI-generated content | Backgrounds are upscaled from low-resolution concepts. Character, icon and panel edges come from estimated alpha |
| `ThirdParty/PotionPals_Additional_Assets` (24 PNG) | Additional backgrounds and UI sprites | Created for Potion Pals from an AI-generated atlas, as stated in the pack README | Project art | Sprites were extracted and resized |

The Hearthbrew UI, alchemy icons, CE potion pack and the Kenney/particle sprites used for UI are **no longer referenced** by the game (kept in the project, not packed). Still in use: audio (see above), Almios / VFX Basics flipbooks (supplementary VFX), Fraunces / Andika fonts.

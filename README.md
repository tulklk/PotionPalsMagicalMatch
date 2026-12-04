# Potion Pals – Magical Match

A 2D triple-tile-match puzzle for Android (portrait), set in a cozy magical alchemy workshop.
Built as a Technical Artist intern test project, with a focus on visuals, UI motion, VFX, shaders and game feel.

| | |
|---|---|
| Unity | **6000.3.21f1** (Unity 6.3 LTS) — open with exactly this version |
| Render pipeline | URP 17.3.0, 2D Renderer |
| Platform | Android, Portrait, 1080 × 1920 design resolution |
| Package name | `com.potionpals.magicalmatch` |
| Version | 0.1.0 |
| Animation | DOTween (free) 1.3.045 |
| UI | uGUI + TextMeshPro, New Input System |

## Opening the project

1. Install **Unity 6000.3.21f1** with **Android Build Support** (OpenJDK, Android SDK & NDK) through Unity Hub.
2. Unity Hub → **Add → Add project from disk** → select this folder.
3. The first import rebuilds `Library/`, which takes a few minutes.
4. Open `Assets/_PotionPals/Scenes/SCN_Main.unity`.
5. Game view: select **Potion Pals Portrait (1080×1920)**. If the preset is missing, add it as a Fixed Resolution entry, because Game View presets are stored per machine, not in the project.

### Restoring optional audio and VFX

The public repository omits third-party asset source files with redistribution restrictions or unverified licences. The main scene and VFX materials reference clips and textures from the following packs. Download them from their creators and extract them into the matching folders under `Assets/ThirdParty/`.

| Pack | Folder under `Assets/ThirdParty/` |
|---|---|
| [Witchy UI Sounds](https://walrussoundqueen.itch.io/witchy-ui-sounds) | `Witchy_UI_Sounds/` |
| [Witchcraft & Potions SFX](https://walrussoundqueen.itch.io/witchcraft-potions-sfx) | `Witchcraft_and_Potions_SFX/` |
| [Almios VFX Flipbooks Lite](https://dimensionalmios.itch.io/almios-free-vfx-flipbooks-lite) | `almios-free-vfx-flipbooks-lite-flipbooks/` |
| [Almios Reward Flipbooks Lite](https://dimensionalmios.itch.io/almios-free-reward-flipbooks-lite) | `almios-free-reward-flipbooks-lite-flipbooks/` |
| [2D VFX Basics](https://munchkin-jonesy.itch.io/cute-2d-vfx-free) | `VFX_2D_Effects_Basics_v1.1/` |

If you have the original project, copy those folders with their Unity `.meta` files before opening the clone to preserve existing references. For a fresh download, Unity assigns new asset GUIDs. Reassign the clips in the main scene's AudioManager and the textures in the affected `MAT_VFX_*` materials. The expected paths are listed in `PotionPalsAudioSetup.cs`, `PotionPalsGameplayBuilder.cs` and `PotionPalsVfxBuilder.cs`.

The other excluded art and music packs are listed in [ASSET_INVENTORY.md](ASSET_INVENTORY.md). Hearthbrew's Fraunces and Andika fonts are included with their SIL Open Font License notices.

## Project tools

The **Tools → Potion Pals** menu provides:

- **Apply Project Setup**: applies every technical setting (Player, Graphics, Quality, URP, sorting layers, folders, Volume, SCN_Main, scene list). It is idempotent, so you can run it again at any time.
- **Validate Project**: runs a read-only check of all settings and of SCN_Main.
- **Run EditMode / PlayMode Tests**: writes results to `Logs/`.

See [PROJECT_SETUP.md](PROJECT_SETUP.md) for the full technical configuration and [ASSET_CREDITS.md](ASSET_CREDITS.md) for asset sources and licences.

## Folder layout

```
Assets/
  _PotionPals/     all project-owned content (Art, Audio, Animations, Data, Materials, Shaders, VFX, Prefabs, Scenes, Scripts, Settings, Tests)
  Plugins/         DOTween (Demigiant), left in its default location
  Settings/        URP asset, Renderer2D (template defaults)
  TextMesh Pro/    TMP Essential Resources
  ThirdParty/      external asset packs
```

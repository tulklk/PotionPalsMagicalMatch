<div align="center">

# 🧪 Potion Pals – Magical Match

**A cozy, magical triple-tile-match puzzle for Android, built in Unity 6.**

Match three ingredients and brew potions with a little wizard cat. The project covers a full mobile game loop
(onboarding, levels, boosters, rewards and meta systems) with a strong focus on **game feel, UI motion, VFX and tooling**.

![Unity](https://img.shields.io/badge/Unity-6000.3.21f1%20(6.3%20LTS)-black?logo=unity)
![Platform](https://img.shields.io/badge/Platform-Android%20%C2%B7%20Portrait-3DDC84?logo=android&logoColor=white)
![Render](https://img.shields.io/badge/URP-2D%20Renderer-6E4AFF)
![C#](https://img.shields.io/badge/C%23-~31k%20lines-239120?logo=csharp&logoColor=white)
![Tests](https://img.shields.io/badge/tests-264%20EditMode%20%2B%2070%20PlayMode-success)
![Languages](https://img.shields.io/badge/i18n-English%20%7C%20Ti%E1%BA%BFng%20Vi%E1%BB%87t-orange)

</div>

---

## 📸 Screenshots

| Home | Gameplay | Magic Combo |
|:---:|:---:|:---:|
| <img src="Docs/Screenshots/FTUE_Home_AfterFTUE.png" width="250"/> | <img src="Docs/Screenshots/GF_L4_Board.png" width="250"/> | <img src="Docs/Screenshots/GF_Combo_x5_MAGICAL.png" width="250"/> |
| **Guided tutorial** | **Victory – rigged wizard cat** | **Rewards summoned from the chest** |
| <img src="Docs/Screenshots/FTUE_L4_MagicMatch.png" width="250"/> | <img src="Docs/Screenshots/Victory_WizardCat.png" width="250"/> | <img src="Docs/Screenshots/PhaseReward_Flying.png" width="250"/> |
| **Phase reward summary** | **Daily Magic Rewards** | **Magic Shop & Profile** |
| <img src="Docs/Screenshots/PhaseReward_Summary.png" width="250"/> | <img src="Docs/Screenshots/Daily_Panel_Gifts.png" width="250"/> | <img src="Docs/Screenshots/Profile_Panel_Avatars.png" width="250"/> |

---

## ✨ Highlights

### Core gameplay
- **Triple-tile matching** on layered boards: tiles block the ones beneath them, a 7-slot tray, and win/lose rules.
- **Solvable by construction**: every level is validated by a search-based `BoardSolver`, and the Shuffle booster only ever re-deals into a winnable board.
- **Boosters**: **Undo** (sends the last ingredient back), **Shuffle** and **Magic Match** (brews a triple instantly). Each runs as its own transaction and never costs a charge when it fails.
- **Magic Combo tiers** (GREAT → MAGICAL) for back-to-back clean matches, with escalating feedback.
- **Phases of 4 levels**: music and celebrations follow the player's progress through the phases.

### Onboarding (FTUE)
- **Data-driven tutorial engine**: steps are defined in ScriptableObjects (trigger, targets, allowed actions, completion rule, spotlight mode).
- A logic-level **input gate**, so the tutorial overlay is never just visual. Targets are lifted above a dimmed screen, a hand animator glides between them, and a narrator cat speaks in a bubble that places itself where it fits.
- Boosters unlock one at a time (levels 2–4), each with a guided first use.

### Rewards & meta systems
- **Phase reward screen**: the chest charges up and bursts open. The title badge and every booster are summoned **from inside the chest** and fly on their own Bézier arcs to their cards. The chest then dissolves into magic dust.
- **Daily Magic Rewards** (mystery gift), **Daily Magic Streak** (7-day chests), **Magic Shop** (demo storefront) and **Magic Profile** (avatars and frames as cosmetics).
- **Transaction-safe rewards**: every claim is committed atomically *before* any animation and is idempotent by reward id. Skipping, double-tapping or killing the app mid-animation can never lose or duplicate a reward.

### Game feel, animation & VFX
- **Rigged 2D wizard cat** (uGUI rig, no Sprite Skin) with a time-based state machine:
  - entrance, celebration, magical burst, paw wave, cheers, star eyes, phase-complete;
  - weighted random idles, blinking;
  - spring follow-through on the hat and cape, overlapping action;
  - monotone cubic keyframe interpolation.
- **Tile dissolve shader**: the dissolve amount travels through UV vertex streams, so every tile shares **one material**. No per-tile instances, and batching is preserved.
- Pooled UI VFX: sparkles, trails, bursts and shatter. Squash and stretch, haptics, and audio pitched up through reward sequences.
- All presentation runs on **unscaled time**, with **no per-frame allocation** in the animation loops.

### Polish & UX
- **Localization**: English / Tiếng Việt, switchable at runtime, including NFC-normalized Vietnamese text.
- A **typography system**: theme styles applied by tool, with matching SDF materials and atlases.
- Safe-area aware, responsive portrait layouts (tested from 720×1280 to 1080×2400).
- Settings: music, SFX, haptics and language. Phase-based background music through an AudioMixer.

---

## 🧱 Architecture

```
Assets/_PotionPals/
├── Scripts/
│   ├── Core/          save system (PlayerProgressService), progression rules, localization, haptics, startup routing
│   ├── Gameplay/      pure C# rules: GameSession, LevelLayout, BoardSolver, boosters (no Unity UI dependencies)
│   ├── Presentation/  board / tile / tray views, feedback controller (game feel)
│   ├── Tutorial/      data-driven FTUE: controller, input gate, overlay, dialogue, hand animator
│   ├── UI/            screens & popups: victory, phase reward, daily rewards, streak, shop, profile, settings
│   ├── VictoryCat/ WizardCat/   rigged character animators (state machines + secondary motion)
│   ├── VFX/           dissolve mesh effect, pooled effects
│   ├── Audio/         AudioManager (SFX, phase music, mixer groups)
│   └── Editor/        idempotent builders for scenes, prefabs, atlases and typography; validation & preview tools
├── Data/              ScriptableObjects: levels, tutorials, rewards, UI theme
├── Prefabs/ Scenes/ Art/ Materials/ Shaders/ VFX/
└── Tests/             EditMode + PlayMode test suites
```

**Key design decisions**
- **Rules and presentation are separate.** `GameSession` resolves each move instantly and the views catch up on their own, so the player can keep tapping while earlier tiles still fly. A session token makes stale callbacks harmless.
- **Save first, animate second.** Progression and rewards are written in one atomic save. Animations only *present* what the save already holds.
- **Content built by code.** Editor builders generate scenes, prefabs, sprite atlases and layouts, and can be re-run safely. This keeps the project reproducible, and GUIDs and serialized references are preserved.
- **Offline asset tooling.** Node.js scripts in `Tools/` extract character parts from concept sheets, derive sprites (e.g. the closed wizard hat and the tile-shaped glow outline) and produce contact sheets.

---

## ✅ Testing

| Suite | Count | What it covers |
|---|---:|---|
| **EditMode** | 264 | Rules, solver, save/progression, reward idempotency, localization (every key has Vietnamese), typography and atlas consistency, animation data (seamless loops, rest poses), prefab wiring, zero-allocation checks |
| **PlayMode** | 70 | End-to-end flows: the full FTUE (levels 1–4) played by an **autopilot** that follows guided steps and uses the solver in free play, boosters, victory, chest claim (exactly once), resume after restart, daily systems, shop, profile |

PlayMode tests also capture screenshots at key checkpoints (see `Docs/Screenshots`).
Run them from **Tools → Potion Pals → Run EditMode / PlayMode Tests** or from the Unity Test Runner.

---

## 🛠 Tech stack

| | |
|---|---|
| Engine | **Unity 6000.3.21f1** (Unity 6.3 LTS) |
| Rendering | URP 17.3 · 2D Renderer · custom UI shaders |
| UI | uGUI · TextMeshPro · New Input System |
| Animation | DOTween (free) · custom uGUI rigs |
| Platform | Android · Portrait · 1080 × 1920 design resolution (safe-area aware) |
| Tooling | C# Editor tools · Node.js asset scripts · Unity Test Framework |

---

## 🚀 Getting started

**Requirements:** Unity Hub, **Unity 6000.3.21f1** (Unity 6.3 LTS) and Git. Git LFS is not needed. **Android Build Support** is only needed to build the APK.

```bash
git clone https://github.com/tulklk/PotionPalsMagicalMatch.git
```

1. In Unity Hub choose **Add → Add project from disk** and select the cloned folder.
2. Open it with **Unity 6000.3.21f1** and let Unity resolve the packages and import the assets (the first import takes a few minutes). DOTween is already included and configured, so no DOTween Setup step is needed.
3. Open `Assets/_PotionPals/Scenes/SCN_Loading.unity` (the boot scene of the build) and press **Play**. To jump straight to the Home screen, open `Assets/_PotionPals/Scenes/SCN_Main.unity` instead.
4. In the Game view, select a portrait resolution such as **1080 × 1920** or **1080 × 2400**.

The project opens on the Standalone platform by default. Switching to Android (**File → Build Profiles**) is only required to build the APK.

The **Tools → Potion Pals** menu contains the project setup, the validator, the scene and prefab builders, the test runners and the preview tools.

---

## 🎨 Credits

- **Code, tools, shaders, UI and animation:** Phan Thanh Tu.
- **Game art** (backgrounds, characters, tiles, UI): created for Potion Pals **with AI assistance**, then curated, cleaned and extracted with project tooling.
- **Third-party assets:**
  - **Engine & tools:** DOTween (Demigiant); TextMesh Pro (Unity).
  - **Fonts:** Baloo 2, Nunito, Sansita Swashed, Fraunces and Andika (SIL OFL 1.1).
  - **UI art:** Cozy Apothecary UI Kit – Hearthbrew Lite (Brunka Games); 32 Free Fantasy Alchemy Icons (AssetSmithy).
  - **Particles & VFX:** Kenney Particle Pack, Light Masks and Music Jingles (CC0); Almios VFX/Reward Flipbooks Lite; VFX 2D Effects Basics.
  - **Sound effects:** Witchy UI Sounds and Witchcraft & Potions SFX (walrussoundqueen); Softpop UI Sounds (CC0); Chisper Magic SFX (CC0).
  - **Music:** Fantasy Song Pack Vol. 1; Puzzle Loops Vol. 1 (CC0).
- All third-party assets remain the property of their authors and are used under their respective licences. They are included for evaluation of this portfolio project only; please obtain them from their creators for any other use.

---

<div align="center">

Made with 💜 and a little magic.

</div>

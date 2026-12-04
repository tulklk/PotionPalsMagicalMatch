# Development Rules – Potion Pals

These rules apply to every phase. Read this file and `DEVELOPMENT_PROGRESS.md` before starting work.

## Tooling and token budget
- Prefer file tools, the terminal, C# and the Unity Editor API. Use Unity MCP **only** to refresh/compile, run an Editor tool, read the Console (errors/warnings only), or capture a checkpoint image.
- Never call MCP per GameObject, component or property. Write or extend an Editor tool (`Assets/_PotionPals/Scripts/Editor/`) that does the whole batch in one run.
- Reuse existing tools: `PotionPalsProjectSetup`, `PotionPalsProjectValidator`, `PotionPalsTestRunner`, `PotionPalsArtPipeline`, `PotionPalsUIBuilder`.
- Editor tools must be idempotent: create only if missing, and never overwrite user edits unless the menu item says *Rebuild*.
- Read only the relevant files and regions, and keep tool output short (no full asset or log dumps).
- Screenshots only at important checkpoints. Use contact sheets (one image per asset group) for art review.
- Run the related tests after a change and the full regression at the end of a phase.
- When something fails, find the cause before retrying the tool.

## Project safety
- Never start a second Unity instance while the Editor has the project open.
- No package upgrades. Never delete assets, never break GUIDs (use `AssetDatabase.MoveAsset`), never overwrite user changes.
- Do not copy third-party textures. Reference them in place and only change import settings of assets that are actually used.
- No commits or pushes unless the user asks.
- Record every third-party asset in `ASSET_CREDITS.md` and `ASSET_INVENTORY.md` with its licence. Packs that forbid redistribution are flagged before any public push.

## Code conventions
- Runtime code goes in the `PotionPals.Runtime` asmdef, editor code in `PotionPals.Editor`, tests in `PotionPals.Tests.*`.
- DOTween Free only. Every tween on a scene object uses `SetLink(gameObject)` or is killed in `OnDisable`.
- `GameBootstrap` is the only owner of the target frame rate.
- No per-frame allocations or logging. Use shared materials (no `.material` instances on many objects).

## Reporting
- Report only what was done and verified, and say clearly what was not verified.
- Update `DEVELOPMENT_PROGRESS.md` with a short checkpoint at the end of each step or phase.

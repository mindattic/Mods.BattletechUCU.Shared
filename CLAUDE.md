# Mods.BattletechUCU.Shared

The code every **BattletechUCU** mod for BATTLETECH UCU shares (owner, 2026-12-10). Every one of the owner's BATTLETECH UCU mods is `Mods.BattletechUCU.{modName}` (owner, 2026-12-10: no MechCommander part) for repo, GitHub (mindattic/...), DLL, log, mod.json Name and C# namespace (no hyphen); version = the UCU release; `dist\` holds only `Mods.BattletechUCU.{modName}.{ucuVersion}.zip`, holding the folder `Mods.BattletechUCU.{modName}.{ucuVersion}`, which is also the game Mods folder (owner, 2026-12-11: the zip, the folder in it and the install folder carry the repo's name and the release). Deploy hands `imported\` and `modstate.json` from any older folder of the mod to the new one and removes the old (`tools\adopt-mod-folders.ps1`), so the game never loads a mod twice.

## What Shared is
- **Source, not a DLL.** Each mod's csproj sets `ModName` and imports `build\Mod.targets`, which compiles `src\Common` into the mod's own DLL, references the player's UCU, versions it from the mod's `TARGET_VERSION.txt`, writes the dist zip and deploys into `<GameDir>\Mods\<ModName>.<UCU release>` (own folder; older folders and `OldModFolders` handed over and removed). Every mod therefore always builds from the same Shared, needs nothing else installed, and works alone or in any combination.
- **The mods** (`tools\mods.json`; all beside Shared in the workspace, each has a thin `build.ps1`/`test.ps1` calling `tools\build-mod.ps1`/`tools\test-mod.ps1`; build.ps1 clones Shared if missing):
  - **SeamlessCoop** (owner, 2026-12-11: CampaignCoop, CareerCoop and SkirmishCoop merged into it and archived; the co-op code, its tests, NOTES.md and the owner's co-op rules moved there from Shared the same day): Campaign, Career and Skirmish co-op. Read its CLAUDE.md for co-op work.
  - **BattleLog**: merged into SeamlessCoop (owner, 2026-12-12: its `src\Coop\BattleLog`); the repo is archived and its folder is removed from the game's Mods on deploy (SeamlessCoop's `OldModFolders`).
  - **Weapons**: planned (docs\weapons.html); skeleton mod using `src\Common`.
- **Common** (`Mods.BattletechUCU.Shared` namespace, `internal`): `Log` (one log per mod: `<ModName>.log`), `SettingsReader` (no Newtonsoft), `GameLook`, `TextScroll`, `FloatingPanel` + `PanelRules` (every mod's floating panel). Put code here only when more than one mod uses it.
- Nothing in Shared is co-op: co-op code lives in SeamlessCoop. Mods link only at runtime by type name.
- **UCU auto-update for every mod** (owner, 2026-12-10): `tools\install-ucu-watch.ps1` registers `\MindAttic\Scheduler\BattletechUCU\UcuWatch` (nightly 00:30, never during the day; removes the old SeamlessCoop tasks). `tools\ucu-watch.ps1`, one step per run: UCU behind -> `UcuUpdate` (launcher headless `--remote --dest`); a mod behind -> `UcuBump` (`ucu-bump.ps1`: worktree set of origin/main, set every TARGET_VERSION/mod.json, build, run every test; all green -> commit each repo with its dist zip, **push to main** and deploy; the owner chose this, 2026-12-10); bump failed -> `UcuPort` (Claude headless on `auto/ucu-<release>` in each changed repo, PRs, never main); all on latest -> `UcuDeploy` whenever a mod's origin/main moved since the watch last deployed it (merged port or any push), so the game always runs the newest dist. State/logs `%LOCALAPPDATA%\MindAttic\BattletechUCU`. The owner's checkouts are never touched (work sets under that folder).

## Layout
- `build\Mod.targets`: the one build. `src\Common`: the code every mod compiles in.
- `tests\` (NUnit): Shared's common code (settings reader, NEWS popup, panel rules, shop ammo rules). Each mod's own tests are in its repo (SeamlessCoop). `test.ps1` runs these, then builds and tests every mod in mods.json.
- `tools\`: build-mod.ps1, test-mod.ps1, mod-build/mod-test templates (a new mod's build.ps1/test.ps1), mods.json, the UCU watch.

## Owner's machine
- Retail game: `D:\Games\Steam\steamapps\common\BATTLETECH`
- UCU install: `D:\Games\Steam\steamapps\common\BATTLETECH-UCU` (ModTek in `Mods\ModTek`)
- Workspace: `D:\Projects\MindAttic` (Shared and every mod side by side)

## Rules
- The version of every repo is the UCU release it is built and checked for: first line of `TARGET_VERSION.txt` (UTF-8, no BOM); each mod's mod.json Version equals it. After a UCU update the watch moves them; by hand: change them all, then `test.ps1`.
- **Hard rule:** each mod's zip goes to its own `dist\` only, `<Mod>.<UCU release>.zip`, committed with each release.
- UCU's game code is closed. Patch targets come from decompiling `BATTLETECH-UCU\BattleTech_Data\Managed\Assembly-CSharp.dll` with ilspycmd. Never commit decompiled code or game DLLs.
- No new save system or files. Co-op combat must stay deterministic: don't add logic that runs on only one player's game during combat.
- Don't reference Newtonsoft.Json; settings go through `SettingsReader`.
- A patch must never stop the game: catch, log, and fall back to UCU's behaviour.
- Mods link only at runtime by type name (e.g. SeamlessCoop finds an old BattleLog's `...BattleLog.BattleLogApi` to stay out of its way); nothing found, nothing sent. No DependsOn.
- Every shop that sells a weapon sells its ammo (owner, 2026-12-10: "no picking up a cool weapon then not being able to use it"). src/Common/ShopAmmo.cs patches Shop.OnItemsCollected once for any mix of mods; every mod's Init calls ShopAmmo.Install(); the rule is ShopAmmoRules (tested). New stock from any mod is in addition to the plain game's, never instead.
- Text never scrolls or blinks (owner, 2026-12-11: "everything is scrolling and flashing and nothing fits in the little boxes"; replaces the 2026-12-10 marquee rule): a label too wide for its space shrinks to fit (`TextScroll.FitScale`, down to 60%), and only then ends in "…" (`TextScroll.Cut`); `GameLook.Fit`, `CoopLook.Fit` and the COOP screen's labels all do this. Keep labels short so they fit: the host is always P1 and the impersonated players are just P2, P3, P4 (owner, 2026-12-11). Paragraphs sized to their own text (notes, the NEXT banner) are the only text that flows onto more lines.
- Say "Mech"/"MECHS", never "'Mech" (owner, 2026-12-10): no apostrophe in any text, label, doc or test.

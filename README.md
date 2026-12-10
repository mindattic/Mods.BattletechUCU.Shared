# Mods.BattletechUCU.MechCommander.Shared

The code every **MechCommander** mod for [BATTLETECH UCU](https://github.com/BATTLETECH-Unofficial-Community-Update/BattleTech-UCU) shares, the one build they all use, and the nightly job that keeps them all on UCU's newest release.

| Mod | What it does | Uses from Shared |
|---|---|---|
| [CampaignCoop](https://github.com/mindattic/Mods.BattletechUCU.MechCommander.CampaignCoop) | Campaign co-op for up to four players | Common, Coop |
| [CareerCoop](https://github.com/mindattic/Mods.BattletechUCU.MechCommander.CareerCoop) | Career co-op for up to four players | Common, Coop |
| [BattleLog](https://github.com/mindattic/Mods.BattletechUCU.MechCommander.BattleLog) | Every shot, hit chance, location, damage and move at the lower left | Common |
| [Armory](https://github.com/mindattic/Mods.BattletechUCU.MechCommander.Armory) | MechWarrior 5 weapons and equipment (planned) | Common |

Players don't install Shared: it is compiled into each mod, so every mod works alone or with any of the others. CampaignCoop and CareerCoop replace SeamlessCoop (retired); with both installed they share one co-op core.

## Build a mod

Put Shared beside the mod's folder (each mod's `build.ps1` clones it there if missing) and run the mod's `build.ps1`: it builds against your UCU (`-GameDir`), writes `dist\MechCommander.<Mod>.<UCU release>.zip`, and installs into `BATTLETECH-UCU\Mods\Mods.BattletechUCU.MechCommander.<Mod>`. `test.ps1` here builds and tests every mod.

A new mod: a csproj that sets `ModName` and imports `build\Mod.targets`, a `TARGET_VERSION.txt`, a mod.json, `build.ps1`/`test.ps1` from `tools\mod-*.ps1.template`, and a line in `tools\mods.json`.

## Staying up to date with UCU

On the owner's PC, `tools\install-ucu-watch.ps1` registers `\MindAttic\Scheduler\MechCommander\UcuWatch`, which runs `tools\ucu-watch.ps1` nightly at 00:30 (`-Remove` takes it away). One step per run, each in fresh git worktrees so no checkout is touched:

1. **UCU released:** `UcuUpdate` updates UCU with its own launcher, headless (`--remote --dest`), unless the game is running.
2. **Mods behind:** `UcuBump` sets every repo to the new release, builds every mod and runs every test. All green: each repo is committed with its new dist zip, **pushed to main**, and every mod is installed in the game.
3. **Code has to change:** `UcuPort` runs Claude Code headless with `tools\ucu-port-prompt.md` on branch `auto/ucu-<release>` in each repo it changes, and opens pull requests. Main is changed only when you merge.
4. **Everything current:** `UcuDeploy` installs any mod whose `main` moved since it was last installed (a merged port, any push), so the game always has the newest dist.

Each step is tried at most three times per release; then (and when pull requests wait) you get a Psst notice. Log: `%LOCALAPPDATA%\MindAttic\MechCommander\ucu-watch.log`.

# Changes

## v2.4.6-5B (for UCU 2.4.6-5B, 2026-12-11)
- Built for UCU 2.4.6-5B (a launcher and graphics release). Its game code was compared with 2.4.5-5B: nothing the mods use changed, so no code changed.

## Renamed (2026-12-10)
- The MechCommander part is gone from every name: the mod is now `Mods.BattletechUCU.Shared` (repo, folder, DLL, log, namespace) and the download `Shared.<UCU release>.zip`. Installing it removes the Mods.BattletechUCU.MechCommander.Shared folder.

## v2.4.4-5B (for UCU 2.4.4-5B)
- **First release of Shared.** The co-op code from SeamlessCoop (now `src\Coop`, namespace `Mods.BattletechUCU.MechCommander.Coop`), the common log and settings reader (`src\Common`), one build for every MechCommander mod (`build\Mod.targets`), the co-op tests, and the UCU watch.
- **Co-op split by mode.** `CoopCore.Start` takes the mode (Campaign or Career). CampaignCoop and CareerCoop each start it; the first runs the core and the other adds its mode (`CoopModes`), so the game is never patched twice. Mode gates: the main menu's COOP button, auto-hosting, Esc > COOP and the players list.
- **The UCU watch covers every mod** (`tools\mods.json`) and now finishes the job when nothing has to change: bump, build, test, commit the new dist zips, push to main, install in the game. Code changes still go through a branch and pull requests. A new `UcuDeploy` step installs any mod whose main moved since it was last installed. Scheduler folder `\MindAttic\Scheduler\MechCommander\` (the old SeamlessCoop tasks are removed on install).

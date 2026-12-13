# Changes

## UCU watch: no late jobs (2026-12-13)
- **A missed one-shot no longer fires days later.** UcuPort for 2.4.5-5B was queued on 2026-12-10 12:39, missed its start, and the retried bump finished the job at 12:45. Because one-shots start "when available" and never expired, the task ran on 2026-12-13, when the mods were on 2.4.7-5B. Following its prompt would have moved both repos back to 2.4.5-5B, so that run changed nothing in the mods.
- One-shot tasks (UcuUpdate, UcuBump, UcuPort, UcuDeploy) now expire an hour after their start time and are deleted a day later. The next nightly watch queues again whatever is still needed.
- UcuUpdate, UcuBump and UcuPort first check that their release is still UCU's latest (`Test-StepStale`). If it is not, they log it and do nothing. Without this, a late update could install an older UCU and a late bump could push old versions to main. UcuPort also does nothing when every repo is already on its release on origin/main.
- Still needs a live check: the next real UCU release goes through the watch with the expiring tasks.

## v2.4.6-5B (for UCU 2.4.6-5B, 2026-12-11)
- Built for UCU 2.4.6-5B (a launcher and graphics release). Its game code was compared with 2.4.5-5B: nothing the mods use changed, so no code changed.

## Renamed (2026-12-10)
- The MechCommander part is gone from every name: the mod is now `Mods.BattletechUCU.Shared` (repo, folder, DLL, log, namespace) and the download `Shared.<UCU release>.zip`. Installing it removes the Mods.BattletechUCU.MechCommander.Shared folder.

## v2.4.4-5B (for UCU 2.4.4-5B)
- **First release of Shared.** The co-op code from SeamlessCoop (now `src\Coop`, namespace `Mods.BattletechUCU.MechCommander.Coop`), the common log and settings reader (`src\Common`), one build for every MechCommander mod (`build\Mod.targets`), the co-op tests, and the UCU watch.
- **Co-op split by mode.** `CoopCore.Start` takes the mode (Campaign or Career). CampaignCoop and CareerCoop each start it; the first runs the core and the other adds its mode (`CoopModes`), so the game is never patched twice. Mode gates: the main menu's COOP button, auto-hosting, Esc > COOP and the players list.
- **The UCU watch covers every mod** (`tools\mods.json`) and now finishes the job when nothing has to change: bump, build, test, commit the new dist zips, push to main, install in the game. Code changes still go through a branch and pull requests. A new `UcuDeploy` step installs any mod whose main moved since it was last installed. Scheduler folder `\MindAttic\Scheduler\MechCommander\` (the old SeamlessCoop tasks are removed on install).

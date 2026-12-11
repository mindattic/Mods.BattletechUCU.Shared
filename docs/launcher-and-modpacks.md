# UCU's launcher, big mod packs, and the BattletechUCU mods

Research of 2026-12-10, against UCU 2.4.4-5B on the owner's PC plus UCU's public docs. The launcher itself was not decompiled; its settings behaviour is taken from the Mod-Options repo, which powers both the launcher tab and the in-game screen.

## How UCU loads mods and links packs
- **Loader chain:**
  - Doorstop (`winhttp.dll`), then `BattleTechPortBootstrap.dll`, then stock ModTek 4.5.2 with HarmonyX 2.16.
  - Config: `ModSupport\doorstop_config.ini`.
- **Where mods load from:** `BATTLETECH-UCU\Mods\`.
  - UCU's own mods live in `Mods\UCU Official Mods\`, tracked by `.ucu-official-mods.tsv`.
  - `.ucu-placed-mods.txt` lists the folders UCU's installer owns.
- **The launcher's Mods tab** (also `ModSupport\Link mods.cmd` / `link-mods.ps1`) links a pack installed on retail BATTLETECH:
  - each folder in the pack's `Mods\` becomes a directory junction in UCU's `Mods\`;
  - `Link mods (copy).cmd` copies them instead (about 20 GB);
  - `.mod-link.json` records the link;
  - before Play, the launcher offers to relink if the pack changed.
- **Packs' own mods in co-op:** UCU ships sync adapters (CustomAmmoCategories, CustomUnits, MechEngineer, MissionControl, BEX:T and others). Every player needs the same pack.
- **Mod Options** (a launcher tab and an in-game screen, from [Mod-Options](https://github.com/BATTLETECH-Unofficial-Community-Update/Mod-Options)):
  - Each mod's settings come from, first match wins:
    1. a `modoptions.json` or a `"ModOptions"` block in mod.json;
    2. a built-in UCU profile;
    3. auto-discovery of mod.json `"Settings"`, settings.json or *.ini.
  - Option fields: key, label, tooltip, section, type (bool, int, float, string, enum), default, and applyMode (live, nextLoad, or restart, the default).
  - Values are written back into the mod's settings file.

## Pack status on UCU
| Pack | UCU rating |
|---|---|
| BattleTech Advanced 3062 (BTA) | Good |
| BEX: Tactics | Good |
| Hyades Rim, XAI 3025 | Good |
| BEX-CE | Not rated (co-op fixes mention it) |
| RogueTech | **Incompatible**: it needs retail `BattleTech.exe` and its own launcher |

## Hazard: linking can remove our mods
`link-mods.ps1` treats a folder in `Mods\` as UCU's own only in three cases: it is `UCU Official Mods`, it is listed in `.ucu-placed-mods.txt`, or it holds a `.ucu-bundled` file. Ours are none of these. As a result:
- **First link:** refused while `Mods\` holds other folders.
- **Copy mode:** our folders are purged.
- **Unlink:** our folders are deleted.
- **Junction mode on an already-linked install:** our folders are kept, as local overrides.

**Until UCU lists our mods:** link the pack first, then install our mods, and use junction mode only. Never copy-mode or Unlink with our mods installed.

## Plan
1. **Settings in the launcher.** Add a `"ModOptions"` block to each mod's mod.json: labels, tooltips, sections, defaults, all `restart`, with dev toggles (ImpersonatePlayer and the like) under `ignore`.
   - Caveat: a deploy rewrites mod.json, so a player's launcher choices are lost when the mod updates.
   - Fix: settings in their own file that deploy keeps.
2. **Ask UCU to list the mods as placed or official,** so linking leaves them alone ([issues](https://issues.btucu.org)). Marking our folders with `.ucu-bundled` ourselves would work, but needs UCU's agreement.
3. **Test** CampaignCoop and BattleLog on a junction-linked BTA or BEX:T install and read `Mods\.modtek\ModTek.log` and `HarmonyFileLog.log`. Our patches target UCU's session code, not pack internals, so little overlap is expected; this test is the missing evidence.
4. **Only for conflicts that test shows:**
   - add `OptionallyDependsOn` in mod.json (it only orders, never requires);
   - add `HarmonyAfter` / `HarmonyPriority`;
   - add per-pack adapters that apply only when the pack's assembly is loaded. This is the same runtime type-name link the mods already use.
5. **Co-op handshake:** compare the pack and the mod list, not just our version, and say so in COOP when they differ.
6. **Weapons:** packs replace the item schema (CustomComponents / MechEngineer), so Weapons would need per-pack data, or vanilla UCU only.
7. **RogueTech:** not a target while UCU rates it incompatible.

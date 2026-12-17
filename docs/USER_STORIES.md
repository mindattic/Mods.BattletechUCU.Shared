---
codex: 1
project: Mods.BattletechUCU.Shared
code: MBUS
layer: stories
status: living
updated: 2026-12-11
---
<!-- GENERATED from MindAttic.Tickets/data/Tickets.db by `tickets db render`. Do not edit: this file is rewritten from the database; change stories and tickets with the tickets CLI. -->

# Mods.BattletechUCU.Shared — User Stories
> ✅ done (shipped & tested) · 🟡 partial · ⬜ planned. Every ✅ cites the test.

## Priority backlog
_Nothing recorded yet._

## Tickets
> Permanent log of every change and fix — this repo's ticket system. Rows are append-only: never
> delete or reword one; only move its Status (open → closed / wont-do) and fill in Ref. Status is
> a word, not a glyph, so tickets don't count toward the story index. Keep this section last.

| ID | Date | Type | Status | Summary | Ref |
|---|---|---|---|---|---|
| MBUS-T1 | 2026-12-11 | docs | closed | Start the permanent ticket log in the ticket database | — |
| MBUS-T2 | 2026-12-11 | chore | open | Owner asked for proof that a Steam friend invite joins the party and Mech assignment (seats, battle slots) works: gather unit-test, in-game self-test and log evidence; name what needs two real Steam accounts. | — |
| MBUS-T3 | 2026-12-11 | chore | open | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | — |
| MBUS-T4 | 2026-12-11 | chore | open | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | — |
| MBUS-T5 | 2026-12-11 | fix | open | Owner 2026-12-11: a player must be able to join, drop and rejoin seamlessly for the entire game. A battle loaded straight from the main menu (e.g. the campaign's opening 'Three Years Later' battle) never hosts (AutoHost only hosts on the ship), so nobody can join it. | — |
| MBUS-T6 | 2026-12-11 | feature | open | Owner 2026-12-11: changing players while impersonating (F1-F4, PLAY AS, ACTING AS) must be reported in BattleLog. | — |
| MBUS-T7 | 2026-12-11 | fix | open | Owner 2026-12-11: the drop-in/drop-out fix (host before every battle so friends can join any time) must reach Skirmish too, proven and tested. | — |
| MBUS-T8 | 2026-12-11 | feature | open | Owner 2026-12-11: the PARTY panel must be visible like BattleLog's window (shared FloatingPanel code), listing P1-P4 with their Steam ids and the Mechs each pilots, in each seat's colour wherever relevant. | — |
| MBUS-T9 | 2026-12-11 | fix | closed | HostHelpExplainsSplitColoursAndJoining, EveryMemberTheMenuAndInviteUseByNameExists, AModSetSurvivesTheTrip: tests behind the code (P1 label, Kick/Ban(string), mods sorted by name) (found by /tests) | — |
| MBUS-T10 | 2026-12-11 | fix | closed | TheModHasTheExpectedPatches: HostBeforeContractPatch, SkirmishNeverResolvedPatch, SkirmishBackToShipPatch not in the list (found by /tests) | — |
| MBUS-T11 | 2026-12-11 | chore | closed | Move src/Coop, the co-op tests and NOTES.md into Mods.BattletechUCU.SeamlessCoop; Shared keeps src/Common, build and tools for every mod (owner, 2026-12-11) | — |
| MBUS-T12 | 2026-12-11 | chore | closed | UCU 2.4.7-5B released: update UCU, bump every BattletechUCU mod, check the game code for changes, rebuild, commit dist and deploy the installed ones (owner, 2026-12-11) | — |
| MBUS-T13 | 2026-12-12 | feature | closed | Owner, 2026-12-12: the BattleLog window and the PARTY (players) window drag freely and stay where dropped, or snap to a corner when dropped near one; remove BattleLog's EXPORT button. | — |
| MBUS-T14 | 2026-12-12 | fix | closed | build-mod.ps1 prints the mod log path as Mods\<name>.<release> even for mods that now install into Mods\<name> (SeamlessCoop v50, AutoPlay): print the folder that is there | tools/build-mod.ps1 |
| MBUS-T15 | 2026-12-12 | feature | closed | Floating panels: no corner docking (a dropped panel stays where it is dropped) and resizable from any edge or corner (PanelRules.Drop, EdgesAt) | PanelRulesTests |
| MBUS-T16 | 2026-12-12 | docs | closed | BattleLog is part of SeamlessCoop since 2026-12-12 (repo archived): out of the UCU watch's mods.json, README and CLAUDE.md | tools/mods.json |
| MBUS-T17 | 2026-12-16 | fix | closed | Owner 2026-12-16: UCU 3.x (Unity 7, CoreCLR) is out beside 2.x; GitHub's latest is now v3.0.3-1B. The watch took /releases/latest and ran the launcher's --remote with no tag, so tonight it would put 3.x over the 2.x install. Pick the newest full release of a given line (major 2 or 3) and pass github:<repo>@v<release> to the launcher. | 02741f7890d15dbcdc331a4b6dace179b1e8ae5d |
| MBUS-T18 | 2026-12-16 | feature | closed | ucu-watch updates each install to the newest full release of its own line (Get-LatestUcuRelease -Line 2/3, pinned tags), tests the mods against both game DLLs, deploys to both; red on a line gives a port branch for that line; Mod.targets knows Managed\ at the game root (plan step 6, MOD7-T96) | children done |
| MBUS-T19 | 2026-12-17 | fix | closed | build-mod.ps1 takes an optional -Game3Dir and passes it to the build as the Game3Dir property, so a mod that installs into UCU 3.x as well (SeamlessCoop, MOD7-T103) deploys into the folder given instead of always its default; other mods ignore it | MOD7-T103 |

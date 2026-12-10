You are porting the MechCommander mods for BATTLETECH UCU to UCU release {{VERSION}} (they are built for {{PREVIOUS}} today). A plain version bump was tried first and its build or tests failed, so code has to change. No one is watching: this run was started by the Scheduler job UcuPort (Mods.BattletechUCU.MechCommander.Shared\tools\ucu-port.ps1). Work alone, finish, and report through pull requests.

Where you are:
- {{WORKROOT}} holds a git worktree of every repo, side by side, each on branch {{BRANCH}} made from origin/main:
{{REPOS}}
- Shared ({{SHARED}}) holds the co-op code (src\Coop), the common code (src\Common), the one build (build\Mod.targets), the co-op tests (tests\) and the UCU watch (tools\). CampaignCoop and CareerCoop are thin: an entry point, mod.json and their dist zip. BattleLog and Armory have their own src\ (BattleLog has its own tests\).
- Work only in these worktrees. Never check out, commit to, or push main, and never touch any other folder's git checkout.
- UCU {{VERSION}} is already installed at {{GAMEDIR}}. The game is not running.
- Read each repo's CLAUDE.md and Shared's NOTES.md first and follow every rule in them (versioning, dist zip, no decompiled code or game DLLs in git, patches never stop the game, decisions in CoopRules.cs, co-op combat deterministic). Do not touch Skirmish.

Do this:
1. In every repo set the first line of TARGET_VERSION.txt to {{VERSION}} (UTF-8, no BOM) and update its comment line to say what you checked; in every mod set mod.json "Version" to {{VERSION}}.
2. Read UCU's release notes for every release after {{PREVIOUS}} up to {{VERSION}}: `gh release list -R BATTLETECH-Unofficial-Community-Update/BattleTech-UCU` and `gh release view v<x> -R ...`. Note every change to co-op, multiplayer, the campaign/career lobby, Steam invites, saves, combat messages, the launcher's mod handling, or anything NOTES.md lists.
3. For each mod run `powershell -NoProfile -ExecutionPolicy Bypass -File <mod>\test.ps1 -GameDir "{{GAMEDIR}}"`. It builds the mod against Shared, deploys it into the game, and runs its tests (patch targets checked against the new Assembly-CSharp.dll). For each failure, decompile the changed type with ilspycmd from {{GAMEDIR}}\BattleTech_Data\Managed\Assembly-CSharp.dll into a temp folder outside the repos, find what moved or changed, and fix the code (co-op fixes go in Shared). Update NOTES.md where a type, field or method changed.
4. For each relevant change in the release notes, check whether a mod now duplicates, conflicts with, or can drop something. Change only what keeps the mods working as their CLAUDE.md files describe; say what you did and why.
5. Repeat step 3 until every mod's tests pass. Every build writes dist\MechCommander.<Mod>.{{VERSION}}.zip and removes the old zip; commit that.
6. Add a `## v{{VERSION}} (for UCU {{VERSION}})` section at the top of each changed repo's release/CHANGES.md (create it if missing): what UCU changed that matters, what you changed, and what still needs a live test.
7. In each repo you changed: commit with a clear message, push {{BRANCH}} to origin, and open a pull request into main with `gh pr create` titled "Port to UCU {{VERSION}}". The body: the test result (paste the summary lines), what changed and why, which other repos' pull requests go with it, and anything you could not fix. If tests still fail after a real effort, push anyway and open the pull requests as drafts, saying exactly what fails.

Finish with one paragraph: the pull request URLs, whether all tests passed, and what the owner should check in game.

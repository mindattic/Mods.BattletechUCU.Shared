# Keeps every MechCommander mod on UCU's newest release and installed in the game, with no one at the keyboard.
# Runs nightly (00:30) as the Scheduler job \MindAttic\Scheduler\MechCommander\UcuWatch (tools\install-ucu-watch.ps1).
# The mods are Shared plus every repo in tools\mods.json (CampaignCoop, CareerCoop, BattleLog, Armory).
#
# Versions compared:
#   latest    : UCU's newest GitHub release (pre-releases, e.g. the 3.0 previews, are ignored)
#   installed : BattleTech_Data\build-label.txt in the UCU install
#   each mod  : the first line of its TARGET_VERSION.txt on origin/main
# At most one step is started per run:
#   1. installed != latest -> UcuUpdate (ucu-update.ps1): updates UCU with its launcher's headless updater.
#   2. a mod is behind latest -> UcuBump (ucu-bump.ps1): sets every repo to the new release, builds every mod, runs
#      every test. All pass with no code change -> commits each repo (the new dist zip included), pushes to main and
#      deploys every mod into the game. Something fails -> the bump is marked failed and step 3 takes over.
#   3. the bump failed -> UcuPort (ucu-port.ps1): Claude Code headless fixes the code on branch auto/ucu-<latest> in
#      each repo it changes and opens a pull request; never main. Deploy follows once the owner merges.
#   4. everything is on latest -> UcuDeploy (ucu-deploy.ps1) when origin/main of any mod moved since the watch last
#      deployed it (a merged port, any push): builds origin/main and installs it, so the game always has the newest dist.
# Each step is tried at most $MaxAttempts times per UCU version; then the owner is told (psst) and the watch waits.
# State: %LOCALAPPDATA%\MindAttic\MechCommander\ucu-watch.json. Log: ucu-watch.log beside it.
param(
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU',
    [int]$MaxAttempts = 3,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ucu-common.ps1')

try {
    $state = Read-WatchState
    $latest = Get-LatestUcuRelease
    $installed = Get-InstalledUcuVersion $GameDir
    $repos = @(Get-McRepos)
    foreach ($r in $repos) { Update-Origin $r.Dir }
    # A repo with nothing on origin/main yet (never pushed) is left out until it has.
    $repos = @($repos | Where-Object { Get-OriginHead $_.Dir })
    $behind = @($repos | Where-Object { (Get-ModTargetVersion $_.Dir) -ne $latest })
    Write-WatchLog ("latest $latest, installed $installed; " + (($repos | ForEach-Object { "$($_.Name -replace '^Mods\.BattletechUCU\.MechCommander\.', '') $(Get-ModTargetVersion $_.Dir)" }) -join ', '))

    if ($installed -ne $latest) {
        if (Test-StepBusy 'update' 3) { Write-WatchLog "UCU update to $latest already scheduled or running"; exit 0 }
        if ((Get-StepAttempts $state 'update' $latest) -ge $MaxAttempts) {
            Send-OwnerNoticeOnce $state 'update' $latest "MechCommander: UCU $latest could not be installed after $MaxAttempts tries. Update UCU from its launcher; see $(Get-WatchLogPath)."
            Save-WatchState $state; exit 0
        }
        if ($DryRun) { Write-WatchLog "dry run: would schedule the UCU update to $latest"; exit 0 }
        Start-StepJob $state 'update' $latest 'ucu-update.ps1' "-GameDir `"$GameDir`" -Expected $latest" 3
        Save-WatchState $state; exit 0
    }

    if ($behind.Count -gt 0) {
        $ported = @($behind | Where-Object { Test-RemoteBranch $_.Dir "auto/ucu-$latest" })
        if ($ported.Count -gt 0) {
            Write-WatchLog "branch auto/ucu-$latest exists: the port waits for the owner to merge it"
            Send-OwnerNoticeOnce $state 'merge' $latest "MechCommander: the mods are ported to UCU $latest. Review and merge the pull requests from branch auto/ucu-$latest ($(($ported.Name) -join ', ')); the next night's watch deploys them."
            Save-WatchState $state; exit 0
        }
        $bump = Get-Step $state 'bump' $latest
        if (-not $bump.failed) {
            if (Test-StepBusy 'bump' 4) { Write-WatchLog "bump to $latest already scheduled or running"; exit 0 }
            if ($bump.attempts -ge $MaxAttempts) { $bump.failed = $true; Save-WatchState $state }
            else {
                if ($DryRun) { Write-WatchLog "dry run: would schedule the bump to $latest for $(($behind.Name) -join ', ')"; exit 0 }
                Start-StepJob $state 'bump' $latest 'ucu-bump.ps1' "-GameDir `"$GameDir`" -Version $latest" 4
                Save-WatchState $state; exit 0
            }
        }
        if (Test-StepBusy 'port' 8) { Write-WatchLog "port to $latest already scheduled or running"; exit 0 }
        if ((Get-StepAttempts $state 'port' $latest) -ge $MaxAttempts) {
            Send-OwnerNoticeOnce $state 'port' $latest "MechCommander: porting the mods to UCU $latest failed $MaxAttempts times. Logs: $(Join-Path $script:StateDir 'logs')."
            Save-WatchState $state; exit 0
        }
        if ($DryRun) { Write-WatchLog "dry run: would schedule the port to $latest"; exit 0 }
        $previous = Get-ModTargetVersion $behind[0].Dir
        Start-StepJob $state 'port' $latest 'ucu-port.ps1' "-GameDir `"$GameDir`" -Version $latest -Previous $previous" 8
        Save-WatchState $state; exit 0
    }

    # Everything is on latest: install whatever origin/main has that the game doesn't.
    $stale = @($repos | Where-Object { -not $_.IsShared } | Where-Object {
        $head = Get-OriginHead $_.Dir
        $head -and ($state.deployed[$_.Name] -ne $head -or (Get-DeployedVersion $GameDir $_.Name) -ne $latest)
    })
    if ($stale.Count -eq 0) { Write-WatchLog 'aligned and deployed: nothing to do'; exit 0 }
    if (Test-StepBusy 'deploy' 2) { Write-WatchLog 'deploy already scheduled or running'; exit 0 }
    if ($DryRun) { Write-WatchLog "dry run: would deploy $(($stale.Name) -join ', ')"; exit 0 }
    Start-StepJob $state 'deploy' $latest 'ucu-deploy.ps1' "-GameDir `"$GameDir`"" 2
    Save-WatchState $state
    exit 0
}
catch {
    Write-WatchLog "FAILED: $($_.Exception.Message)"
    exit 1
}

# Shared helpers for the BattletechUCU UCU auto-update pipeline (ucu-watch, ucu-update, ucu-bump, ucu-deploy, ucu-port).
# Dot-source it; it defines functions only.

$script:UcuRepo = 'BATTLETECH-Unofficial-Community-Update/BattleTech-UCU'
$script:TaskFolder = '\MindAttic\Scheduler\BattletechUCU\'
$script:StateDir = Join-Path $env:LOCALAPPDATA 'MindAttic\BattletechUCU'
$script:SharedRepoName = 'Mods.BattletechUCU.Shared'

function Get-WatchLogPath { Join-Path $script:StateDir 'ucu-watch.log' }

function Write-WatchLog([string]$Message) {
    New-Item -ItemType Directory -Force $script:StateDir | Out-Null
    $line = '{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}' -f (Get-Date), (Split-Path $MyInvocation.PSCommandPath -Leaf), $Message
    Write-Host $line
    # A reader holding the log open (a tail, an editor) must never stop a step: retry briefly, then go on without it.
    for ($i = 0; $i -lt 10; $i++) {
        try { [IO.File]::AppendAllText((Get-WatchLogPath), $line + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false))); return }
        catch { Start-Sleep -Milliseconds 300 }
    }
}

# --- repos ----------------------------------------------------------------------------------------
# Shared first, then every mod in tools\mods.json. Each is found by its csproj (or, for Shared, build\Mod.targets)
# among the folders beside Shared, whatever the local folder is called.

function Get-WorkspaceDir { Split-Path (Split-Path $PSScriptRoot -Parent) -Parent }

function Get-McRepos {
    $names = @($script:SharedRepoName) + @((Get-Content -LiteralPath (Join-Path $PSScriptRoot 'mods.json') -Raw | ConvertFrom-Json).mods)
    $ws = Get-WorkspaceDir
    foreach ($name in $names) {
        $dir = if ($name -eq $script:SharedRepoName) { Split-Path $PSScriptRoot -Parent }
               else { Get-ChildItem -LiteralPath $ws -Directory | Where-Object { Test-Path (Join-Path $_.FullName "$name.csproj") } | Select-Object -First 1 -ExpandProperty FullName }
        if (-not $dir) { throw "no local checkout of $name beside Shared in $ws (clone it there)" }
        [pscustomobject]@{ Name = $name; Dir = $dir; IsShared = ($name -eq $script:SharedRepoName) }
    }
}

# --- versions -------------------------------------------------------------------------------------

# UCU's newest full release ("Latest" on GitHub; pre-releases such as the 3.0 previews are never latest).
function Get-LatestUcuRelease {
    $r = Invoke-RestMethod -Uri "https://api.github.com/repos/$script:UcuRepo/releases/latest" `
        -Headers @{ 'User-Agent' = 'BattletechUCU-UcuWatch'; 'Accept' = 'application/vnd.github+json' } -TimeoutSec 60
    if ($r.prerelease) { throw "GitHub's latest release $($r.tag_name) is a pre-release" }
    ConvertTo-UcuVersion $r.tag_name
}

function ConvertTo-UcuVersion([string]$Tag) {
    $v = $Tag.Trim() -replace '^v', ''
    if ($v -notmatch '^\d+\.\d+\.\d+-\w+$') { throw "unexpected UCU version '$Tag'" }
    $v
}

# The launcher writes the installed release to BattleTech_Data\build-label.txt.
function Get-InstalledUcuVersion([string]$GameDir) {
    $label = Join-Path $GameDir 'BattleTech_Data\build-label.txt'
    if (-not (Test-Path -LiteralPath $label)) { throw "no UCU install at $GameDir ($label is missing)" }
    ConvertTo-UcuVersion (Get-Content -LiteralPath $label -TotalCount 1)
}

function Update-Origin([string]$RepoDir) {
    & git -C $RepoDir fetch origin --prune --quiet
    if ($LASTEXITCODE -ne 0) { throw "git fetch failed in $RepoDir" }
}

# The UCU release a repo is built for on origin/main (TARGET_VERSION.txt), or $null if it has none there yet.
function Get-ModTargetVersion([string]$RepoDir) {
    # git writes progress to stderr; under 'Stop', Windows PowerShell turns redirected stderr into an error. Exit codes decide.
    $ErrorActionPreference = 'Continue'
    $text = & git -C $RepoDir show 'origin/main:TARGET_VERSION.txt' 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    ConvertTo-UcuVersion (@($text)[0])
}

function Get-OriginHead([string]$RepoDir) {
    $h = & git -C $RepoDir rev-parse --verify --quiet 'refs/remotes/origin/main'
    if ($LASTEXITCODE -ne 0) { return $null }
    "$h".Trim()
}

function Test-RemoteBranch([string]$RepoDir, [string]$Branch) {
    & git -C $RepoDir rev-parse --verify --quiet "refs/remotes/origin/$Branch" | Out-Null
    $LASTEXITCODE -eq 0
}

function Test-GameRunning { [bool](Get-Process -Name BattleTech -ErrorAction SilentlyContinue) }

# --- work folders ---------------------------------------------------------------------------------
# A fresh set of git worktrees of every repo, side by side under one folder named after the repos (so each mod finds
# ..\Mods.BattletechUCU.Shared), made from origin/main. The owner's own checkouts are never touched.

function New-WorkSet([string]$Label, [string]$Branch) {
    # git writes progress to stderr; under 'Stop', Windows PowerShell turns redirected stderr into an error. Exit codes decide.
    $ErrorActionPreference = 'Continue'
    $root = Join-Path $script:StateDir "work\$Label"
    Remove-WorkSet $Label
    New-Item -ItemType Directory -Force $root | Out-Null
    foreach ($r in Get-McRepos) {
        Update-Origin $r.Dir
        if (-not (Get-OriginHead $r.Dir)) { Write-WatchLog "$($r.Name) has nothing on origin/main yet: left out"; continue }
        $path = Join-Path $root $r.Name
        if ($Branch) { & git -C $r.Dir worktree add -B $Branch $path origin/main 2>&1 | Out-Null }
        else { & git -C $r.Dir worktree add --detach $path origin/main 2>&1 | Out-Null }
        if ($LASTEXITCODE -ne 0) { throw "git worktree add failed for $($r.Name)" }
        [pscustomobject]@{ Name = $r.Name; Dir = $path; Home = $r.Dir; IsShared = $r.IsShared }
    }
}

function Remove-WorkSet([string]$Label) {
    # git writes progress to stderr; under 'Stop', Windows PowerShell turns redirected stderr into an error. Exit codes decide.
    $ErrorActionPreference = 'Continue'
    $root = Join-Path $script:StateDir "work\$Label"
    foreach ($r in Get-McRepos) {
        $path = Join-Path $root $r.Name
        if (Test-Path -LiteralPath $path) { & git -C $r.Dir worktree remove --force $path 2>$null | Out-Null }
        & git -C $r.Dir worktree prune 2>$null
    }
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}

# Builds (and with -Deploy installs) one mod of a work set; returns $true when it built.
function Invoke-ModBuild($Repo, [string]$GameDir, [string]$Log, [switch]$Deploy) {
    $shared = Join-Path (Split-Path $Repo.Dir -Parent) $script:SharedRepoName
    $argv = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $shared 'tools\build-mod.ps1'), '-ModDir', $Repo.Dir, '-GameDir', $GameDir, '-NoPause')
    if (-not $Deploy) { $argv += '-NoDeploy' }
    & powershell.exe @argv *>&1 | Add-Content -LiteralPath $Log -Encoding utf8
    $LASTEXITCODE -eq 0
}

function Invoke-ModTests($Repo, [string]$GameDir, [string]$Log) {
    $shared = Join-Path (Split-Path $Repo.Dir -Parent) $script:SharedRepoName
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $shared 'tools\test-mod.ps1') -ModDir $Repo.Dir -GameDir $GameDir *>&1 |
        Add-Content -LiteralPath $Log -Encoding utf8
    $LASTEXITCODE -eq 0
}

# The version in a mod's installed mod.json (<GameDir>\Mods\<repo>.<UCU release>\mod.json, or an older install's
# <GameDir>\Mods\<repo>\mod.json), or $null when it isn't installed. More than one folder: the newest.
function Get-DeployedVersion([string]$GameDir, [string]$Name) {
    $mods = Join-Path $GameDir 'Mods'
    if (-not (Test-Path -LiteralPath $mods)) { return $null }
    $escaped = [regex]::Escape($Name)
    $dir = Get-ChildItem -LiteralPath $mods -Directory | Where-Object { $_.Name -match "^$escaped(\.\d.*)?$" -and (Test-Path -LiteralPath (Join-Path $_.FullName 'mod.json')) } |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $dir) { return $null }
    $json = Join-Path $dir.FullName 'mod.json'
    try { (Get-Content -LiteralPath $json -Raw | ConvertFrom-Json).Version } catch { $null }
}

# --- state ----------------------------------------------------------------------------------------
# { "<step>": { "version": "2.4.4-5B", "attempts": 1, "lastAttempt": "...", "notified": false, "failed": false },
#   "deployed": { "<repo>": "<origin/main commit last deployed by the watch>" } }

function Get-StatePath { Join-Path $script:StateDir 'ucu-watch.json' }

function Read-WatchState {
    $path = Get-StatePath
    $state = @{ deployed = @{} }
    if (Test-Path -LiteralPath $path) {
        $json = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        foreach ($p in $json.PSObject.Properties) {
            if ($p.Name -eq 'deployed') { foreach ($d in $p.Value.PSObject.Properties) { $state.deployed[$d.Name] = $d.Value }; continue }
            $state[$p.Name] = @{ version = $p.Value.version; attempts = [int]$p.Value.attempts; lastAttempt = $p.Value.lastAttempt; notified = [bool]$p.Value.notified; failed = [bool]$p.Value.failed }
        }
    }
    $state
}

function Save-WatchState($State) {
    New-Item -ItemType Directory -Force $script:StateDir | Out-Null
    $tmp = (Get-StatePath) + '.tmp'
    ($State | ConvertTo-Json -Depth 4) | Set-Content -LiteralPath $tmp -Encoding utf8
    Move-Item -LiteralPath $tmp -Destination (Get-StatePath) -Force
}

function Get-Step($State, [string]$Step, [string]$Version) {
    if (-not $State.ContainsKey($Step) -or $State[$Step].version -ne $Version) {
        $State[$Step] = @{ version = $Version; attempts = 0; lastAttempt = $null; notified = $false; failed = $false }
    }
    $State[$Step]
}

function Get-StepAttempts($State, [string]$Step, [string]$Version) { (Get-Step $State $Step $Version).attempts }

# Called by the step script itself when it really tries (not when it bails out because the game is open).
function Register-StepAttempt([string]$Step, [string]$Version) {
    $state = Read-WatchState
    $s = Get-Step $state $Step $Version
    $s.attempts++
    $s.lastAttempt = (Get-Date).ToString('o')
    Save-WatchState $state
}

function Set-StepFailed([string]$Step, [string]$Version) {
    $state = Read-WatchState
    (Get-Step $state $Step $Version).failed = $true
    Save-WatchState $state
}

function Set-Deployed([string]$Name, [string]$Commit) {
    $state = Read-WatchState
    $state.deployed[$Name] = $Commit
    Save-WatchState $state
}

# Busy = its one-shot task is still waiting to fire or running, and it started less than $Hours ago.
function Test-StepBusy([string]$Step, [int]$Hours) {
    $name = Get-StepTaskName $Step
    $task = Get-ScheduledTask -TaskPath $script:TaskFolder -TaskName $name -ErrorAction SilentlyContinue
    if (-not $task) { return $false }
    $info = Get-ScheduledTaskInfo -InputObject $task
    if ($task.State -eq 'Running') {
        if ($info.LastRunTime -and $info.LastRunTime -gt (Get-Date).AddHours(-$Hours)) { return $true }
        Stop-ScheduledTask -InputObject $task -ErrorAction SilentlyContinue   # hung past its time
        return $false
    }
    [bool]($info.NextRunTime -and $info.NextRunTime -gt (Get-Date))
}

# A step queued for UCU $Version does nothing once $Version is no longer UCU's latest release (the watch has moved on;
# running it would install an older UCU or move the mods back to an older release). Logs why and returns $true.
function Test-StepStale([string]$Step, [string]$Version) {
    $latest = Get-LatestUcuRelease
    if ($latest -eq $Version) { return $false }
    Write-WatchLog "$Step for UCU $Version is stale (UCU's latest release is $latest): nothing done; the watch queues what is needed now"
    $true
}

function Get-StepTaskName([string]$Step) { @{ update = 'UcuUpdate'; bump = 'UcuBump'; port = 'UcuPort'; deploy = 'UcuDeploy' }[$Step] }

# --- jobs -----------------------------------------------------------------------------------------

# A one-shot task under \MindAttic\Scheduler\BattletechUCU\, run hidden through conhost --headless like every
# Scheduler job, a minute from now. Re-registering replaces the previous one-shot of the same name.
# It expires an hour after its start time and is then deleted: a missed one-shot never fires days later for an old
# release (UcuPort for 2.4.5-5B, queued 2026-12-10, fired 2026-12-13 when the mods were long on 2.4.7-5B). The next
# watch queues it again if it is still needed.
function Register-OneShotJob([string]$Name, [string]$CommandLine, [string]$Description, [TimeSpan]$TimeLimit) {
    $action = New-ScheduledTaskAction -Execute 'conhost.exe' -Argument "--headless $CommandLine"
    $at = (Get-Date).AddMinutes(1)
    $trigger = New-ScheduledTaskTrigger -Once -At $at
    $trigger.EndBoundary = $at.AddHours(1).ToString('s')
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -MultipleInstances IgnoreNew -ExecutionTimeLimit $TimeLimit -DeleteExpiredTaskAfter ([TimeSpan]::FromDays(1))
    Register-ScheduledTask -TaskPath $script:TaskFolder -TaskName $Name -Action $action -Trigger $trigger -Settings $settings `
        -Description "$Description (one-shot, made by Mods.BattletechUCU.Shared\tools\ucu-watch.ps1)" -Force | Out-Null
}

function Start-StepJob($State, [string]$Step, [string]$Version, [string]$Script, [string]$ExtraArgs, [int]$Hours) {
    $null = Get-Step $State $Step $Version
    $cmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot $Script)`" $ExtraArgs"
    Register-OneShotJob (Get-StepTaskName $Step) $cmd "BattletechUCU: $Step for UCU $Version" ([TimeSpan]::FromHours($Hours))
    Write-WatchLog "scheduled $(Get-StepTaskName $Step) ($Step for UCU $Version)"
}

# --- owner notices --------------------------------------------------------------------------------

function Send-OwnerNotice([string]$Message) {
    Write-WatchLog "notice: $Message"
    $psst = Join-Path $(if ($env:MINDATTIC_RELEASE) { $env:MINDATTIC_RELEASE } else { 'R:\Apps\' }) 'MindAttic.Psst\psst.exe'
    if (Test-Path -LiteralPath $psst) {
        try { & $psst test $Message | Out-Null } catch { Write-WatchLog "psst failed: $($_.Exception.Message)" }
    } else { Write-WatchLog "psst not found at $psst; the notice is only in this log" }
}

function Send-OwnerNoticeOnce($State, [string]$Step, [string]$Version, [string]$Message) {
    $s = Get-Step $State $Step $Version
    if ($s.notified) { return }
    Send-OwnerNotice $Message
    $s.notified = $true
}

function New-StepLog([string]$Kind, [string]$Version) {
    $dir = Join-Path $script:StateDir 'logs'
    New-Item -ItemType Directory -Force $dir | Out-Null
    Join-Path $dir ("$Kind-$Version-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
}

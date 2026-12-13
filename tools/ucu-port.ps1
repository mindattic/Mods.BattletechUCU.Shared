# Ports the BattletechUCU mods to a new UCU release with Claude Code, headless, when the plain bump (ucu-bump.ps1)
# found that code has to change. Started by the one-shot job UcuPort. It works in a fresh work set of worktrees, every
# repo on branch auto/ucu-<Version> made from origin/main (the owner's checkouts are never touched), and follows
# tools\ucu-port-prompt.md. The result is a pushed branch and a pull request in each repo it changed; main is only ever
# changed by the owner merging them. The next watch then deploys (ucu-deploy.ps1).
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Previous,
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ucu-common.ps1')

$branch = "auto/ucu-$Version"
$label = "port-$Version"
try {
    if (Test-GameRunning) { Write-WatchLog "BATTLETECH is running: the port to $Version waits for the next watch (the build deploys into the game)"; exit 3 }
    if (Test-StepStale 'port' $Version) { exit 0 }
    $repos = @(Get-McRepos)
    foreach ($r in $repos) { Update-Origin $r.Dir }
    if (-not @($repos | Where-Object { (Get-ModTargetVersion $_.Dir) -ne $Version })) {
        Write-WatchLog "port to ${Version}: every repo is already on it on origin/main (the bump went through); nothing done"; exit 0
    }
    Register-StepAttempt 'port' $Version
    $log = New-StepLog 'ucu-port' $Version
    # A fresh work set each attempt: a failed attempt's half-done edits never leak into the next one.
    $set = @(New-WorkSet $label $branch)
    $root = Split-Path $set[0].Dir -Parent
    $shared = ($set | Where-Object IsShared).Dir

    $prompt = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ucu-port-prompt.md') -Raw).
        Replace('{{VERSION}}', $Version).Replace('{{PREVIOUS}}', $Previous).Replace('{{GAMEDIR}}', $GameDir).
        Replace('{{WORKROOT}}', $root).Replace('{{SHARED}}', $shared).Replace('{{BRANCH}}', $branch).
        Replace('{{REPOS}}', (($set | ForEach-Object { "- $($_.Name): $($_.Dir)" }) -join "`n"))

    $claude = (Get-Command claude -ErrorAction Stop).Source
    Write-WatchLog "porting the mods $Previous -> $Version in $root (log: $log)"
    Push-Location $shared
    try {
        # Unattended: no one is there to approve tool calls. The run is confined to its own worktrees and branch by
        # the prompt, and it can never reach main (the prompt forbids it, and the watch only reads main).
        & $claude -p $prompt --add-dir $root --permission-mode bypassPermissions --output-format text *>&1 | Out-File -LiteralPath $log -Encoding utf8
        $code = $LASTEXITCODE
    } finally { Pop-Location }
    Write-WatchLog "Claude finished the port run with exit $code"
    $pushed = @($set | Where-Object { Update-Origin $_.Home; Test-RemoteBranch $_.Home $branch })
    if ($pushed.Count -gt 0) { Write-WatchLog "pushed $branch in $(($pushed.Name) -join ', ')" }
    else { Write-WatchLog "no $branch on origin after the run: the next watch retries (see $log)" }
    Remove-WorkSet $label
    & (Join-Path $PSScriptRoot 'ucu-watch.ps1') -GameDir $GameDir
    exit 0
}
catch {
    Write-WatchLog "port FAILED: $($_.Exception.Message)"
    exit 1
}

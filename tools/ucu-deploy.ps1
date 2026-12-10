# Installs every BattletechUCU mod from origin/main into the game. Started by the one-shot job UcuDeploy when origin/main
# of a mod moved since the watch last deployed it (a merged port or any push), so the game always runs the newest dist.
# Exit codes: 0 done, 3 the game is running (retried next watch), 1 error.
param([string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ucu-common.ps1')

$label = 'deploy'
try {
    if (Test-GameRunning) { Write-WatchLog 'BATTLETECH is running: the deploy waits for the next watch'; exit 3 }
    $version = Get-InstalledUcuVersion $GameDir
    $log = New-StepLog 'ucu-deploy' $version
    $set = @(New-WorkSet $label $null)
    foreach ($r in $set | Where-Object { -not $_.IsShared }) {
        if (Invoke-ModBuild $r $GameDir $log -Deploy) { Set-Deployed $r.Name ((& git -C $r.Dir rev-parse HEAD) | Out-String).Trim(); Write-WatchLog "deployed $($r.Name) from origin/main" }
        else { Write-WatchLog "deploy failed: $($r.Name) (see $log)" }
    }
    Remove-WorkSet $label
    exit 0
}
catch {
    Write-WatchLog "deploy FAILED: $($_.Exception.Message)"
    try { Remove-WorkSet $label } catch { }
    exit 1
}

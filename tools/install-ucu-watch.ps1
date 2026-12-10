# Registers the nightly UCU watch as \MindAttic\Scheduler\MechCommander\UcuWatch (once a day after midnight, -At), run
# hidden through conhost --headless like every MindAttic.Scheduler job. The MechCommander subfolder is a
# runtime owner folder, which MindAttic.Scheduler's install.ps1 leaves alone. Idempotent: run it again any time.
# -Remove unregisters the watch and its one-shot jobs.
param(
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU',
    # Time of day the watch runs. Only after midnight (owner's rule); a night the PC is off is skipped, not run late.
    [string]$At = '00:30',
    [switch]$Remove
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ucu-common.ps1')

if ($Remove) {
    Get-ScheduledTask -TaskPath $script:TaskFolder -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false
    Write-Host "Removed every task in $script:TaskFolder"
    return
}

# The watch used to live in SeamlessCoop (\MindAttic\Scheduler\SeamlessCoop\): remove those tasks.
Get-ScheduledTask -TaskPath '\MindAttic\Scheduler\SeamlessCoop\' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false

$watch = Join-Path $PSScriptRoot 'ucu-watch.ps1'
$action = New-ScheduledTaskAction -Execute 'conhost.exe' `
    -Argument "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$watch`" -GameDir `"$GameDir`""
$nightly = New-ScheduledTaskTrigger -Daily -At ([datetime]::ParseExact($At, 'HH:mm', $null))
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 15)
Register-ScheduledTask -TaskPath $script:TaskFolder -TaskName 'UcuWatch' -Action $action -Trigger $nightly -Settings $settings `
    -Description 'MechCommander: nightly check that UCU and every MechCommander mod (Shared tools\mods.json) are on UCU''s newest release and installed; updates UCU, bumps, tests, pushes and deploys the mods, or ports them on a branch with pull requests when code must change (Mods.BattletechUCU.MechCommander.Shared\tools\ucu-watch.ps1).' -Force | Out-Null
Write-Host "Registered ${script:TaskFolder}UcuWatch (daily at $At). Log: $(Get-WatchLogPath)"

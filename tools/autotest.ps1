# The unattended co-op self test (src\Coop\Patches\AutoTest.cs): starts BATTLETECH UCU, which loads the newest ship
# save and the newest battle save (any mode), runs every co-op check with Impersonate Player as Players 2-4, wins the battles,
# writes a report and quits. Then prints the report.
#   tools\autotest.ps1 [-GameDir <BATTLETECH-UCU folder>] [-TimeoutMinutes 60]
# Needs CampaignCoop and/or CareerCoop deployed, Steam running, and the game closed. It never saves.
param(
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU',
    [int]$TimeoutMinutes = 60
)
$ErrorActionPreference = 'Stop'
if (Get-Process BattleTech -ErrorAction SilentlyContinue) { Write-Host 'BATTLETECH is running: close it first.' -ForegroundColor Red; exit 1 }
$dir = Join-Path $env:LOCALAPPDATA 'MindAttic\BattletechUCU'
New-Item -ItemType Directory -Force $dir | Out-Null
$report = Join-Path $dir 'autotest-report.txt'
Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
Set-Content -LiteralPath (Join-Path $dir 'autotest.request') -Value '1' -Encoding ascii
$exe = Join-Path $GameDir 'BattleTech.exe'
Write-Host "Starting $exe for the self test; up to $TimeoutMinutes minutes"
$p = Start-Process -FilePath $exe -WorkingDirectory $GameDir -PassThru
$deadline = (Get-Date).AddMinutes($TimeoutMinutes)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 10
    $p.Refresh()
    if ($p.HasExited -and -not (Get-Process BattleTech -ErrorAction SilentlyContinue)) { break }
}
if (Get-Process BattleTech -ErrorAction SilentlyContinue) {
    Write-Host "Still running after $TimeoutMinutes minutes: stopping the game it started." -ForegroundColor Yellow
    Get-Process BattleTech | Where-Object { $_.StartTime -ge $p.StartTime.AddSeconds(-5) } | Stop-Process -Force
}
Remove-Item -LiteralPath (Join-Path $dir 'autotest.request') -ErrorAction SilentlyContinue
if (-not (Test-Path -LiteralPath $report)) { Write-Host 'No report: see the co-op mod log (AUTOTEST lines).' -ForegroundColor Red; exit 1 }
$lines = Get-Content -LiteralPath $report
$lines | ForEach-Object { if ($_ -like 'FAIL*') { Write-Host $_ -ForegroundColor Red } elseif ($_ -like 'SKIP*') { Write-Host $_ -ForegroundColor Yellow } else { Write-Host $_ } }
if ($lines | Where-Object { $_ -like 'FAIL*' }) { exit 1 }
exit 0

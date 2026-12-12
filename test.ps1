# Shared's whole check: runs Shared's own tests (the common code every mod compiles in), then builds every mod in
# tools\mods.json and runs its tests (or checks its package).
# Usage: .\test.ps1   or   .\test.ps1 -GameDir "E:\Games\BATTLETECH-UCU"   (-NoDeploy: build without installing)
param([string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU', [switch]$NoDeploy)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\ucu-common.ps1')
$failed = @()
dotnet test (Join-Path $PSScriptRoot 'tests') -nologo
if ($LASTEXITCODE -ne 0) { $failed += 'Shared (tests)' }
foreach ($r in Get-McRepos | Where-Object { -not $_.IsShared }) {
    Write-Host "=== $($r.Name)" -ForegroundColor Cyan
    $argv = @('-ModDir', $r.Dir, '-GameDir', $GameDir, '-NoPause')
    if ($NoDeploy) { $argv += '-NoDeploy' }
    & (Join-Path $PSScriptRoot 'tools\build-mod.ps1') @argv
    if ($LASTEXITCODE -ne 0) { $failed += "$($r.Name) (build)"; continue }
    & (Join-Path $PSScriptRoot 'tools\test-mod.ps1') -ModDir $r.Dir -GameDir $GameDir
    if ($LASTEXITCODE -ne 0) { $failed += "$($r.Name) (tests)" }
}
if ($failed.Count) { Write-Host ("FAILED: " + ($failed -join ', ')) -ForegroundColor Red; exit 1 }
Write-Host 'Every BattletechUCU mod built and passed its tests.' -ForegroundColor Green
exit 0

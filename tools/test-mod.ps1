# Runs the tests for one built MechCommander mod. A mod with a tests\ folder runs its own tests; the co-op mods
# (CampaignCoop, CareerCoop) have none, because their code is Shared's: Shared's tests run with MOD_REPO set to the mod.
#   tools\test-mod.ps1 -ModDir <mod repo> [-GameDir <BATTLETECH-UCU folder>]
param(
    [Parameter(Mandatory)][string]$ModDir,
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU'
)
$ErrorActionPreference = 'Stop'
$ModDir = (Resolve-Path $ModDir).Path
$env:UCU_DIR = $GameDir
$env:MOD_REPO = $ModDir
Remove-Item Env:MOD_DLL -ErrorAction SilentlyContinue
$code = 0
# A co-op mod (CampaignCoop / CareerCoop) has no tests\ of its own: its code and tests are Shared's.
if (-not (Test-Path (Join-Path $ModDir 'tests'))) {
    dotnet test (Join-Path $PSScriptRoot '..\tests') -nologo
    $code = $LASTEXITCODE
} else {
    dotnet test (Join-Path $ModDir 'tests') -nologo
    $code = $LASTEXITCODE
}
exit $code

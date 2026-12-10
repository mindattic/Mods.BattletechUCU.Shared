# Builds this mod and installs it into UCU's Mods folder, in its own folder (Mods\<mod name>).
# Run: right-click > Run with PowerShell, or in a terminal:  .\build.ps1
# Other UCU folder:  .\build.ps1 -GameDir "E:\SteamLibrary\steamapps\common\BATTLETECH-UCU"
# -NoPause skips the "Press Enter" prompt; -NoDeploy only builds (and writes dist\).
# The build uses the MechCommander Shared repo beside this one; it is cloned there if missing.
param(
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU',
    [switch]$NoDeploy,
    [switch]$NoPause
)
$ErrorActionPreference = 'Stop'
$shared = Join-Path (Split-Path $PSScriptRoot -Parent) 'Mods.BattletechUCU.MechCommander.Shared'
if (-not (Test-Path (Join-Path $shared 'tools\build-mod.ps1'))) {
    Write-Host "Getting MechCommander Shared into $shared"
    git clone https://github.com/mindattic/Mods.BattletechUCU.MechCommander.Shared.git $shared
    if ($LASTEXITCODE -ne 0) { Write-Host 'Could not get Shared. Install git, or clone it beside this folder.' -ForegroundColor Red; exit 1 }
}
& (Join-Path $shared 'tools\build-mod.ps1') -ModDir $PSScriptRoot -GameDir $GameDir -NoDeploy:$NoDeploy -NoPause:$NoPause
exit $LASTEXITCODE

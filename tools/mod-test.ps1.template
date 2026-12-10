# Builds this mod (and installs it into the game), then runs its tests: the rule tests, every patch target checked
# against UCU's Assembly-CSharp.dll, and the package checks (versions, dist zip).
# Usage: .\test.ps1   or   .\test.ps1 -GameDir "E:\Games\BATTLETECH-UCU"
param([string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU', [switch]$NoDeploy)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1') -GameDir $GameDir -NoPause -NoDeploy:$NoDeploy
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$shared = Join-Path (Split-Path $PSScriptRoot -Parent) 'Mods.BattletechUCU.MechCommander.Shared'
& (Join-Path $shared 'tools\test-mod.ps1') -ModDir $PSScriptRoot -GameDir $GameDir
exit $LASTEXITCODE

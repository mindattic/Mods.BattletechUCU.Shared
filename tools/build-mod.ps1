# Builds one BattletechUCU mod (its csproj imports Shared's build\Mod.targets), writes its dist zip, and installs it
# into <GameDir>\Mods\<mod name>. Every mod's build.ps1 calls this.
#   tools\build-mod.ps1 -ModDir <mod repo> [-GameDir <BATTLETECH-UCU folder>] [-Game3Dir <BATTLETECH-UCU-U7 folder>] [-NoDeploy] [-NoPause]
# -Game3Dir: for a mod that installs into UCU 3.x too (SeamlessCoop): passed to the build as the Game3Dir property; a mod
# that doesn't use it ignores it (MBUS-T19).
param(
    [Parameter(Mandatory)][string]$ModDir,
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU',
    [string]$Game3Dir,
    [switch]$NoDeploy,
    [switch]$NoPause
)
$ErrorActionPreference = 'Stop'

function Done([int]$code) {
    # Keep the window open so the result can be read when started by double-click / Run with PowerShell.
    if (-not $NoPause) { Read-Host 'Press Enter to close' | Out-Null }
    exit $code
}

$project = Get-ChildItem -LiteralPath $ModDir -Filter '*.csproj' | Select-Object -First 1
if (-not $project) { Write-Host "No mod project in $ModDir" -ForegroundColor Red; Done 1 }
$name = $project.BaseName
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host 'The .NET SDK is not installed. Get it from https://dotnet.microsoft.com/download and run this again.' -ForegroundColor Red
    Done 1
}
if (-not (Test-Path (Join-Path $GameDir 'BattleTech_Data\Managed\Assembly-CSharp.dll'))) {
    Write-Host "No UCU install found at: $GameDir" -ForegroundColor Red
    Write-Host 'Run again with -GameDir "<your BATTLETECH-UCU folder>".'
    Done 1
}
if (-not $NoDeploy -and (Get-Process -Name BattleTech -ErrorAction SilentlyContinue)) {
    Write-Host 'BATTLETECH is running. Close the game first, then run this again.' -ForegroundColor Red
    Done 1
}

$target = if ($NoDeploy) { 'Build' } else { 'Deploy' }
Write-Host "Building $name"
$extra = @(); if ($Game3Dir) { $extra += "-p:Game3Dir=$Game3Dir" }
& dotnet build $project.FullName "-t:$target" -c Release "-p:GameDir=$GameDir" @extra -nologo -v:minimal
if ($LASTEXITCODE -ne 0) { Write-Host 'Build failed. See the errors above.' -ForegroundColor Red; Done $LASTEXITCODE }

Write-Host "Mod zip: $(Join-Path $ModDir 'dist')" -ForegroundColor Green
if (-not $NoDeploy) {
    Write-Host 'Done. Start UCU with mods; the mod log is in' -ForegroundColor Green
    # A mod installs into Mods\<name> (SeamlessCoop from v50, AutoPlay) or Mods\<name>.<release>: name the one that is there.
    $release = (Get-Content -LiteralPath (Join-Path $ModDir 'TARGET_VERSION.txt') -TotalCount 1).Trim()
    $folder = Join-Path $GameDir "Mods\$name"
    if (-not (Test-Path -LiteralPath $folder)) { $folder = Join-Path $GameDir "Mods\$name.$release" }
    Write-Host "  $folder\$name.log"
}
Done 0

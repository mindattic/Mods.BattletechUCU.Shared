# Run by build\Mod.targets' Deploy before it installs a mod into <ModsDir>\<Keep> (<ModName>.<UCU release>).
# Every other folder of the same mod, <ModName> or <ModName>.<another release>, hands the player's own data to the new
# folder (imported\: BattleMechs' imported Mechs; modstate.json: ModTek's on/off state), newest folder first, and is
# then removed, so the game never loads two copies of the mod.
param(
    [Parameter(Mandatory)][string]$ModsDir,
    [Parameter(Mandatory)][string]$ModName,
    [Parameter(Mandatory)][string]$Keep
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ModsDir)) { exit 0 }
$target = Join-Path $ModsDir $Keep
$escaped = [regex]::Escape($ModName)
$others = @(Get-ChildItem -LiteralPath $ModsDir -Directory |
    Where-Object { $_.Name -ne $Keep -and $_.Name -match "^$escaped(\.\d.*)?$" } |
    Sort-Object LastWriteTime -Descending)
foreach ($old in $others) {
    foreach ($item in 'imported', 'modstate.json') {
        $from = Join-Path $old.FullName $item
        $to = Join-Path $target $item
        if ((Test-Path -LiteralPath $from) -and -not (Test-Path -LiteralPath $to)) {
            New-Item -ItemType Directory -Force $target | Out-Null
            Move-Item -LiteralPath $from -Destination $to
            Write-Host "  kept $item from $($old.Name)"
        }
    }
    Remove-Item -LiteralPath $old.FullName -Recurse -Force
    Write-Host "  removed $($old.Name)"
}
exit 0

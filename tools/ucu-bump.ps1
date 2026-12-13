# Moves every BattletechUCU repo to a new UCU release when no code has to change. Started by the one-shot job UcuBump.
# In a fresh work set of origin/main (the owner's checkouts are never touched): sets TARGET_VERSION.txt (and each mod's
# mod.json Version) to -Version, builds every mod, runs every test. All green -> commits each repo with its new dist
# zip, pushes to main, and deploys every mod into the game. Anything red -> nothing is pushed; the bump is marked failed
# and the next watch starts the Claude port (ucu-port.ps1), which works on a branch and opens pull requests.
# Exit codes: 0 pushed and deployed, 2 tests or build failed (port next), 3 the game is running (retried next watch), 1 error.
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ucu-common.ps1')

$label = "bump-$Version"
try {
    if (Test-GameRunning) { Write-WatchLog "BATTLETECH is running: the bump to $Version waits for the next watch (it deploys into the game)"; exit 3 }
    if (Test-StepStale 'bump' $Version) { exit 0 }
    if ((Get-InstalledUcuVersion $GameDir) -ne $Version) { throw "UCU $Version is not installed; the watch updates UCU first" }
    Register-StepAttempt 'bump' $Version
    $log = New-StepLog 'ucu-bump' $Version
    Write-WatchLog "bumping every mod to UCU $Version (log: $log)"
    $set = @(New-WorkSet $label $null)

    foreach ($r in $set) {
        $tv = Join-Path $r.Dir 'TARGET_VERSION.txt'
        # @(...) around the whole if: an if expression unrolls a one-line array back into a plain string.
        $lines = @(if (Test-Path -LiteralPath $tv) { Get-Content -LiteralPath $tv } else { '' })
        $lines[0] = $Version
        [IO.File]::WriteAllLines($tv, [string[]]$lines)   # UTF-8 without a BOM: the build reads the first line as the version
        $mj = Join-Path $r.Dir 'mod.json'
        if (Test-Path -LiteralPath $mj) {
            $text = Get-Content -LiteralPath $mj -Raw
            $text = [regex]::Replace($text, '("Version"\s*:\s*")[^"]*(")', "`${1}$Version`${2}", 1)
            [IO.File]::WriteAllText($mj, $text)
        }
    }

    $ok = $true
    foreach ($r in $set | Where-Object { -not $_.IsShared }) {
        if (-not (Invoke-ModBuild $r $GameDir $log)) { Write-WatchLog "build failed: $($r.Name)"; $ok = $false; continue }
        if (-not (Invoke-ModTests $r $GameDir $log)) { Write-WatchLog "tests failed: $($r.Name)"; $ok = $false }
    }
    if (-not $ok) {
        Set-StepFailed 'bump' $Version
        Write-WatchLog "the bump to $Version needs code changes: the next watch starts the port (see $log)"
        Remove-WorkSet $label
        & (Join-Path $PSScriptRoot 'ucu-watch.ps1') -GameDir $GameDir
        exit 2
    }

    # Shared first: every mod is built from it.
    foreach ($r in $set) {
        & git -C $r.Dir add -A
        & git -C $r.Dir diff --cached --quiet
        if ($LASTEXITCODE -eq 0) { continue }
        & git -C $r.Dir commit -q -m "UCU $Version`n`nBuilt and tested for UCU $Version by the nightly BattletechUCU UCU watch (Shared tools\ucu-bump.ps1): no code changes were needed."
        if ($LASTEXITCODE -ne 0) { throw "commit failed in $($r.Name)" }
        & git -C $r.Dir push -q origin HEAD:main
        if ($LASTEXITCODE -ne 0) { throw "push to main failed in $($r.Name) (main moved?); the next watch retries" }
        Write-WatchLog "pushed $($r.Name) for UCU $Version"
    }

    foreach ($r in $set | Where-Object { -not $_.IsShared }) {
        if (Invoke-ModBuild $r $GameDir $log -Deploy) { Set-Deployed $r.Name ((& git -C $r.Dir rev-parse HEAD) | Out-String).Trim(); Write-WatchLog "deployed $($r.Name) $Version" }
        else { Write-WatchLog "deploy failed: $($r.Name) (see $log)" }
    }
    Remove-WorkSet $label
    Send-OwnerNotice "BattletechUCU: every mod is now built, tested, pushed and installed for UCU $Version."
    exit 0
}
catch {
    Write-WatchLog "bump FAILED: $($_.Exception.Message)"
    try { Remove-WorkSet $label } catch { }
    exit 1
}

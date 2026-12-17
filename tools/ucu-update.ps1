# Updates the UCU install to its newest release with UCU's own launcher, headless (--remote --dest), then
# runs ucu-watch.ps1 again so the mods' bump starts at once. Started by the one-shot job UcuUpdate.
# Exit codes: 0 updated, 3 the game is running (nothing done; the next nightly watch tries again), 1 failed.
param(
    [string]$GameDir = 'D:\Games\Steam\steamapps\common\BATTLETECH-UCU',
    [Parameter(Mandatory)][string]$Expected
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ucu-common.ps1')

try {
    if (Test-GameRunning) { Write-WatchLog "BATTLETECH is running: the update to $Expected waits for the next watch"; exit 3 }
    $before = Get-InstalledUcuVersion $GameDir
    if ($before -eq $Expected) { Write-WatchLog "UCU is already $Expected" }
    else {
        Register-StepAttempt 'update' $Expected
        $launcher = Join-Path $GameDir 'BattleTech UCU Launcher.exe'
        if (-not (Test-Path -LiteralPath $launcher)) { throw "the UCU launcher is missing: $launcher" }
        $log = Join-Path (Join-Path $script:StateDir 'logs') ("ucu-update-$Expected-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
        New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
        Write-WatchLog "updating UCU $before -> $Expected (launcher log: $log)"
        # The launcher finds BATTLETECH itself (Steam libraries, GOG registry), backs up the saves, keeps the
        # Mods folder, and downloads only the files that changed.
        # The release is named (github:<repo>@v<release>): a bare --remote takes GitHub's newest, which may be the other
        # line (3.x) and would go over this 2.x install.
        $p = Start-Process -FilePath $launcher -ArgumentList '--remote', "github:$script:UcuRepo@v$Expected", '--dest', "`"$GameDir`"" `
            -RedirectStandardOutput $log -RedirectStandardError "$log.err" -PassThru -NoNewWindow
        if (-not $p.WaitForExit([int][TimeSpan]::FromHours(2.5).TotalMilliseconds)) {
            Stop-Process -Id $p.Id -Force
            throw 'the launcher did not finish within 2.5 hours'
        }
        Get-Content -LiteralPath "$log.err" -ErrorAction SilentlyContinue | Add-Content -LiteralPath $log
        Remove-Item -LiteralPath "$log.err" -ErrorAction SilentlyContinue
        $after = Get-InstalledUcuVersion $GameDir
        if ($after -ne $Expected) { throw "after the launcher ran UCU is $after, not $Expected (see $log)" }
        Write-WatchLog "UCU is now $after"
    }
    & (Join-Path $PSScriptRoot 'ucu-watch.ps1') -GameDir $GameDir
    exit 0
}
catch {
    Write-WatchLog "UCU update FAILED: $($_.Exception.Message)"
    exit 1
}

# Runs the tests for one built BattletechUCU mod. A mod with a tests\ folder runs its own tests; the co-op mods
# (CampaignCoop, CareerCoop) have none, because their code is Shared's: Shared's tests run with MOD_REPO set to the mod.
# A mod with neither (Weapons, SkirmishCoop) gets its package checked: version, name and the dist zip's contents.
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
$csproj = Get-ChildItem -LiteralPath $ModDir -Filter *.csproj | Select-Object -First 1
$isCoop = $csproj -and ((Get-Content -LiteralPath $csproj.FullName -Raw) -match '<SharedParts>[^<]*\bCoop\b')
if (Test-Path (Join-Path $ModDir 'tests')) {
    # A mod with tests of its own (BattleLog) runs them.
    dotnet test (Join-Path $ModDir 'tests') -nologo
    $code = $LASTEXITCODE
} elseif ($isCoop) {
    # A co-op mod (CampaignCoop / CareerCoop) has no tests\ of its own: its code and tests are Shared's.
    dotnet test (Join-Path $PSScriptRoot '..\tests') -nologo
    $code = $LASTEXITCODE
} else {
    # A mod with neither (Weapons, SkirmishCoop for now): its package is checked. The co-op tests don't apply to it.
    $name = $csproj.BaseName
    $folder = "$name.$((Get-Content -LiteralPath (Join-Path $ModDir 'TARGET_VERSION.txt') -TotalCount 1).Trim())"  # the zip and the folder in it
    $problems = @()
    $version = (Get-Content -LiteralPath (Join-Path $ModDir 'TARGET_VERSION.txt') -TotalCount 1).Trim()
    $modJson = Get-Content -LiteralPath (Join-Path $ModDir 'mod.json') -Raw | ConvertFrom-Json
    if ($modJson.Version -ne $version) { $problems += "mod.json Version $($modJson.Version) is not TARGET_VERSION $version" }
    if ($modJson.Name -ne $name) { $problems += "mod.json Name $($modJson.Name) is not $name" }
    $zips = @(Get-ChildItem -LiteralPath (Join-Path $ModDir 'dist') -Filter *.zip -ErrorAction SilentlyContinue | ForEach-Object Name)
    if (($zips -join ',') -ne "$folder.zip") { $problems += "dist holds '$($zips -join ', ')', expected only $folder.zip" }
    else {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $ModDir "dist\$folder.zip"))
        try { $entries = @($zip.Entries | ForEach-Object FullName) } finally { $zip.Dispose() }
        foreach ($need in "$folder/$name.dll", "$folder/mod.json") { if ($entries -notcontains $need) { $problems += "the zip has no $need" } }
        if (@($entries | Where-Object { -not $_.StartsWith("$folder/") }).Count) { $problems += "the zip has files outside $folder/" }
    }
    if ($problems.Count) { $problems | ForEach-Object { Write-Host "FAIL $name package: $_" }; $code = 1 }
    else { Write-Host "Passed! $name package: $folder.zip holds $folder/$name.dll and mod.json at version $version"; $code = 0 }
}
exit $code

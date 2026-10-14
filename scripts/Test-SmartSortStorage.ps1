param(
    [Parameter(Mandatory = $true)][string]$TmlPath,
    [string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$tmlRoot = (Resolve-Path -LiteralPath $TmlPath).Path
if (-not $OutputRoot) { $OutputRoot = Join-Path $repoRoot '.test-output' }
New-Item -ItemType Directory -Force -Path $OutputRoot | Out-Null
$testRoot = (Resolve-Path -LiteralPath $OutputRoot).Path
$saves = Join-Path $testRoot 'saves'
$runtime = Join-Path $testRoot 'runtime'
$dotnet = Join-Path $tmlRoot 'dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { throw 'The bundled tModLoader .NET runtime was not found.' }
New-Item -ItemType Directory -Force -Path $runtime, (Join-Path $saves 'Mods') | Out-Null

Push-Location $tmlRoot
try {
    & $dotnet 'tModLoader.dll' -server -build (Join-Path $repoRoot 'SmartSortStorage') -tmlsavedirectory $saves
    if ($LASTEXITCODE -ne 0) { throw 'SmartSortStorage failed to compile.' }
    & $dotnet 'tModLoader.dll' -server -build (Join-Path $repoRoot 'tests\SmartSortStorageTests') -tmlsavedirectory $saves
    if ($LASTEXITCODE -ne 0) { throw 'The verification mod failed to compile.' }
}
finally { Pop-Location }

foreach ($file in @('tModLoader.dll', 'tModLoader.deps.json', 'tModLoader.runtimeconfig.json', 'tModLoader.runtimeconfig.dev.json')) {
    Copy-Item -LiteralPath (Join-Path $tmlRoot $file) -Destination $runtime -Force
}
foreach ($directory in @('Libraries', 'Content')) {
    $link = Join-Path $runtime $directory
    if (-not (Test-Path -LiteralPath $link)) {
        New-Item -ItemType Junction -Path $link -Target (Join-Path $tmlRoot $directory) | Out-Null
    }
}
Set-Content -LiteralPath (Join-Path $saves 'Mods\enabled.json') -Value '["SmartSortStorage", "SmartSortStorageTests"]' -Encoding UTF8
Push-Location $runtime
try {
    & $dotnet 'tModLoader.dll' -server -nosteam -tmlsavedirectory $saves
    if ($LASTEXITCODE -ne 0) { throw 'Verification failed; inspect saves\verification.txt and runtime\tModLoader-Logs.' }
    $report = Join-Path $saves 'verification.txt'
    if (-not (Test-Path -LiteralPath $report)) { throw 'Verification completed without a report.' }
    Get-Content -LiteralPath $report | Select-Object -Last 1
}
finally { Pop-Location }

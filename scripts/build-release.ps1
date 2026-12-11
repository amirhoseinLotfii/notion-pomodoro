# Notion Pomodoro release build script (Windows).
# Produces: dist\publish\NotionPomodoro.exe (portable), dist\NotionPomodoro-Setup-<version>.exe (installer),
# and .sha256 files for both. Runs the full automated test suite first.
#
# Usage:  pwsh scripts\build-release.ps1 [-SkipTests]

[CmdletBinding()]
param(
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$dotnet = "dotnet"
$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) was not found. Install it from https://jrsoftware.org/isdl.php and re-run."
}

function Invoke-Step {
    param([string]$Name, [scriptblock]$Action)
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE." }
}

if (-not $SkipTests) {
    Invoke-Step "Worker tests (node --test)" { Push-Location backend\notion-pomodoro-oauth-worker; npm test; Pop-Location }
    Invoke-Step "Worker typecheck" { Push-Location backend\notion-pomodoro-oauth-worker; npm run typecheck; Pop-Location }
    Invoke-Step "Contract tests (28 checks)" {
        dotnet run --project tests\NotionPomodoro.ContractTests -c Release
    }
    Invoke-Step "xUnit suite (tests\NotionPomodoro.Tests)" {
        dotnet test tests\NotionPomodoro.Tests -c Release --logger "console;verbosity=normal"
    }
}

New-Item -ItemType Directory -Force -Path dist | Out-Null
Remove-Item -Recurse -Force dist\publish -ErrorAction SilentlyContinue

Invoke-Step "Publish portable single-file EXE (win-x64, self-contained)" {
    dotnet publish NotionPomodoro.csproj -c Release -r win-x64 --self-contained true `
        /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true `
        /p:EnableCompressionInSingleFile=true /p:DebugType=None /p:DebugSymbols=false `
        -o dist\publish
}

Invoke-Step "Compile installer (Inno Setup 6)" {
    & $iscc installer\NotionPomodoro.iss
}

Write-Host "==> Writing SHA256 checksums" -ForegroundColor Cyan
$portable = "dist\publish\NotionPomodoro.exe"
$installer = Get-ChildItem dist\NotionPomodoro-Setup-*.exe | Sort-Object LastWriteTime -Descending | Select-Object -First 1
foreach ($artifact in @($portable, $installer.FullName)) {
    if (Test-Path $artifact) {
        $hash = (Get-FileHash $artifact -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $artifact)" | Set-Content -Encoding ASCII "$artifact.sha256"
        Write-Host "  $hash  $artifact"
    }
}

Write-Host "Release build complete. Artifacts are in dist\." -ForegroundColor Green

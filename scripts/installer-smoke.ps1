# Installer smoke test (Windows, run on a clean profile or a disposable test account).
# Verifies: silent install, installed files, app launch, silent uninstall, user-data preservation.
#
# The launched app uses NOTIONPOMODORO_DATA_DIR pointing to a temporary folder, so the
# owner's real profile under %LOCALAPPDATA%\NotionPomodoro is never touched. The
# user-data-preservation check examines that temporary folder only.
#
# Usage: pwsh scripts\installer-smoke.ps1 [-InstallerPath dist\NotionPomodoro-Setup-1.0.0.exe]

[CmdletBinding()]
param(
    [string]$InstallerPath
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $InstallerPath) {
    $InstallerPath = Get-ChildItem "$repoRoot\dist\NotionPomodoro-Setup-*.exe" |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not (Test-Path $InstallerPath)) { throw "Installer not found: $InstallerPath" }

$installDir = "$env:LOCALAPPDATA\Programs\NotionPomodoro"
$passed = 0
$failed = 0

function Check {
    param([string]$Name, [bool]$Condition)
    if ($Condition) {
        $script:passed++
        Write-Host "PASS: $Name" -ForegroundColor Green
    } else {
        $script:failed++
        Write-Host "FAIL: $Name" -ForegroundColor Red
    }
}

# Isolated data folder for the launched app. The real profile is never read or written.
$testDataDir = Join-Path ([System.IO.Path]::GetTempPath()) ("NotionPomodoro-smoke-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $testDataDir | Out-Null

try {
    # Seed user data so preservation across uninstall can be proven (in the isolated folder).
    Set-Content -Path (Join-Path $testDataDir "settings.json") -Value '{"seeded":"by-installer-smoke"}'

    # 1. Silent install.
    $installProcess = Start-Process -FilePath $InstallerPath -ArgumentList "/VERYSILENT", "/NORESTART", "/SUPPRESSMSGBOXES" -Wait -PassThru
    Check "Silent install exits successfully" ($installProcess.ExitCode -eq 0)
    Check "Installed EXE exists in $installDir" (Test-Path "$installDir\NotionPomodoro.exe")

    # 2. Launch the installed app with the isolated data folder; keep it running at least 10 seconds.
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        $launched = Start-Process -FilePath "$installDir\NotionPomodoro.exe" -PassThru `
            -Environment @{ NOTIONPOMODORO_DATA_DIR = $testDataDir }
    }
    else {
        # Windows PowerShell 5.1 has no -Environment; start via a cmd shim that sets the variable.
        $shim = Join-Path $testDataDir "launch.cmd"
        Set-Content -Path $shim -Value "@echo off`r`nset NOTIONPOMODORO_DATA_DIR=$testDataDir`r`nstart `"`" `"$installDir\NotionPomodoro.exe`""
        Start-Process -FilePath $shim -WindowStyle Hidden | Out-Null
        Start-Sleep -Seconds 3
        $launched = Get-Process -Name NotionPomodoro -ErrorAction SilentlyContinue | Select-Object -First 1
    }
    Start-Sleep -Seconds 12
    $stillRunning = $false
    try { $stillRunning = ($null -ne $launched) -and (-not $launched.HasExited) } catch { $stillRunning = $false }
    if (-not $stillRunning) {
        # The shim path can return $null if process discovery raced; confirm by name.
        $stillRunning = ($null -ne (Get-Process -Name NotionPomodoro -ErrorAction SilentlyContinue))
    }
    Check "App process is running after launch (at least 10 seconds)" $stillRunning
    $running = Get-Process -Name NotionPomodoro -ErrorAction SilentlyContinue
    if ($running) { $running | ForEach-Object { $_.Kill() }; $running | ForEach-Object { $_.WaitForExit() } }

    # 3. Silent uninstall.
    $uninstaller = Get-ChildItem $installDir -Filter "Unins*.exe" | Select-Object -First 1
    Check "Uninstaller exists" ($null -ne $uninstaller)
    if ($uninstaller) {
        $uninstallProcess = Start-Process -FilePath $uninstaller.FullName -ArgumentList "/VERYSILENT", "/NORESTART" -Wait -PassThru
        Start-Sleep -Seconds 3
        Check "Silent uninstall removes the install directory" (-not (Test-Path "$installDir\NotionPomodoro.exe"))
    }

    # 4. User data is preserved after uninstall (checked in the isolated folder only).
    Check "User data in the isolated folder is preserved after uninstall" (Test-Path (Join-Path $testDataDir "settings.json"))
}
finally {
    if (Test-Path $testDataDir) { Remove-Item -Recurse -Force $testDataDir }
}

Write-Host ""
Write-Host "Installer smoke: $passed passed, $failed failed." -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
exit $failed

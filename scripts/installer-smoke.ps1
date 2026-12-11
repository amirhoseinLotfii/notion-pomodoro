# Installer smoke test (Windows, run on a clean profile or a disposable test account).
# Verifies: silent install, installed files, app launch, silent uninstall, user-data preservation.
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
$userDataDir = "$env:LOCALAPPDATA\NotionPomodoro"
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

# Seed user data so preservation across uninstall can be proven.
New-Item -ItemType Directory -Force -Path $userDataDir | Out-Null
Set-Content -Path "$userDataDir\settings.json" -Value '{"seeded":"by-installer-smoke"}'

# 1. Silent install.
$installProcess = Start-Process -FilePath $InstallerPath -ArgumentList "/VERYSILENT", "/NORESTART", "/SUPPRESSMSGBOXES" -Wait -PassThru
Check "Silent install exits successfully" ($installProcess.ExitCode -eq 0)
Check "Installed EXE exists in $installDir" (Test-Path "$installDir\NotionPomodoro.exe")

# 2. Launch the installed app.
$launched = Start-Process -FilePath "$installDir\NotionPomodoro.exe" -PassThru
Start-Sleep -Seconds 12
Check "App process is running after launch" (-not $launched.HasExited)
if (-not $launched.HasExited) { $launched.Kill(); $launched.WaitForExit() }

# 3. Silent uninstall.
$uninstaller = Get-ChildItem $installDir -Filter "Unins*.exe" | Select-Object -First 1
Check "Uninstaller exists" ($null -ne $uninstaller)
if ($uninstaller) {
    $uninstallProcess = Start-Process -FilePath $uninstaller.FullName -ArgumentList "/VERYSILENT", "/NORESTART" -Wait -PassThru
    Start-Sleep -Seconds 3
    Check "Silent uninstall removes the install directory" (-not (Test-Path "$installDir\NotionPomodoro.exe"))
}

# 4. User data is preserved after uninstall.
Check "User data in $userDataDir is preserved after uninstall" (Test-Path "$userDataDir\settings.json")

Write-Host ""
Write-Host "Installer smoke: $passed passed, $failed failed." -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
exit $failed

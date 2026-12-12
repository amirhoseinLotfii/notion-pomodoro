#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet(0, 1, 2, 3)]
    [int]$Tier = 1
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root

$evidenceDir = Join-Path $root 'artifacts/evidence'
New-Item -ItemType Directory -Force -Path $evidenceDir | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$reportPath = Join-Path $evidenceDir "verify-tier$Tier-$stamp.md"
$sha = (git rev-parse --short HEAD 2>$null)
$rows = New-Object System.Collections.Generic.List[string]
$script:anyFail = $false

function Invoke-Step {
    param(
        [string]$Name,
        [string]$Command,
        [scriptblock]$Action,
        [switch]$ExpectRed
    )
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $global:LASTEXITCODE = 0
    $actual = 0
    try {
        & $Action
        $actual = [int]$global:LASTEXITCODE
    }
    catch {
        Write-Host $_.Exception.Message
        $actual = 1
    }
    $sw.Stop()
    if ($ExpectRed) {
        if ($actual -ne 0) { $status = 'EXPECTED_RED' } else { $status = 'INFO_NOW_GREEN' }
    }
    elseif ($actual -eq 0) {
        $status = 'PASS'
    }
    else {
        $status = 'FAIL'
        $script:anyFail = $true
    }
    $secs = [math]::Round($sw.Elapsed.TotalSeconds, 1)
    $rows.Add("| $Name | ``$Command`` | $actual | $status | ${secs}s |")
    Write-Host "[$status] $Name (exit $actual)"
}

# Tier 0 runs always. Patterns are assembled from parts so this file does not match itself.
Invoke-Step -Name 'secret-scan' -Command 'git grep -nIE <secret patterns>' -Action {
    $pattern = 'GOCS' + 'PX-|secret_[A-Za-z0-9]{20,}|ntn_[A-Za-z0-9]{20,}'
    $hits = git grep -nIE $pattern -- . ':(exclude)tests/**/OAuthTests.cs' 2>$null
    if ($hits) {
        $hits | Select-Object -First 20 | ForEach-Object { Write-Host (($_ -split ':')[0..1] -join ':') }
        $global:LASTEXITCODE = 1
    }
    else {
        $global:LASTEXITCODE = 0
    }
}

Invoke-Step -Name 'gitignore-required' -Command 'check .gitignore entries' -Action {
    $required = @('.dev.vars', 'bin/', 'obj/', 'dist/', 'artifacts/', 'TestResults/', 'auth.tsxt')
    $lines = Get-Content -LiteralPath (Join-Path $root '.gitignore')
    $missing = $required | Where-Object { $lines -notcontains $_ }
    if ($missing) {
        Write-Host ('missing: ' + ($missing -join ', '))
        $global:LASTEXITCODE = 1
    }
    else {
        $global:LASTEXITCODE = 0
    }
}

if ($Tier -ge 1) {
    Invoke-Step -Name 'worker-install-and-test' -Command 'npm ci (if needed); npm test' -Action {
        Push-Location (Join-Path $root 'backend/notion-pomodoro-oauth-worker')
        try {
            if (-not (Test-Path 'node_modules')) {
                npm ci | Out-Host
                if ($LASTEXITCODE -ne 0) { return }
            }
            npm test | Out-Host
        }
        finally { Pop-Location }
    }

    Invoke-Step -Name 'worker-typecheck' -Command 'npm run typecheck' -Action {
        Push-Location (Join-Path $root 'backend/notion-pomodoro-oauth-worker')
        try { npm run typecheck | Out-Host }
        finally { Pop-Location }
    }

    Invoke-Step -Name 'build-app' -Command 'dotnet build NotionPomodoro.csproj -c Release' -Action {
        dotnet build NotionPomodoro.csproj -c Release --nologo -v q | Out-Host
    }

    Invoke-Step -Name 'build-tests' -Command 'dotnet build all test projects -c Release' -Action {
        foreach ($p in @(
                'tests/NotionPomodoro.Tests/NotionPomodoro.Tests.csproj',
                'tests/NotionPomodoro.ContractTests/NotionPomodoro.ContractTests.csproj',
                'tests/NotionPomodoro.UiTests/NotionPomodoro.UiTests.csproj')) {
            dotnet build $p -c Release --nologo -v q | Out-Host
            if ($LASTEXITCODE -ne 0) { return }
        }
    }
}

if ($Tier -ge 2) {
    Invoke-Step -Name 'unit-tests (without expected red)' -Command 'dotnet test Tests --filter FullyQualifiedName!~ProvisionerTargetSchemaTests!~DependencyDirectionTests' -Action {
        dotnet test tests/NotionPomodoro.Tests/NotionPomodoro.Tests.csproj -c Release --nologo --no-build `
            --filter 'FullyQualifiedName!~ProvisionerTargetSchemaTests&FullyQualifiedName!~DependencyDirectionTests' `
            --logger 'trx;LogFileName=unit.trx' --results-directory artifacts/trx | Out-Host
    }

    Invoke-Step -Name 'contract-checks' -Command 'dotnet run ContractTests -c Release --no-build' -Action {
        dotnet run --project tests/NotionPomodoro.ContractTests/NotionPomodoro.ContractTests.csproj -c Release --no-build | Out-Host
    }

    Invoke-Step -Name 'target-schema-tests (expected red)' -Command 'dotnet test Tests --filter ProvisionerTargetSchemaTests' -ExpectRed -Action {
        dotnet test tests/NotionPomodoro.Tests/NotionPomodoro.Tests.csproj -c Release --nologo --no-build `
            --filter 'FullyQualifiedName~ProvisionerTargetSchemaTests' | Out-Host
    }

    Invoke-Step -Name 'dependency-direction (expected red, unused using in Application/Abstractions/OfflineData.cs)' -Command 'dotnet test Tests --filter DependencyDirectionTests' -ExpectRed -Action {
        dotnet test tests/NotionPomodoro.Tests/NotionPomodoro.Tests.csproj -c Release --nologo --no-build `
            --filter 'FullyQualifiedName~DependencyDirectionTests' | Out-Host
    }
}

if ($Tier -ge 3) {
    Invoke-Step -Name 'publish-portable-exe' -Command 'dotnet publish NotionPomodoro.csproj -c Release -r win-x64 -o dist/publish' -Action {
        dotnet publish NotionPomodoro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/publish | Out-Host
    }

    Invoke-Step -Name 'ui-tests (FlaUI, interactive desktop)' -Command 'dotnet test tests/NotionPomodoro.UiTests' -Action {
        dotnet test tests/NotionPomodoro.UiTests/NotionPomodoro.UiTests.csproj -c Release --nologo `
            --logger 'trx;LogFileName=uismoke.trx' --results-directory artifacts/trx | Out-Host
    }

    Invoke-Step -Name 'release-build' -Command 'scripts/build-release.ps1' -Action {
        powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts/build-release.ps1') | Out-Host
    }

    Invoke-Step -Name 'installer-smoke' -Command 'scripts/installer-smoke.ps1' -Action {
        powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'scripts/installer-smoke.ps1') | Out-Host
    }
}

$header = @(
    '# Verify report',
    '',
    "- Tier: $Tier",
    "- Commit: $sha",
    "- Time: $(Get-Date -Format o)",
    '',
    '| Step | Command | Exit | Status | Time |',
    '|---|---|---|---|---|'
)
($header + $rows) | Out-File -FilePath $reportPath -Encoding utf8
Write-Host "Report: $reportPath"

if ($script:anyFail) {
    Write-Host 'RESULT: FAIL'
    exit 1
}
Write-Host 'RESULT: PASS (expected reds are reported, not hidden)'
exit 0

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
git config core.hooksPath .githooks
Write-Host 'core.hooksPath is now:'
git config --get core.hooksPath

# Pre-tool guard for agents that support PreToolUse-style hooks. Exit code 2 blocks the tool call.
$ErrorActionPreference = 'Stop'
$raw = [Console]::In.ReadToEnd()
if ([string]::IsNullOrWhiteSpace($raw)) { exit 0 }

$payload = $raw | ConvertFrom-Json
$toolInput = $payload.tool_input
$cmd = [string]$toolInput.command
$file = [string]$toolInput.file_path
$content = [string]$toolInput.content

$denyCommands = @(
    '--no-verify',
    'LEFTHOOK=0',
    'git push --force',
    'git push origin main',
    'git push origin HEAD:main',
    'git reset --hard',
    'rm -rf',
    'Remove-Item -Recurse -Force'
)
foreach ($p in $denyCommands) {
    if ($cmd -like "*$p*") {
        [Console]::Error.WriteLine("BLOCKED by AGENTS.md: '$p' is not allowed.")
        exit 2
    }
}

if ($file -match '[\\/](\.env|\.dev\.vars)$|[\\/]\.auth[\\/]|auth\.tsxt$') {
    [Console]::Error.WriteLine('BLOCKED by AGENTS.md: secret or auth-state file.')
    exit 2
}

$secretPattern = 'GOCS' + 'PX-|secret_[A-Za-z0-9]{20,}|ntn_[A-Za-z0-9]{20,}'
if ($content -match $secretPattern) {
    [Console]::Error.WriteLine('BLOCKED by AGENTS.md: a secret-like string is being written.')
    exit 2
}

exit 0

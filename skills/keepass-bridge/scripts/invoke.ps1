[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidateSet('Request','Validate','PromptTest','SecurePromptTest')][string]$Mode,
    [string]$RequestPath
)
$ErrorActionPreference = 'Stop'
$skillDir = Split-Path -Parent $PSScriptRoot
$locator = Join-Path $skillDir 'bridge-install.json'
$root = Join-Path $env:LOCALAPPDATA 'Programs\KeePassBridge'
if (Test-Path -LiteralPath $locator) { $root = (Get-Content -LiteralPath $locator -Raw | ConvertFrom-Json).installRoot }
$manifest = Join-Path $root 'current.json'
if (Test-Path -LiteralPath $manifest) {
    $state = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    if ($state.schema -ne 1) { throw 'Unsupported installation manifest.' }
    $exe = [IO.Path]::GetFullPath($state.executable)
    $prefix = [IO.Path]::GetFullPath((Join-Path $root 'versions')).TrimEnd('\')+'\'
    if (-not $exe.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($exe) -ne 'KeePassBridge.exe') { throw 'Executable is outside the installation directory.' }
} else {
    $exe = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\dist\KeePassBridge.exe'))
}
if (-not (Test-Path -LiteralPath $exe)) { throw 'KeePass Bridge is not installed. Follow the repository installation instructions.' }
switch ($Mode) {
    'PromptTest' { & $exe --prompt-test }
    'SecurePromptTest' { & $exe --secure-prompt-test }
    default {
        if (-not $RequestPath) { throw 'RequestPath is required for Request and Validate.' }
        $request = (Resolve-Path -LiteralPath $RequestPath).Path
        if ($Mode -eq 'Validate') { & $exe --validate $request } else { & $exe --request $request }
    }
}
exit $LASTEXITCODE

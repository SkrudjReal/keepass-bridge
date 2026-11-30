[CmdletBinding()]
param([string]$InstallRoot = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($InstallRoot).TrimEnd('\')
$manifest = Join-Path $root 'current.json'
if (-not (Test-Path -LiteralPath $manifest)) { throw 'No installation manifest; refusing to remove files.' }
$state = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
if ($state.schema -ne 1) { throw 'Unknown installation manifest.' }
if ((Get-Process KeePassBridge -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase) })) { throw 'Close KeePass Bridge before uninstalling.' }
$allowed = @('.agents\skills\keepass-bridge','.claude\skills\keepass-bridge','.gemini\config\skills\keepass-bridge') | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $env:USERPROFILE $_)) }
foreach ($skill in $state.skills) {
    $skill = [IO.Path]::GetFullPath($skill)
    if ($allowed -notcontains $skill) { throw 'Manifest contains an unexpected skill directory.' }
    if (-not (Test-Path -LiteralPath $skill)) { continue }
    if ((Get-Item -LiteralPath $skill).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Skill is a link; remove it manually.' }
    $locator = Join-Path $skill 'bridge-install.json'
    if (-not (Test-Path -LiteralPath $locator)) { throw 'Skill is not owned by this installer.' }
    if ([IO.Path]::GetFullPath((Get-Content -LiteralPath $locator -Raw | ConvertFrom-Json).installRoot).TrimEnd('\') -ne $root) { throw 'Skill belongs to another installation.' }
    # Absolute target is checked against the fixed per-agent allowlist above.
    Remove-Item -LiteralPath $skill -Recurse -Force
}
$versions = [IO.Path]::GetFullPath((Join-Path $root 'versions'))
if (-not $versions.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe removal path.' }
if (Test-Path -LiteralPath $versions) {
    if ((Get-Item -LiteralPath $versions).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Versions directory is a link.' }
    Remove-Item -LiteralPath $versions -Recurse -Force
}
Remove-Item -LiteralPath $manifest -Force
Write-Host ('Removed program versions and installed skills. Kept backups and this uninstaller at '+$root)
Write-Host 'No password databases or KeePassXC files were removed.'

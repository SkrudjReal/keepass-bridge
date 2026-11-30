# Requires Windows PowerShell 5.1+ or PowerShell 7 on Windows.
[CmdletBinding()]
param(
    [ValidatePattern('^v\d+\.\d+\.\d+$')][string]$Version = 'v0.1.1',
    [ValidateSet('Codex','Claude','Antigravity','None')][string[]]$Agents = @('Codex','Claude','Antigravity'),
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'Programs\KeePassBridge')
)

function Assert-BridgeChildPath {
    param([string]$Path, [string]$Parent)
    $absolute = [IO.Path]::GetFullPath($Path)
    $basePath = [IO.Path]::GetFullPath($Parent).TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    if (-not $absolute.StartsWith($basePath,[StringComparison]::OrdinalIgnoreCase)) { throw 'Path escapes the intended directory.' }
    return $absolute
}

function Get-BridgeSkillPaths {
    param([string[]]$Names, [string]$HomeDirectory)
    $paths = @{
        Codex = '.agents\skills\keepass-bridge'
        Claude = '.claude\skills\keepass-bridge'
        Antigravity = '.gemini\config\skills\keepass-bridge'
    }
    foreach ($name in ($Names | Select-Object -Unique)) {
        if ($name -eq 'None') { continue }
        if (-not $paths.ContainsKey($name)) { throw 'Unknown agent.' }
        Join-Path $HomeDirectory $paths[$name]
    }
}

function Test-BridgeChecksum {
    param([string]$Archive, [string]$Checksums, [string]$AssetName)
    $match = @(Get-Content -LiteralPath $Checksums | Where-Object { $_ -match ('^[a-fA-F0-9]{64}\s+\*?' + [regex]::Escape($AssetName) + '$') })
    if ($match.Count -ne 1) { throw 'Expected exactly one checksum for this asset.' }
    $expected = ($match[0] -split '\s+')[0]
    if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $expected) { throw 'Download checksum mismatch.' }
}

function Expand-BridgeArchive {
    param([string]$Archive, [string]$Destination)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        foreach ($entry in $zip.Entries) {
            $null = Assert-BridgeChildPath -Path (Join-Path $Destination $entry.FullName) -Parent $Destination
            if (($entry.ExternalAttributes -band 0xA0000000) -eq 0xA0000000) { throw 'Archive links are not supported.' }
        }
    } finally { $zip.Dispose() }
    [IO.Compression.ZipFile]::ExtractToDirectory($Archive,$Destination)
}

function Install-BridgePayload {
    param([string]$Payload,[string]$Root,[string]$Release,[string[]]$SkillPaths)
    $ErrorActionPreference = 'Stop'
    $rootPath = [IO.Path]::GetFullPath($Root)
    if (Test-Path -LiteralPath $rootPath) {
        if ((Get-Item -LiteralPath $rootPath).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Install directory must not be a link.' }
    }
    $exeSource = Join-Path $Payload 'app\KeePassBridge.exe'
    $skillSource = Join-Path $Payload 'skills\keepass-bridge'
    foreach ($required in @($exeSource,(Join-Path $skillSource 'SKILL.md'),(Join-Path $skillSource 'scripts\invoke.ps1'),(Join-Path $Payload 'scripts\uninstall.ps1'))) {
        if (-not (Test-Path -LiteralPath $required)) { throw 'Incomplete release payload.' }
    }
    $versions = Join-Path $rootPath 'versions'
    $versionDir = Assert-BridgeChildPath (Join-Path $versions $Release) $versions
    $currentFile = Join-Path $rootPath 'current.json'
    $hadManifest = Test-Path -LiteralPath $currentFile
    $oldManifest = if ($hadManifest) { [IO.File]::ReadAllText($currentFile) } else { $null }
    $oldState = if ($hadManifest) { $oldManifest | ConvertFrom-Json } else { $null }
    if ((Test-Path -LiteralPath $versionDir) -and (-not $oldState -or $oldState.version -ne $Release)) { throw 'Unmanaged version directory already exists; refusing to replace it.' }
    $null = New-Item -ItemType Directory -Path $rootPath,$versions -Force
    $backupDir = Join-Path $rootPath ('backups\'+[Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $backupDir -Force
    $installedSkills = @()
    $savedSkills = @()
    $savedVersion = $null
    $newVersionCreated = $false
    try {
        if (Test-Path -LiteralPath $versionDir) {
            $saveTo = Assert-BridgeChildPath (Join-Path $backupDir 'previous-app') $rootPath
            $null = Assert-BridgeChildPath $versionDir $rootPath
            Move-Item -LiteralPath $versionDir -Destination $saveTo
            $savedVersion = $saveTo
        }
        $newVersionCreated = $true
        Copy-Item -LiteralPath (Join-Path $Payload 'app') -Destination $versionDir -Recurse
        $exe = Join-Path $versionDir 'KeePassBridge.exe'
        $info = & $exe --version
        if ($LASTEXITCODE -ne 0 -or $info -ne ('KeePassBridge '+$Release.Substring(1))) { throw 'Installed executable smoke test failed.' }
        foreach ($skill in $SkillPaths) {
            $skill = [IO.Path]::GetFullPath($skill)
            if ((Split-Path -Leaf $skill) -ne 'keepass-bridge') { throw 'Unexpected skill directory name.' }
            $null = New-Item -ItemType Directory -Path (Split-Path -Parent $skill) -Force
            if (Test-Path -LiteralPath $skill) {
                if ((Get-Item -LiteralPath $skill).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Existing skill directory is a link; remove it manually first.' }
                $saved = Assert-BridgeChildPath (Join-Path $backupDir ('skill-'+$savedSkills.Count)) $rootPath
                Move-Item -LiteralPath $skill -Destination $saved
                $savedSkills += [pscustomobject]@{ original=$skill; backup=$saved }
            }
            $installedSkills += $skill
            Copy-Item -LiteralPath $skillSource -Destination $skill -Recurse
            # A fixed local locator lets an installed skill find custom installation roots.
            @{ schema=1; installRoot=$rootPath } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $skill 'bridge-install.json') -Encoding UTF8
        }
        $allSkills = @($installedSkills)
        if ($oldState) { $allSkills = @(@($oldState.skills)+@($installedSkills) | Select-Object -Unique) }
        $manifest = @{ schema=1; version=$Release; executable=$exe; skills=@($allSkills); installedUtc=[DateTime]::UtcNow.ToString('o') }
        $manifestTemp = Join-Path $rootPath 'current.json.new'
        $manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestTemp -Encoding UTF8
        Move-Item -LiteralPath $manifestTemp -Destination $currentFile -Force
        Copy-Item -LiteralPath (Join-Path $Payload 'scripts\uninstall.ps1') -Destination (Join-Path $rootPath 'uninstall.ps1') -Force
        return [pscustomobject]@{ executable=$exe; version=$Release; skills=@($installedSkills); backup=$backupDir }
    } catch {
        foreach ($skill in $installedSkills) {
            if (Test-Path -LiteralPath $skill) {
                $null = Assert-BridgeChildPath $skill (Split-Path -Parent $skill)
                Remove-Item -LiteralPath $skill -Recurse -Force
            }
        }
        foreach ($saved in $savedSkills) { Move-Item -LiteralPath $saved.backup -Destination $saved.original }
        if ($newVersionCreated -and (Test-Path -LiteralPath $versionDir)) {
            $null = Assert-BridgeChildPath $versionDir $rootPath
            Remove-Item -LiteralPath $versionDir -Recurse -Force
        }
        if ($savedVersion) { Move-Item -LiteralPath $savedVersion -Destination $versionDir }
        if ($hadManifest) { [IO.File]::WriteAllText($currentFile,$oldManifest) }
        elseif (Test-Path -LiteralPath $currentFile) { Remove-Item -LiteralPath $currentFile -Force }
        throw
    }
}

function Install-KeePassBridge {
    param([string]$Release,[string[]]$AgentNames,[string]$Root)
    $ErrorActionPreference = 'Stop'
    if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or -not [Environment]::Is64BitOperatingSystem) { throw 'Windows x64 is required.' }
    if (-not [Environment]::Is64BitProcess) { throw 'Use 64-bit Windows PowerShell or PowerShell 7.' }
    if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { throw 'This release targets Windows x64, not ARM64.' }
    $cli = Join-Path ${env:ProgramFiles} 'KeePassXC\keepassxc-cli.exe'
    if (-not (Test-Path -LiteralPath $cli)) { throw 'Install KeePassXC first: winget install --id KeePassXCTeam.KeePassXC --exact --source winget' }
    foreach ($process in (Get-Process KeePassBridge -ErrorAction SilentlyContinue)) {
        if ($process.Path -and $process.Path.StartsWith([IO.Path]::GetFullPath($Root),[StringComparison]::OrdinalIgnoreCase)) { throw 'Close the installed KeePass Bridge before updating.' }
    }
    $asset = 'keepass-bridge-windows-x64.zip'
    $url = 'https://github.com/SkrudjReal/keepass-bridge/releases/download/'+$Release
    $tempDir = Join-Path ([IO.Path]::GetTempPath()) ('keepass-bridge-install-'+[Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $tempDir
    $oldProgress = $ProgressPreference
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $ProgressPreference = 'SilentlyContinue'
        $archive = Join-Path $tempDir $asset
        $checksums = Join-Path $tempDir 'SHA256SUMS.txt'
        Invoke-WebRequest -UseBasicParsing -Uri ($url+'/'+$asset) -OutFile $archive
        Invoke-WebRequest -UseBasicParsing -Uri ($url+'/SHA256SUMS.txt') -OutFile $checksums
        Test-BridgeChecksum $archive $checksums $asset
        $payload = Join-Path $tempDir 'payload'
        Expand-BridgeArchive $archive $payload
        $skillPaths = @(Get-BridgeSkillPaths $AgentNames $env:USERPROFILE)
        $result = Install-BridgePayload $payload $Root $Release $skillPaths
        Write-Host ('Installed KeePass Bridge '+$Release+' without changing PATH or opening a database.')
        Write-Host ('Program: '+$result.executable)
        foreach ($skill in $result.skills) { Write-Host ('Skill: '+$skill) }
        Write-Host 'Restart/reload your agent to discover its skill. First run the public dummy-password test:'
        Write-Host ('& "'+$result.executable+'" --prompt-test')
    } finally {
        $ProgressPreference = $oldProgress
        if (Test-Path -LiteralPath $tempDir) {
            $null = Assert-BridgeChildPath $tempDir ([IO.Path]::GetTempPath())
            Remove-Item -LiteralPath $tempDir -Recurse -Force
        }
    }
}

# Dot-sourcing loads functions for installer tests without downloading or installing anything.
if ($MyInvocation.InvocationName -ne '.') { Install-KeePassBridge $Version $Agents $InstallRoot }

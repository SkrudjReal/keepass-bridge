$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
. (Join-Path $repo 'install.ps1')
$tempDir=Join-Path ([IO.Path]::GetTempPath()) ('bridge-installer-tests-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $tempDir
$passed=0
function Check([string]$Name,[scriptblock]$Test) {
    & $Test
    $script:passed++
    Write-Host ('PASS '+$Name)
}
function Must-Fail([scriptblock]$Action) {
    $failed=$false
    try { & $Action } catch { $failed=$true }
    if(-not $failed){throw 'Expected failure'}
}
try {
    Check 'path guard blocks traversal' { Must-Fail { Assert-BridgeChildPath (Join-Path $tempDir '..\escape') $tempDir } }
    Check 'all three skill destinations are distinct' {
        $paths=@(Get-BridgeSkillPaths @('Codex','Claude','Antigravity') (Join-Path $tempDir 'profile'))
        if($paths.Count -ne 3 -or @($paths | Select-Object -Unique).Count -ne 3){throw 'Skill destination mismatch'}
    }
    $archive=Join-Path $repo 'artifacts\keepass-bridge-windows-x64.zip'
    $checksums=Join-Path $repo 'artifacts\SHA256SUMS.txt'
    Check 'release checksum validates' { Test-BridgeChecksum $archive $checksums 'keepass-bridge-windows-x64.zip' }
    Check 'tampered checksum is rejected' {
        $bad=Join-Path $tempDir 'bad-sums.txt'
        ('0'*64+'  keepass-bridge-windows-x64.zip') | Set-Content -LiteralPath $bad
        Must-Fail { Test-BridgeChecksum $archive $bad 'keepass-bridge-windows-x64.zip' }
    }
    $payload=Join-Path $tempDir 'payload'
    Check 'release archive expands within its destination' { Expand-BridgeArchive $archive $payload }
    Check 'bundled runtime licenses and third-party notices are included' {
        foreach($notice in @('app\third-party\Microsoft.NETCore.App\LICENSE.TXT','app\third-party\Microsoft.NETCore.App\THIRD-PARTY-NOTICES.TXT','app\third-party\Microsoft.WindowsDesktop.App\LICENSE')) {
            if(-not(Test-Path -LiteralPath (Join-Path $payload $notice))){throw 'Runtime notice missing'}
        }
    }
    Check 'malicious archive path is rejected before extraction' {
        $evil=Join-Path $tempDir 'evil.zip'
        $zip=[IO.Compression.ZipFile]::Open($evil,[IO.Compression.ZipArchiveMode]::Create)
        $entry=$zip.CreateEntry('../outside.txt'); $stream=$entry.Open(); $stream.Dispose(); $zip.Dispose()
        Must-Fail { Expand-BridgeArchive $evil (Join-Path $tempDir 'evil-output') }
        if(Test-Path -LiteralPath (Join-Path $tempDir 'outside.txt')){throw 'Archive escaped'}
    }
    $root=Join-Path $tempDir 'installed'
    $homeDir=Join-Path $tempDir 'profile'
    $skills=@(Get-BridgeSkillPaths @('Codex','Claude','Antigravity') $homeDir)
    Check 'standalone program and all skills install in isolated directories' {
        $state=Install-BridgePayload $payload $root 'v0.1.1' $skills
        foreach($skill in $skills){if(-not(Test-Path -LiteralPath (Join-Path $skill 'references\security.md'))){throw 'Skill reference missing'}}
        $info=& $state.executable --version
        if($LASTEXITCODE -ne 0 -or $info -ne 'KeePassBridge 0.1.1'){throw 'Program smoke test failed'}
    }
    Check 'installed helper resolves custom application root' {
        $request=Join-Path $tempDir 'request.json'
        Copy-Item -LiteralPath (Join-Path $repo 'example.request.json') -Destination $request
        $output=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $skills[0] 'scripts\invoke.ps1') -Mode Validate -RequestPath $request
        if($LASTEXITCODE -ne 0 -or ($output | ConvertFrom-Json).status -ne 'valid'){throw 'Installed helper failed'}
    }
    Check 'update backs up user-customized skill contents' {
        $marker=Join-Path $skills[0] 'custom-note.txt'; 'keep me' | Set-Content -LiteralPath $marker
        $state=Install-BridgePayload $payload $root 'v0.1.1' $skills
        if(-not(Test-Path -LiteralPath (Join-Path $state.backup 'skill-0\custom-note.txt'))){throw 'Existing skill not backed up'}
    }
    Check 'failed update preserves prior manifest and installation' {
        $before=Get-Content -LiteralPath (Join-Path $root 'current.json') -Raw
        Must-Fail { Install-BridgePayload $payload $root 'v99.0.0' $skills }
        $after=Get-Content -LiteralPath (Join-Path $root 'current.json') -Raw
        if($before -ne $after -or -not(Test-Path -LiteralPath (Join-Path $root 'versions\v0.1.1\KeePassBridge.exe'))){throw 'Rollback failed'}
    }
    Check 'uninstall removes only installer-owned app and skill files' {
        $oldProfile=$env:USERPROFILE
        try {
            $env:USERPROFILE=$homeDir
            & (Join-Path $root 'uninstall.ps1') -InstallRoot $root
        } finally { $env:USERPROFILE=$oldProfile }
        if(Test-Path -LiteralPath (Join-Path $root 'current.json')){throw 'Manifest still present'}
        foreach($skill in $skills){if(Test-Path -LiteralPath $skill){throw 'Skill still present'}}
        if(-not(Test-Path -LiteralPath (Join-Path $root 'backups'))){throw 'Backups removed'}
    }
    Write-Host ('Installer checks passed: '+$passed)
} finally {
    $absolute=Assert-BridgeChildPath $tempDir ([IO.Path]::GetTempPath())
    if(Test-Path -LiteralPath $absolute){Remove-Item -LiteralPath $absolute -Recurse -Force}
}

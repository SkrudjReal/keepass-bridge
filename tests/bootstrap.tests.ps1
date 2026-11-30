# Run only after the public repository and release assets exist.
$ErrorActionPreference='Stop'
$tempDir=Join-Path ([IO.Path]::GetTempPath()) ('bridge-bootstrap-test-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $tempDir
$originalProfile=$env:USERPROFILE
try {
    $env:USERPROFILE=Join-Path $tempDir 'profile'
    $installRoot=Join-Path $tempDir 'installed'
    $script=Invoke-RestMethod 'https://raw.githubusercontent.com/SkrudjReal/keepass-bridge/main/install.ps1'
    & ([scriptblock]::Create($script)) -InstallRoot $installRoot
    $state=Get-Content -LiteralPath (Join-Path $installRoot 'current.json') -Raw | ConvertFrom-Json
    if($state.version -ne 'v0.1.1' -or @($state.skills).Count -ne 3){throw 'Remote installation manifest mismatch'}
    $info=& $state.executable --version
    if($LASTEXITCODE -ne 0 -or $info -ne 'KeePassBridge 0.1.1'){throw 'Remote executable failed'}
    $request=Join-Path $tempDir 'request.json'
    @{database='C:\Users\Example\Passwords.kdbx';actions=@(@{op='ls';path='/'})} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $request
    foreach($skill in $state.skills){
        $response=& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $skill 'scripts\invoke.ps1') -Mode Validate -RequestPath $request
        if($LASTEXITCODE -ne 0 -or ($response | ConvertFrom-Json).status -ne 'valid'){throw 'Remote installed skill helper failed'}
    }
    & (Join-Path $installRoot 'uninstall.ps1')
    Write-Host 'PASS public GitHub bootstrap downloads, verifies, installs, resolves all three skills, validates a dummy request and uninstalls.'
} finally {
    $env:USERPROFILE=$originalProfile
    $absolute=[IO.Path]::GetFullPath($tempDir)
    $prefix=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')+'\'
    if(-not $absolute.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe test cleanup path'}
    if(Test-Path -LiteralPath $absolute){Remove-Item -LiteralPath $absolute -Recurse -Force}
}

[CmdletBinding()]
param([ValidatePattern('^v\d+\.\d+\.\d+$')][string]$Version='v0.1.1')
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'build.ps1')
$artifacts=Join-Path $repo 'artifacts'
$stage=Join-Path $artifacts ([Guid]::NewGuid().ToString('N'))
$app=Join-Path $stage 'app'
$null=New-Item -ItemType Directory -Path $stage -Force
try {
    dotnet publish (Join-Path $repo 'src\KeePassBridge.csproj') --configuration Release --runtime win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false --output $app
    if($LASTEXITCODE -ne 0){throw 'Self-contained publish failed'}
    $info=& (Join-Path $app 'KeePassBridge.exe') --version
    if($LASTEXITCODE -ne 0 -or $info -ne ('KeePassBridge '+$Version.Substring(1))){throw 'Version mismatch'}
    $runtime=Get-Content -LiteralPath (Join-Path $app 'KeePassBridge.runtimeconfig.json') -Raw | ConvertFrom-Json
    $nuget=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{Join-Path $env:USERPROFILE '.nuget\packages'}
    foreach($framework in $runtime.runtimeOptions.includedFrameworks){
        $pack=Join-Path $nuget ($framework.name.ToLowerInvariant()+'.runtime.win-x64\'+$framework.version)
        $noticeDir=Join-Path $app ('third-party\'+$framework.name)
        $null=New-Item -ItemType Directory -Path $noticeDir -Force
        $notices=@(Get-ChildItem -LiteralPath $pack -File | Where-Object {$_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)'})
        if($notices.Count -eq 0){throw 'Bundled runtime license missing from NuGet package'}
        foreach($notice in $notices){Copy-Item -LiteralPath $notice.FullName -Destination $noticeDir}
    }
    Copy-Item -LiteralPath (Join-Path $repo 'skills') -Destination (Join-Path $stage 'skills') -Recurse
    Copy-Item -LiteralPath (Join-Path $repo 'docs') -Destination (Join-Path $stage 'docs') -Recurse
    $null=New-Item -ItemType Directory -Path (Join-Path $stage 'scripts')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'uninstall.ps1') -Destination (Join-Path $stage 'scripts\uninstall.ps1')
    Copy-Item -LiteralPath (Join-Path $repo 'README.md'),(Join-Path $repo 'example.request.json') -Destination $stage
    $archive=Join-Path $artifacts 'keepass-bridge-windows-x64.zip'
    if(Test-Path -LiteralPath $archive){Remove-Item -LiteralPath $archive -Force}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage,$archive,[IO.Compression.CompressionLevel]::Optimal,$false)
    $hash=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $artifacts 'SHA256SUMS.txt'),$hash+'  keepass-bridge-windows-x64.zip'+"`n",[Text.Encoding]::ASCII)
    Write-Host ('Release package: '+$archive)
} finally {
    $absolute=[IO.Path]::GetFullPath($stage)
    if(-not $absolute.StartsWith([IO.Path]::GetFullPath($artifacts)+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe staging path'}
    if(Test-Path -LiteralPath $absolute){Remove-Item -LiteralPath $absolute -Recurse -Force}
}

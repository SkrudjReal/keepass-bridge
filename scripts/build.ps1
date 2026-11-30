$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
dotnet run --project (Join-Path $repo 'tests\BridgeTests.csproj') --configuration Release
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
dotnet publish (Join-Path $repo 'src\KeePassBridge.csproj') --configuration Release --runtime win-x64 --self-contained false --output (Join-Path $repo 'dist')
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }

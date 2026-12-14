$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $sdks = dotnet --list-sdks
    if (-not ($sdks -match '^10\.')) { throw '.NET 10 SDK not found. Run .\scripts\install-sdk.ps1 first.' }
    dotnet restore .\ProjectB.sln
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet run --project .\tests\ProjectB.SmokeTests\ProjectB.SmokeTests.csproj
    if ($LASTEXITCODE -ne 0) { throw 'Smoke tests failed.' }
    New-Item -ItemType Directory -Force .\artifacts\api, .\artifacts\desktop | Out-Null
    dotnet publish .\src\ProjectB.Telemetry.Api\ProjectB.Telemetry.Api.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\artifacts\api
    if ($LASTEXITCODE -ne 0) { throw 'API publish failed.' }
    dotnet publish .\src\ProjectB.Desktop\ProjectB.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\artifacts\desktop
    if ($LASTEXITCODE -ne 0) { throw 'Desktop publish failed.' }
    Write-Host 'Publish complete. See .\artifacts\.'
}
finally { Pop-Location }

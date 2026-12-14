$ErrorActionPreference = 'Stop'
if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    $installed = dotnet --list-sdks
    if ($installed -match '^10\.') {
        Write-Host '.NET 10 SDK already installed.'
        exit 0
    }
}
if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    throw 'winget is required. Install .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0'
}
winget install --id Microsoft.DotNet.SDK.10 -e --accept-package-agreements --accept-source-agreements
if ($LASTEXITCODE -ne 0) { throw 'SDK installation failed.' }
Write-Host 'Open a new PowerShell window and run: dotnet --info'

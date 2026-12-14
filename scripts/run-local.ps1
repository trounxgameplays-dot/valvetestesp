param([string]$Token = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Token)) { $Token = Read-Host 'Enter a shared API token (32+ characters)' }
if ($Token.Length -lt 32) { throw 'Token must contain at least 32 characters.' }
$env:PROJECTB_API_TOKEN = $Token
$env:PROJECTB_API_URL = 'http://127.0.0.1:5098/'
$apiProject = Join-Path $root 'src\ProjectB.Telemetry.Api\ProjectB.Telemetry.Api.csproj'
$desktopProject = Join-Path $root 'src\ProjectB.Desktop\ProjectB.Desktop.csproj'
$apiProcess = Start-Process -FilePath 'dotnet' -ArgumentList @('run', '--project', $apiProject) -WorkingDirectory $root -PassThru
try {
    Start-Sleep -Seconds 2
    dotnet run --project $desktopProject
}
finally {
    if ($apiProcess -and -not $apiProcess.HasExited) { Stop-Process -Id $apiProcess.Id -Force }
}

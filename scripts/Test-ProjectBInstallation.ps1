$ErrorActionPreference = "Stop"
$installRoot = Split-Path -Parent $PSScriptRoot
$checks = @(
    @{ Name = "Desktop Observer"; Path = Join-Path $installRoot "desktop\ProjectB.Observer.exe" },
    @{ Name = "CS2 Overlay"; Path = Join-Path $installRoot "overlay\ProjectB.Overlay.exe" },
    @{ Name = "Telemetry API"; Path = Join-Path $installRoot "api\ProjectB.Telemetry.Api.exe" },
    @{ Name = "CS2 adapter"; Path = Join-Path $installRoot "cs2-adapter\ProjectB.Cs2Adapter.dll" },
    @{ Name = "Server config template"; Path = Join-Path $installRoot "server-config\ProjectBObserver.example.json" }
)
$failed = $false
foreach ($check in $checks) {
    if (Test-Path -LiteralPath $check.Path) {
        Write-Host "[OK] $($check.Name)" -ForegroundColor Green
    }
    else {
        Write-Host "[FALHA] $($check.Name): $($check.Path)" -ForegroundColor Red
        $failed = $true
    }
}
if ($failed) { exit 1 }

try {
    $health = Invoke-RestMethod -Uri "http://127.0.0.1:5098/health" -TimeoutSec 3
    Write-Host "[OK] API respondeu: $($health.status)" -ForegroundColor Green
}
catch {
    Write-Host "[AVISO] API ainda não respondeu em localhost:5098. Inicie a API pelo menu Iniciar." -ForegroundColor Yellow
}
Write-Host "Verificação de arquivos concluída."

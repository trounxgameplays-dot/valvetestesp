# Start the self-contained API in the foreground so its logs remain visible.
$ErrorActionPreference = "Stop"
$apiExe = Join-Path $PSScriptRoot "..\api\ProjectB.Telemetry.Api.exe"
$apiExe = [IO.Path]::GetFullPath($apiExe)

if (-not (Test-Path -LiteralPath $apiExe)) {
    throw "Executável da API não encontrado: $apiExe. Reinstale o componente 'API local'."
}

$required = @(
    "PROJECTB_SERVER_ID",
    "PROJECTB_API_TOKEN",
    "PROJECTB_READER_TOKEN",
    "PROJECTB_SERVER_TOKEN",
    "PROJECTB_SIGNING_SECRET"
)
$missing = @($required | Where-Object {
    [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($_, [EnvironmentVariableTarget]::Process))
})
if ($missing.Count -gt 0) {
    Write-Host "Configure as credenciais primeiro pelo atalho 'Configurar credenciais'." -ForegroundColor Yellow
    Write-Host "Variáveis ausentes: $($missing -join ', ')"
    exit 2
}

Write-Host "Project B API — executando em http://127.0.0.1:5098/" -ForegroundColor Cyan
Write-Host "Health: http://127.0.0.1:5098/health"
Write-Host "Mantenha esta janela aberta. Ctrl+C encerra a API."
Push-Location (Split-Path -Parent $apiExe)
try {
    & $apiExe
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}

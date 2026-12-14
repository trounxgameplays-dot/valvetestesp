$ErrorActionPreference = "Stop"
$processes = @(Get-Process -Name "ProjectB.Telemetry.Api" -ErrorAction SilentlyContinue)
if ($processes.Count -eq 0) {
    Write-Host "A API do Project B não está em execução."
    exit 0
}
foreach ($process in $processes) {
    Stop-Process -Id $process.Id
    Write-Host "Processo da API encerrado (PID $($process.Id))."
}

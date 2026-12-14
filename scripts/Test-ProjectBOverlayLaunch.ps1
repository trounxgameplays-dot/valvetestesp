[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ExePath,
    [ValidateRange(3, 60)]
    [int]$StartupWaitSeconds = 10,
    [switch]$StopAfterTest
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ExePath -PathType Leaf)) {
    throw "Executável não encontrado: $ExePath"
}

$exe = (Resolve-Path -LiteralPath $ExePath).Path
$logPath = Join-Path $env:LOCALAPPDATA 'ProjectB\logs\overlay-startup.log'
Write-Host "Executável: $exe"
Write-Host "Aguardando inicialização por $StartupWaitSeconds segundos..."
$process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -PassThru
$exited = $process.WaitForExit($StartupWaitSeconds * 1000)

if ($exited) {
    $process.Refresh()
    Write-Host "RESULTADO: PROCESSO FINALIZOU DURANTE A INICIALIZAÇÃO" -ForegroundColor Red
    Write-Host "PID: $($process.Id)"
    Write-Host "ExitCode: $($process.ExitCode)"
    if (Test-Path -LiteralPath $logPath -PathType Leaf) {
        Write-Host ([Environment]::NewLine + 'Últimas 80 linhas do log:')
        Get-Content -LiteralPath $logPath -Tail 80
    }
    else {
        Write-Warning "O log de inicialização não foi criado: $logPath"
    }
    throw "Falha de inicialização do overlay (ExitCode $($process.ExitCode))."
}

$process.Refresh()
Write-Host "RESULTADO: PROCESSO PERMANECE ATIVO" -ForegroundColor Green
Write-Host "PID: $($process.Id)"
Write-Host "Tempo observado: $StartupWaitSeconds s"
if (Test-Path -LiteralPath $logPath -PathType Leaf) {
    $lastLines = Get-Content -LiteralPath $logPath -Tail 30
    Write-Host ([Environment]::NewLine + 'Últimas linhas do log:')
    $lastLines
    if (($lastLines -join [Environment]::NewLine) -match 'FATAL:|WINDOW CREATION FAILED|DISPATCHER ERROR') {
        Write-Warning 'Há uma exceção registrada no log. Revise o conteúdo antes de aprovar o runtime.'
    }
}
else {
    Write-Warning "Processo ativo, mas o log ainda não existe: $logPath"
}

if ($StopAfterTest) {
    Stop-Process -Id $process.Id -Force -ErrorAction Stop
    Write-Host "Processo de teste encerrado: PID $($process.Id)"
}
else {
    Write-Host 'O overlay foi deixado aberto para inspeção manual. Feche com Ctrl+Shift+Q.'
}

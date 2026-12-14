[CmdletBinding()]
param(
    [string]$GameRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive',
    [string]$ServerRoot = '',
    [string]$OverlayExe = '',
    [switch]$LaunchOverlay
)

$ErrorActionPreference = 'Continue'
$checks = [System.Collections.Generic.List[object]]::new()

function Add-Check {
    param([string]$Area, [string]$Status, [string]$Detail)
    $checks.Add([pscustomobject]@{ Area = $Area; Status = $Status; Detail = $Detail })
}

function Test-TcpPort {
    param(
        [Parameter(Mandatory)][System.Net.IPAddress]$Address,
        [Parameter(Mandatory)][int]$Port
    )
    $client = [System.Net.Sockets.TcpClient]::new($Address.AddressFamily)
    try {
        $task = $client.ConnectAsync($Address, $Port)
        if (-not $task.Wait(800)) { return $false }
        return $client.Connected
    }
    catch { return $false }
    finally { $client.Dispose() }
}

function Get-SecretLength {
    param([Parameter(Mandatory)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return 0 }
    try { return ([System.IO.File]::ReadAllText($Path)).Trim().Length }
    catch { return -1 }
}

Write-Host ''
Write-Host 'WSV — diagnóstico local (somente leitura)' -ForegroundColor Cyan
Write-Host 'Nenhum token, SteamID completo ou conteúdo privado será exibido.'
Write-Host ''

if (Test-Path -LiteralPath $GameRoot -PathType Container) {
    Add-Check 'Pasta do jogo' 'OK' $GameRoot
    $cfgDir = Join-Path $GameRoot 'game\csgo\cfg'
    $projectBGsi = Join-Path $cfgDir 'gamestate_integration_projectb.cfg'
    $logitechGsi = Join-Path $cfgDir 'gamestate_integration_logitech.cfg'
    Add-Check 'GSI Project B' $(if (Test-Path -LiteralPath $projectBGsi) {'OK'} else {'PENDENTE'}) $projectBGsi
    Add-Check 'GSI Logitech' $(if (Test-Path -LiteralPath $logitechGsi) {'OK'} else {'NÃO LOCALIZADO'}) $logitechGsi
}
else { Add-Check 'Pasta do jogo' 'NÃO LOCALIZADA' $GameRoot }

$projectBDir = Join-Path $env:LOCALAPPDATA 'ProjectB'
$gsiTokenPath = Join-Path $projectBDir 'gsi-token.txt'
$botTokenPath = Join-Path $projectBDir 'bot-esp-token.txt'
$botConfigPath = Join-Path $projectBDir 'bot-esp-server-config.json'
$networkSettingsPath = Join-Path $projectBDir 'bot-esp-network-settings.json'
$logPath = Join-Path $projectBDir 'logs\overlay-startup.log'

$botEspListenAddress = [System.Net.IPAddress]::Loopback
$botEspNetworkMode = 'local'
if (Test-Path -LiteralPath $networkSettingsPath -PathType Leaf) {
    try {
        $networkSettings = Get-Content -LiteralPath $networkSettingsPath -Raw | ConvertFrom-Json -ErrorAction Stop
        if ($networkSettings.mode -eq 'private-network') {
            $candidate = $null
            if ([System.Net.IPAddress]::TryParse([string]$networkSettings.overlayIp, [ref]$candidate) -and
                $candidate.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork) {
                $botEspListenAddress = $candidate
                $botEspNetworkMode = 'private-network'
            }
            else {
                Add-Check 'Rede Bot ESP' 'ERRO' 'IP do overlay inválido no arquivo de rede.'
            }
        }
        Add-Check 'Modo de rede Bot ESP' 'OK' ("{0}; receiver em {1}:5106 (token oculto)" -f $botEspNetworkMode, $botEspListenAddress)
    }
    catch {
        Add-Check 'Modo de rede Bot ESP' 'ERRO' 'Arquivo de rede inválido; verifique o overlay.'
    }
}
else {
    Add-Check 'Modo de rede Bot ESP' 'PADRÃO LOCAL' '127.0.0.1:5106'
}
$gsiLength = Get-SecretLength -Path $gsiTokenPath
$botLength = Get-SecretLength -Path $botTokenPath
Add-Check 'Token GSI local' $(if ($gsiLength -ge 32) {'OK'} elseif ($gsiLength -gt 0) {'INVÁLIDO'} elseif ($gsiLength -eq 0) {'AUSENTE'} else {'SEM ACESSO'}) $(if ($gsiLength -ge 0) {"presente; $gsiLength caracteres"} else {'não foi possível ler'})
Add-Check 'Token Bot ESP local' $(if ($botLength -ge 32) {'OK'} elseif ($botLength -gt 0) {'INVÁLIDO'} elseif ($botLength -eq 0) {'AUSENTE'} else {'SEM ACESSO'}) $(if ($botLength -ge 0) {"presente; $botLength caracteres"} else {'não foi possível ler'})
Add-Check 'Log de inicialização' $(if (Test-Path -LiteralPath $logPath -PathType Leaf) {'OK'} else {'AINDA NÃO CRIADO'}) $logPath

if (Test-Path -LiteralPath $botConfigPath -PathType Leaf) {
    try {
        $botConfig = Get-Content -LiteralPath $botConfigPath -Raw | ConvertFrom-Json -ErrorAction Stop
        $endpoint = [string]$botConfig.botEspEndpoint
        $interval = [string]$botConfig.botEspCaptureIntervalMs
        $enabled = [string]$botConfig.enableBotEsp
        Add-Check 'Config Bot ESP' 'OK' "enableBotEsp=$enabled; endpoint=$endpoint; intervalo=${interval}ms (token oculto)"
    }
    catch { Add-Check 'Config Bot ESP' 'ERRO' 'JSON inválido ou arquivo sem permissão de leitura.' }
}
else { Add-Check 'Config Bot ESP' 'PENDENTE' $botConfigPath }

$gameProcess = Get-Process -Name 'cs2' -ErrorAction SilentlyContinue | Select-Object -First 1
Add-Check 'Processo do jogo' $(if ($gameProcess) {'ATIVO'} else {'NÃO ATIVO'}) $(if ($gameProcess) {"PID $($gameProcess.Id)"} else {'cs2.exe não está em execução'})
$ports = @(
    @{ Port = 5000; Name = 'Logitech GSI externo'; Address = [System.Net.IPAddress]::Loopback },
    @{ Port = 5105; Name = 'GSI Project B'; Address = [System.Net.IPAddress]::Loopback },
    @{ Port = 5106; Name = 'Bot ESP receiver'; Address = $botEspListenAddress },
    @{ Port = 5098; Name = 'Project B API'; Address = [System.Net.IPAddress]::Loopback }
)

if ($LaunchOverlay) {
    if ([string]::IsNullOrWhiteSpace($OverlayExe)) {
        $OverlayExe = Join-Path (Split-Path -Parent $PSScriptRoot) 'ProjectB-Overlay-0.14.0.exe'
    }
    if (Test-Path -LiteralPath $OverlayExe -PathType Leaf) {
        try {
            $started = Start-Process -FilePath $OverlayExe -PassThru
            Start-Sleep -Seconds 2
            Add-Check 'Inicialização do overlay' 'INICIADO' "PID $($started.Id); $OverlayExe"
        }
        catch { Add-Check 'Inicialização do overlay' 'ERRO' $_.Exception.Message }
    }
    else { Add-Check 'Inicialização do overlay' 'NÃO LOCALIZADO' $OverlayExe }
}

# Check listeners after the optional overlay launch.
foreach ($item in $ports) {
    $listening = Test-TcpPort -Address $item.Address -Port $item.Port
    Add-Check "Porta $($item.Port)" $(if ($listening) {'ESCUTANDO'} else {'FECHADA'}) ("{0} · {1}" -f $item.Name, $item.Address)
}

if (-not [string]::IsNullOrWhiteSpace($ServerRoot)) {
    $pluginDir = Join-Path $ServerRoot 'game\csgo\addons\counterstrikesharp\plugins\ProjectB.Cs2Adapter'
    $pluginDll = Join-Path $pluginDir 'ProjectB.Cs2Adapter.dll'
    $contractsDll = Join-Path $pluginDir 'ProjectB.Contracts.dll'
    $serverConfigPath = Join-Path $ServerRoot 'game\csgo\addons\counterstrikesharp\configs\ProjectBObserver.json'
    Add-Check 'Plugin do servidor' $(if (Test-Path -LiteralPath $pluginDll -PathType Leaf) {'OK'} else {'AUSENTE'}) $pluginDll
    Add-Check 'Contracts DLL' $(if (Test-Path -LiteralPath $contractsDll -PathType Leaf) {'OK'} else {'AUSENTE'}) $contractsDll
    if (Test-Path -LiteralPath $serverConfigPath -PathType Leaf) {
        try {
            $serverConfig = Get-Content -LiteralPath $serverConfigPath -Raw | ConvertFrom-Json -ErrorAction Stop
            $enabled = [string]$serverConfig.enableBotEsp
            $endpoint = [string]$serverConfig.botEspEndpoint
            $interval = [string]$serverConfig.botEspCaptureIntervalMs
            Add-Check 'Config do servidor' 'OK' "enableBotEsp=$enabled; endpoint=$endpoint; intervalo=${interval}ms (segredos ocultos)"
        }
        catch { Add-Check 'Config do servidor' 'ERRO' 'JSON inválido ou arquivo sem permissão de leitura.' }
    }
    else { Add-Check 'Config do servidor' 'AUSENTE' $serverConfigPath }
}

Write-Host 'RESULTADO' -ForegroundColor Cyan
$checks | Format-Table -AutoSize -Wrap
Write-Host ''
Write-Host 'Este diagnóstico não altera Registro, firewall, arquivos de configuração ou credenciais.' -ForegroundColor Green
Write-Host 'Bot ESP: local usa loopback; remoto vincula o IP privado/VPN do overlay e permite apenas o IP privado/VPN do servidor. Não exponha TCP 5106 à internet.' -ForegroundColor Yellow

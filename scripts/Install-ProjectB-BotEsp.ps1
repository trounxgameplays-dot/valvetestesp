$ErrorActionPreference = "Stop"

function Test-IsAdministrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdministrator)) {
    $argumentLine = '-NoProfile -ExecutionPolicy Bypass -File "' + "$PSCommandPath" + '"'
    Start-Process -FilePath "powershell.exe" -Verb RunAs -ArgumentList $argumentLine
    exit
}

Add-Type -AssemblyName System.Windows.Forms

$packageRoot = Split-Path -Parent $PSScriptRoot
$pluginSource = Join-Path $packageRoot "server-plugin"
$requiredPluginFiles = @("ProjectB.Cs2Adapter.dll", "ProjectB.Contracts.dll")
if (-not (Test-Path -LiteralPath $pluginSource)) { throw "Pasta server-plugin não encontrada: $pluginSource" }
foreach ($file in $requiredPluginFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $pluginSource $file))) { throw "Arquivo ausente no pacote: $file" }
}

# Ask for the config snippet so the installer also works when the overlay and
# the dedicated server are on different computers.
$snippetDialog = New-Object System.Windows.Forms.OpenFileDialog
$snippetDialog.Title = "Selecione bot-esp-server-config.json gerado pelo overlay"
$snippetDialog.Filter = "Project B Bot ESP config (bot-esp-server-config.json)|bot-esp-server-config.json|JSON (*.json)|*.json"
$snippetDialog.CheckFileExists = $true
$snippetDialog.FileName = "bot-esp-server-config.json"
$localProjectB = Join-Path $env:LOCALAPPDATA "ProjectB"
if (Test-Path -LiteralPath $localProjectB -PathType Container) {
    $snippetDialog.InitialDirectory = $localProjectB
}
if ($snippetDialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
    Write-Host "Cancelado. Nenhum arquivo alterado."
    return
}

$snippetPath = $snippetDialog.FileName
$snippet = Get-Content -LiteralPath $snippetPath -Raw | ConvertFrom-Json
if (-not $snippet.enableBotEsp -or
    [string]::IsNullOrWhiteSpace($snippet.botEspObserverSteamId) -or
    $snippet.botEspObserverSteamId -notmatch '^\d{15,20}$' -or
    [string]::IsNullOrWhiteSpace($snippet.botEspToken) -or
    $snippet.botEspToken.Length -lt 32) {
    throw "O snippet Bot ESP está incompleto ou inválido."
}

$endpointUri = $null
if (-not [Uri]::TryCreate([string]$snippet.botEspEndpoint, [UriKind]::Absolute, [ref]$endpointUri)) {
    throw "botEspEndpoint não é uma URL válida."
}
$endpointIp = $null
if (-not [System.Net.IPAddress]::TryParse($endpointUri.Host, [ref]$endpointIp)) {
    throw "botEspEndpoint deve usar um endereço IPv4 literal, não hostname."
}
$endpointBytes = $endpointIp.GetAddressBytes()
$isPrivate = ($endpointIp.AddressFamily -eq [System.Net.Sockets.AddressFamily]::InterNetwork) -and (
    $endpointBytes[0] -eq 10 -or
    ($endpointBytes[0] -eq 172 -and $endpointBytes[1] -ge 16 -and $endpointBytes[1] -le 31) -or
    ($endpointBytes[0] -eq 192 -and $endpointBytes[1] -eq 168) -or
    ($endpointBytes[0] -eq 100 -and $endpointBytes[1] -ge 64 -and $endpointBytes[1] -le 127)
)
$isLoopback = [System.Net.IPAddress]::IsLoopback($endpointIp)
if ($endpointUri.Scheme -ne "http" -or
    $endpointUri.Port -ne 5106 -or
    $endpointUri.AbsolutePath -ne "/" -or
    (-not $isLoopback -and -not $isPrivate)) {
    throw "Endpoint deve ser HTTP na porta 5106 e apontar para loopback ou IPv4 privado/VPN."
}

if (-not $isLoopback) {
    $newLine = [Environment]::NewLine
    $message = "O feed será enviado a $($endpointUri.Host):5106 por HTTP." + $newLine + $newLine +
        "Continue somente se este endereço pertence ao PC do overlay e a comunicação passa por VPN privada criptografada (WireGuard/Tailscale) ou LAN de laboratório isolada. Não use IP público nem redirecionamento de porta no roteador." + $newLine + $newLine +
        "Deseja continuar?"
    $answer = [System.Windows.Forms.MessageBox]::Show(
        $message,
        "Project B — confirmar rede privada",
        [System.Windows.Forms.MessageBoxButtons]::OKCancel,
        [System.Windows.Forms.MessageBoxIcon]::Warning)
    if ($answer -ne [System.Windows.Forms.DialogResult]::OK) {
        Write-Host "Cancelado. Nenhum arquivo alterado."
        return
    }
}

$folderDialog = New-Object System.Windows.Forms.FolderBrowserDialog
$folderDialog.Description = "Selecione a pasta plugins do CounterStrikeSharp no SERVIDOR DEDICADO: game\csgo\addons\counterstrikesharp\plugins"
$folderDialog.ShowNewFolderButton = $false
if ($folderDialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
    Write-Host "Cancelado. Nenhum arquivo alterado."
    return
}

$pluginDestination = Join-Path $folderDialog.SelectedPath "ProjectB.Cs2Adapter"
New-Item -ItemType Directory -Force -Path $pluginDestination | Out-Null
Copy-Item -Path (Join-Path $pluginSource "*") -Destination $pluginDestination -Recurse -Force
foreach ($file in $requiredPluginFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $pluginDestination $file))) { throw "Falha ao copiar $file" }
}

$configDialog = New-Object System.Windows.Forms.OpenFileDialog
$configDialog.Title = "Selecione ProjectBObserver.json em addons\counterstrikesharp\configs"
$configDialog.Filter = "Project B config (ProjectBObserver.json)|ProjectBObserver.json|JSON (*.json)|*.json"
$configDialog.CheckFileExists = $false
$configDialog.FileName = "ProjectBObserver.json"
if ($configDialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
    Write-Host "Plugin copiado, mas a seleção da configuração foi cancelada." -ForegroundColor Yellow
    Write-Host "Plugin: $pluginDestination"
    return
}
$configPath = $configDialog.FileName

if (Test-Path -LiteralPath $configPath) {
    $serverConfig = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
} else {
    $serverConfig = [pscustomobject]@{
        apiUrl = ""
        serverToken = ""
        signingSecret = ""
        serverId = "projectb-bot-lab"
        matchId = "bot-lab-session"
        captureIntervalMs = 500
        allowLiveMatchTelemetry = $false
        maps = @{}
    }
}

$fields = @("enableBotEsp", "botEspObserverSteamId", "botEspEndpoint", "botEspToken", "botEspCaptureIntervalMs")
foreach ($name in $fields) {
    $value = $snippet.$name
    $property = $serverConfig.PSObject.Properties[$name]
    if ($null -ne $property) { $property.Value = $value }
    else { $serverConfig | Add-Member -NotePropertyName $name -NotePropertyValue $value }
}

$backupPath = "$configPath.backup-$(Get-Date -Format yyyyMMdd-HHmmss)"
if (Test-Path -LiteralPath $configPath) { Copy-Item -LiteralPath $configPath -Destination $backupPath }
$tempPath = "$configPath.tmp"
$serverConfig | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $tempPath -Encoding UTF8
Move-Item -LiteralPath $tempPath -Destination $configPath -Force

Write-Host ""
Write-Host "PROJECT B BOT ESP INSTALADO" -ForegroundColor Green
Write-Host "Plugin: $pluginDestination"
Write-Host "Configuração: $configPath"
if (Test-Path -LiteralPath $backupPath) { Write-Host "Backup: $backupPath" }
Write-Host "Identidade do observador configurada (SteamID oculto)."
Write-Host "Endpoint: $($serverConfig.botEspEndpoint)"
Write-Host "Token oculto. Reinicie o servidor dedicado para carregar o plugin."

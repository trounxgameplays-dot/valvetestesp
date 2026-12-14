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

$packageRoot = Split-Path -Parent $PSScriptRoot
$pluginSource = Join-Path $packageRoot "server-plugin"
$requiredPluginFiles = @("ProjectB.Cs2Adapter.dll", "ProjectB.Contracts.dll")
if (-not (Test-Path -LiteralPath $pluginSource)) { throw "Pasta server-plugin não encontrada: $pluginSource" }
foreach ($file in $requiredPluginFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $pluginSource $file))) { throw "Arquivo ausente no pacote: $file" }
}

$snippetPath = Join-Path $env:LOCALAPPDATA "ProjectB\bot-esp-server-config.json"
if (-not (Test-Path -LiteralPath $snippetPath)) {
    throw "Snippet Bot ESP não encontrado. Abra primeiro o Project B, confirme GSI CONECTADO e execute novamente."
}
$snippet = Get-Content -LiteralPath $snippetPath -Raw | ConvertFrom-Json
if (-not $snippet.enableBotEsp -or [string]::IsNullOrWhiteSpace($snippet.botEspObserverSteamId) -or
    [string]::IsNullOrWhiteSpace($snippet.botEspToken) -or $snippet.botEspToken.Length -lt 32 -or
    $snippet.botEspEndpoint -ne "http://127.0.0.1:5106/") {
    throw "O snippet Bot ESP está incompleto ou não aponta para o receiver local esperado."
}

Add-Type -AssemblyName System.Windows.Forms
$folderDialog = New-Object System.Windows.Forms.FolderBrowserDialog
$folderDialog.Description = "Selecione a pasta plugins do CounterStrikeSharp no SERVIDOR DEDICADO: game\csgo\addons\counterstrikesharp\plugins"
$folderDialog.ShowNewFolderButton = $false
if ($folderDialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { Write-Host "Cancelado. Nenhum arquivo alterado."; return }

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
Write-Host "Observer: $($serverConfig.botEspObserverSteamId)"
Write-Host "Endpoint: $($serverConfig.botEspEndpoint)"
Write-Host "Token oculto. Reinicie o servidor dedicado para carregar o plugin."

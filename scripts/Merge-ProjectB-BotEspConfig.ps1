$ErrorActionPreference = "Stop"

$snippetPath = Join-Path $env:LOCALAPPDATA "ProjectB\bot-esp-server-config.json"
if (-not (Test-Path -LiteralPath $snippetPath)) {
    throw "Arquivo gerado pelo overlay não encontrado: $snippetPath. Abra o Project B, conecte o GSI e tente novamente."
}

Add-Type -AssemblyName System.Windows.Forms
$dialog = New-Object System.Windows.Forms.OpenFileDialog
$dialog.Title = "Selecione ProjectBObserver.json do servidor dedicado local"
$dialog.Filter = "Project B server config (ProjectBObserver.json)|ProjectBObserver.json|JSON (*.json)|*.json"
$dialog.CheckFileExists = $true
if ($dialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
    Write-Host "Operação cancelada. Nenhum arquivo foi alterado."
    return
}

$targetPath = $dialog.FileName
$snippet = Get-Content -LiteralPath $snippetPath -Raw | ConvertFrom-Json
if (-not $snippet.enableBotEsp -or
    [string]::IsNullOrWhiteSpace($snippet.botEspObserverSteamId) -or
    [string]::IsNullOrWhiteSpace($snippet.botEspToken) -or
    $snippet.botEspToken.Length -lt 32 -or
    $snippet.botEspEndpoint -ne "http://127.0.0.1:5106/") {
    throw "O snippet Bot ESP está incompleto ou não aponta para o receiver loopback esperado."
}

if (Test-Path -LiteralPath $targetPath) {
    $target = Get-Content -LiteralPath $targetPath -Raw | ConvertFrom-Json
} else {
    $target = [pscustomobject]@{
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

$fields = @(
    "enableBotEsp",
    "botEspObserverSteamId",
    "botEspEndpoint",
    "botEspToken",
    "botEspCaptureIntervalMs"
)

foreach ($name in $fields) {
    $value = $snippet.$name
    $property = $target.PSObject.Properties[$name]
    if ($null -ne $property) {
        $property.Value = $value
    } else {
        $target | Add-Member -NotePropertyName $name -NotePropertyValue $value
    }
}

$backupPath = "$targetPath.backup-$(Get-Date -Format yyyyMMdd-HHmmss)"
if (Test-Path -LiteralPath $targetPath) {
    Copy-Item -LiteralPath $targetPath -Destination $backupPath
}

$tempPath = "$targetPath.tmp"
$target | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $tempPath -Encoding UTF8
Move-Item -LiteralPath $tempPath -Destination $targetPath -Force

Write-Host ""
Write-Host "Project B Bot ESP foi mesclado na configuração do servidor." -ForegroundColor Green
Write-Host "Configuração: $targetPath"
if (Test-Path -LiteralPath $backupPath) {
    Write-Host "Backup: $backupPath"
}
Write-Host "EnableBotEsp: $($target.enableBotEsp)"
Write-Host "Observer SteamID: $($target.botEspObserverSteamId)"
Write-Host "Endpoint local: $($target.botEspEndpoint)"
Write-Host "O token não é exibido. Reinicie/recarregue o plugin CounterStrikeSharp."

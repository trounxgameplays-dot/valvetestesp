# Configure secrets for a single Project B deployment.
# Secrets are entered as secure strings and are never printed by this script.
$ErrorActionPreference = "Stop"

function Read-PlainSecret([string]$Prompt) {
    $secure = Read-Host -Prompt $Prompt -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try {
        return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
    }
}

function Set-UserEnvironment([string]$Name, [string]$Value) {
    [Environment]::SetEnvironmentVariable($Name, $Value, [EnvironmentVariableTarget]::User)
    [Environment]::SetEnvironmentVariable($Name, $Value, [EnvironmentVariableTarget]::Process)
}

Write-Host ""
Write-Host "Project B — configuração local" -ForegroundColor Cyan
Write-Host "Os quatro segredos precisam ser independentes e ter pelo menos 32 caracteres."
Write-Host "Use os mesmos valores de servidor e assinatura no arquivo ProjectBObserver.json do CS2."
Write-Host ""

$serverId = Read-Host "PROJECTB_SERVER_ID (identificador curto deste servidor)"
if ([string]::IsNullOrWhiteSpace($serverId) -or $serverId.Trim().Length -gt 80) {
    throw "PROJECTB_SERVER_ID é obrigatório e deve ter até 80 caracteres."
}
$serverId = $serverId.Trim()

$apiUrl = Read-Host "URL da API [http://127.0.0.1:5098/]"
if ([string]::IsNullOrWhiteSpace($apiUrl)) { $apiUrl = "http://127.0.0.1:5098/" }
$parsedApiUrl = $null
if (-not [Uri]::TryCreate($apiUrl, [UriKind]::Absolute, [ref]$parsedApiUrl)) {
    throw "URL da API inválida."
}
if ($parsedApiUrl.Scheme -ne "https" -and
    -not ($parsedApiUrl.Scheme -eq "http" -and $parsedApiUrl.IsLoopback)) {
    throw "Use HTTPS para acesso remoto. HTTP só é permitido em localhost."
}
if (-not $apiUrl.EndsWith("/")) { $apiUrl += "/" }

$operatorToken = Read-PlainSecret "PROJECTB_API_TOKEN — segredo do operador"
$readerToken = Read-PlainSecret "PROJECTB_READER_TOKEN — segredo de leitura"
$serverToken = Read-PlainSecret "PROJECTB_SERVER_TOKEN — segredo do plugin CS2"
$signingSecret = Read-PlainSecret "PROJECTB_SIGNING_SECRET — segredo HMAC independente"

$secrets = @($operatorToken, $readerToken, $serverToken, $signingSecret)
foreach ($secret in $secrets) {
    if ([string]::IsNullOrWhiteSpace($secret) -or $secret.Length -lt 32) {
        throw "Cada segredo deve ter pelo menos 32 caracteres."
    }
}
if (($secrets | Select-Object -Unique).Count -ne 4) {
    throw "Os quatro segredos precisam ser diferentes entre si."
}

# The API runs under this Windows account. User scope avoids exposing secrets
# as machine-wide environment variables. Protect this Windows account.
$values = @{
    PROJECTB_SERVER_ID = $serverId
    PROJECTB_API_TOKEN = $operatorToken
    PROJECTB_READER_TOKEN = $readerToken
    PROJECTB_SERVER_TOKEN = $serverToken
    PROJECTB_SIGNING_SECRET = $signingSecret
    PROJECTB_API_URL = $apiUrl
    PROJECTB_MAPS_DIR = (Join-Path $env:LOCALAPPDATA "ProjectB\maps")
}
foreach ($entry in $values.GetEnumerator()) {
    Set-UserEnvironment $entry.Key $entry.Value
}

$mapsDirectory = Join-Path $env:LOCALAPPDATA "ProjectB\maps"
New-Item -ItemType Directory -Path $mapsDirectory -Force | Out-Null

Write-Host ""
Write-Host "Configuração salva no perfil Windows atual." -ForegroundColor Green
Write-Host "Pasta para imagens reais dos mapas: $mapsDirectory"
Write-Host "Feche e reabra os aplicativos. Se os atalhos não enxergarem as novas variáveis, saia e entre no Windows."
Write-Host ""
Write-Host "No servidor CS2, use serverToken e signingSecret correspondentes no ProjectBObserver.json."
Write-Host "Não compartilhe esses valores em chat nem os salve no repositório."

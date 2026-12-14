# Configure credentials for a combined host, an API host, or a desktop-only workstation.
# Secrets are entered as secure strings and are never printed by this script.
param(
    [ValidateSet("Combined", "ApiHost", "Desktop")]
    [string]$Role = "Combined"
)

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
Write-Host "Project B — configuração local ($Role)" -ForegroundColor Cyan
Write-Host "Os segredos são digitados sem aparecer na tela e não são impressos pelo script."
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
if ([string]::IsNullOrWhiteSpace($operatorToken) -or $operatorToken.Length -lt 32) {
    throw "PROJECTB_API_TOKEN deve ter pelo menos 32 caracteres."
}

$values = @{
    PROJECTB_SERVER_ID = $serverId
    PROJECTB_API_TOKEN = $operatorToken
    PROJECTB_API_URL = $apiUrl
    PROJECTB_MAPS_DIR = (Join-Path $env:LOCALAPPDATA "ProjectB\maps")
}

if ($Role -ne "Desktop") {
    $readerToken = Read-PlainSecret "PROJECTB_READER_TOKEN — segredo de leitura"
    $serverToken = Read-PlainSecret "PROJECTB_SERVER_TOKEN — segredo do plugin CS2"
    $signingSecret = Read-PlainSecret "PROJECTB_SIGNING_SECRET — segredo HMAC independente"

    $apiSecrets = @($operatorToken, $readerToken, $serverToken, $signingSecret)
    foreach ($secret in $apiSecrets) {
        if ([string]::IsNullOrWhiteSpace($secret) -or $secret.Length -lt 32) {
            throw "Cada segredo da API deve ter pelo menos 32 caracteres."
        }
    }
    if (($apiSecrets | Select-Object -Unique).Count -ne 4) {
        throw "Os quatro segredos da API precisam ser diferentes entre si."
    }

    $values["PROJECTB_READER_TOKEN"] = $readerToken
    $values["PROJECTB_SERVER_TOKEN"] = $serverToken
    $values["PROJECTB_SIGNING_SECRET"] = $signingSecret
}

# User scope limits credential visibility to the Windows account running the API.
# Protect this account. For a service running as another account, configure that
# service account's environment separately.
foreach ($entry in $values.GetEnumerator()) {
    Set-UserEnvironment $entry.Key $entry.Value
}

$mapsDirectory = Join-Path $env:LOCALAPPDATA "ProjectB\maps"
New-Item -ItemType Directory -Path $mapsDirectory -Force | Out-Null

Write-Host ""
Write-Host "Configuração salva no perfil Windows atual." -ForegroundColor Green
Write-Host "Pasta para imagens reais dos mapas: $mapsDirectory"
if ($Role -eq "Desktop") {
    Write-Host "Esta estação recebeu somente o token do operador, a URL da API e o ID do servidor."
}
else {
    Write-Host "Esta conta está configurada para executar a API. Use a mesma conta ao iniciar o processo."
    Write-Host "No servidor CS2, configure serverToken e signingSecret correspondentes no ProjectBObserver.json."
}
Write-Host "Feche e reabra os aplicativos. Se os atalhos não enxergarem as variáveis novas, saia e entre no Windows."
Write-Host "Não compartilhe segredos em chat nem os salve no repositório."

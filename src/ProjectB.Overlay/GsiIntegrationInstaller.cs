using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;

namespace ProjectB.Overlay;

public sealed record GsiInstallResult(bool Success, string Message, string? ConfigPath);

public static class GsiIntegrationInstaller
{
    public const string GameRoot = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive";
    private const string ConfigFileName = "gamestate_integration_projectb.cfg";

    public static string GetDataDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectB");

    public static string GetOrCreateToken()
    {
        var directory = GetDataDirectory();
        Directory.CreateDirectory(directory);
        var tokenPath = Path.Combine(directory, "gsi-token.txt");
        if (File.Exists(tokenPath))
        {
            var existing = File.ReadAllText(tokenPath).Trim();
            if (existing.Length >= 32)
                return existing;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        File.WriteAllText(tokenPath, token);
        return token;
    }

    public static async Task<GsiInstallResult> EnsureInstalledAsync(string token)
    {
        var configDirectory = Path.Combine(GameRoot, "game", "csgo", "cfg");
        if (!Directory.Exists(configDirectory))
            return new GsiInstallResult(false,
                "Não encontrei a pasta do CS2 no caminho informado. Confira a instalação pela Steam.",
                null);

        var destination = Path.Combine(configDirectory, ConfigFileName);
        var content = BuildConfig(token);

        try
        {
            if (File.Exists(destination) &&
                string.Equals(await File.ReadAllTextAsync(destination), content, StringComparison.Ordinal))
            {
                return new GsiInstallResult(true, "Integração GSI já configurada.", destination);
            }

            try
            {
                await File.WriteAllTextAsync(destination, content);
            }
            catch (UnauthorizedAccessException)
            {
                var elevated = await CopyWithElevationAsync(content, destination);
                if (!elevated)
                    return new GsiInstallResult(false,
                        "O Windows não autorizou instalar o arquivo GSI. Execute o overlay novamente e aceite a solicitação do Controle de Conta de Usuário.",
                        destination);
            }

            return new GsiInstallResult(true, "Integração GSI Project B instalada sem alterar o arquivo Logitech.", destination);
        }
        catch (Exception exception)
        {
            return new GsiInstallResult(false, $"Falha ao configurar GSI: {exception.Message}", destination);
        }
    }

    private static string BuildConfig(string token) => $@"""Project B CS2 Overlay GSI""
{{
    ""uri"" ""http://127.0.0.1:{GsiHttpReceiver.DefaultPort}/gsi""
    ""timeout"" ""2.0""
    ""buffer"" ""0.1""
    ""throttle"" ""0.1""
    ""heartbeat"" ""5.0""
    ""auth""
    {{
        ""token"" ""{token}""
    }}
    ""output""
    {{
        ""precision_time"" ""2""
        ""precision_position"" ""1""
        ""precision_vector"" ""2""
    }}
    ""data""
    {{
        ""provider"" ""1""
        ""map"" ""1""
        ""round"" ""1""
        ""player_id"" ""1""
        ""player_state"" ""1""
        ""player_weapons"" ""1""
        ""player_match_stats"" ""1""
        ""player_position"" ""1""
    }}
}}
";

    private static async Task<bool> CopyWithElevationAsync(string content, string destination)
    {
        var dataDirectory = GetDataDirectory();
        Directory.CreateDirectory(dataDirectory);
        var source = Path.Combine(dataDirectory, ConfigFileName);
        var script = Path.Combine(dataDirectory, "Install-ProjectB-GSI.ps1");
        var scriptContent = """
param(
    [Parameter(Mandatory=$true)][string]$Source,
    [Parameter(Mandatory=$true)][string]$Destination
)
$ErrorActionPreference = "Stop"
if (-not (Test-Path -LiteralPath $Source)) { throw "GSI source file not found." }
$parent = Split-Path -Parent $Destination
if (-not (Test-Path -LiteralPath $parent)) { throw "CS2 config folder not found." }
Copy-Item -LiteralPath $Source -Destination $Destination -Force
if (-not (Test-Path -LiteralPath $Destination)) { throw "GSI config copy failed." }
""";
        await File.WriteAllTextAsync(source, content);
        await File.WriteAllTextAsync(script, scriptContent);

        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-File");
        start.ArgumentList.Add(script);
        start.ArgumentList.Add("-Source");
        start.ArgumentList.Add(source);
        start.ArgumentList.Add("-Destination");
        start.ArgumentList.Add(destination);

        try
        {
            using var process = Process.Start(start);
            if (process is null)
                return false;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            return false;
        }
    }
}

using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProjectB.Contracts;

namespace ProjectB.Overlay;

public sealed record BotEspServerConfigSnippet(
    bool EnableBotEsp,
    string BotEspObserverSteamId,
    string BotEspEndpoint,
    string BotEspToken,
    int BotEspCaptureIntervalMs);

public static class BotEspIntegrationInstaller
{
    public const string LocalEndpoint = "http://127.0.0.1:5106/";
    private const string NetworkSettingsFileName = "bot-esp-network-settings.json";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static string GetToken()
    {
        var directory = GsiIntegrationInstaller.GetDataDirectory();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "bot-esp-token.txt");

        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path).Trim();
            if (existing.Length >= 32)
                return existing;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        File.WriteAllText(path, token, new UTF8Encoding(false));
        return token;
    }

    public static BotEspNetworkSettings LoadNetworkSettings()
    {
        var path = GetNetworkSettingsPath();
        if (!File.Exists(path))
            return new BotEspNetworkSettings();

        try
        {
            var settings = JsonSerializer.Deserialize<BotEspNetworkSettings>(
                File.ReadAllText(path), JsonOptions);
            if (settings is not null &&
                settings.TryResolve(out _, out _, out _, out _))
                return settings;
        }
        catch
        {
            // Corrupt or outdated settings safely fall back to loopback.
        }

        return new BotEspNetworkSettings();
    }

    public static string SaveNetworkSettings(BotEspNetworkSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.TryResolve(out _, out _, out _, out var error))
            throw new InvalidOperationException(error);

        var directory = GsiIntegrationInstaller.GetDataDirectory();
        Directory.CreateDirectory(directory);
        var path = GetNetworkSettingsPath();
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(settings, JsonOptions),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    public static string GetNetworkSettingsPath() =>
        Path.Combine(GsiIntegrationInstaller.GetDataDirectory(), NetworkSettingsFileName);

    public static string GetServerConfigSnippetPath() =>
        Path.Combine(GsiIntegrationInstaller.GetDataDirectory(), "bot-esp-server-config.json");

    public static string WriteServerConfigSnippet(string observerSteamId, string token)
    {
        if (string.IsNullOrWhiteSpace(observerSteamId) ||
            observerSteamId.Length is < 15 or > 20 ||
            observerSteamId.Any(character => !char.IsAsciiDigit(character)))
            throw new ArgumentException("A numeric SteamID is required.", nameof(observerSteamId));
        if (string.IsNullOrWhiteSpace(token) || token.Length < 32)
            throw new ArgumentException("Bot ESP token is invalid.", nameof(token));

        var networkSettings = LoadNetworkSettings();
        if (!networkSettings.TryResolve(out _, out _, out var endpoint, out var error))
            throw new InvalidOperationException(error);

        var snippet = new BotEspServerConfigSnippet(
            EnableBotEsp: true,
            BotEspObserverSteamId: observerSteamId,
            BotEspEndpoint: endpoint,
            BotEspToken: token,
            BotEspCaptureIntervalMs: 100);

        var directory = GsiIntegrationInstaller.GetDataDirectory();
        Directory.CreateDirectory(directory);
        var path = GetServerConfigSnippetPath();
        var json = JsonSerializer.Serialize(snippet, JsonOptions);
        File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }
}

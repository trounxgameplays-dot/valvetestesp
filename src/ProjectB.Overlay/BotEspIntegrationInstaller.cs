using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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

    public static string WriteServerConfigSnippet(string observerSteamId, string token)
    {
        if (string.IsNullOrWhiteSpace(observerSteamId) ||
            observerSteamId.Length is < 15 or > 20 ||
            observerSteamId.Any(character => !char.IsAsciiDigit(character)))
            throw new ArgumentException("A numeric SteamID is required.", nameof(observerSteamId));
        if (string.IsNullOrWhiteSpace(token) || token.Length < 32)
            throw new ArgumentException("Bot ESP token is invalid.", nameof(token));

        var snippet = new BotEspServerConfigSnippet(
            EnableBotEsp: true,
            BotEspObserverSteamId: observerSteamId,
            BotEspEndpoint: LocalEndpoint,
            BotEspToken: token,
            BotEspCaptureIntervalMs: 100);

        var directory = GsiIntegrationInstaller.GetDataDirectory();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "bot-esp-server-config.json");
        var json = JsonSerializer.Serialize(snippet, JsonOptions);
        File.WriteAllText(path, json, new UTF8Encoding(false));
        return path;
    }
}

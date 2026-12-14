using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using ProjectB.Contracts;

namespace ProjectB.Cs2Adapter;

[MinimumApiVersion(80)]
public sealed class ProjectBObserverPlugin : BasePlugin
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private AdapterConfig? _config;
    private HttpClient? _httpClient;
    private CancellationTokenSource? _shutdown;
    private int _sendInProgress;
    private string? _lastMapWarning;
    private DateTimeOffset _lastNetworkWarning = DateTimeOffset.MinValue;

    public override string ModuleName => "Project B Server Telemetry Adapter";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "Project B";
    public override string ModuleDescription => "Sends authenticated snapshots from an administrator-operated CS2 server to Project B.";

    public override void Load(bool hotReload)
    {
        var configPath = Path.Combine(
            Server.GameDirectory,
            "addons",
            "counterstrikesharp",
            "configs",
            "ProjectBObserver.json");

        try
        {
            if (!File.Exists(configPath))
            {
                Logger.LogError("Project B config not found at {Path}. Copy the example config and set real server values.", configPath);
                return;
            }

            _config = JsonSerializer.Deserialize<AdapterConfig>(File.ReadAllText(configPath), JsonOptions)
                ?? throw new InvalidOperationException("The Project B config file is empty or invalid.");

            ValidateConfig(_config);

            if (!_config.AllowLiveMatchTelemetry)
            {
                Logger.LogWarning("Telemetry export is disabled. Set allowLiveMatchTelemetry=true only on a private server you own or administer.");
                return;
            }

            _httpClient = new HttpClient { BaseAddress = new Uri(_config.ApiUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(2) };
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _config.ApiToken);
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-ProjectB-ServerId", _config.ServerId);
            _shutdown = new CancellationTokenSource();

            AddTimer(
                _config.CaptureIntervalMs / 1000.0f,
                CaptureAndQueue,
                TimerFlags.REPEAT);

            Logger.LogInformation(
                "Project B adapter loaded for server {ServerId}. Match ID: {MatchId}. Capture interval: {Interval} ms.",
                _config.ServerId,
                _config.MatchId,
                _config.CaptureIntervalMs);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Project B adapter could not start. Check the local config file and CounterStrikeSharp version.");
            _httpClient?.Dispose();
            _httpClient = null;
            _shutdown?.Dispose();
            _shutdown = null;
        }
    }

    public override void Unload(bool hotReload)
    {
        _shutdown?.Cancel();
        _httpClient?.Dispose();
        _httpClient = null;
        _shutdown?.Dispose();
        _shutdown = null;
    }

    private void CaptureAndQueue()
    {
        if (_config is null || _httpClient is null || _shutdown is null || _shutdown.IsCancellationRequested)
            return;

        var mapName = Server.MapName;
        var calibration = _config.Maps.FirstOrDefault(
            item => string.Equals(item.Key, mapName, StringComparison.OrdinalIgnoreCase)).Value;

        if (calibration is null || !calibration.IsValid)
        {
            if (!string.Equals(_lastMapWarning, mapName, StringComparison.OrdinalIgnoreCase))
            {
                Logger.LogWarning("No valid real map calibration exists for {Map}. No player positions will be sent.", mapName);
                _lastMapWarning = mapName;
            }
            return;
        }

        var players = new List<PlayerSnapshot>();
        foreach (var controller in Utilities.GetPlayers())
        {
            try
            {
                if (!controller.IsValid || !controller.PlayerPawn.IsValid)
                    continue;

                var pawn = controller.PlayerPawn.Value;
                if (pawn is null || !pawn.IsValid)
                    continue;

                var origin = pawn.AbsOrigin;
                if (origin is null)
                    continue;

                if (!calibration.TryTransform(
                    origin.X,
                    origin.Y,
                    pawn.EyeAngles.Y,
                    out var x,
                    out var y,
                    out var yaw))
                {
                    WarnNetworkOrCalibration(
                        "One or more players are outside the configured map bounds. Snapshot skipped; adjust the map calibration using real server coordinates.");
                    return;
                }

                var rawId = controller.NetworkIDString;
                if (string.IsNullOrWhiteSpace(rawId) || controller.IsBot)
                    rawId = $"slot:{controller.Slot}:{rawId}";

                var displayName = (controller.PlayerName ?? $"Player {controller.Slot}").Trim();
                if (displayName.Length > 40)
                    displayName = displayName[..40];

                players.Add(new PlayerSnapshot
                {
                    PlayerId = CreatePseudonymousPlayerId(_config, rawId),
                    DisplayName = displayName,
                    Team = MapTeam(controller.Team),
                    X = x,
                    Y = y,
                    Yaw = yaw,
                    Health = Math.Clamp(pawn.Health, 0, 100),
                    Armor = Math.Clamp(pawn.ArmorValue, 0, 100),
                    IsAlive = pawn.Health > 0
                });
            }
            catch (Exception exception)
            {
                Logger.LogDebug("Skipping a player whose server entity was unavailable during capture: {Message}", exception.Message);
            }
        }

        var snapshot = new MatchSnapshot
        {
            SchemaVersion = 1,
            ServerId = _config.ServerId,
            MatchId = _config.MatchId,
            MapName = mapName,
            Tick = (ulong)Math.Max(Server.TickCount, 0),
            CapturedAtUtc = DateTimeOffset.UtcNow,
            Players = players
        };

        if (Interlocked.CompareExchange(ref _sendInProgress, 1, 0) != 0)
            return;

        _ = SendSnapshotAsync(snapshot, _shutdown.Token);
    }

    private async Task SendSnapshotAsync(MatchSnapshot snapshot, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient!.PostAsJsonAsync(
                "api/v1/snapshot",
                snapshot,
                JsonOptions,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                WarnNetworkOrCalibration(
                    $"Project B API returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}). Check API URL, token and server ID.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Plugin is unloading.
        }
        catch (Exception exception)
        {
            WarnNetworkOrCalibration($"Could not send telemetry to Project B API: {exception.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _sendInProgress, 0);
        }
    }

    private void WarnNetworkOrCalibration(string message)
    {
        if (DateTimeOffset.UtcNow - _lastNetworkWarning < TimeSpan.FromSeconds(10))
            return;

        _lastNetworkWarning = DateTimeOffset.UtcNow;
        Logger.LogWarning("{Message}", message);
    }

    private static string MapTeam(CsTeam team) => team switch
    {
        CsTeam.Terrorist => "T",
        CsTeam.CounterTerrorist => "CT",
        CsTeam.Spectator => "Spectator",
        _ => "Spectator"
    };

    private static string CreatePseudonymousPlayerId(AdapterConfig config, string serverPlayerId)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(config.ApiToken));
        var digest = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{config.ServerId}:{serverPlayerId}"));
        return Convert.ToHexString(digest.AsSpan(0, 10)).ToLowerInvariant();
    }

    private static void ValidateConfig(AdapterConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.ServerId) || config.ServerId.Length > 80)
            throw new InvalidOperationException("serverId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(config.MatchId) || config.MatchId.Length > 80)
            throw new InvalidOperationException("matchId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(config.ApiToken) || config.ApiToken.Length < 32)
            throw new InvalidOperationException("apiToken must contain at least 32 characters.");
        if (config.CaptureIntervalMs is < 250 or > 2000)
            throw new InvalidOperationException("captureIntervalMs must be between 250 and 2000.");
        if (!Uri.TryCreate(config.ApiUrl, UriKind.Absolute, out var apiUri) ||
            !(apiUri.Scheme == Uri.UriSchemeHttps || (apiUri.Scheme == Uri.UriSchemeHttp && apiUri.IsLoopback)))
        {
            throw new InvalidOperationException("apiUrl must use HTTPS; HTTP is allowed only for localhost.");
        }
        if (config.Maps is null || (config.AllowLiveMatchTelemetry &&
            (config.Maps.Count == 0 || config.Maps.Any(item => item.Value is null || !item.Value.IsValid))))
        {
            throw new InvalidOperationException("When live export is enabled, at least one valid real map calibration must be configured.");
        }
    }

    private sealed class AdapterConfig
    {
        public string ApiUrl { get; init; } = string.Empty;
        public string ApiToken { get; init; } = string.Empty;
        public string ServerId { get; init; } = string.Empty;
        public string MatchId { get; init; } = string.Empty;
        public int CaptureIntervalMs { get; init; } = 500;
        public bool AllowLiveMatchTelemetry { get; init; }
        public Dictionary<string, MapCalibration> Maps { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }
}

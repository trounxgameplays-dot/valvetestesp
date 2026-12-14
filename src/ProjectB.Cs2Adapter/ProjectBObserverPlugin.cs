using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using ProjectB.Contracts;

namespace ProjectB.Cs2Adapter;

[MinimumApiVersion(80)]
public sealed class ProjectBObserverPlugin : BasePlugin
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private AdapterConfig? _config;
    private string? _configPath;
    private HttpClient? _httpClient;
    private HttpClient? _botEspHttpClient;
    private CancellationTokenSource? _shutdown;
    private CalibrationSession? _calibrationSession;
    private int _sendInProgress;
    private int _botEspSendInProgress;
    private string? _lastMapWarning;
    private DateTimeOffset _lastNetworkWarning = DateTimeOffset.MinValue;
    private readonly ConcurrentQueue<MatchEvent> _pendingEvents = new();
    private int _queuedEventCount;
    private int _eventSendInProgress;
    private long _eventSequence;
    private int _roundNumber;
    private DateTimeOffset _nextEventRetryUtc = DateTimeOffset.MinValue;

    public override string ModuleName => "Project B Server Telemetry Adapter";
    public override string ModuleVersion => "1.3.0";
    public override string ModuleAuthor => "Project B";
    public override string ModuleDescription => "Authenticated server-side CS2 telemetry, measured map calibration and match event timeline.";

    public override void Load(bool hotReload)
    {
        _configPath = Path.Combine(
            Server.GameDirectory,
            "addons",
            "counterstrikesharp",
            "configs",
            "ProjectBObserver.json");

        try
        {
            if (!File.Exists(_configPath))
            {
                Logger.LogError("Project B config not found at {Path}. Copy the example config and set real server values.", _configPath);
                return;
            }

            _config = JsonSerializer.Deserialize<AdapterConfig>(File.ReadAllText(_configPath), JsonOptions)
                ?? throw new InvalidOperationException("The Project B config file is empty or invalid.");

            ValidateConfig(_config);

            AddTimer(1.0f, LogCalibrationSessionStatus, TimerFlags.REPEAT);

            if (!_config.AllowLiveMatchTelemetry && !_config.EnableBotEsp)
            {
                Logger.LogWarning("Telemetry export and Bot ESP are disabled. Map calibration commands remain available to authorized administrators.");
                return;
            }

            _shutdown = new CancellationTokenSource();

            if (_config.AllowLiveMatchTelemetry)
            {
                _httpClient = new HttpClient
                {
                    BaseAddress = new Uri(_config.ApiUrl.TrimEnd('/') + "/"),
                    Timeout = TimeSpan.FromSeconds(2)
                };
                _httpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", _config.ServerToken);
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation(
                    "X-ProjectB-ServerId", _config.ServerId);

                RegisterGameEventHandlers();
                AddTimer(_config.CaptureIntervalMs / 1000.0f, CaptureAndQueue, TimerFlags.REPEAT);
                AddTimer(0.5f, FlushQueuedEvents, TimerFlags.REPEAT);
            }

            if (_config.EnableBotEsp)
            {
                _botEspHttpClient = new HttpClient
                {
                    BaseAddress = new Uri(_config.BotEspEndpoint.TrimEnd('/') + "/"),
                    Timeout = TimeSpan.FromSeconds(1)
                };
                _botEspHttpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", _config.BotEspToken);
                AddTimer(
                    _config.BotEspCaptureIntervalMs / 1000.0f,
                    CaptureBotEspAndQueue,
                    TimerFlags.REPEAT);

                Logger.LogInformation(
                    "ESP enabled for observer SteamID {ObserverSteamId}; local endpoint {Endpoint}; interval {Interval} ms.",
                    _config.BotEspObserverSteamId,
                    _config.BotEspEndpoint,
                    _config.BotEspCaptureIntervalMs);
            }

            Logger.LogInformation(
                "Project B adapter loaded for server {ServerId}. Match ID: {MatchId}. Live match telemetry: {LiveTelemetry}; Bot ESP: {BotEsp}.",
                _config.ServerId,
                _config.MatchId,
                _config.AllowLiveMatchTelemetry,
                _config.EnableBotEsp);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Project B adapter could not start. Check the local config file and CounterStrikeSharp version.");
            _httpClient?.Dispose();
            _httpClient = null;
            _botEspHttpClient?.Dispose();
            _botEspHttpClient = null;
            _shutdown?.Cancel();
            _shutdown?.Dispose();
            _shutdown = null;
        }
    }

    public override void Unload(bool hotReload)
    {
        _calibrationSession = null;
        _shutdown?.Cancel();
        _httpClient?.Dispose();
        _httpClient = null;
        _botEspHttpClient?.Dispose();
        _botEspHttpClient = null;
        _shutdown?.Dispose();
        _shutdown = null;
    }

    [ConsoleCommand("css_projectb_calibrate_start", "Start measured map calibration for the current CS2 map.")]
    [RequiresPermissions("@projectb/calibrate")]
    public void StartCalibrationCommand(CCSPlayerController? player, CommandInfo command)
    {
        if (!TryGetCalibrationAdminPawn(player, command, out var pawn))
            return;

        if (_calibrationSession is not null)
        {
            command.ReplyToCommand($"Project B calibration is already active for {_calibrationSession.MapName}. Finish or cancel it first.");
            return;
        }

        _calibrationSession = new CalibrationSession(Server.MapName);
        command.ReplyToCommand(
            $"Calibration started for {Server.MapName}. Stand on a recognizable map landmark, then run css_projectb_calibrate_mark <mapX> <mapY>.");
        command.ReplyToCommand("Use normalized map-image coordinates (0..1, origin at upper-left). Capture at least 4 well-spread landmarks.");
    }

    [ConsoleCommand("css_projectb_calibrate_mark", "Record the current admin position against a known normalized map-image point.")]
    [RequiresPermissions("@projectb/calibrate")]
    [CommandHelper(minArgs: 2, usage: "<mapX 0..1> <mapY 0..1>", whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void MarkCalibrationPointCommand(CCSPlayerController? player, CommandInfo command)
    {
        if (!TryGetCalibrationAdminPawn(player, command, out var pawn))
            return;

        var session = _calibrationSession;
        if (session is null)
        {
            command.ReplyToCommand("No calibration is active. Run css_projectb_calibrate_start first.");
            return;
        }

        if (!string.Equals(session.MapName, Server.MapName, StringComparison.OrdinalIgnoreCase))
        {
            _calibrationSession = null;
            command.ReplyToCommand("Map changed during calibration. The session was discarded; start again on the current map.");
            return;
        }

        if (!double.TryParse(command.GetArg(1), NumberStyles.Float, CultureInfo.InvariantCulture, out var mapX) ||
            !double.TryParse(command.GetArg(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var mapY) ||
            !double.IsFinite(mapX) || !double.IsFinite(mapY) ||
            mapX is < 0 or > 1 || mapY is < 0 or > 1)
        {
            command.ReplyToCommand("Coordinates must be decimal values between 0 and 1. Example: css_projectb_calibrate_mark 0.25 0.70");
            return;
        }

        var origin = pawn.AbsOrigin;
        if (origin is null || !float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
        {
            command.ReplyToCommand("The server did not return a valid player world position; point not recorded.");
            return;
        }

        if (session.Points.Any(point =>
                Math.Abs(point.MapX - mapX) < 1e-5 &&
                Math.Abs(point.MapY - mapY) < 1e-5))
        {
            command.ReplyToCommand("That map-image point is already recorded. Choose a different landmark.");
            return;
        }

        if (session.Points.Any(point =>
                Math.Abs(point.WorldX - origin.X) < 0.5 &&
                Math.Abs(point.WorldY - origin.Y) < 0.5))
        {
            command.ReplyToCommand("This world location is too close to an existing reference. Move to a different landmark.");
            return;
        }

        var label = $"P{session.Points.Count + 1:00}";
        session.Points.Add(new MapCalibrationReferencePoint(
            origin.X,
            origin.Y,
            mapX,
            mapY,
            label));

        command.ReplyToCommand(
            $"Recorded {label}: world=({origin.X:0.00}, {origin.Y:0.00}) map=({mapX:0.000}, {mapY:0.000}). Total: {session.Points.Count}/4 minimum.");
    }

    [ConsoleCommand("css_projectb_calibrate_status", "Show progress for the current map calibration session.")]
    [RequiresPermissions("@projectb/calibrate")]
    public void CalibrationStatusCommand(CCSPlayerController? player, CommandInfo command)
    {
        if (player is null)
        {
            command.ReplyToCommand("Run this command in-game as an administrator with @projectb/calibrate.");
            return;
        }

        if (_calibrationSession is null)
        {
            command.ReplyToCommand("No active calibration session.");
            return;
        }

        command.ReplyToCommand(
            $"Calibration: {_calibrationSession.MapName} · {_calibrationSession.Points.Count} reference points · started {_calibrationSession.StartedAtUtc:HH:mm:ss} UTC.");
    }

    [ConsoleCommand("css_projectb_calibrate_finish", "Fit and persist the current measured map calibration.")]
    [RequiresPermissions("@projectb/calibrate")]
    public void FinishCalibrationCommand(CCSPlayerController? player, CommandInfo command)
    {
        if (player is null)
        {
            command.ReplyToCommand("Run this command in-game as an administrator with @projectb/calibrate.");
            return;
        }

        var session = _calibrationSession;
        if (session is null)
        {
            command.ReplyToCommand("No active calibration session.");
            return;
        }

        if (!string.Equals(session.MapName, Server.MapName, StringComparison.OrdinalIgnoreCase))
        {
            _calibrationSession = null;
            command.ReplyToCommand("Map changed during calibration. The session was discarded; start again.");
            return;
        }

        if (!MapCalibrationFitter.TryFit(session.Points, out var calibration, out var error))
        {
            command.ReplyToCommand($"Calibration not saved: {error}");
            return;
        }

        if (calibration!.ReferenceRmsError > 0.015 || calibration.ReferenceMaxError > 0.04)
        {
            command.ReplyToCommand(
                $"Calibration rejected: RMS error {calibration.ReferenceRmsError:P2}, max error {calibration.ReferenceMaxError:P2}. Recheck landmark coordinates and record more spread-out points.");
            return;
        }

        try
        {
            var existingMapKey = _config!.Maps.Keys.FirstOrDefault(
                key => string.Equals(key, session.MapName, StringComparison.OrdinalIgnoreCase));
            if (existingMapKey is not null)
                _config.Maps.Remove(existingMapKey);

            _config.Maps[session.MapName] = calibration;
            PersistConfig();
            _calibrationSession = null;

            command.ReplyToCommand(
                $"Calibration saved for {session.MapName}: {calibration.ReferencePointCount} points, RMS {calibration.ReferenceRmsError:P2}, max {calibration.ReferenceMaxError:P2}.");
            command.ReplyToCommand("The server plugin will use this measured transform for the next telemetry snapshot.");
        }
        catch (Exception exception)
        {
            command.ReplyToCommand($"Could not save calibration to the server config: {exception.Message}");
            Logger.LogError(exception, "Failed to persist map calibration for {MapName}.", session.MapName);
        }
    }

    [ConsoleCommand("css_projectb_calibrate_cancel", "Discard the current unsaved map calibration session.")]
    [RequiresPermissions("@projectb/calibrate")]
    public void CancelCalibrationCommand(CCSPlayerController? player, CommandInfo command)
    {
        if (player is null)
        {
            command.ReplyToCommand("Run this command in-game as an administrator with @projectb/calibrate.");
            return;
        }

        _calibrationSession = null;
        command.ReplyToCommand("Unsaved calibration session discarded. Existing saved map calibration was not changed.");
    }

    private bool TryGetCalibrationAdminPawn(
        CCSPlayerController? player,
        CommandInfo command,
        out CCSPlayerPawn pawn)
    {
        pawn = null!;

        if (player is null || !player.IsValid)
        {
            command.ReplyToCommand("Run this command in-game as an administrator with @projectb/calibrate.");
            return false;
        }

        if (!player.PlayerPawn.IsValid || player.PlayerPawn.Value is not { IsValid: true } currentPawn)
        {
            command.ReplyToCommand("Your server-side player pawn is not available; no calibration point was recorded.");
            return false;
        }

        pawn = currentPawn;
        return true;
    }

    private void PersistConfig()
    {
        if (_config is null || string.IsNullOrWhiteSpace(_configPath))
            throw new InvalidOperationException("The server-local Project B config path is unavailable.");

        var temporaryPath = _configPath + ".tmp";
        var json = JsonSerializer.Serialize(_config, JsonOptions);

        try
        {
            File.WriteAllText(temporaryPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryPath, _configPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private void LogCalibrationSessionStatus()
    {
        var session = _calibrationSession;
        if (session is null)
            return;

        if (!string.Equals(session.MapName, Server.MapName, StringComparison.OrdinalIgnoreCase))
        {
            _calibrationSession = null;
            Logger.LogWarning("Calibration session discarded because the server map changed.");
            return;
        }

        if (DateTimeOffset.UtcNow - session.StartedAtUtc > TimeSpan.FromMinutes(30))
        {
            _calibrationSession = null;
            Logger.LogWarning("Calibration session expired after 30 minutes without being saved.");
        }
    }


    private void RegisterGameEventHandlers()
    {
        RegisterEventHandler<EventRoundStart>((@event, _) =>
        {
            var round = Interlocked.Increment(ref _roundNumber);
            var objective = string.IsNullOrWhiteSpace(@event.Objective)
                ? "não informado"
                : @event.Objective.Trim();
            QueueMatchEvent(
                MatchEventTypes.RoundStarted,
                $"Rodada {round} iniciada · objetivo {objective} · limite {@event.Timelimit}s");
            return HookResult.Continue;
        });

        RegisterEventHandler<EventPlayerHurt>((@event, _) =>
        {
            var actorName = GetEventPlayerName(@event.Attacker) ?? "Ambiente";
            var targetName = GetEventPlayerName(@event.Userid) ?? "jogador";
            var weapon = LimitEventText(@event.Weapon, 40);

            QueueMatchEvent(
                MatchEventTypes.PlayerDamaged,
                $"{actorName} causou {Math.Max(@event.DmgHealth, 0)} HP / {Math.Max(@event.DmgArmor, 0)} ARM em {targetName}",
                actor: @event.Attacker,
                target: @event.Userid,
                damageHealth: Math.Clamp(@event.DmgHealth, 0, 100),
                damageArmor: Math.Clamp(@event.DmgArmor, 0, 100),
                remainingHealth: Math.Clamp(@event.Health, 0, 100),
                weapon: weapon,
                hitgroup: Math.Clamp(@event.Hitgroup, 0, 10));
            return HookResult.Continue;
        });

        RegisterEventHandler<EventPlayerDeath>((@event, _) =>
        {
            var attackerName = GetEventPlayerName(@event.Attacker);
            var victimName = GetEventPlayerName(@event.Userid) ?? "jogador";
            var weapon = LimitEventText(@event.Weapon, 40);
            var action = attackerName is null
                ? $"{victimName} morreu"
                : $"{attackerName} eliminou {victimName}";
            var headshot = @event.Headshot;

            QueueMatchEvent(
                MatchEventTypes.PlayerDied,
                $"{action} com {weapon}{(headshot ? " · headshot" : string.Empty)}",
                actor: @event.Attacker,
                target: @event.Userid,
                damageHealth: Math.Clamp(@event.DmgHealth, 0, 100),
                damageArmor: Math.Clamp(@event.DmgArmor, 0, 100),
                remainingHealth: 0,
                weapon: weapon,
                hitgroup: Math.Clamp(@event.Hitgroup, 0, 10),
                headshot: headshot);
            return HookResult.Continue;
        });

        RegisterEventHandler<EventBombPlanted>((@event, _) =>
        {
            var site = GetBombSiteLabel(@event.Site);
            var playerName = GetEventPlayerName(@event.Userid) ?? "jogador";
            QueueMatchEvent(
                MatchEventTypes.BombPlanted,
                $"{playerName} plantou a C4 no bombsite {site}",
                actor: @event.Userid,
                objectiveSite: site);
            return HookResult.Continue;
        });

        RegisterEventHandler<EventBombDefused>((@event, _) =>
        {
            var site = GetBombSiteLabel(@event.Site);
            var playerName = GetEventPlayerName(@event.Userid) ?? "jogador";
            QueueMatchEvent(
                MatchEventTypes.BombDefused,
                $"{playerName} desarmou a C4 no bombsite {site}",
                actor: @event.Userid,
                objectiveSite: site);
            return HookResult.Continue;
        });

        RegisterEventHandler<EventBombExploded>((@event, _) =>
        {
            var site = GetBombSiteLabel(@event.Site);
            var playerName = GetEventPlayerName(@event.Userid);
            var description = playerName is null
                ? $"A C4 explodiu no bombsite {site}"
                : $"A C4 plantada por {playerName} explodiu no bombsite {site}";
            QueueMatchEvent(
                MatchEventTypes.BombExploded,
                description,
                actor: @event.Userid,
                objectiveSite: site);
            return HookResult.Continue;
        });
    }

    private void QueueMatchEvent(
        string eventType,
        string description,
        CCSPlayerController? actor = null,
        CCSPlayerController? target = null,
        int? damageHealth = null,
        int? damageArmor = null,
        int? remainingHealth = null,
        string? weapon = null,
        int? hitgroup = null,
        bool? headshot = null,
        string? objectiveSite = null)
    {
        var config = _config;
        if (config is null || _httpClient is null || _shutdown is null || _shutdown.IsCancellationRequested)
            return;

        var actorIdentity = CaptureEventPlayer(actor, config);
        var targetIdentity = CaptureEventPlayer(target, config);
        var mapName = Server.MapName;
        if (string.IsNullOrWhiteSpace(mapName))
            return;

        var item = new MatchEvent
        {
            EventId = Guid.NewGuid().ToString("N"),
            Sequence = Interlocked.Increment(ref _eventSequence),
            SchemaVersion = 1,
            ServerId = config.ServerId,
            MatchId = config.MatchId,
            MapName = LimitEventText(mapName, 80),
            Type = eventType,
            Tick = (ulong)Math.Max(Server.TickCount, 0),
            OccurredAtUtc = DateTimeOffset.UtcNow,
            RoundNumber = Math.Max(Volatile.Read(ref _roundNumber), 0),
            ActorPlayerId = actorIdentity?.PlayerId,
            ActorDisplayName = actorIdentity?.DisplayName,
            ActorTeam = actorIdentity?.Team,
            TargetPlayerId = targetIdentity?.PlayerId,
            TargetDisplayName = targetIdentity?.DisplayName,
            TargetTeam = targetIdentity?.Team,
            Description = LimitEventText(description, 180),
            DamageHealth = damageHealth,
            DamageArmor = damageArmor,
            RemainingHealth = remainingHealth,
            Weapon = weapon,
            Hitgroup = hitgroup,
            Headshot = headshot,
            ObjectiveSite = objectiveSite
        };

        _pendingEvents.Enqueue(item);
        var pending = Interlocked.Increment(ref _queuedEventCount);
        while (pending > 2000 && _pendingEvents.TryDequeue(out _))
            pending = Interlocked.Decrement(ref _queuedEventCount);
    }

    private void FlushQueuedEvents()
    {
        if (_config is null ||
            _httpClient is null ||
            _shutdown is null ||
            _shutdown.IsCancellationRequested ||
            DateTimeOffset.UtcNow < _nextEventRetryUtc ||
            Interlocked.CompareExchange(ref _eventSendInProgress, 1, 0) != 0)
        {
            return;
        }

        var items = new List<MatchEvent>(50);
        while (items.Count < 50 && _pendingEvents.TryDequeue(out var item))
        {
            Interlocked.Decrement(ref _queuedEventCount);
            items.Add(item);
        }

        if (items.Count == 0)
        {
            Interlocked.Exchange(ref _eventSendInProgress, 0);
            return;
        }

        _ = SendEventBatchAsync(items, _shutdown.Token);
    }

    private async Task<HttpResponseMessage> SendSignedPostAsync<T>(
        string relativePath,
        T payload,
        CancellationToken cancellationToken)
    {
        var config = _config ?? throw new InvalidOperationException("Adapter configuration is unavailable.");
        var client = _httpClient ?? throw new InvalidOperationException("Adapter HTTP client is unavailable.");
        var body = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var requestUri = new Uri(client.BaseAddress!, relativePath);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var timestampText = timestamp.ToString(CultureInfo.InvariantCulture);
        var nonce = Guid.NewGuid().ToString("N");
        var signature = RequestSigning.CreateSignature(
            config.SigningSecret, timestamp, nonce, HttpMethod.Post.Method,
            requestUri.PathAndQuery, config.ServerId, body);

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new ByteArrayContent(body)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TryAddWithoutValidation("X-ProjectB-Timestamp", timestampText);
        request.Headers.TryAddWithoutValidation("X-ProjectB-Nonce", nonce);
        request.Headers.TryAddWithoutValidation("X-ProjectB-Signature", signature);

        return await client.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private async Task SendEventBatchAsync(List<MatchEvent> items, CancellationToken cancellationToken)
    {
        try
        {
            var batch = new MatchEventBatch
            {
                SchemaVersion = 1,
                ServerId = _config!.ServerId,
                Events = items
            };

            using var response = await SendSignedPostAsync(
                "api/v1/events/batch",
                batch,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                RequeueEvents(items);
                _nextEventRetryUtc = DateTimeOffset.UtcNow.AddSeconds(10);
                WarnNetworkOrCalibration(
                    $"Project B API rejeitou o lote de eventos com HTTP {(int)response.StatusCode} ({response.ReasonPhrase}). Os eventos continuam na fila para nova tentativa.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Plugin is unloading.
        }
        catch (Exception exception)
        {
            RequeueEvents(items);
            _nextEventRetryUtc = DateTimeOffset.UtcNow.AddSeconds(5);
            WarnNetworkOrCalibration($"Não foi possível enviar os eventos da partida ao Project B: {exception.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _eventSendInProgress, 0);
        }
    }

    private void RequeueEvents(IEnumerable<MatchEvent> items)
    {
        foreach (var item in items.OrderBy(item => item.Sequence))
        {
            _pendingEvents.Enqueue(item);
            Interlocked.Increment(ref _queuedEventCount);
        }

        while (Volatile.Read(ref _queuedEventCount) > 2000 && _pendingEvents.TryDequeue(out _))
            Interlocked.Decrement(ref _queuedEventCount);
    }

    private static PlayerEventIdentity? CaptureEventPlayer(CCSPlayerController? controller, AdapterConfig config)
    {
        try
        {
            if (controller is null || !controller.IsValid)
                return null;

            var rawId = controller.NetworkIDString;
            if (controller.IsBot || string.IsNullOrWhiteSpace(rawId))
                rawId = $"slot:{controller.Slot}";

            var name = string.IsNullOrWhiteSpace(controller.PlayerName)
                ? $"Player {controller.Slot}"
                : controller.PlayerName.Trim();

            return new PlayerEventIdentity(
                CreatePseudonymousPlayerId(config, rawId),
                LimitEventText(name, 40),
                MapTeam(controller.Team));
        }
        catch
        {
            return null;
        }
    }

    private static string? GetEventPlayerName(CCSPlayerController? controller)
    {
        try
        {
            if (controller is null || !controller.IsValid || string.IsNullOrWhiteSpace(controller.PlayerName))
                return null;
            return LimitEventText(controller.PlayerName.Trim(), 40);
        }
        catch
        {
            return null;
        }
    }

    private static string GetBombSiteLabel(int site) => site switch
    {
        0 => "A",
        1 => "B",
        _ => $"#{site}"
    };

    private static string LimitEventText(string? value, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        var trimmed = value.Trim();
        return trimmed.Length <= maximumLength ? trimmed : trimmed[..maximumLength];
    }

    private void CaptureBotEspAndQueue()
    {
        var config = _config;
        var client = _botEspHttpClient;
        var shutdown = _shutdown;
        if (config is null || !config.EnableBotEsp || client is null ||
            shutdown is null || shutdown.IsCancellationRequested)
            return;

        try
        {
            // Bind the feed to exactly one human observer. The SteamID comes from GSI
            // provider.steamid and is re-checked on every server capture.
            if (!ulong.TryParse(
                    config.BotEspObserverSteamId,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var observerSteamId))
                return;

            var observer = Utilities.GetPlayers().FirstOrDefault(controller =>
                controller.IsValid &&
                !controller.IsBot &&
                controller.SteamID == observerSteamId);

            if (observer is null ||
                observer.Team is not (CsTeam.Terrorist or CsTeam.CounterTerrorist) ||
                !observer.PlayerPawn.IsValid ||
                observer.PlayerPawn.Value is not { IsValid: true } observerPawn)
                return;

            var observerOrigin = observerPawn.AbsOrigin;
            var viewOffset = observerPawn.ViewOffset;
            if (observerOrigin is null)
                return;

            var observerEye = new Vector(
                observerOrigin.X + viewOffset.X,
                observerOrigin.Y + viewOffset.Y,
                observerOrigin.Z + viewOffset.Z);

            var observerTeam = MapTeam(observer.Team);
            var cameraServices = observerPawn.CameraServices as CCSPlayerBase_CameraServices;
            var fieldOfView = cameraServices is null || cameraServices.FOV == 0
                ? 90.0
                : Math.Clamp((double)cameraServices.FOV, 30.0, 140.0);

            var bots = new List<BotEspTarget>(8);
            foreach (var controller in Utilities.GetPlayers())
            {
                try
                {
                    // This is the central safety boundary: the outgoing target list
                    // can contain bots only, never human opponents.
                    if (!controller.IsValid ||
                        !controller.IsBot ||
                        controller.Team is not (CsTeam.Terrorist or CsTeam.CounterTerrorist) ||
                        controller.Team == observer.Team ||
                        !controller.PlayerPawn.IsValid ||
                        controller.PlayerPawn.Value is not { IsValid: true } botPawn ||
                        botPawn.Health <= 0)
                        continue;

                    var origin = botPawn.AbsOrigin;
                    var collision = botPawn.Collision;
                    if (origin is null || collision is null)
                        continue;

                    // Bots use the same server-side three-point visibility check as
                    // human targets; occluded bot coordinates are omitted.
                    if (!HasConfirmedLineOfSight(
                            observerPawn,
                            observerEye,
                            botPawn,
                            origin,
                            collision.Mins,
                            collision.Maxs))
                        continue;

                    var botName = string.IsNullOrWhiteSpace(controller.PlayerName)
                        ? $"BOT {controller.Slot}"
                        : controller.PlayerName.Trim();
                    if (botName.Length > 40)
                        botName = botName[..40];

                    bots.Add(new BotEspTarget
                    {
                        BotId = $"bot-slot:{controller.Slot}",
                        DisplayName = botName,
                        Team = MapTeam(controller.Team),
                        OriginX = origin.X,
                        OriginY = origin.Y,
                        OriginZ = origin.Z,
                        MinsX = collision.Mins.X,
                        MinsY = collision.Mins.Y,
                        MinsZ = collision.Mins.Z,
                        MaxsX = collision.Maxs.X,
                        MaxsY = collision.Maxs.Y,
                        MaxsZ = collision.Maxs.Z,
                        Health = Math.Clamp(botPawn.Health, 0, 100),
                        IsAlive = true,
                        LineOfSightConfirmed = true
                    });
                }
                catch (Exception exception)
                {
                    Logger.LogDebug(
                        "Skipping a bot whose server entity was unavailable during Bot ESP capture: {Message}",
                        exception.Message);
                }
            }

            var visiblePlayers = new List<VisiblePlayerTarget>(8);
            foreach (var controller in Utilities.GetPlayers())
            {
                try
                {
                    if (!controller.IsValid ||
                        controller.IsBot ||
                        controller.SteamID == observer.SteamID ||
                        controller.Team is not (CsTeam.Terrorist or CsTeam.CounterTerrorist) ||
                        controller.Team == observer.Team ||
                        !controller.PlayerPawn.IsValid ||
                        controller.PlayerPawn.Value is not { IsValid: true } targetPawn ||
                        targetPawn.Health <= 0)
                        continue;

                    var targetOrigin = targetPawn.AbsOrigin;
                    var targetCollision = targetPawn.Collision;
                    if (targetOrigin is null || targetCollision is null)
                        continue;

                    // Human targets use the same three-point server-side visibility
                    // filter as bots. A wall or another occluder prevents their
                    // coordinates from entering the outgoing snapshot.
                    if (!HasConfirmedLineOfSight(
                            observerPawn,
                            observerEye,
                            targetPawn,
                            targetOrigin,
                            targetCollision.Mins,
                            targetCollision.Maxs))
                        continue;

                    var playerName = string.IsNullOrWhiteSpace(controller.PlayerName)
                        ? $"PLAYER {controller.Slot}"
                        : controller.PlayerName.Trim();
                    if (playerName.Length > 40)
                        playerName = playerName[..40];

                    visiblePlayers.Add(new VisiblePlayerTarget
                    {
                        PlayerId = $"player-slot:{controller.Slot}",
                        DisplayName = playerName,
                        Team = MapTeam(controller.Team),
                        OriginX = targetOrigin.X,
                        OriginY = targetOrigin.Y,
                        OriginZ = targetOrigin.Z,
                        MinsX = targetCollision.Mins.X,
                        MinsY = targetCollision.Mins.Y,
                        MinsZ = targetCollision.Mins.Z,
                        MaxsX = targetCollision.Maxs.X,
                        MaxsY = targetCollision.Maxs.Y,
                        MaxsZ = targetCollision.Maxs.Z,
                        Health = Math.Clamp(targetPawn.Health, 0, 100),
                        IsAlive = true,
                        LineOfSightConfirmed = true
                    });
                }
                catch (Exception exception)
                {
                    Logger.LogDebug(
                        "Skipping a player without a valid server visibility result: {Message}",
                        exception.Message);
                }
            }

            var snapshot = new BotEspSnapshot
            {
                SchemaVersion = 1,
                ServerId = config.ServerId,
                MatchId = config.MatchId,
                MapName = Server.MapName,
                Tick = (ulong)Math.Max(Server.TickCount, 0),
                CapturedAtUtc = DateTimeOffset.UtcNow,
                ObserverSteamId = config.BotEspObserverSteamId,
                ObserverDisplayName = LimitEventText(observer.PlayerName, 40),
                ObserverTeam = observerTeam,
                Camera = new BotEspCamera
                {
                    X = observerOrigin.X + viewOffset.X,
                    Y = observerOrigin.Y + viewOffset.Y,
                    Z = observerOrigin.Z + viewOffset.Z,
                    Pitch = observerPawn.EyeAngles.X,
                    Yaw = observerPawn.EyeAngles.Y,
                    FieldOfView = fieldOfView
                },
                EnemyBots = bots,
                VisibleEnemyPlayers = visiblePlayers
            };

            if (BotEspSnapshotValidator.Validate(snapshot).Count > 0)
            {
                Logger.LogDebug("ESP snapshot rejected by the contract validator.");
                return;
            }

            if (Interlocked.CompareExchange(ref _botEspSendInProgress, 1, 0) != 0)
                return;

            _ = SendBotEspSnapshotAsync(snapshot, shutdown.Token);
        }
        catch (Exception exception)
        {
            Logger.LogDebug("Bot ESP capture skipped: {Message}", exception.Message);
        }
    }

    private static bool HasConfirmedLineOfSight(
        CCSPlayerPawn observerPawn,
        Vector observerEye,
        CCSPlayerPawn targetPawn,
        Vector targetOrigin,
        Vector collisionMins,
        Vector collisionMaxs)
    {
        var height = collisionMaxs.Z - collisionMins.Z;
        if (!float.IsFinite(height) || height < 32 || height > 256)
            return false;

        var sampleHeights = new[]
        {
            collisionMins.Z + height * 0.78f,
            collisionMins.Z + height * 0.50f,
            collisionMins.Z + height * 0.22f
        };

        foreach (var sampleHeight in sampleHeights)
        {
            var endpoint = new Vector(
                targetOrigin.X,
                targetOrigin.Y,
                targetOrigin.Z + sampleHeight);

            var trace = Trace.TraceEndShape(observerEye, endpoint, observerPawn);
            if (!trace.DidHit())
                return false;

            var hit = trace.HitEntity();
            if (hit is null || !hit.IsValid || hit.Index != targetPawn.Index)
                return false;
        }

        return true;
    }

    private async Task SendBotEspSnapshotAsync(
        BotEspSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = _botEspHttpClient;
            if (client is null)
                return;

            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(
                "bot-esp",
                content,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                WarnNetworkOrCalibration(
                    $"Bot ESP receiver returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Plugin is unloading.
        }
        catch (Exception exception)
        {
            WarnNetworkOrCalibration($"Could not send the bot-only ESP feed to the local overlay: {exception.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _botEspSendInProgress, 0);
        }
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
                        "One or more players are outside the configured map transform. Snapshot skipped; verify measured landmarks and map boundaries.");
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
            using var response = await SendSignedPostAsync(
                "api/v1/snapshot",
                snapshot,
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
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(config.ServerToken));
        var digest = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{config.ServerId}:{serverPlayerId}"));
        return Convert.ToHexString(digest.AsSpan(0, 10)).ToLowerInvariant();
    }

    private static void ValidateConfig(AdapterConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.ServerId) || config.ServerId.Length > 80)
            throw new InvalidOperationException("serverId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(config.MatchId) || config.MatchId.Length > 80)
            throw new InvalidOperationException("matchId is required and must be at most 80 characters.");

        if (!config.AllowLiveMatchTelemetry && !config.EnableBotEsp)
            return;

        if (config.AllowLiveMatchTelemetry)
        {
            if (string.IsNullOrWhiteSpace(config.ServerToken) || config.ServerToken.Length < 32)
                throw new InvalidOperationException("serverToken must contain at least 32 characters.");
            if (string.IsNullOrWhiteSpace(config.SigningSecret) || config.SigningSecret.Length < 32)
                throw new InvalidOperationException("signingSecret must contain at least 32 characters.");
            if (config.CaptureIntervalMs is < 250 or > 2000)
                throw new InvalidOperationException("captureIntervalMs must be between 250 and 2000.");
            if (!Uri.TryCreate(config.ApiUrl, UriKind.Absolute, out var apiUri) ||
                !(apiUri.Scheme == Uri.UriSchemeHttps || (apiUri.Scheme == Uri.UriSchemeHttp && apiUri.IsLoopback)))
            {
                throw new InvalidOperationException("apiUrl must use HTTPS; HTTP is allowed only for localhost.");
            }
            if (config.Maps is null || config.Maps.Any(item => item.Value is null || !item.Value.IsValid))
                throw new InvalidOperationException("Every configured map calibration must be complete and mathematically valid.");
            if (config.Maps.Count == 0)
                throw new InvalidOperationException("Live telemetry cannot be enabled until at least one measured map calibration has been saved.");
        }

        if (config.EnableBotEsp)
        {
            if (string.IsNullOrWhiteSpace(config.BotEspObserverSteamId) ||
                config.BotEspObserverSteamId.Length is < 15 or > 20 ||
                config.BotEspObserverSteamId.Any(character => !char.IsAsciiDigit(character)))
                throw new InvalidOperationException("botEspObserverSteamId must be the numeric SteamID of the human observer.");
            if (string.IsNullOrWhiteSpace(config.BotEspToken) || config.BotEspToken.Length < 32)
                throw new InvalidOperationException("botEspToken must contain at least 32 characters.");
            if (config.BotEspCaptureIntervalMs is < 50 or > 500)
                throw new InvalidOperationException("botEspCaptureIntervalMs must be between 50 and 500.");
            var validBotEspEndpoint =
                Uri.TryCreate(config.BotEspEndpoint, UriKind.Absolute, out var botEspUri) &&
                botEspUri.Scheme == Uri.UriSchemeHttp &&
                botEspUri.Port == 5106 &&
                botEspUri.AbsolutePath == "/" &&
                (botEspUri.IsLoopback ||
                 (System.Net.IPAddress.TryParse(botEspUri.Host, out var botEspAddress) &&
                  BotEspNetworkSettings.IsPrivateOrVpnIPv4(botEspAddress)));

            if (!validBotEspEndpoint)
                throw new InvalidOperationException(
                    "botEspEndpoint must use HTTP port 5106 and point to localhost or a private/VPN IPv4 address on the overlay PC. Remote mode must use an encrypted VPN or isolated lab network.");
        }
    }

    private sealed class CalibrationSession(string mapName)
    {
        public string MapName { get; } = mapName;
        public DateTimeOffset StartedAtUtc { get; } = DateTimeOffset.UtcNow;
        public List<MapCalibrationReferencePoint> Points { get; } = new();
    }

    private sealed record PlayerEventIdentity(string PlayerId, string DisplayName, string Team);

    private sealed class AdapterConfig
    {
        public string ApiUrl { get; init; } = string.Empty;
        public string ServerToken { get; init; } = string.Empty;
        public string SigningSecret { get; init; } = string.Empty;
        public string ServerId { get; init; } = string.Empty;
        public string MatchId { get; init; } = string.Empty;
        public int CaptureIntervalMs { get; init; } = 500;
        public bool AllowLiveMatchTelemetry { get; init; }
        public bool EnableBotEsp { get; init; }
        public string BotEspObserverSteamId { get; init; } = string.Empty;
        public string BotEspEndpoint { get; init; } = "http://127.0.0.1:5106/";
        public string BotEspToken { get; init; } = string.Empty;
        public int BotEspCaptureIntervalMs { get; init; } = 100;
        public Dictionary<string, MapCalibration> Maps { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }
}

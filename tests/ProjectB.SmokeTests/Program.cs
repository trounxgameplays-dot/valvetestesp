using System.Net;
using System.Text;
using System.Text.Json;
using ProjectB.Contracts;
using ProjectB.Telemetry.Api;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

const string signingSecret = "projectb-smoke-test-signing-secret-32chars";
var signedBody = Encoding.UTF8.GetBytes("{\"serverId\":\"private-test-server\",\"tick\":100}");
var signedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
const string signedNonce = "0123456789abcdef0123456789abcdef";
var validSignature = RequestSigning.CreateSignature(
    signingSecret, signedAt, signedNonce, "POST", "/api/v1/snapshot",
    "private-test-server", signedBody);
Assert(RequestSigning.VerifySignature(
    signingSecret, signedAt, signedNonce, "POST", "/api/v1/snapshot",
    "private-test-server", signedBody, validSignature),
    "A valid server HMAC signature must verify.");
Assert(!RequestSigning.VerifySignature(
    signingSecret, signedAt, signedNonce, "POST", "/api/v1/snapshot",
    "private-test-server", Encoding.UTF8.GetBytes("{}"), validSignature),
    "Changing the signed request body must invalidate its HMAC signature.");
Assert(!RequestSigning.VerifySignature(
    signingSecret, signedAt, signedNonce, "POST", "/api/v1/events/batch",
    "private-test-server", signedBody, validSignature),
    "Changing the signed request path must invalidate its HMAC signature.");

var localNetworkSettings = new BotEspNetworkSettings();
Assert(localNetworkSettings.TryResolve(
        out var localListenAddress,
        out var localAllowedRemote,
        out var localEndpoint,
        out var localNetworkError) &&
       IPAddress.IsLoopback(localListenAddress) &&
       localAllowedRemote is null &&
       localEndpoint == "http://127.0.0.1:5106/",
    $"Default Bot ESP networking must stay loopback-only. {localNetworkError}");

var privateVpnSettings = new BotEspNetworkSettings
{
    Mode = "private-network",
    ServerIp = "100.91.10.20",
    OverlayIp = "100.91.10.30"
};
Assert(privateVpnSettings.TryResolve(
        out var remoteListenAddress,
        out var remoteAllowedAddress,
        out var remoteEndpoint,
        out var remoteNetworkError) &&
       remoteListenAddress.Equals(IPAddress.Parse("100.91.10.30")) &&
       remoteAllowedAddress?.Equals(IPAddress.Parse("100.91.10.20")) == true &&
       remoteEndpoint == "http://100.91.10.30:5106/",
    $"Private/VPN networking must bind to the overlay address and allow exactly the dedicated server source. {remoteNetworkError}");

var publicServerSettings = privateVpnSettings with { ServerIp = "8.8.8.8" };
Assert(!publicServerSettings.TryResolve(out _, out _, out _, out _),
    "Public server IPs must be rejected; remote Bot ESP must use a private/VPN address.");

var wildcardOverlaySettings = privateVpnSettings with { OverlayIp = "0.0.0.0" };
Assert(!wildcardOverlaySettings.TryResolve(out _, out _, out _, out _),
    "Wildcard listener addresses must be rejected.");

var identicalNetworkSettings = privateVpnSettings with { OverlayIp = privateVpnSettings.ServerIp };
Assert(!identicalNetworkSettings.TryResolve(out _, out _, out _, out _),
    "Remote mode must reject identical server and overlay IPs.");

const string gsiToken = "projectb-gsi-smoke-token-32-characters";
var gsiParser = new GsiStateAccumulator();
const string gsiInitial = """{"auth":{"token":"projectb-gsi-smoke-token-32-characters"},"provider":{"name":"Counter-Strike: Global Offensive"},"map":{"name":"de_mirage","phase":"live","round":7,"team_ct":{"score":4},"team_t":{"score":2}},"round":{"phase":"live"},"player":{"name":"LocalPlayer","state":{"health":87,"armor":100,"money":4200,"helmet":true},"match_stats":{"kills":12,"assists":3,"deaths":6,"mvps":2,"score":18},"weapons":{"weapon_ak47":{"name":"ak47","state":"active","ammo_clip":21,"ammo_reserve":90}}}}""";
Assert(gsiParser.TryApply(gsiInitial, gsiToken, out var firstGsi, out var gsiError),
    $"A valid authenticated CS2 GSI payload should be accepted. {gsiError}");
Assert(firstGsi.MapName == "de_mirage" && firstGsi.Health == 87 &&
       firstGsi.Armor == 100 && firstGsi.Kills == 12 &&
       firstGsi.ActiveWeapon == "ak47" && firstGsi.AmmoClip == 21,
    "The GSI projection should expose local player, match, weapon and map fields.");
const string gsiDelta = """{"auth":{"token":"projectb-gsi-smoke-token-32-characters"},"previously":{"player":{"state":{"health":87}}},"player":{"state":{"health":64},"match_stats":{"kills":13}}}""";
Assert(gsiParser.TryApply(gsiDelta, gsiToken, out var deltaGsi, out gsiError),
    $"A valid GSI delta should be accepted. {gsiError}");
Assert(deltaGsi.Health == 64 && deltaGsi.Armor == 100 && deltaGsi.Kills == 13 &&
       deltaGsi.MapName == "de_mirage" && deltaGsi.CtScore == 4 &&
       deltaGsi.ActiveWeapon == "ak47" && deltaGsi.AmmoClip == 21,
    "GSI delta updates must merge changed fields without losing untouched current state.");
Assert(!gsiParser.TryApply(gsiDelta.Replace(gsiToken, "wrong-gsi-token-32-characters"), gsiToken, out _, out var gsiAuthError) &&
       gsiAuthError == "invalid_gsi_token",
    "The local GSI receiver must reject payloads with an invalid auth token.");
Assert(!gsiParser.TryApply("{invalid", gsiToken, out _, out var gsiJsonError) &&
       gsiJsonError == "invalid_json",
    "The GSI parser must reject malformed JSON without crashing.");


var validBotEsp = new BotEspSnapshot
{
    ServerId = "private-test-server",
    MatchId = "bot-lab-0001",
    MapName = "de_mirage",
    Tick = 512,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    ObserverSteamId = "76561198000000001",
    ObserverDisplayName = "LocalObserver",
    ObserverTeam = "CT",
    Camera = new BotEspCamera
    {
        X = 120,
        Y = -80,
        Z = 68,
        Pitch = -2,
        Yaw = 90,
        FieldOfView = 90
    },
    EnemyBots = new[]
    {
        new BotEspTarget
        {
            BotId = "bot-slot:4",
            DisplayName = "BOT RIFLE",
            Team = "T",
            OriginX = 420,
            OriginY = -130,
            OriginZ = 0,
            MinsX = -16,
            MinsY = -16,
            MinsZ = 0,
            MaxsX = 16,
            MaxsY = 16,
            MaxsZ = 72,
            Health = 100,
            IsAlive = true,
            LineOfSightConfirmed = true
        }
    },
    VisibleEnemyPlayers = new[]
    {
        new VisiblePlayerTarget
        {
            PlayerId = "player-slot:7",
            DisplayName = "VISIBLE PLAYER",
            Team = "T",
            OriginX = 360,
            OriginY = -100,
            OriginZ = 0,
            MinsX = -16,
            MinsY = -16,
            MinsZ = 0,
            MaxsX = 16,
            MaxsY = 16,
            MaxsZ = 72,
            Health = 91,
            IsAlive = true,
            LineOfSightConfirmed = true
        }
    }
};
Assert(BotEspSnapshotValidator.Validate(validBotEsp).Count == 0,
    "A server-sourced bot-only snapshot with an enemy bot and one human observer camera should pass validation.");

var serializedBotEsp = JsonSerializer.Serialize(validBotEsp);
var restoredBotEsp = JsonSerializer.Deserialize<BotEspSnapshot>(serializedBotEsp);
Assert(restoredBotEsp is not null &&
       BotEspSnapshotValidator.Validate(restoredBotEsp).Count == 0 &&
       restoredBotEsp.EnemyBots.Count == 1 &&
       restoredBotEsp.VisibleEnemyPlayers.Count == 1 &&
       restoredBotEsp.ObserverSteamId == validBotEsp.ObserverSteamId,
    "Bot ESP snapshots must preserve the observer identity, camera and bot-only target list through JSON.");

var humanAsBotEspTarget = validBotEsp with
{
    EnemyBots = new[]
    {
        validBotEsp.EnemyBots[0] with { BotId = "player-steamid-76561198000000002" }
    }
};
Assert(BotEspSnapshotValidator.Validate(humanAsBotEspTarget).Any(error => error.Contains("bot-slot")),
    "The Bot ESP contract must reject target IDs that are not explicitly bot-slot identifiers.");

var sameTeamBotEspTarget = validBotEsp with
{
    EnemyBots = new[]
    {
        validBotEsp.EnemyBots[0] with { Team = "CT" }
    }
};
Assert(BotEspSnapshotValidator.Validate(sameTeamBotEspTarget).Any(error => error.Contains("opposing team")),
    "The Bot ESP contract must reject bots on the observer's own team.");

var deadBotEspTarget = validBotEsp with
{
    EnemyBots = new[]
    {
        validBotEsp.EnemyBots[0] with { Health = 0, IsAlive = false }
    }
};
Assert(BotEspSnapshotValidator.Validate(deadBotEspTarget).Any(error => error.Contains("living bots")),
    "The live Bot ESP contract must reject dead targets.");

var occludedBotTarget = validBotEsp with
{
    EnemyBots = new[]
    {
        validBotEsp.EnemyBots[0] with { LineOfSightConfirmed = false }
    }
};
Assert(BotEspSnapshotValidator.Validate(occludedBotTarget)
        .Any(error => error.Contains("line-of-sight", StringComparison.Ordinal)),
    "Bot targets without server-confirmed line of sight must be rejected.");

var hiddenHumanTarget = validBotEsp with
{
    VisibleEnemyPlayers = new[]
    {
        validBotEsp.VisibleEnemyPlayers[0] with { LineOfSightConfirmed = false }
    }
};
Assert(BotEspSnapshotValidator.Validate(hiddenHumanTarget)
        .Any(error => error.Contains("line-of-sight", StringComparison.Ordinal)),
    "Human player targets without server-confirmed line of sight must be rejected.");


var validPlayer = new PlayerSnapshot
{
    PlayerId = "p1",
    DisplayName = "Player One",
    Team = "CT",
    X = 0.25,
    Y = 0.75,
    Yaw = 90,
    Health = 100,
    Armor = 100,
    IsAlive = true
};

var valid = new MatchSnapshot
{
    ServerId = "private-test-server",
    MatchId = "match-0001",
    MapName = "de_example",
    Tick = 100,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new[] { validPlayer }
};
Assert(SnapshotValidator.Validate(valid).Count == 0, "A valid snapshot should pass validation.");

var invalidCoordinates = new MatchSnapshot
{
    ServerId = "s",
    MatchId = "m",
    MapName = "map",
    Tick = 1,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new[] { new PlayerSnapshot { PlayerId = "p1", Team = "CT", X = 2, Y = -1, Health = 100, Armor = 0 } }
};
Assert(SnapshotValidator.Validate(invalidCoordinates).Count >= 1, "Invalid coordinates must be rejected.");

var duplicateIds = new MatchSnapshot
{
    ServerId = "s",
    MatchId = "m",
    MapName = "map",
    Tick = 2,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new[]
    {
        validPlayer,
        new PlayerSnapshot { PlayerId = "p1", DisplayName = "Duplicate", Team = "T", X = 0.5, Y = 0.5, Health = 80 }
    }
};
Assert(SnapshotValidator.Validate(duplicateIds).Any(e => e.Contains("Duplicate playerId", StringComparison.Ordinal)),
    "Duplicate player IDs must be rejected.");

var invalidFields = new MatchSnapshot
{
    ServerId = "s",
    MatchId = "m",
    MapName = "map",
    Tick = 3,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new[]
    {
        new PlayerSnapshot { PlayerId = "p2", DisplayName = "Bad Team", Team = "UNKNOWN", X = 0.2, Y = 0.2, Yaw = 720, Health = 101, Armor = 0 }
    }
};
Assert(SnapshotValidator.Validate(invalidFields).Count >= 3,
    "Unsupported team, yaw and health values must be rejected.");

var nullEntry = new MatchSnapshot
{
    ServerId = "s",
    MatchId = "m",
    MapName = "map",
    Tick = 4,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new PlayerSnapshot[] { null! }
};
Assert(SnapshotValidator.Validate(nullEntry).Any(e => e.Contains("null entries", StringComparison.Ordinal)),
    "Null player entries must be rejected without throwing.");

var legacyCalibration = new MapCalibration
{
    MinWorldX = -100,
    MaxWorldX = 100,
    MinWorldY = -50,
    MaxWorldY = 50,
    YawOffsetDegrees = 90
};
Assert(legacyCalibration.IsValid, "A legacy axis-aligned map calibration should remain supported.");
Assert(legacyCalibration.TryTransform(-100, -50, 0, out var legacyX, out var legacyY, out var legacyYaw),
    "A legacy map calibration should transform the minimum world corner.");
Assert(Math.Abs(legacyX) < 0.000001 && Math.Abs(legacyY - 1) < 0.000001 && Math.Abs(legacyYaw - 90) < 0.000001,
    "Legacy axis-aligned transform and yaw offset should remain compatible.");
Assert(!legacyCalibration.TryTransform(101, 0, 0, out _, out _, out _),
    "Legacy bounds must reject positions outside the configured world rectangle.");

var measuredPoints = new[]
{
    new MapCalibrationReferencePoint(-100, -50, 0.05, 0.95, "A"),
    new MapCalibrationReferencePoint(100, -50, 0.85, 0.85, "B"),
    new MapCalibrationReferencePoint(-100, 50, 0.15, 0.15, "C"),
    new MapCalibrationReferencePoint(100, 50, 0.95, 0.05, "D"),
    new MapCalibrationReferencePoint(0, 0, 0.50, 0.50, "E")
};
Assert(MapCalibrationFitter.TryFit(measuredPoints, out var affineCalibration, out var fitError),
    $"Five non-collinear measured points should fit an affine transform. {fitError}");
Assert(affineCalibration is not null && affineCalibration.IsValid,
    "The fitted affine transform should be valid.");
Assert(affineCalibration!.ReferencePointCount == measuredPoints.Length,
    "The fitted transform should record the number of measured reference points.");
Assert(affineCalibration.ReferenceRmsError < 0.000001 && affineCalibration.ReferenceMaxError < 0.000001,
    "The exact affine reference set should have near-zero residual error.");
Assert(affineCalibration.TryTransform(0, 0, 0, out var affineX, out var affineY, out var affineYaw),
    "The fitted affine transform should transform a measured center point.");
Assert(Math.Abs(affineX - 0.50) < 0.000001 && Math.Abs(affineY - 0.50) < 0.000001,
    "The fitted transform should recover the center map-image point.");
Assert(Math.Abs(affineYaw - 352.8749836510982) < 0.0001,
    "The affine transform should convert direction vectors using the fitted map orientation.");
Assert(affineCalibration.ReferencePoints is { Length: 5 },
    "The measured world/map landmark pairs must be retained for auditing.");
var calibrationJson = JsonSerializer.Serialize(affineCalibration);
var reloadedCalibration = JsonSerializer.Deserialize<MapCalibration>(calibrationJson);
Assert(reloadedCalibration is not null && reloadedCalibration.IsValid &&
       reloadedCalibration.ReferencePoints is { Length: 5 },
    "The fitted transform and its real reference-pair metadata must survive JSON persistence.");
Assert(!affineCalibration.TryTransform(1000, 0, 0, out _, out _, out _),
    "Positions outside the calibrated map image must be rejected rather than clamped.");

var tooFewPoints = measuredPoints.Take(3).ToArray();
Assert(!MapCalibrationFitter.TryFit(tooFewPoints, out _, out _),
    "Three points must be rejected because they cannot provide a residual quality check.");

var collinearPoints = new[]
{
    new MapCalibrationReferencePoint(0, 0, 0.1, 0.1, "A"),
    new MapCalibrationReferencePoint(100, 100, 0.3, 0.3, "B"),
    new MapCalibrationReferencePoint(200, 200, 0.5, 0.5, "C"),
    new MapCalibrationReferencePoint(300, 300, 0.7, 0.7, "D")
};
Assert(!MapCalibrationFitter.TryFit(collinearPoints, out _, out _),
    "Collinear world reference points must be rejected.");

var invalidMapPoint = new[]
{
    new MapCalibrationReferencePoint(0, 0, 0.1, 0.1, "A"),
    new MapCalibrationReferencePoint(100, 0, 0.9, 0.1, "B"),
    new MapCalibrationReferencePoint(0, 100, 0.1, 0.9, "C"),
    new MapCalibrationReferencePoint(100, 100, 1.2, 0.9, "D")
};
Assert(!MapCalibrationFitter.TryFit(invalidMapPoint, out _, out _),
    "Map image reference coordinates outside 0..1 must be rejected.");


var validEvent = new MatchEvent
{
    EventId = "event-0001",
    Sequence = 1,
    ServerId = "private-test-server",
    MatchId = "match-0001",
    MapName = "de_example",
    Type = MatchEventTypes.PlayerDamaged,
    Tick = 123456,
    OccurredAtUtc = DateTimeOffset.UtcNow,
    RoundNumber = 4,
    ActorPlayerId = "p-attacker",
    ActorDisplayName = "Attacker",
    ActorTeam = "T",
    TargetPlayerId = "p-target",
    TargetDisplayName = "Target",
    TargetTeam = "CT",
    Description = "Attacker causou 34 HP / 0 ARM em Target",
    DamageHealth = 34,
    DamageArmor = 0,
    RemainingHealth = 66,
    Weapon = "ak47",
    Hitgroup = 1
};
var validEventBatch = new MatchEventBatch
{
    ServerId = "private-test-server",
    Events = new[] { validEvent }
};
Assert(MatchEventBatchValidator.Validate(validEventBatch, "private-test-server").Count == 0,
    "A real-shaped, server-bound match event batch should pass contract validation.");
var serializedEvents = JsonSerializer.Serialize(validEventBatch);
var restoredEvents = JsonSerializer.Deserialize<MatchEventBatch>(serializedEvents);
Assert(restoredEvents is not null &&
       MatchEventBatchValidator.Validate(restoredEvents, "private-test-server").Count == 0 &&
       restoredEvents.Events.Count == 1 &&
       restoredEvents.Events[0].Tick == validEvent.Tick,
    "Match event batches must preserve tick-correlated records through JSON serialization.");

var mismatchedEventBatch = new MatchEventBatch
{
    ServerId = "private-test-server",
    Events = new[]
    {
        new MatchEvent
        {
            EventId = "event-0002",
            Sequence = 2,
            ServerId = "another-server",
            MatchId = "match-0001",
            MapName = "de_example",
            Type = MatchEventTypes.RoundStarted,
            Tick = 123457,
            OccurredAtUtc = DateTimeOffset.UtcNow,
            Description = "Rodada iniciada"
        }
    }
};
Assert(MatchEventBatchValidator.Validate(mismatchedEventBatch, "private-test-server").Count > 0,
    "Events from a different server must be rejected.");

var unsupportedEventBatch = new MatchEventBatch
{
    ServerId = "private-test-server",
    Events = new[]
    {
        new MatchEvent
        {
            EventId = "event-0003",
            Sequence = 3,
            ServerId = "private-test-server",
            MatchId = "match-0001",
            MapName = "de_example",
            Type = "client_memory_read",
            Tick = 123458,
            OccurredAtUtc = DateTimeOffset.UtcNow,
            Description = "Unsupported event"
        }
    }
};
Assert(MatchEventBatchValidator.Validate(unsupportedEventBatch)
        .Any(error => error.Contains("unsupported type", StringComparison.Ordinal)),
    "Only the documented dedicated-server event types must be accepted.");


var detectionOptions = new DetectionOptions
{
    KillBurstMinimum = 3,
    KillBurstWindowTicks = 160,
    DamageBurstMinimum = 4,
    DamageBurstWindowTicks = 64,
    HeadshotSampleMinimum = 5,
    HeadshotRatioMinimum = 0.8
};
var detectionEngine = new DetectionEngine(detectionOptions);
var detectionEvents = new[]
{
    new MatchEvent
    {
        EventId = "kill-01", Sequence = 1, ServerId = "private-test-server",
        MatchId = "match-detection", MapName = "de_example",
        Type = MatchEventTypes.PlayerDied, Tick = 100,
        OccurredAtUtc = DateTimeOffset.UtcNow, RoundNumber = 2,
        ActorPlayerId = "pseudo-attacker", ActorDisplayName = "Attacker",
        Description = "Attacker eliminou Target 1", Headshot = true
    },
    new MatchEvent
    {
        EventId = "kill-02", Sequence = 2, ServerId = "private-test-server",
        MatchId = "match-detection", MapName = "de_example",
        Type = MatchEventTypes.PlayerDied, Tick = 150,
        OccurredAtUtc = DateTimeOffset.UtcNow, RoundNumber = 2,
        ActorPlayerId = "pseudo-attacker", ActorDisplayName = "Attacker",
        Description = "Attacker eliminou Target 2", Headshot = true
    },
    new MatchEvent
    {
        EventId = "kill-03", Sequence = 3, ServerId = "private-test-server",
        MatchId = "match-detection", MapName = "de_example",
        Type = MatchEventTypes.PlayerDied, Tick = 190,
        OccurredAtUtc = DateTimeOffset.UtcNow, RoundNumber = 2,
        ActorPlayerId = "pseudo-attacker", ActorDisplayName = "Attacker",
        Description = "Attacker eliminou Target 3", Headshot = false
    }
};
var generatedSignals = detectionEngine.Evaluate(detectionEvents);
Assert(generatedSignals.Any(signal => signal.RuleId == "rapid_kill_cluster"),
    "The configured rapid elimination threshold should produce an explainable review signal.");
var killSignal = generatedSignals.Single(signal => signal.RuleId == "rapid_kill_cluster");
Assert(killSignal.Evidence.Count == 3 &&
       killSignal.Evidence[0].EventId == "kill-01" &&
       killSignal.FirstTick == 100 &&
       killSignal.LastTick == 190,
    "A detection signal must retain its exact event IDs and server-tick evidence.");
Assert(killSignal.ReviewStatus == DetectionReviewStatuses.Pending &&
       !string.IsNullOrWhiteSpace(killSignal.Limitations) &&
       !string.IsNullOrWhiteSpace(killSignal.ThresholdSummary),
    "Signals must start pending and state their threshold and non-verdict limitations.");
Assert(detectionEngine.Evaluate(new[] { detectionEvents[2] }).Count == 0,
    "Replayed event IDs must not create duplicate detection signals.");

var damageEngine = new DetectionEngine(detectionOptions);
var damageEvents = Enumerable.Range(0, 4).Select(index => new MatchEvent
{
    EventId = $"damage-{index + 1}",
    Sequence = index + 1,
    ServerId = "private-test-server",
    MatchId = "match-damage",
    MapName = "de_example",
    Type = MatchEventTypes.PlayerDamaged,
    Tick = (ulong)(200 + index * 8),
    OccurredAtUtc = DateTimeOffset.UtcNow,
    RoundNumber = 1,
    ActorPlayerId = "pseudo-attacker",
    ActorDisplayName = "Attacker",
    TargetPlayerId = $"pseudo-target-{index}",
    Description = "Damage event"
}).ToArray();
var damageSignals = damageEngine.Evaluate(damageEvents);
Assert(damageSignals.Any(signal => signal.RuleId == "damage_cadence"),
    "The configured damage cadence threshold should generate a review signal.");

var headshotEngine = new DetectionEngine(detectionOptions);
var headshotEvents = Enumerable.Range(0, 5).Select(index => new MatchEvent
{
    EventId = $"headshot-{index + 1}",
    Sequence = index + 1,
    ServerId = "private-test-server",
    MatchId = "match-headshot",
    MapName = "de_example",
    Type = MatchEventTypes.PlayerDied,
    Tick = (ulong)(1000 + index * 100),
    OccurredAtUtc = DateTimeOffset.UtcNow,
    RoundNumber = index + 1,
    ActorPlayerId = "pseudo-attacker",
    ActorDisplayName = "Attacker",
    Description = "Kill event",
    Headshot = index < 4
}).ToArray();
var headshotSignals = headshotEngine.Evaluate(headshotEvents);
Assert(headshotSignals.Any(signal => signal.RuleId == "headshot_concentration"),
    "The minimum sample and configured headshot ratio should produce a review signal.");
Assert(DetectionReviewStatuses.IsSupported(DetectionReviewStatuses.Pending) &&
       DetectionReviewStatuses.IsSupported(DetectionReviewStatuses.Reviewed) &&
       DetectionReviewStatuses.IsSupported(DetectionReviewStatuses.FalsePositive) &&
       !DetectionReviewStatuses.IsSupported("confirmed_cheater"),
    "The review workflow should support pending, reviewed and false-positive states only.");

var rules = detectionEngine.GetRules();
Assert(rules.Count == 3 && rules.All(rule =>
        !string.IsNullOrWhiteSpace(rule.Trigger) &&
        !string.IsNullOrWhiteSpace(rule.DefaultThreshold) &&
        !string.IsNullOrWhiteSpace(rule.Limitations)),
    "Every detection rule must expose its trigger, threshold and limitations.");

var restartTimestamp = DateTimeOffset.UtcNow.AddMinutes(-1);
var restartEvents = new[]
{
    new MatchEvent
    {
        EventId = "restart-session-kill-01", Sequence = 8000,
        ServerId = "private-test-server", MatchId = "match-restart-order",
        MapName = "de_example", Type = MatchEventTypes.PlayerDied, Tick = 1000,
        OccurredAtUtc = restartTimestamp, RoundNumber = 5,
        ActorPlayerId = "pseudo-restart-attacker", ActorDisplayName = "Attacker",
        Description = "Kill before adapter restart"
    },
    new MatchEvent
    {
        EventId = "restart-session-kill-02", Sequence = 1,
        ServerId = "private-test-server", MatchId = "match-restart-order",
        MapName = "de_example", Type = MatchEventTypes.PlayerDied, Tick = 1050,
        OccurredAtUtc = restartTimestamp.AddSeconds(1), RoundNumber = 5,
        ActorPlayerId = "pseudo-restart-attacker", ActorDisplayName = "Attacker",
        Description = "Kill after adapter restart one"
    },
    new MatchEvent
    {
        EventId = "restart-session-kill-03", Sequence = 2,
        ServerId = "private-test-server", MatchId = "match-restart-order",
        MapName = "de_example", Type = MatchEventTypes.PlayerDied, Tick = 1100,
        OccurredAtUtc = restartTimestamp.AddSeconds(2), RoundNumber = 5,
        ActorPlayerId = "pseudo-restart-attacker", ActorDisplayName = "Attacker",
        Description = "Kill after adapter restart two"
    }
};
Assert(new DetectionEngine(detectionOptions).Evaluate(restartEvents)
        .Any(signal => signal.RuleId == "rapid_kill_cluster"),
    "Detection warm-up must order events by occurrence time when adapter sequence resets after a plugin restart.");

Console.WriteLine("Project B snapshot, event, detection, review and map-calibration smoke tests passed.");


// SQLite persistence, idempotency, review durability, audit and retention integration checks.
var persistenceDirectory = Path.Combine(
    Path.GetTempPath(),
    "ProjectB-SmokeTests",
    Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(persistenceDirectory);
var databasePath = Path.Combine(persistenceDirectory, "projectb-test.sqlite3");
var testRetention = new TelemetryRetentionOptions
{
    SnapshotRetentionDays = 30,
    EventRetentionDays = 1,
    DetectionRetentionDays = 30,
    AuditRetentionDays = 30,
    MaximumSnapshots = 1000,
    MaximumEvents = 1000,
    MaximumDetections = 1000,
    MaximumAuditEntries = 1000,
    CleanupIntervalMinutes = 60
};

var persistentDatabase = new SqliteTelemetryDatabase(databasePath, testRetention);
var persistentSnapshots = new SnapshotStore(persistentDatabase, "private-test-server");
Assert(persistentSnapshots.TryPublish(valid, out var snapshotConflict) && snapshotConflict is null,
    "A valid snapshot should be committed to SQLite.");
Assert(persistentSnapshots.GetCurrent()?.Tick == valid.Tick,
    "The current server snapshot should be readable from SQLite.");

var persistentEvents = new EventStore(persistentDatabase);
Assert(persistentEvents.Append(new[] { validEvent }).Count == 1,
    "A new match event should be stored durably.");
Assert(persistentEvents.Append(new[] { validEvent }).Count == 0,
    "A duplicate server/event ID must be ignored by the SQLite unique key.");
Assert(persistentEvents.GetRecent("private-test-server", "match-0001", 20)
        .Any(item => item.EventId == validEvent.EventId),
    "The durable event should be returned by the match history query.");

var warmupEngine = new DetectionEngine(detectionOptions);
var persistedForWarmup = persistentEvents.Append(detectionEvents);
Assert(persistedForWarmup.Count == detectionEvents.Length,
    "New detection source events should be committed before rule evaluation.");
var persistedSignals = warmupEngine.Evaluate(
    persistentEvents.GetDetectionWarmupEvents("private-test-server"));
Assert(persistedSignals.Any(signal => signal.RuleId == "rapid_kill_cluster"),
    "Detection state should be reconstructable from persisted match events.");
var persistentDetections = new DetectionStore(persistentDatabase);
var insertedSignals = persistentDetections.AddRange(persistedSignals);
Assert(insertedSignals.Any(signal => signal.RuleId == "rapid_kill_cluster"),
    "Generated detection signals should be stored in SQLite.");
var signalToReview = insertedSignals.Single(signal => signal.RuleId == "rapid_kill_cluster");
Assert(persistentDetections.TryReview(
        "private-test-server",
        signalToReview.SignalId,
        new DetectionReviewUpdate
        {
            Status = DetectionReviewStatuses.FalsePositive,
            Note = "Revisão de persistência do teste"
        },
        out var reviewedSignal) &&
       reviewedSignal?.ReviewStatus == DetectionReviewStatuses.FalsePositive,
    "An operator review should update the persisted signal and produce an audit entry.");

var expiredEvent = new MatchEvent
{
    EventId = "expired-event-001",
    Sequence = 999,
    ServerId = "private-test-server",
    MatchId = "match-expired",
    MapName = "de_example",
    Type = MatchEventTypes.RoundStarted,
    Tick = 999999,
    OccurredAtUtc = DateTimeOffset.UtcNow.AddDays(-5),
    RoundNumber = 1,
    Description = "Evento antigo para validar a retenção"
};
Assert(persistentEvents.Append(new[] { expiredEvent }).Count == 1,
    "An old event should be inserted before the retention test.");
var cleanup = persistentDatabase.ApplyRetention();
Assert(cleanup.EventsDeleted >= 1,
    "Retention must remove source events older than the configured event retention window.");
Assert(!persistentEvents.GetRecent("private-test-server", "match-expired", 20)
        .Any(item => item.EventId == expiredEvent.EventId),
    "An expired event must no longer appear in match history.");

var persistentStats = persistentDatabase.GetStatistics("private-test-server");
Assert(persistentStats.SnapshotCount == 1 &&
       persistentStats.EventCount >= 4 &&
       persistentStats.DetectionCount >= 1 &&
       persistentStats.AuditCount >= 4,
    "Storage statistics should count persisted snapshots, events, detections and audit records.");

var reopenedDatabase = new SqliteTelemetryDatabase(databasePath, testRetention);
var reopenedSnapshots = new SnapshotStore(reopenedDatabase, "private-test-server");
var reopenedEvents = new EventStore(reopenedDatabase);
var reopenedDetections = new DetectionStore(reopenedDatabase);
Assert(reopenedSnapshots.GetCurrent()?.MatchId == valid.MatchId,
    "The latest snapshot must survive disposal and reopening of the database service.");

var staleSnapshot = new MatchSnapshot
{
    ServerId = valid.ServerId,
    MatchId = valid.MatchId,
    MapName = valid.MapName,
    Tick = valid.Tick - 1,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = valid.Players
};
Assert(!reopenedSnapshots.TryPublish(staleSnapshot, out var staleConflict) &&
       !string.IsNullOrWhiteSpace(staleConflict),
    "Persisted tick ordering must reject an older snapshot after the API service is reopened.");
Assert(reopenedEvents.GetRecent("private-test-server", "match-0001", 20)
        .Any(item => item.EventId == validEvent.EventId),
    "Match events must survive API process restarts.");
var reopenedSignal = reopenedDetections.GetRecent("private-test-server", "match-detection", 20)
    .Single(signal => signal.SignalId == signalToReview.SignalId);
Assert(reopenedSignal.ReviewStatus == DetectionReviewStatuses.FalsePositive &&
       reopenedSignal.ReviewNote == "Revisão de persistência do teste",
    "Operator review status and notes must survive API process restarts.");

var restartedDetectionEngine = new DetectionEngine(detectionOptions);
var regeneratedAfterRestart = restartedDetectionEngine.Evaluate(
    reopenedEvents.GetDetectionWarmupEvents("private-test-server"));
Assert(regeneratedAfterRestart.Any(signal => signal.SignalId == signalToReview.SignalId),
    "The detection engine must reconstruct its analysis window from the durable event history after restart.");
Assert(reopenedDetections.AddRange(regeneratedAfterRestart).Count == 0 &&
       reopenedDetections.GetRecent("private-test-server", "match-detection", 20)
           .Single(signal => signal.SignalId == signalToReview.SignalId).ReviewStatus ==
       DetectionReviewStatuses.FalsePositive,
    "Reprocessing the warm-up history must not duplicate signals or overwrite their saved review state.");
Assert(reopenedDatabase.GetAuditLog("private-test-server", null, null, null, 100)
        .Any(entry => entry.Action == "detection_review_updated"),
    "Audit history must retain the review action across database reopen.");
Assert(reopenedDatabase.GetEvents("private-test-server", "match-0001", null, null, 50000).Count == 1,
    "The match-filtered export query should return only the selected match's persisted events.");
Assert(reopenedDatabase.GetEvents("private-test-server", null, null, null, 50000).Count >= 4,
    "The unfiltered export query must expose events from all retained matches.");
var csvExport = TelemetryExportFormatter.ToCsv(
    "events",
    reopenedEvents.GetForExport("private-test-server", "match-0001", null, null, 50000));
Assert(csvExport.Contains("eventId", StringComparison.Ordinal) &&
       csvExport.Contains("event-0001", StringComparison.Ordinal),
    "CSV export must include a header and the persisted event identifiers.");

var nonceNow = DateTimeOffset.UtcNow;
const string persistedNonce = "abcdef0123456789abcdef0123456789";
Assert(reopenedDatabase.TryRegisterRequestNonce(
    "private-test-server", persistedNonce, nonceNow.AddMinutes(3), nonceNow),
    "A fresh signed-request nonce must be accepted once.");
var reopenedNonceDatabase = new SqliteTelemetryDatabase(databasePath, testRetention);
Assert(!reopenedNonceDatabase.TryRegisterRequestNonce(
    "private-test-server", persistedNonce, nonceNow.AddMinutes(3), nonceNow),
    "A request nonce must remain rejected after reopening SQLite.");

var simulatedPast = nonceNow.AddMinutes(-5);
const string expiredNonce = "expirednonce0123456789abcdef01234";
Assert(reopenedNonceDatabase.TryRegisterRequestNonce(
    "private-test-server", expiredNonce, simulatedPast.AddMinutes(2), simulatedPast),
    "An expired-nonce test fixture should be inserted.");
Assert(reopenedNonceDatabase.TryRegisterRequestNonce(
    "private-test-server", expiredNonce, nonceNow.AddMinutes(3), nonceNow),
    "Expired replay records must be pruned so nonce storage stays bounded.");

Console.WriteLine("Project B HMAC signing, replay protection, SQLite persistence, audit, review, export and retention tests passed.");

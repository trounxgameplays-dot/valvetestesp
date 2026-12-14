using System.Text.Json;
using ProjectB.Contracts;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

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

Console.WriteLine("Project B snapshot, event, detection, review and map-calibration smoke tests passed.");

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
Assert(SnapshotValidator.Validate(invalidCoordinates).Count >= 2, "Invalid coordinates must be rejected.");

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

Console.WriteLine("Project B contract smoke tests passed.");

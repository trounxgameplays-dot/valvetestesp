using ProjectB.Contracts;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var valid = new MatchSnapshot
{
    ServerId = "private-test-server",
    MatchId = "match-0001",
    MapName = "de_example",
    Tick = 100,
    CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new[]
    {
        new PlayerSnapshot { PlayerId = "p1", DisplayName = "Player One", Team = "CT", X = 0.25, Y = 0.75, Yaw = 90, Health = 100, Armor = 100, IsAlive = true }
    }
};
Assert(SnapshotValidator.Validate(valid).Count == 0, "A valid snapshot should pass validation.");

var invalid = new MatchSnapshot
{
    ServerId = "s", MatchId = "m", MapName = "map", Tick = 1, CapturedAtUtc = DateTimeOffset.UtcNow,
    Players = new[] { new PlayerSnapshot { PlayerId = "p1", Team = "CT", X = 2, Y = -1, Health = 150, Armor = 0 } }
};
Assert(SnapshotValidator.Validate(invalid).Count >= 2, "Invalid coordinates and health must be rejected.");
Console.WriteLine("Project B contract smoke tests passed.");

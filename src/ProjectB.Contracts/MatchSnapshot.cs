namespace ProjectB.Contracts;

public sealed class MatchSnapshot
{
    public int SchemaVersion { get; init; } = 1;
    public string ServerId { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string MapName { get; init; } = string.Empty;
    public ulong Tick { get; init; }
    public DateTimeOffset CapturedAtUtc { get; init; }
    public IReadOnlyList<PlayerSnapshot> Players { get; init; } = Array.Empty<PlayerSnapshot>();
}

public sealed class PlayerSnapshot
{
    public string PlayerId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Team { get; init; } = string.Empty; // T, CT, or Spectator
    public double X { get; init; } // normalized map-plane coordinates: 0..1
    public double Y { get; init; } // normalized map-plane coordinates: 0..1
    public double Yaw { get; init; }
    public int Health { get; init; }
    public int Armor { get; init; }
    public bool IsAlive { get; init; }
}

public static class SnapshotValidator
{
    public static IReadOnlyList<string> Validate(MatchSnapshot? snapshot)
    {
        var errors = new List<string>();
        if (snapshot is null) return new[] { "Snapshot body is required." };
        if (snapshot.SchemaVersion != 1) errors.Add("schemaVersion must be 1.");
        if (string.IsNullOrWhiteSpace(snapshot.ServerId) || snapshot.ServerId.Length > 80) errors.Add("serverId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(snapshot.MatchId) || snapshot.MatchId.Length > 80) errors.Add("matchId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(snapshot.MapName) || snapshot.MapName.Length > 80) errors.Add("mapName is required and must be at most 80 characters.");
        if (snapshot.CapturedAtUtc == default) errors.Add("capturedAtUtc is required.");
        if (snapshot.Tick > long.MaxValue) errors.Add("tick exceeds the supported signed 64-bit storage range.");
        if (snapshot.Players is null) errors.Add("players is required.");
        else
        {
            if (snapshot.Players.Count > 64) errors.Add("players cannot contain more than 64 entries.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in snapshot.Players)
            {
                if (p is null)
                {
                    errors.Add("players cannot contain null entries.");
                    continue;
                }
                if (string.IsNullOrWhiteSpace(p.PlayerId) || p.PlayerId.Length > 80) errors.Add("Every player requires a playerId of at most 80 characters.");
                else if (!ids.Add(p.PlayerId)) errors.Add($"Duplicate playerId: {p.PlayerId}.");
                if (p.DisplayName is null || p.DisplayName.Length > 40) errors.Add("displayName must be at most 40 characters.");
                if (p.Team is not ("T" or "CT" or "Spectator")) errors.Add($"Invalid team for player {p.PlayerId}.");
                if (!double.IsFinite(p.X) || p.X < 0 || p.X > 1 || !double.IsFinite(p.Y) || p.Y < 0 || p.Y > 1) errors.Add($"Coordinates for player {p.PlayerId} must be normalized between 0 and 1.");
                if (!double.IsFinite(p.Yaw) || p.Yaw < -360 || p.Yaw > 360) errors.Add($"Yaw for player {p.PlayerId} must be between -360 and 360.");
                if (p.Health is < 0 or > 100) errors.Add($"Health for player {p.PlayerId} must be between 0 and 100.");
                if (p.Armor is < 0 or > 100) errors.Add($"Armor for player {p.PlayerId} must be between 0 and 100.");
            }
        }
        return errors;
    }
}

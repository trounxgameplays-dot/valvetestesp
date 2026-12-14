namespace ProjectB.Contracts;

/// <summary>
/// Dedicated-server feed for the Project B entity overlay.
/// Bot and human opponent targets are included only when the server confirms line of sight
/// to head, torso and lower-body sample points. Occluded target coordinates are excluded.
/// </summary>
public sealed record BotEspSnapshot
{
    public int SchemaVersion { get; init; } = 1;
    public string ServerId { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string MapName { get; init; } = string.Empty;
    public ulong Tick { get; init; }
    public DateTimeOffset CapturedAtUtc { get; init; }
    public string ObserverSteamId { get; init; } = string.Empty;
    public string ObserverDisplayName { get; init; } = string.Empty;
    public string ObserverTeam { get; init; } = string.Empty;
    public BotEspCamera Camera { get; init; } = new();
    public IReadOnlyList<BotEspTarget> EnemyBots { get; init; } = Array.Empty<BotEspTarget>();
    public IReadOnlyList<VisiblePlayerTarget> VisibleEnemyPlayers { get; init; } = Array.Empty<VisiblePlayerTarget>();
}

public sealed record BotEspCamera
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double Pitch { get; init; }
    public double Yaw { get; init; }
    public double FieldOfView { get; init; } = 90;
}

public sealed record BotEspTarget
{
    public string BotId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Team { get; init; } = string.Empty;
    public double OriginX { get; init; }
    public double OriginY { get; init; }
    public double OriginZ { get; init; }
    public double MinsX { get; init; }
    public double MinsY { get; init; }
    public double MinsZ { get; init; }
    public double MaxsX { get; init; }
    public double MaxsY { get; init; }
    public double MaxsZ { get; init; }
    public int Health { get; init; }
    public bool IsAlive { get; init; }
    public bool LineOfSightConfirmed { get; init; }
}

public sealed record VisiblePlayerTarget
{
    public string PlayerId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Team { get; init; } = string.Empty;
    public double OriginX { get; init; }
    public double OriginY { get; init; }
    public double OriginZ { get; init; }
    public double MinsX { get; init; }
    public double MinsY { get; init; }
    public double MinsZ { get; init; }
    public double MaxsX { get; init; }
    public double MaxsY { get; init; }
    public double MaxsZ { get; init; }
    public int Health { get; init; }
    public bool IsAlive { get; init; }
    public bool LineOfSightConfirmed { get; init; }
}

public static class BotEspSnapshotValidator
{
    public static IReadOnlyList<string> Validate(BotEspSnapshot? snapshot)
    {
        var errors = new List<string>();
        if (snapshot is null)
            return new[] { "Bot ESP snapshot is required." };

        if (snapshot.SchemaVersion != 1)
            errors.Add("schemaVersion must be 1.");
        if (string.IsNullOrWhiteSpace(snapshot.ServerId) || snapshot.ServerId.Length > 80)
            errors.Add("serverId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(snapshot.MatchId) || snapshot.MatchId.Length > 80)
            errors.Add("matchId is required and must be at most 80 characters.");
        if (string.IsNullOrWhiteSpace(snapshot.MapName) || snapshot.MapName.Length > 80)
            errors.Add("mapName is required and must be at most 80 characters.");
        if (snapshot.CapturedAtUtc == default)
            errors.Add("capturedAtUtc is required.");
        if (snapshot.Tick > long.MaxValue)
            errors.Add("tick exceeds the supported signed 64-bit storage range.");
        if (!IsSteamId(snapshot.ObserverSteamId))
            errors.Add("observerSteamId must be a numeric SteamID.");
        if (string.IsNullOrWhiteSpace(snapshot.ObserverDisplayName) || snapshot.ObserverDisplayName.Length > 40)
            errors.Add("observerDisplayName is required and must be at most 40 characters.");
        if (snapshot.ObserverTeam is not ("T" or "CT"))
            errors.Add("observerTeam must be T or CT.");

        var camera = snapshot.Camera;
        if (camera is null)
        {
            errors.Add("camera is required.");
        }
        else
        {
            if (!AllFinite(camera.X, camera.Y, camera.Z, camera.Pitch, camera.Yaw, camera.FieldOfView))
                errors.Add("camera values must be finite.");
            if (camera.Pitch is < -89.9 or > 89.9)
                errors.Add("camera pitch must be between -89.9 and 89.9 degrees.");
            if (camera.Yaw is < -360 or > 360)
                errors.Add("camera yaw must be between -360 and 360 degrees.");
            if (camera.FieldOfView is < 30 or > 140)
                errors.Add("camera field of view must be between 30 and 140 degrees.");
        }

        if (snapshot.EnemyBots is null)
        {
            errors.Add("enemyBots is required.");
        }
        else
        {
            if (snapshot.EnemyBots.Count > 32)
                errors.Add("enemyBots cannot contain more than 32 bots.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var bot in snapshot.EnemyBots)
            {
                if (bot is null)
                {
                    errors.Add("enemyBots cannot contain null entries.");
                    continue;
                }

                if (!bot.BotId.StartsWith("bot-slot:", StringComparison.Ordinal) || bot.BotId.Length > 40)
                    errors.Add("Every target must use a bot-slot identifier.");
                else if (!ids.Add(bot.BotId))
                    errors.Add($"Duplicate bot identifier: {bot.BotId}.");

                if (string.IsNullOrWhiteSpace(bot.DisplayName) || bot.DisplayName.Length > 40)
                    errors.Add($"Bot {bot.BotId} requires a display name of at most 40 characters.");
                if (bot.Team is not ("T" or "CT"))
                    errors.Add($"Invalid team for bot {bot.BotId}.");
                else if ((snapshot.ObserverTeam is "T" or "CT") && bot.Team == snapshot.ObserverTeam)
                    errors.Add($"Bot {bot.BotId} must be on the observer's opposing team.");

                var values = new[]
                {
                    bot.OriginX, bot.OriginY, bot.OriginZ,
                    bot.MinsX, bot.MinsY, bot.MinsZ,
                    bot.MaxsX, bot.MaxsY, bot.MaxsZ
                };
                if (values.Any(value => !double.IsFinite(value)))
                    errors.Add($"Position and bounds for bot {bot.BotId} must be finite.");
                else if (bot.MaxsX <= bot.MinsX || bot.MaxsY <= bot.MinsY || bot.MaxsZ <= bot.MinsZ ||
                         bot.MaxsX - bot.MinsX > 256 || bot.MaxsY - bot.MinsY > 256 ||
                         bot.MaxsZ - bot.MinsZ > 256)
                    errors.Add($"Collision bounds for bot {bot.BotId} are invalid.");

                if (bot.Health is < 0 or > 100)
                    errors.Add($"Health for bot {bot.BotId} must be between 0 and 100.");
                if (!bot.IsAlive || bot.Health <= 0)
                    errors.Add($"Only living bots may be included in enemyBots.");
                if (!bot.LineOfSightConfirmed)
                    errors.Add($"Bot {bot.BotId} requires server-confirmed line-of-sight.");
            }
        }

        if (snapshot.VisibleEnemyPlayers is null)
        {
            errors.Add("visibleEnemyPlayers is required.");
        }
        else
        {
            if (snapshot.VisibleEnemyPlayers.Count > 32)
                errors.Add("visibleEnemyPlayers cannot contain more than 32 players.");

            var playerIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var player in snapshot.VisibleEnemyPlayers)
            {
                if (player is null)
                {
                    errors.Add("visibleEnemyPlayers cannot contain null entries.");
                    continue;
                }

                if (!player.PlayerId.StartsWith("player-slot:", StringComparison.Ordinal) || player.PlayerId.Length > 40)
                    errors.Add("Every visible player must use a player-slot identifier.");
                else if (!playerIds.Add(player.PlayerId))
                    errors.Add($"Duplicate visible player identifier: {player.PlayerId}.");

                if (string.IsNullOrWhiteSpace(player.DisplayName) || player.DisplayName.Length > 40)
                    errors.Add($"Player {player.PlayerId} requires a display name of at most 40 characters.");
                if (player.Team is not ("T" or "CT"))
                    errors.Add($"Invalid team for player {player.PlayerId}.");
                else if ((snapshot.ObserverTeam is "T" or "CT") && player.Team == snapshot.ObserverTeam)
                    errors.Add($"Player {player.PlayerId} must be on the observer's opposing team.");

                var values = new[]
                {
                    player.OriginX, player.OriginY, player.OriginZ,
                    player.MinsX, player.MinsY, player.MinsZ,
                    player.MaxsX, player.MaxsY, player.MaxsZ
                };
                if (values.Any(value => !double.IsFinite(value)))
                    errors.Add($"Position and bounds for player {player.PlayerId} must be finite.");
                else if (player.MaxsX <= player.MinsX || player.MaxsY <= player.MinsY || player.MaxsZ <= player.MinsZ ||
                         player.MaxsX - player.MinsX > 256 || player.MaxsY - player.MinsY > 256 ||
                         player.MaxsZ - player.MinsZ > 256)
                    errors.Add($"Collision bounds for player {player.PlayerId} are invalid.");

                if (player.Health is < 0 or > 100)
                    errors.Add($"Health for player {player.PlayerId} must be between 0 and 100.");
                if (!player.IsAlive || player.Health <= 0)
                    errors.Add($"Only living players may be included in visibleEnemyPlayers.");
                if (!player.LineOfSightConfirmed)
                    errors.Add($"Player {player.PlayerId} requires server-confirmed line-of-sight.");
            }
        }

        return errors;
    }

    private static bool IsSteamId(string? value) =>
        value is { Length: >= 15 and <= 20 } && value.All(char.IsAsciiDigit);

    private static bool AllFinite(params double[] values) =>
        values.All(double.IsFinite);
}

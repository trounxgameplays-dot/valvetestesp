namespace ProjectB.Contracts;

public static class MatchEventTypes
{
    public const string RoundStarted = "round_started";
    public const string PlayerDamaged = "player_damaged";
    public const string PlayerDied = "player_died";
    public const string BombPlanted = "bomb_planted";
    public const string BombDefused = "bomb_defused";
    public const string BombExploded = "bomb_exploded";

    private static readonly HashSet<string> Supported = new(StringComparer.Ordinal)
    {
        RoundStarted, PlayerDamaged, PlayerDied, BombPlanted, BombDefused, BombExploded
    };

    public static bool IsSupported(string? eventType) =>
        eventType is not null && Supported.Contains(eventType);
}

public sealed class MatchEventBatch
{
    public int SchemaVersion { get; init; } = 1;
    public string ServerId { get; init; } = string.Empty;
    public IReadOnlyList<MatchEvent> Events { get; init; } = Array.Empty<MatchEvent>();
}

public sealed class MatchEvent
{
    public string EventId { get; init; } = string.Empty;
    public long Sequence { get; init; }
    public int SchemaVersion { get; init; } = 1;
    public string ServerId { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string MapName { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public ulong Tick { get; init; }
    public DateTimeOffset OccurredAtUtc { get; init; }
    public int RoundNumber { get; init; }
    public string? ActorPlayerId { get; init; }
    public string? ActorDisplayName { get; init; }
    public string? ActorTeam { get; init; }
    public string? TargetPlayerId { get; init; }
    public string? TargetDisplayName { get; init; }
    public string? TargetTeam { get; init; }
    public string Description { get; init; } = string.Empty;
    public int? DamageHealth { get; init; }
    public int? DamageArmor { get; init; }
    public int? RemainingHealth { get; init; }
    public string? Weapon { get; init; }
    public int? Hitgroup { get; init; }
    public bool? Headshot { get; init; }
    public string? ObjectiveSite { get; init; }
}

public static class MatchEventBatchValidator
{
    public static IReadOnlyList<string> Validate(MatchEventBatch? batch, string? expectedServerId = null)
    {
        var errors = new List<string>();
        if (batch is null)
            return new[] { "Event batch body is required." };
        if (batch.SchemaVersion != 1)
            errors.Add("schemaVersion must be 1.");
        if (string.IsNullOrWhiteSpace(batch.ServerId) || batch.ServerId.Length > 80)
            errors.Add("serverId is required and must be at most 80 characters.");
        if (!string.IsNullOrWhiteSpace(expectedServerId) &&
            !string.Equals(batch.ServerId, expectedServerId, StringComparison.Ordinal))
            errors.Add("batch serverId does not match the configured server.");

        if (batch.Events is null || batch.Events.Count is < 1 or > 100)
        {
            errors.Add("events must contain between 1 and 100 entries.");
            return errors;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in batch.Events)
        {
            if (item is null)
            {
                errors.Add("events cannot contain null entries.");
                continue;
            }
            if (item.SchemaVersion != 1)
                errors.Add("Every event schemaVersion must be 1.");
            if (string.IsNullOrWhiteSpace(item.EventId) || item.EventId.Length > 100)
                errors.Add("Every event requires an eventId of at most 100 characters.");
            else if (!ids.Add(item.EventId))
                errors.Add($"Duplicate eventId in batch: {item.EventId}.");
            if (item.Sequence < 1)
                errors.Add($"Event {item.EventId} requires a positive sequence.");
            if (item.Tick > long.MaxValue)
                errors.Add($"Event {item.EventId} tick exceeds the supported signed 64-bit storage range.");
            if (!string.Equals(item.ServerId, batch.ServerId, StringComparison.Ordinal))
                errors.Add($"Event {item.EventId} has a different serverId from its batch.");
            if (string.IsNullOrWhiteSpace(item.MatchId) || item.MatchId.Length > 80)
                errors.Add($"Event {item.EventId} requires a matchId of at most 80 characters.");
            if (string.IsNullOrWhiteSpace(item.MapName) || item.MapName.Length > 80)
                errors.Add($"Event {item.EventId} requires a mapName of at most 80 characters.");
            if (!MatchEventTypes.IsSupported(item.Type))
                errors.Add($"Event {item.EventId} has an unsupported type.");
            if (item.OccurredAtUtc == default)
                errors.Add($"Event {item.EventId} requires occurredAtUtc.");
            if (item.RoundNumber is < 0 or > 10000)
                errors.Add($"Event {item.EventId} has an invalid roundNumber.");
            if (string.IsNullOrWhiteSpace(item.Description) || item.Description.Length > 180)
                errors.Add($"Event {item.EventId} requires a description of at most 180 characters.");

            ValidateIdentity(item.EventId, "actor", item.ActorPlayerId, item.ActorDisplayName, item.ActorTeam, errors);
            ValidateIdentity(item.EventId, "target", item.TargetPlayerId, item.TargetDisplayName, item.TargetTeam, errors);

            if (item.DamageHealth is < 0 or > 100)
                errors.Add($"Event {item.EventId} damageHealth must be between 0 and 100.");
            if (item.DamageArmor is < 0 or > 100)
                errors.Add($"Event {item.EventId} damageArmor must be between 0 and 100.");
            if (item.RemainingHealth is < 0 or > 100)
                errors.Add($"Event {item.EventId} remainingHealth must be between 0 and 100.");
            if (item.Hitgroup is < 0 or > 10)
                errors.Add($"Event {item.EventId} hitgroup must be between 0 and 10.");
            if (item.Weapon is { Length: > 40 })
                errors.Add($"Event {item.EventId} weapon must be at most 40 characters.");
            if (item.ObjectiveSite is { Length: > 24 })
                errors.Add($"Event {item.EventId} objectiveSite must be at most 24 characters.");
        }
        return errors;
    }

    private static void ValidateIdentity(
        string eventId,
        string role,
        string? playerId,
        string? displayName,
        string? team,
        ICollection<string> errors)
    {
        if (playerId is { Length: > 80 })
            errors.Add($"Event {eventId} {role} playerId must be at most 80 characters.");
        if (displayName is { Length: > 40 })
            errors.Add($"Event {eventId} {role} displayName must be at most 40 characters.");
        if (team is not null && team is not ("T" or "CT" or "Spectator"))
            errors.Add($"Event {eventId} {role} team is invalid.");
    }
}

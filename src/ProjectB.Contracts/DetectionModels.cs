namespace ProjectB.Contracts;

public static class DetectionReviewStatuses
{
    public const string Pending = "pending";
    public const string Reviewed = "reviewed";
    public const string FalsePositive = "false_positive";

    public static bool IsSupported(string? status) =>
        status is Pending or Reviewed or FalsePositive;
}

public sealed record DetectionEvidence
{
    public string EventId { get; init; } = string.Empty;
    public ulong Tick { get; init; }
    public string EventType { get; init; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; init; }
    public string Description { get; init; } = string.Empty;
}

public sealed record DetectionSignal
{
    public string SignalId { get; init; } = string.Empty;
    public int SchemaVersion { get; init; } = 1;
    public string ServerId { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public string MapName { get; init; } = string.Empty;
    public string RuleId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Severity { get; init; } = "review";
    public string Explanation { get; init; } = string.Empty;
    public string ThresholdSummary { get; init; } = string.Empty;
    public string Limitations { get; init; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; init; }
    public int RoundNumber { get; init; }
    public ulong FirstTick { get; init; }
    public ulong LastTick { get; init; }
    public string? ActorPlayerId { get; init; }
    public string? ActorDisplayName { get; init; }
    public IReadOnlyList<DetectionEvidence> Evidence { get; init; } = Array.Empty<DetectionEvidence>();
    public string ReviewStatus { get; init; } = DetectionReviewStatuses.Pending;
    public DateTimeOffset? ReviewedAtUtc { get; init; }
    public string? ReviewNote { get; init; }
}

public sealed class DetectionSignalBatch
{
    public int SchemaVersion { get; init; } = 1;
    public string ServerId { get; init; } = string.Empty;
    public string MatchId { get; init; } = string.Empty;
    public IReadOnlyList<DetectionSignal> Signals { get; init; } = Array.Empty<DetectionSignal>();
}

public sealed class DetectionReviewUpdate
{
    public string Status { get; init; } = DetectionReviewStatuses.Reviewed;
    public string? Note { get; init; }
}

public sealed record DetectionRuleDescription(
    string RuleId,
    string Name,
    string Trigger,
    string DefaultThreshold,
    string Meaning,
    string Limitations);

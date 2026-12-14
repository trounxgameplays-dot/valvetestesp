namespace ProjectB.Contracts;

public sealed record AuditLogEntry
{
    public long Id { get; init; }
    public string ServerId { get; init; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; init; }
    public string Action { get; init; } = string.Empty;
    public string Actor { get; init; } = string.Empty;
    public string? SubjectId { get; init; }
    public string DetailsJson { get; init; } = "{}";
}

public sealed record TelemetryRetentionPolicy
{
    public int SnapshotRetentionDays { get; init; }
    public int EventRetentionDays { get; init; }
    public int DetectionRetentionDays { get; init; }
    public int AuditRetentionDays { get; init; }
    public int MaximumSnapshots { get; init; }
    public int MaximumEvents { get; init; }
    public int MaximumDetections { get; init; }
    public int MaximumAuditEntries { get; init; }
    public int CleanupIntervalMinutes { get; init; }
}

public sealed record TelemetryStorageStatistics
{
    public string DatabaseFileName { get; init; } = string.Empty;
    public long DatabaseSizeBytes { get; init; }
    public long DatabaseWalSizeBytes { get; init; }
    public long SnapshotCount { get; init; }
    public long EventCount { get; init; }
    public long DetectionCount { get; init; }
    public long AuditCount { get; init; }
    public DateTimeOffset? LastAuditAtUtc { get; init; }
    public TelemetryRetentionPolicy Retention { get; init; } = new();
}

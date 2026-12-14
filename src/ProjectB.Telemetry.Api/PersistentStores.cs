using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public sealed class SnapshotStore(SqliteTelemetryDatabase database, string serverId)
{
    public MatchSnapshot? GetCurrent() => database.GetCurrentSnapshot(serverId);

    public bool TryPublish(MatchSnapshot snapshot, out string? conflict) =>
        database.TrySaveSnapshot(snapshot, out conflict);
}

public sealed class EventStore(SqliteTelemetryDatabase database)
{
    public IReadOnlyList<MatchEvent> Append(IEnumerable<MatchEvent> incoming) =>
        database.AppendEvents(incoming);

    public IReadOnlyList<MatchEvent> GetRecent(string serverId, string? matchId, int limit) =>
        database.GetEvents(serverId, matchId, null, null, Math.Clamp(limit, 1, 200));

    public IReadOnlyList<MatchEvent> GetDetectionWarmupEvents(string serverId) =>
        database.GetDetectionWarmupEvents(serverId);

    public IReadOnlyList<MatchEvent> GetForExport(
        string serverId, string? matchId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int limit) =>
        database.GetEvents(serverId, matchId, fromUtc, toUtc, limit);
}

public sealed class DetectionStore(SqliteTelemetryDatabase database)
{
    public IReadOnlyList<DetectionSignal> AddRange(IEnumerable<DetectionSignal> incoming) =>
        database.AddDetectionSignals(incoming);

    public IReadOnlyList<DetectionSignal> GetRecent(string serverId, string? matchId, int limit) =>
        database.GetDetectionSignals(serverId, matchId, null, null, Math.Clamp(limit, 1, 200));

    public IReadOnlyList<DetectionSignal> GetForExport(
        string serverId, string? matchId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, int limit) =>
        database.GetDetectionSignals(serverId, matchId, fromUtc, toUtc, limit);

    public bool TryReview(
        string serverId,
        string signalId,
        DetectionReviewUpdate update,
        out DetectionSignal? updated) =>
        database.TryReviewDetection(serverId, signalId, update, out updated);
}

public sealed class RetentionWorker(
    SqliteTelemetryDatabase database,
    ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(database.Retention.CleanupIntervalMinutes);
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var result = database.ApplyRetention();
                logger.LogInformation(
                    "SQLite retention completed. Deleted snapshots={Snapshots}, events={Events}, detections={Detections}, audit={Audit}.",
                    result.SnapshotsDeleted,
                    result.EventsDeleted,
                    result.DetectionsDeleted,
                    result.AuditEntriesDeleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "SQLite retention cleanup failed.");
            }
        }
    }
}

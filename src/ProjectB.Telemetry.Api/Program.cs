using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using ProjectB.Contracts;
using ProjectB.Telemetry.Api;

var token = Environment.GetEnvironmentVariable("PROJECTB_API_TOKEN");
if (string.IsNullOrWhiteSpace(token) || token.Length < 32)
    throw new InvalidOperationException("Set PROJECTB_API_TOKEN to a secret of at least 32 characters before starting the API.");

var expectedServerId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID");
if (string.IsNullOrWhiteSpace(expectedServerId))
    throw new InvalidOperationException("Set PROJECTB_SERVER_ID before starting the API.");
if (expectedServerId.Length > 80)
    throw new InvalidOperationException("PROJECTB_SERVER_ID must be at most 80 characters.");

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "http://127.0.0.1:5098");
builder.Services.AddSingleton(new SqliteTelemetryDatabase());
builder.Services.AddSingleton<SnapshotStore>(services =>
    new SnapshotStore(services.GetRequiredService<SqliteTelemetryDatabase>(), expectedServerId));
builder.Services.AddSingleton<EventStore>();
builder.Services.AddSingleton<DetectionStore>();
builder.Services.AddSingleton<DetectionEngine>();
builder.Services.AddHostedService<RetentionWorker>();
builder.Services.AddSignalR(options =>
{
    options.KeepAliveInterval = TimeSpan.FromSeconds(10);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(35);
    options.HandshakeTimeout = TimeSpan.FromSeconds(15);
});
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1_048_576);

var app = builder.Build();
var expectedToken = Encoding.UTF8.GetBytes(token);

// Apply retention and rebuild the in-memory detection window from persisted server events.
// Signal IDs are stored idempotently, preserving saved operator reviews.
var database = app.Services.GetRequiredService<SqliteTelemetryDatabase>();
var startupCleanup = database.ApplyRetention();
app.Logger.LogInformation(
    "Project B SQLite database ready. Startup retention deleted snapshots={Snapshots}, events={Events}, detections={Detections}, audit={Audit}.",
    startupCleanup.SnapshotsDeleted,
    startupCleanup.EventsDeleted,
    startupCleanup.DetectionsDeleted,
    startupCleanup.AuditEntriesDeleted);
var detectionEngine = app.Services.GetRequiredService<DetectionEngine>();
var detectionStore = app.Services.GetRequiredService<DetectionStore>();
var recoveredSignals = detectionEngine.Evaluate(
    app.Services.GetRequiredService<EventStore>().GetDetectionWarmupEvents(expectedServerId));
var recoveredCount = detectionStore.AddRange(recoveredSignals).Count;
if (recoveredCount > 0)
    app.Logger.LogInformation("Reconstructed {SignalCount} missing detection signals from persisted match events.", recoveredCount);

app.Use(async (context, next) =>
{
    var isProtectedRoute =
        context.Request.Path.StartsWithSegments("/api") ||
        context.Request.Path.StartsWithSegments("/hubs/telemetry");

    if (isProtectedRoute)
    {
        var remoteAddress = context.Connection.RemoteIpAddress;
        if (!context.Request.IsHttps && remoteAddress is not null && !IPAddress.IsLoopback(remoteAddress))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = "https_required_for_remote_api_requests" });
            return;
        }

        var header = context.Request.Headers["Authorization"].ToString();
        var supplied = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : string.Empty;
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        var valid = suppliedBytes.Length == expectedToken.Length &&
                    CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedToken);
        if (!valid)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "unauthorized" });
            return;
        }
    }

    await next();
});

app.MapGet("/health", (SqliteTelemetryDatabase store) => Results.Ok(new
{
    status = "ok",
    service = "ProjectB.Telemetry.Api",
    contractVersion = 1,
    serverIdConfigured = true,
    transport = "SignalR",
    heartbeatSeconds = 10,
    clientTimeoutSeconds = 35,
    persistence = "SQLite",
    schemaVersion = 1,
    databaseReady = true
}));

app.MapGet("/api/v1/snapshot", (SnapshotStore store) =>
{
    var snapshot = store.GetCurrent();
    return snapshot is null ? Results.NoContent() : Results.Ok(snapshot);
});

app.MapGet("/api/v1/events", (HttpRequest request, EventStore store) =>
{
    var serverId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty;
    var matchId = request.Query["matchId"].ToString();
    var limit = int.TryParse(request.Query["limit"], out var requestedLimit)
        ? Math.Clamp(requestedLimit, 1, 200)
        : 100;
    return Results.Ok(store.GetRecent(serverId, matchId, limit));
});

app.MapGet("/api/v1/detection-rules", (DetectionEngine engine) => Results.Ok(engine.GetRules()));

app.MapGet("/api/v1/detections", (HttpRequest request, DetectionStore store) =>
{
    var serverId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty;
    var matchId = request.Query["matchId"].ToString();
    var limit = int.TryParse(request.Query["limit"], out var requestedLimit)
        ? Math.Clamp(requestedLimit, 1, 200)
        : 100;
    return Results.Ok(store.GetRecent(serverId, matchId, limit));
});

app.MapGet("/api/v1/audit", (HttpRequest request, SqliteTelemetryDatabase store) =>
{
    var serverId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty;
    var limit = int.TryParse(request.Query["limit"], out var requestedLimit)
        ? Math.Clamp(requestedLimit, 1, 5000)
        : 100;
    DateTimeOffset? fromUtc = null;
    DateTimeOffset? toUtc = null;
    if (request.Query.TryGetValue("fromUtc", out var fromValue))
    {
        if (!DateTimeOffset.TryParse(fromValue, out var parsedFrom))
            return Results.BadRequest(new { error = "invalid_fromUtc" });
        fromUtc = parsedFrom.ToUniversalTime();
    }
    if (request.Query.TryGetValue("toUtc", out var toValue))
    {
        if (!DateTimeOffset.TryParse(toValue, out var parsedTo))
            return Results.BadRequest(new { error = "invalid_toUtc" });
        toUtc = parsedTo.ToUniversalTime();
    }
    if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
        return Results.BadRequest(new { error = "fromUtc_must_not_be_after_toUtc" });

    var action = request.Query["action"].ToString();
    return Results.Ok(store.GetAuditLog(serverId, fromUtc, toUtc, action, limit));
});

app.MapGet("/api/v1/storage", (SqliteTelemetryDatabase store) =>
    Results.Ok(store.GetStatistics(Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty)));

app.MapGet("/api/v1/exports/{dataset}", (
    string dataset,
    HttpRequest request,
    SqliteTelemetryDatabase database,
    EventStore events,
    DetectionStore detections) =>
{
    dataset = dataset.ToLowerInvariant();
    var serverId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty;
    var matchId = request.Query["matchId"].ToString();
    var format = request.Query["format"].ToString().ToLowerInvariant();
    if (string.IsNullOrWhiteSpace(format))
        format = "json";
    if (format is not ("json" or "csv"))
        return Results.BadRequest(new { error = "format_must_be_json_or_csv" });

    var limit = int.TryParse(request.Query["limit"], out var requestedLimit)
        ? Math.Clamp(requestedLimit, 1, 50000)
        : 50000;
    DateTimeOffset? fromUtc = null;
    DateTimeOffset? toUtc = null;
    if (request.Query.TryGetValue("fromUtc", out var fromValue))
    {
        if (!DateTimeOffset.TryParse(fromValue, out var parsedFrom))
            return Results.BadRequest(new { error = "invalid_fromUtc" });
        fromUtc = parsedFrom.ToUniversalTime();
    }
    if (request.Query.TryGetValue("toUtc", out var toValue))
    {
        if (!DateTimeOffset.TryParse(toValue, out var parsedTo))
            return Results.BadRequest(new { error = "invalid_toUtc" });
        toUtc = parsedTo.ToUniversalTime();
    }
    if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
        return Results.BadRequest(new { error = "fromUtc_must_not_be_after_toUtc" });

    object records = dataset switch
    {
        "snapshots" => database.GetSnapshots(serverId, matchId, fromUtc, toUtc, limit),
        "events" => events.GetForExport(serverId, matchId, fromUtc, toUtc, limit),
        "detections" => detections.GetForExport(serverId, matchId, fromUtc, toUtc, limit),
        "audit" => database.GetAuditLog(serverId, fromUtc, toUtc, null, limit),
        _ => Array.Empty<object>()
    };
    if (dataset is not ("snapshots" or "events" or "detections" or "audit"))
        return Results.NotFound(new { error = "unknown_export_dataset", supported = new[] { "snapshots", "events", "detections", "audit" } });

    var count = records switch
    {
        IReadOnlyList<MatchSnapshot> snapshots => snapshots.Count,
        IReadOnlyList<MatchEvent> eventItems => eventItems.Count,
        IReadOnlyList<DetectionSignal> signals => signals.Count,
        IReadOnlyList<AuditLogEntry> auditItems => auditItems.Count,
        _ => 0
    };
    var content = format == "csv"
        ? TelemetryExportFormatter.ToCsv(dataset, records)
        : dataset switch
        {
            "snapshots" => TelemetryExportFormatter.ToJson((IReadOnlyList<MatchSnapshot>)records),
            "events" => TelemetryExportFormatter.ToJson((IReadOnlyList<MatchEvent>)records),
            "detections" => TelemetryExportFormatter.ToJson((IReadOnlyList<DetectionSignal>)records),
            "audit" => TelemetryExportFormatter.ToJson((IReadOnlyList<AuditLogEntry>)records),
            _ => "[]"
        };

    database.RecordOperatorAction(
        serverId,
        "data_exported",
        "operator-token",
        dataset,
        new { dataset, format, recordCount = count, matchId, fromUtc, toUtc });

    var extension = format == "csv" ? "csv" : "json";
    var contentType = format == "csv" ? "text/csv; charset=utf-8" : "application/json; charset=utf-8";
    var fileName = $"projectb-{dataset}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.{extension}";
    return Results.File(System.Text.Encoding.UTF8.GetBytes(content), contentType, fileName);
});

app.MapPost("/api/v1/snapshot", PublishSnapshotAsync);
app.MapPost("/api/v1/events/batch", PublishEventsAsync);
app.MapPost("/api/v1/detections/{signalId}/review", ReviewDetectionAsync);
app.MapHub<TelemetryHub>("/hubs/telemetry");

app.Run();

static async Task<IResult> PublishSnapshotAsync(
    MatchSnapshot snapshot,
    HttpRequest request,
    SnapshotStore store,
    IHubContext<TelemetryHub> hub,
    ILogger<Program> logger,
    CancellationToken cancellationToken)
{
    var expectedServerId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID");
    if (string.IsNullOrWhiteSpace(expectedServerId))
    {
        return Results.Problem(
            title: "Server identity is not configured.",
            detail: "Set PROJECTB_SERVER_ID on the API host before accepting server telemetry.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var headerServerId = request.Headers["X-ProjectB-ServerId"].ToString();
    if (!string.Equals(headerServerId, expectedServerId, StringComparison.Ordinal) ||
        !string.Equals(snapshot.ServerId, expectedServerId, StringComparison.Ordinal))
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    var errors = SnapshotValidator.Validate(snapshot);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(
            errors.GroupBy(e => "snapshot").ToDictionary(g => g.Key, g => g.ToArray()));
    }

    if (!store.TryPublish(snapshot, out var conflict))
        return Results.Conflict(new { error = conflict });

    try
    {
        await hub.Clients
            .Group(TelemetryHub.GroupName(snapshot.ServerId))
            .SendAsync(TelemetryHub.SnapshotEvent, snapshot, cancellationToken);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw;
    }
    catch (Exception exception)
    {
        // A transient client transport failure must not reject a snapshot already accepted by the store.
        logger.LogWarning(exception, "Snapshot {MatchId}/{Tick} was stored, but the live SignalR broadcast failed.", snapshot.MatchId, snapshot.Tick);
    }

    return Results.Accepted(
        "/api/v1/snapshot",
        new { accepted = true, snapshot.MatchId, snapshot.Tick, players = snapshot.Players.Count });
}


static async Task<IResult> PublishEventsAsync(
    MatchEventBatch batch,
    HttpRequest request,
    EventStore store,
    DetectionEngine detectionEngine,
    DetectionStore detectionStore,
    IHubContext<TelemetryHub> hub,
    ILogger<Program> logger,
    CancellationToken cancellationToken)
{
    var expectedServerId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID");
    if (string.IsNullOrWhiteSpace(expectedServerId))
    {
        return Results.Problem(
            title: "Server identity is not configured.",
            detail: "Set PROJECTB_SERVER_ID on the API host before accepting server events.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var headerServerId = request.Headers["X-ProjectB-ServerId"].ToString();
    if (!string.Equals(headerServerId, expectedServerId, StringComparison.Ordinal) ||
        !string.Equals(batch?.ServerId, expectedServerId, StringComparison.Ordinal))
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    var errors = MatchEventBatchValidator.Validate(batch, expectedServerId);
    if (errors.Count > 0)
    {
        return Results.ValidationProblem(
            errors.GroupBy(e => "events").ToDictionary(g => g.Key, g => g.ToArray()));
    }

    var acceptedEvents = store.Append(batch!.Events);
    var createdSignals = detectionStore.AddRange(detectionEngine.Evaluate(acceptedEvents));

    if (createdSignals.Count > 0)
    {
        var signalBatch = new DetectionSignalBatch
        {
            SchemaVersion = 1,
            ServerId = expectedServerId,
            MatchId = batch!.Events[0].MatchId,
            Signals = createdSignals
        };

        try
        {
            await hub.Clients
                .Group(TelemetryHub.GroupName(expectedServerId))
                .SendAsync(TelemetryHub.DetectionsEvent, signalBatch, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Detection signals were stored but their live SignalR broadcast failed.");
        }
    }

    if (acceptedEvents.Count > 0)
    {
        var acceptedBatch = new MatchEventBatch
        {
            SchemaVersion = 1,
            ServerId = expectedServerId,
            Events = acceptedEvents
        };

        try
        {
            await hub.Clients
                .Group(TelemetryHub.GroupName(expectedServerId))
                .SendAsync(TelemetryHub.EventsEvent, acceptedBatch, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Accepted {EventCount} match events for server {ServerId}, but the live SignalR broadcast failed.",
                acceptedEvents.Count,
                expectedServerId);
        }
    }

    return Results.Accepted(
        "/api/v1/events",
        new { accepted = acceptedEvents.Count, received = batch.Events.Count });
}


static async Task<IResult> ReviewDetectionAsync(
    string signalId,
    DetectionReviewUpdate update,
    HttpRequest request,
    DetectionStore store,
    IHubContext<TelemetryHub> hub,
    ILogger<Program> logger,
    CancellationToken cancellationToken)
{
    var expectedServerId = Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID");
    var headerServerId = request.Headers["X-ProjectB-ServerId"].ToString();
    if (string.IsNullOrWhiteSpace(expectedServerId) ||
        !string.Equals(headerServerId, expectedServerId, StringComparison.Ordinal))
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    if (signalId.Length > 80 ||
        !DetectionReviewStatuses.IsSupported(update.Status) ||
        update.Note is { Length: > 500 })
    {
        return Results.BadRequest(new { error = "invalid_review_payload" });
    }

    if (!store.TryReview(expectedServerId, signalId, update, out var updated) || updated is null)
        return Results.NotFound(new { error = "detection_signal_not_found" });

    try
    {
        await hub.Clients
            .Group(TelemetryHub.GroupName(expectedServerId))
            .SendAsync(TelemetryHub.DetectionReviewEvent, updated, cancellationToken);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw;
    }
    catch (Exception exception)
    {
        logger.LogWarning(exception, "Detection review {SignalId} was stored, but its live SignalR broadcast failed.", signalId);
    }

    return Results.Ok(updated);
}

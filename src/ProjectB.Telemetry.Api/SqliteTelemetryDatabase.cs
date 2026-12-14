using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public sealed class TelemetryRetentionOptions
{
    public int SnapshotRetentionDays { get; init; } = ReadInt("PROJECTB_RETENTION_SNAPSHOT_DAYS", 7, 1, 365);
    public int EventRetentionDays { get; init; } = ReadInt("PROJECTB_RETENTION_EVENT_DAYS", 90, 1, 3650);
    public int DetectionRetentionDays { get; init; } = ReadInt("PROJECTB_RETENTION_DETECTION_DAYS", 90, 1, 3650);
    public int AuditRetentionDays { get; init; } = ReadInt("PROJECTB_RETENTION_AUDIT_DAYS", 365, 7, 3650);
    public int MaximumSnapshots { get; init; } = ReadInt("PROJECTB_MAX_SNAPSHOTS", 50000, 1000, 1000000);
    public int MaximumEvents { get; init; } = ReadInt("PROJECTB_MAX_EVENTS", 250000, 1000, 2000000);
    public int MaximumDetections { get; init; } = ReadInt("PROJECTB_MAX_DETECTIONS", 50000, 500, 500000);
    public int MaximumAuditEntries { get; init; } = ReadInt("PROJECTB_MAX_AUDIT_ENTRIES", 100000, 1000, 1000000);
    public int CleanupIntervalMinutes { get; init; } = ReadInt("PROJECTB_RETENTION_CLEANUP_MINUTES", 60, 5, 1440);

    public TelemetryRetentionPolicy ToContract() => new()
    {
        SnapshotRetentionDays = SnapshotRetentionDays,
        EventRetentionDays = EventRetentionDays,
        DetectionRetentionDays = DetectionRetentionDays,
        AuditRetentionDays = AuditRetentionDays,
        MaximumSnapshots = MaximumSnapshots,
        MaximumEvents = MaximumEvents,
        MaximumDetections = MaximumDetections,
        MaximumAuditEntries = MaximumAuditEntries,
        CleanupIntervalMinutes = CleanupIntervalMinutes
    };

    private static int ReadInt(string name, int fallback, int minimum, int maximum) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value)
            ? Math.Clamp(value, minimum, maximum)
            : fallback;
}

public sealed record RetentionCleanupResult(
    int SnapshotsDeleted,
    int EventsDeleted,
    int DetectionsDeleted,
    int AuditEntriesDeleted,
    DateTimeOffset CompletedAtUtc);

public sealed class SqliteTelemetryDatabase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly object _initializationGate = new();

    public TelemetryRetentionOptions Retention { get; }

    public string DatabasePath => _databasePath;

    public SqliteTelemetryDatabase(
        string? databasePath = null,
        TelemetryRetentionOptions? retention = null)
    {
        Retention = retention ?? new TelemetryRetentionOptions();
        _databasePath = ResolveDatabasePath(databasePath);
        var directory = Path.GetDirectoryName(_databasePath);
        if (string.IsNullOrWhiteSpace(directory))
            throw new InvalidOperationException("The Project B SQLite database requires a parent directory.");
        Directory.CreateDirectory(directory);

        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true,
            DefaultTimeout = 10
        };
        _connectionString = connection.ToString();
        Initialize();
    }

    private static string ResolveDatabasePath(string? path)
    {
        var configuredFile = path ?? Environment.GetEnvironmentVariable("PROJECTB_DATABASE_PATH");
        if (!string.IsNullOrWhiteSpace(configuredFile))
            return Path.GetFullPath(configuredFile.Trim());

        var configuredDirectory = Environment.GetEnvironmentVariable("PROJECTB_DATA_DIR");
        var localDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localDataDirectory))
            localDataDirectory = AppContext.BaseDirectory;

        var dataDirectory = !string.IsNullOrWhiteSpace(configuredDirectory)
            ? Path.GetFullPath(configuredDirectory.Trim())
            : Path.Combine(localDataDirectory, "ProjectB", "data");

        return Path.Combine(dataDirectory, "projectb-telemetry.sqlite3");
    }

    private void Initialize()
    {
        lock (_initializationGate)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=10000;";
                pragma.ExecuteNonQuery();
            }

            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS snapshots (
                    server_id TEXT NOT NULL,
                    match_id TEXT NOT NULL,
                    tick INTEGER NOT NULL,
                    captured_at_utc TEXT NOT NULL,
                    payload_json TEXT NOT NULL,
                    PRIMARY KEY (server_id, match_id, tick)
                );

                CREATE INDEX IF NOT EXISTS ix_snapshots_server_time
                    ON snapshots(server_id, captured_at_utc DESC);

                CREATE TABLE IF NOT EXISTS match_events (
                    server_id TEXT NOT NULL,
                    event_id TEXT NOT NULL,
                    match_id TEXT NOT NULL,
                    sequence INTEGER NOT NULL,
                    tick INTEGER NOT NULL,
                    occurred_at_utc TEXT NOT NULL,
                    payload_json TEXT NOT NULL,
                    PRIMARY KEY (server_id, event_id)
                );

                CREATE INDEX IF NOT EXISTS ix_events_server_match_time
                    ON match_events(server_id, match_id, occurred_at_utc DESC, sequence DESC);

                CREATE TABLE IF NOT EXISTS detection_signals (
                    server_id TEXT NOT NULL,
                    signal_id TEXT NOT NULL,
                    match_id TEXT NOT NULL,
                    rule_id TEXT NOT NULL,
                    created_at_utc TEXT NOT NULL,
                    review_status TEXT NOT NULL,
                    payload_json TEXT NOT NULL,
                    PRIMARY KEY (server_id, signal_id)
                );

                CREATE INDEX IF NOT EXISTS ix_detections_server_match_time
                    ON detection_signals(server_id, match_id, created_at_utc DESC);

                CREATE TABLE IF NOT EXISTS audit_log (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    server_id TEXT NOT NULL,
                    occurred_at_utc TEXT NOT NULL,
                    action TEXT NOT NULL,
                    actor TEXT NOT NULL,
                    subject_id TEXT NULL,
                    details_json TEXT NOT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_audit_server_time
                    ON audit_log(server_id, occurred_at_utc DESC, id DESC);

                CREATE TABLE IF NOT EXISTS request_nonces (
                    server_id TEXT NOT NULL,
                    nonce TEXT NOT NULL,
                    expires_at_utc TEXT NOT NULL,
                    PRIMARY KEY (server_id, nonce)
                );

                CREATE INDEX IF NOT EXISTS ix_request_nonces_expiry
                    ON request_nonces(expires_at_utc);

                PRAGMA user_version = 2;
                """;
            command.ExecuteNonQuery();
        }
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=10000;";
        command.ExecuteNonQuery();
        return connection;
    }

    public MatchSnapshot? GetCurrentSnapshot(string serverId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload_json
            FROM snapshots
            WHERE server_id = $server
            ORDER BY captured_at_utc DESC, rowid DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$server", serverId);
        var json = command.ExecuteScalar() as string;
        return json is null ? null : Deserialize<MatchSnapshot>(json);
    }

    public bool TrySaveSnapshot(MatchSnapshot snapshot, out string? conflict)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        using (var read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = """
                SELECT MAX(tick)
                FROM snapshots
                WHERE server_id = $server AND match_id = $match;
                """;
            read.Parameters.AddWithValue("$server", snapshot.ServerId);
            read.Parameters.AddWithValue("$match", snapshot.MatchId);
            var value = read.ExecuteScalar();
            if (value is not null && value is not DBNull &&
                Convert.ToInt64(value, CultureInfo.InvariantCulture) > ToSqliteInteger(snapshot.Tick))
            {
                conflict = $"Tick {snapshot.Tick} is older than the most recent persisted tick for this match.";
                transaction.Rollback();
                return false;
            }
        }

        using (var write = connection.CreateCommand())
        {
            write.Transaction = transaction;
            write.CommandText = """
                INSERT INTO snapshots(server_id, match_id, tick, captured_at_utc, payload_json)
                VALUES($server, $match, $tick, $captured, $payload)
                ON CONFLICT(server_id, match_id, tick) DO UPDATE SET
                    captured_at_utc = excluded.captured_at_utc,
                    payload_json = excluded.payload_json;
                """;
            write.Parameters.AddWithValue("$server", snapshot.ServerId);
            write.Parameters.AddWithValue("$match", snapshot.MatchId);
            write.Parameters.AddWithValue("$tick", ToSqliteInteger(snapshot.Tick));
            write.Parameters.AddWithValue("$captured", FormatUtc(snapshot.CapturedAtUtc));
            write.Parameters.AddWithValue("$payload", Serialize(snapshot));
            write.ExecuteNonQuery();
        }

        InsertAudit(
            connection,
            transaction,
            snapshot.ServerId,
            "snapshot_received",
            "server-adapter",
            snapshot.MatchId,
            new { snapshot.Tick, playerCount = snapshot.Players.Count });

        transaction.Commit();
        conflict = null;
        return true;
    }

    public IReadOnlyList<MatchSnapshot> GetSnapshots(
        string serverId,
        string? matchId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int limit)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload_json
            FROM snapshots
            WHERE server_id = $server
              AND ($match IS NULL OR match_id = $match)
              AND ($from IS NULL OR captured_at_utc >= $from)
              AND ($to IS NULL OR captured_at_utc <= $to)
            ORDER BY captured_at_utc DESC, tick DESC
            LIMIT $limit;
            """;
        AddQueryParameters(command, serverId, matchId, fromUtc, toUtc, limit);
        return ReadPayloads<MatchSnapshot>(command);
    }

    public IReadOnlyList<MatchEvent> AppendEvents(IEnumerable<MatchEvent> incoming)
    {
        var accepted = new List<MatchEvent>();
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO match_events(
                server_id, event_id, match_id, sequence, tick, occurred_at_utc, payload_json)
            VALUES($server, $eventId, $match, $sequence, $tick, $occurred, $payload);
            """;
        var server = command.Parameters.Add("$server", SqliteType.Text);
        var eventId = command.Parameters.Add("$eventId", SqliteType.Text);
        var match = command.Parameters.Add("$match", SqliteType.Text);
        var sequence = command.Parameters.Add("$sequence", SqliteType.Integer);
        var tick = command.Parameters.Add("$tick", SqliteType.Integer);
        var occurred = command.Parameters.Add("$occurred", SqliteType.Text);
        var payload = command.Parameters.Add("$payload", SqliteType.Text);

        foreach (var item in incoming)
        {
            server.Value = item.ServerId;
            eventId.Value = item.EventId;
            match.Value = item.MatchId;
            sequence.Value = item.Sequence;
            tick.Value = ToSqliteInteger(item.Tick);
            occurred.Value = FormatUtc(item.OccurredAtUtc);
            payload.Value = Serialize(item);
            if (command.ExecuteNonQuery() > 0)
                accepted.Add(item);
        }

        if (accepted.Count > 0)
        {
            var matchId = accepted[0].MatchId;
            InsertAudit(
                connection,
                transaction,
                accepted[0].ServerId,
                "events_batch_received",
                "server-adapter",
                matchId,
                new { acceptedCount = accepted.Count, eventIds = accepted.Select(item => item.EventId).ToArray() });
        }

        transaction.Commit();
        return accepted;
    }

    public IReadOnlyList<MatchEvent> GetEvents(
        string serverId,
        string? matchId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int limit)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload_json
            FROM match_events
            WHERE server_id = $server
              AND ($match IS NULL OR match_id = $match)
              AND ($from IS NULL OR occurred_at_utc >= $from)
              AND ($to IS NULL OR occurred_at_utc <= $to)
            ORDER BY occurred_at_utc DESC, sequence DESC
            LIMIT $limit;
            """;
        AddQueryParameters(command, serverId, matchId, fromUtc, toUtc, limit);
        return ReadPayloads<MatchEvent>(command);
    }

    public IReadOnlyList<MatchEvent> GetDetectionWarmupEvents(string serverId, int perMatchLimit = 2500, int totalLimit = 50000)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload_json
            FROM (
                SELECT payload_json, sequence, occurred_at_utc
                FROM (
                    SELECT payload_json, sequence, occurred_at_utc,
                           ROW_NUMBER() OVER (
                               PARTITION BY match_id
                               ORDER BY occurred_at_utc DESC, sequence DESC
                           ) AS match_rank
                    FROM match_events
                    WHERE server_id = $server
                )
                WHERE match_rank <= $perMatch
                ORDER BY occurred_at_utc DESC, sequence DESC
                LIMIT $total
            )
            ORDER BY occurred_at_utc ASC, sequence ASC;
            """;
        command.Parameters.AddWithValue("$server", serverId);
        command.Parameters.AddWithValue("$perMatch", Math.Clamp(perMatchLimit, 100, 10000));
        command.Parameters.AddWithValue("$total", Math.Clamp(totalLimit, 1000, 100000));
        return ReadPayloads<MatchEvent>(command);
    }

    public IReadOnlyList<MatchEvent> GetEventsForMatch(string serverId, string matchId, int limit = 2500)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload_json
            FROM match_events
            WHERE server_id = $server AND match_id = $match
            ORDER BY occurred_at_utc ASC, sequence ASC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$server", serverId);
        command.Parameters.AddWithValue("$match", matchId);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10000));
        return ReadPayloads<MatchEvent>(command);
    }

    public IReadOnlyList<DetectionSignal> AddDetectionSignals(IEnumerable<DetectionSignal> incoming)
    {
        var added = new List<DetectionSignal>();
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO detection_signals(
                server_id, signal_id, match_id, rule_id, created_at_utc, review_status, payload_json)
            VALUES($server, $signal, $match, $rule, $created, $status, $payload);
            """;
        var server = command.Parameters.Add("$server", SqliteType.Text);
        var signalId = command.Parameters.Add("$signal", SqliteType.Text);
        var match = command.Parameters.Add("$match", SqliteType.Text);
        var rule = command.Parameters.Add("$rule", SqliteType.Text);
        var created = command.Parameters.Add("$created", SqliteType.Text);
        var status = command.Parameters.Add("$status", SqliteType.Text);
        var payload = command.Parameters.Add("$payload", SqliteType.Text);

        foreach (var signal in incoming)
        {
            server.Value = signal.ServerId;
            signalId.Value = signal.SignalId;
            match.Value = signal.MatchId;
            rule.Value = signal.RuleId;
            created.Value = FormatUtc(signal.CreatedAtUtc);
            status.Value = signal.ReviewStatus;
            payload.Value = Serialize(signal);
            if (command.ExecuteNonQuery() > 0)
                added.Add(signal);
        }

        if (added.Count > 0)
        {
            InsertAudit(
                connection,
                transaction,
                added[0].ServerId,
                "detection_signals_generated",
                "detection-engine",
                added[0].MatchId,
                new { count = added.Count, signalIds = added.Select(signal => signal.SignalId).ToArray() });
        }

        transaction.Commit();
        return added;
    }

    public IReadOnlyList<DetectionSignal> GetDetectionSignals(
        string serverId,
        string? matchId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int limit)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT payload_json
            FROM detection_signals
            WHERE server_id = $server
              AND ($match IS NULL OR match_id = $match)
              AND ($from IS NULL OR created_at_utc >= $from)
              AND ($to IS NULL OR created_at_utc <= $to)
            ORDER BY created_at_utc DESC
            LIMIT $limit;
            """;
        AddQueryParameters(command, serverId, matchId, fromUtc, toUtc, limit);
        return ReadPayloads<DetectionSignal>(command);
    }

    public bool TryReviewDetection(
        string serverId,
        string signalId,
        DetectionReviewUpdate update,
        out DetectionSignal? updated)
    {
        updated = null;
        if (!DetectionReviewStatuses.IsSupported(update.Status) || update.Note is { Length: > 500 })
            return false;

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var read = connection.CreateCommand();
        read.Transaction = transaction;
        read.CommandText = """
            SELECT payload_json
            FROM detection_signals
            WHERE server_id = $server AND signal_id = $signal
            LIMIT 1;
            """;
        read.Parameters.AddWithValue("$server", serverId);
        read.Parameters.AddWithValue("$signal", signalId);
        var existingJson = read.ExecuteScalar() as string;
        if (existingJson is null)
        {
            transaction.Rollback();
            return false;
        }

        var existing = Deserialize<DetectionSignal>(existingJson);
        updated = existing with
        {
            ReviewStatus = update.Status,
            ReviewedAtUtc = update.Status == DetectionReviewStatuses.Pending
                ? null
                : DateTimeOffset.UtcNow,
            ReviewNote = string.IsNullOrWhiteSpace(update.Note) ? null : update.Note.Trim()
        };

        using (var write = connection.CreateCommand())
        {
            write.Transaction = transaction;
            write.CommandText = """
                UPDATE detection_signals
                SET review_status = $status, payload_json = $payload
                WHERE server_id = $server AND signal_id = $signal;
                """;
            write.Parameters.AddWithValue("$status", updated.ReviewStatus);
            write.Parameters.AddWithValue("$payload", Serialize(updated));
            write.Parameters.AddWithValue("$server", serverId);
            write.Parameters.AddWithValue("$signal", signalId);
            write.ExecuteNonQuery();
        }

        InsertAudit(
            connection,
            transaction,
            serverId,
            "detection_review_updated",
            "operator-token",
            signalId,
            new { status = updated.ReviewStatus, note = updated.ReviewNote, matchId = updated.MatchId });

        transaction.Commit();
        return true;
    }

    public IReadOnlyList<AuditLogEntry> GetAuditLog(
        string serverId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        string? action,
        int limit)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, server_id, occurred_at_utc, action, actor, subject_id, details_json
            FROM audit_log
            WHERE server_id = $server
              AND ($from IS NULL OR occurred_at_utc >= $from)
              AND ($to IS NULL OR occurred_at_utc <= $to)
              AND ($action IS NULL OR action = $action)
            ORDER BY occurred_at_utc DESC, id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$server", serverId);
        command.Parameters.AddWithValue("$from", fromUtc is null ? DBNull.Value : FormatUtc(fromUtc.Value));
        command.Parameters.AddWithValue("$to", toUtc is null ? DBNull.Value : FormatUtc(toUtc.Value));
        command.Parameters.AddWithValue("$action", string.IsNullOrWhiteSpace(action) ? DBNull.Value : action);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 50000));

        var result = new List<AuditLogEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new AuditLogEntry
            {
                Id = reader.GetInt64(0),
                ServerId = reader.GetString(1),
                OccurredAtUtc = ParseUtc(reader.GetString(2)),
                Action = reader.GetString(3),
                Actor = reader.GetString(4),
                SubjectId = reader.IsDBNull(5) ? null : reader.GetString(5),
                DetailsJson = reader.GetString(6)
            });
        }
        return result;
    }

    public bool TryRegisterRequestNonce(
        string serverId,
        string nonce,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(serverId) ||
            string.IsNullOrWhiteSpace(nonce) ||
            expiresAtUtc <= nowUtc)
            return false;

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        using (var cleanup = connection.CreateCommand())
        {
            cleanup.Transaction = transaction;
            cleanup.CommandText = "DELETE FROM request_nonces WHERE expires_at_utc <= $now;";
            cleanup.Parameters.AddWithValue("$now", FormatUtc(nowUtc));
            cleanup.ExecuteNonQuery();
        }

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = """
            INSERT OR IGNORE INTO request_nonces(server_id, nonce, expires_at_utc)
            VALUES($server, $nonce, $expires);
            """;
        insert.Parameters.AddWithValue("$server", serverId);
        insert.Parameters.AddWithValue("$nonce", nonce);
        insert.Parameters.AddWithValue("$expires", FormatUtc(expiresAtUtc));
        var inserted = insert.ExecuteNonQuery() == 1;
        transaction.Commit();
        return inserted;
    }

    public void RecordOperatorAction(string serverId, string action, string actor, string? subjectId, object details)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        InsertAudit(connection, transaction, serverId, action, actor, subjectId, details);
        transaction.Commit();
    }

    public TelemetryStorageStatistics GetStatistics(string serverId)
    {
        using var connection = OpenConnection();
        return new TelemetryStorageStatistics
        {
            DatabaseFileName = Path.GetFileName(_databasePath),
            DatabaseSizeBytes = File.Exists(_databasePath) ? new FileInfo(_databasePath).Length : 0,
            DatabaseWalSizeBytes = File.Exists(_databasePath + "-wal") ? new FileInfo(_databasePath + "-wal").Length : 0,
            SnapshotCount = Count(connection, "snapshots", serverId),
            EventCount = Count(connection, "match_events", serverId),
            DetectionCount = Count(connection, "detection_signals", serverId),
            AuditCount = Count(connection, "audit_log", serverId),
            LastAuditAtUtc = GetLastAuditAt(connection, serverId),
            Retention = Retention.ToContract()
        };
    }

    public RetentionCleanupResult ApplyRetention()
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();

        var snapshots = DeleteExpired(connection, transaction, "snapshots", "captured_at_utc", now.AddDays(-Retention.SnapshotRetentionDays));
        var events = DeleteExpired(connection, transaction, "match_events", "occurred_at_utc", now.AddDays(-Retention.EventRetentionDays));
        var detections = DeleteExpired(connection, transaction, "detection_signals", "created_at_utc", now.AddDays(-Retention.DetectionRetentionDays));
        var audit = DeleteExpired(connection, transaction, "audit_log", "occurred_at_utc", now.AddDays(-Retention.AuditRetentionDays));

        snapshots += TrimOldest(connection, transaction, "snapshots", "captured_at_utc", Retention.MaximumSnapshots);
        events += TrimOldest(connection, transaction, "match_events", "occurred_at_utc", Retention.MaximumEvents);
        detections += TrimOldest(connection, transaction, "detection_signals", "created_at_utc", Retention.MaximumDetections);
        audit += TrimOldest(connection, transaction, "audit_log", "occurred_at_utc", Retention.MaximumAuditEntries);

        var result = new RetentionCleanupResult(snapshots, events, detections, audit, now);
        InsertAudit(
            connection,
            transaction,
            Environment.GetEnvironmentVariable("PROJECTB_SERVER_ID") ?? string.Empty,
            "retention_cleanup",
            "retention-worker",
            null,
            result);
        transaction.Commit();
        return result;
    }

    private static int DeleteExpired(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        string timestampColumn,
        DateTimeOffset cutoff)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"DELETE FROM {table} WHERE {timestampColumn} < $cutoff;";
        command.Parameters.AddWithValue("$cutoff", FormatUtc(cutoff));
        return command.ExecuteNonQuery();
    }

    private static int TrimOldest(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        string timestampColumn,
        int maximumRows)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            DELETE FROM {table}
            WHERE rowid IN (
                SELECT rowid FROM {table}
                ORDER BY {timestampColumn} DESC
                LIMIT -1 OFFSET $maximum
            );
            """;
        command.Parameters.AddWithValue("$maximum", maximumRows);
        return command.ExecuteNonQuery();
    }

    private static long Count(SqliteConnection connection, string table, string serverId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table} WHERE server_id = $server;";
        command.Parameters.AddWithValue("$server", serverId);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static DateTimeOffset? GetLastAuditAt(SqliteConnection connection, string serverId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT occurred_at_utc FROM audit_log WHERE server_id = $server ORDER BY id DESC LIMIT 1;";
        command.Parameters.AddWithValue("$server", serverId);
        var value = command.ExecuteScalar() as string;
        return value is null ? null : ParseUtc(value);
    }

    private static void InsertAudit(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string serverId,
        string action,
        string actor,
        string? subjectId,
        object details)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO audit_log(server_id, occurred_at_utc, action, actor, subject_id, details_json)
            VALUES($server, $occurred, $action, $actor, $subject, $details);
            """;
        command.Parameters.AddWithValue("$server", serverId);
        command.Parameters.AddWithValue("$occurred", FormatUtc(DateTimeOffset.UtcNow));
        command.Parameters.AddWithValue("$action", action);
        command.Parameters.AddWithValue("$actor", actor);
        command.Parameters.AddWithValue("$subject", subjectId is null ? DBNull.Value : subjectId);
        command.Parameters.AddWithValue("$details", Serialize(details));
        command.ExecuteNonQuery();
    }

    private static void AddQueryParameters(
        SqliteCommand command,
        string serverId,
        string? matchId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        int limit)
    {
        command.Parameters.AddWithValue("$server", serverId);
        command.Parameters.AddWithValue("$match", string.IsNullOrWhiteSpace(matchId) ? DBNull.Value : matchId);
        command.Parameters.AddWithValue("$from", fromUtc is null ? DBNull.Value : FormatUtc(fromUtc.Value));
        command.Parameters.AddWithValue("$to", toUtc is null ? DBNull.Value : FormatUtc(toUtc.Value));
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 50000));
    }

    private static IReadOnlyList<T> ReadPayloads<T>(SqliteCommand command)
    {
        var result = new List<T>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            result.Add(Deserialize<T>(reader.GetString(0)));
        return result;
    }

    private static string Serialize<T>(T item) => JsonSerializer.Serialize(item, JsonOptions);

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, JsonOptions)
        ?? throw new InvalidDataException($"A persisted {typeof(T).Name} JSON record is empty or invalid.");

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.None);

    private static long ToSqliteInteger(ulong value)
    {
        if (value > long.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "Server tick exceeds SQLite's signed 64-bit integer range.");
        return (long)value;
    }
}

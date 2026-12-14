using System.Globalization;
using System.Text;
using System.Text.Json;
using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public static class TelemetryExportFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static string ToJson<T>(IReadOnlyList<T> records) =>
        JsonSerializer.Serialize(records, JsonOptions);

    public static string ToCsv(string dataset, object records)
    {
        return dataset switch
        {
            "snapshots" => Csv(
                ["serverId", "matchId", "mapName", "tick", "capturedAtUtc", "playerId",
                 "displayName", "team", "x", "y", "yaw", "health", "armor", "isAlive"],
                ((IReadOnlyList<MatchSnapshot>)records).SelectMany(snapshot =>
                    snapshot.Players.Count == 0
                        ? new[] { new[]
                        {
                            snapshot.ServerId, snapshot.MatchId, snapshot.MapName,
                            snapshot.Tick.ToString(CultureInfo.InvariantCulture),
                            snapshot.CapturedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                            "", "", "", "", "", "", "", "", ""
                        } }
                        : snapshot.Players.Select(player => new[]
                        {
                            snapshot.ServerId, snapshot.MatchId, snapshot.MapName,
                            snapshot.Tick.ToString(CultureInfo.InvariantCulture),
                            snapshot.CapturedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                            player.PlayerId, player.DisplayName, player.Team,
                            player.X.ToString("0.######", CultureInfo.InvariantCulture),
                            player.Y.ToString("0.######", CultureInfo.InvariantCulture),
                            player.Yaw.ToString("0.##", CultureInfo.InvariantCulture),
                            player.Health.ToString(CultureInfo.InvariantCulture),
                            player.Armor.ToString(CultureInfo.InvariantCulture),
                            player.IsAlive.ToString()
                        }))),
            "events" => Csv(
                ["serverId", "matchId", "eventId", "sequence", "tick", "occurredAtUtc", "roundNumber", "type",
                 "actorPlayerId", "actorDisplayName", "actorTeam", "targetPlayerId", "targetDisplayName", "targetTeam",
                 "damageHealth", "damageArmor", "remainingHealth", "weapon", "hitgroup", "headshot", "objectiveSite", "description"],
                ((IReadOnlyList<MatchEvent>)records).Select(item => new[]
                {
                    item.ServerId, item.MatchId, item.EventId,
                    item.Sequence.ToString(CultureInfo.InvariantCulture),
                    item.Tick.ToString(CultureInfo.InvariantCulture),
                    item.OccurredAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                    item.RoundNumber.ToString(CultureInfo.InvariantCulture), item.Type,
                    item.ActorPlayerId ?? "", item.ActorDisplayName ?? "", item.ActorTeam ?? "",
                    item.TargetPlayerId ?? "", item.TargetDisplayName ?? "", item.TargetTeam ?? "",
                    item.DamageHealth?.ToString(CultureInfo.InvariantCulture) ?? "",
                    item.DamageArmor?.ToString(CultureInfo.InvariantCulture) ?? "",
                    item.RemainingHealth?.ToString(CultureInfo.InvariantCulture) ?? "",
                    item.Weapon ?? "", item.Hitgroup?.ToString(CultureInfo.InvariantCulture) ?? "",
                    item.Headshot?.ToString() ?? "", item.ObjectiveSite ?? "", item.Description
                })),
            "detections" => Csv(
                ["serverId", "matchId", "signalId", "ruleId", "title", "severity", "createdAtUtc", "roundNumber",
                 "firstTick", "lastTick", "actorPlayerId", "actorDisplayName", "reviewStatus", "reviewedAtUtc",
                 "reviewNote", "thresholdSummary", "explanation", "limitations", "evidenceEventIds"],
                ((IReadOnlyList<DetectionSignal>)records).Select(item => new[]
                {
                    item.ServerId, item.MatchId, item.SignalId, item.RuleId, item.Title, item.Severity,
                    item.CreatedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                    item.RoundNumber.ToString(CultureInfo.InvariantCulture),
                    item.FirstTick.ToString(CultureInfo.InvariantCulture),
                    item.LastTick.ToString(CultureInfo.InvariantCulture),
                    item.ActorPlayerId ?? "", item.ActorDisplayName ?? "", item.ReviewStatus,
                    item.ReviewedAtUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? "",
                    item.ReviewNote ?? "", item.ThresholdSummary, item.Explanation, item.Limitations,
                    string.Join(";", item.Evidence.Select(evidence => evidence.EventId))
                })),
            "audit" => Csv(
                ["id", "serverId", "occurredAtUtc", "action", "actor", "subjectId", "detailsJson"],
                ((IReadOnlyList<AuditLogEntry>)records).Select(item => new[]
                {
                    item.Id.ToString(CultureInfo.InvariantCulture), item.ServerId,
                    item.OccurredAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                    item.Action, item.Actor, item.SubjectId ?? "", item.DetailsJson
                })),
            _ => throw new ArgumentOutOfRangeException(nameof(dataset), "Unsupported export dataset.")
        };
    }

    private static string Csv(IReadOnlyList<string> headers, IEnumerable<string[]> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(",", headers.Select(Escape)));
        foreach (var row in rows)
            builder.AppendLine(string.Join(",", row.Select(Escape)));
        return builder.ToString();
    }

    private static string Escape(string? value)
    {
        value ??= string.Empty;
        // Prefix formula-leading text to prevent spreadsheet formula execution on open.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}

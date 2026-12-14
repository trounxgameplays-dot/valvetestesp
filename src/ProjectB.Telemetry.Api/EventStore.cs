using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public sealed class EventStore
{
    private const int Capacity = 2500;
    private readonly object _gate = new();
    private readonly List<MatchEvent> _events = new();
    private readonly HashSet<string> _eventIds = new(StringComparer.Ordinal);
    private readonly Queue<(string ServerId, string EventId)> _insertionOrder = new();

    public IReadOnlyList<MatchEvent> Append(IEnumerable<MatchEvent> incoming)
    {
        var accepted = new List<MatchEvent>();
        lock (_gate)
        {
            foreach (var item in incoming)
            {
                var key = $"{item.ServerId}:{item.EventId}";
                if (!_eventIds.Add(key))
                    continue;
                _events.Add(item);
                _insertionOrder.Enqueue((item.ServerId, item.EventId));
                accepted.Add(item);
            }

            while (_events.Count > Capacity && _insertionOrder.TryDequeue(out var oldest))
            {
                _eventIds.Remove($"{oldest.ServerId}:{oldest.EventId}");
                _events.RemoveAll(item =>
                    string.Equals(item.ServerId, oldest.ServerId, StringComparison.Ordinal) &&
                    string.Equals(item.EventId, oldest.EventId, StringComparison.Ordinal));
            }
        }
        return accepted;
    }

    public IReadOnlyList<MatchEvent> GetRecent(string serverId, string? matchId, int limit)
    {
        lock (_gate)
        {
            return _events
                .Where(item => string.Equals(item.ServerId, serverId, StringComparison.Ordinal))
                .Where(item => string.IsNullOrWhiteSpace(matchId) ||
                               string.Equals(item.MatchId, matchId, StringComparison.Ordinal))
                .OrderByDescending(item => item.OccurredAtUtc)
                .ThenByDescending(item => item.Sequence)
                .Take(Math.Clamp(limit, 1, 200))
                .ToArray();
        }
    }
}

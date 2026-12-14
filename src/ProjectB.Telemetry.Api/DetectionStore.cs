using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public sealed class DetectionStore
{
    private const int Capacity = 1000;
    private readonly object _gate = new();
    private readonly List<DetectionSignal> _signals = new();
    private readonly Dictionary<string, int> _indexById = new(StringComparer.Ordinal);

    public IReadOnlyList<DetectionSignal> AddRange(IEnumerable<DetectionSignal> incoming)
    {
        var added = new List<DetectionSignal>();
        lock (_gate)
        {
            foreach (var signal in incoming)
            {
                if (_indexById.ContainsKey(signal.SignalId))
                    continue;

                _signals.Add(signal);
                _indexById[signal.SignalId] = _signals.Count - 1;
                added.Add(signal);
            }

            while (_signals.Count > Capacity)
            {
                _signals.RemoveAt(0);
                RebuildIndex();
            }
        }

        return added;
    }

    public IReadOnlyList<DetectionSignal> GetRecent(string serverId, string? matchId, int limit)
    {
        lock (_gate)
        {
            return _signals
                .Where(signal => string.Equals(signal.ServerId, serverId, StringComparison.Ordinal))
                .Where(signal => string.IsNullOrWhiteSpace(matchId) ||
                                 string.Equals(signal.MatchId, matchId, StringComparison.Ordinal))
                .OrderByDescending(signal => signal.CreatedAtUtc)
                .Take(Math.Clamp(limit, 1, 200))
                .ToArray();
        }
    }

    public bool TryReview(
        string serverId,
        string signalId,
        DetectionReviewUpdate update,
        out DetectionSignal? updated)
    {
        updated = null;
        if (!DetectionReviewStatuses.IsSupported(update.Status))
            return false;
        if (update.Note is { Length: > 500 })
            return false;

        lock (_gate)
        {
            if (!_indexById.TryGetValue(signalId, out var index))
                return false;

            var existing = _signals[index];
            if (!string.Equals(existing.ServerId, serverId, StringComparison.Ordinal))
                return false;

            updated = existing with
            {
                ReviewStatus = update.Status,
                ReviewedAtUtc = update.Status == DetectionReviewStatuses.Pending
                    ? null
                    : DateTimeOffset.UtcNow,
                ReviewNote = string.IsNullOrWhiteSpace(update.Note)
                    ? null
                    : update.Note.Trim()
            };
            _signals[index] = updated;
            return true;
        }
    }

    private void RebuildIndex()
    {
        _indexById.Clear();
        for (var i = 0; i < _signals.Count; i++)
            _indexById[_signals[i].SignalId] = i;
    }
}

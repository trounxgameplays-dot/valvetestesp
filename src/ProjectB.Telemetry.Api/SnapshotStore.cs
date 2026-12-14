using ProjectB.Contracts;

namespace ProjectB.Telemetry.Api;

public sealed class SnapshotStore
{
    private readonly object _gate = new();
    private MatchSnapshot? _current;

    public MatchSnapshot? GetCurrent()
    {
        lock (_gate) return _current;
    }

    public bool TryPublish(MatchSnapshot snapshot, out string? conflict)
    {
        lock (_gate)
        {
            if (_current is not null && _current.MatchId == snapshot.MatchId && snapshot.Tick < _current.Tick)
            {
                conflict = $"Tick {snapshot.Tick} is older than the current tick {_current.Tick}.";
                return false;
            }
            _current = snapshot;
            conflict = null;
            return true;
        }
    }
}

namespace Xapi.Lrs.Statements;

// X-Experience-API-Consistent-Through (IEEE 9274.1.1, 4.1.6.1 GET): statements get their stored time before
// the write commits, so a statement stored "earlier" can become visible after a later one. The header therefore
// stays before the start of the oldest write in flight. Stored times have whole milliseconds and since is
// exclusive, so it is the millisecond before that start, or before the current time, in which a write can still
// begin. This covers one process only; docs/lrs.md says what that means for several instances on one database.
internal sealed class StatementWriteTracker(TimeProvider timeProvider)
{
    private static readonly TimeSpan Millisecond = TimeSpan.FromMilliseconds(1);

    // Held while the clock is read, so that no write has a start time the header does not know about yet
    private readonly Lock _gate = new();
    private readonly Dictionary<long, DateTimeOffset> _inFlight = [];
    private long _next;

    public IDisposable Begin()
    {
        lock (_gate)
        {
            var id = ++_next;
            _inFlight[id] = timeProvider.GetUtcNow();
            return new Registration(this, id);
        }
    }

    public DateTimeOffset ConsistentThrough()
    {
        DateTimeOffset oldest;
        lock (_gate)
        {
            oldest = timeProvider.GetUtcNow();
            foreach (var started in _inFlight.Values)
            {
                if (started < oldest)
                {
                    oldest = started;
                }
            }
        }

        return oldest.AddTicks(-(oldest.Ticks % TimeSpan.TicksPerMillisecond)) - Millisecond;
    }

    private void End(long id)
    {
        lock (_gate)
        {
            _inFlight.Remove(id);
        }
    }

    private sealed class Registration(StatementWriteTracker tracker, long id) : IDisposable
    {
        public void Dispose() => tracker.End(id);
    }
}

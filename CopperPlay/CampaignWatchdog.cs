namespace CopperPlay;

public enum WatchdogAction { Monitor, Starting, Stalled, Wait, Restart, Review, Stop }

/// <summary>One observation of a single worker. Pass null for missing or stale-owner progress.</summary>
public sealed record WorkerObservation(bool ProcessAlive, bool LeaseHeld, DateTimeOffset? Progress,
    bool Stopped = false, bool NeedsReview = false, bool DependencyReady = true);

public sealed record WatchdogDecision(WatchdogAction Action, DateTimeOffset? EarliestStart = null);
public sealed record WatchdogArchive(string Scope, DateTimeOffset? MissingSince, DateTimeOffset[] Starts);

/// <summary>Independent supervision per worker. Restart is a recommendation, never
/// permission to terminate a live worker or override its exclusive lease.</summary>
public sealed class CampaignWatchdog
{
    readonly string scope;
    readonly TimeSpan stallAfter, restartDelay, window;
    readonly int maxStarts;
    readonly List<DateTimeOffset> starts = [];
    DateTimeOffset? missingSince;

    public CampaignWatchdog(string scope, TimeSpan stallAfter, TimeSpan restartDelay,
        TimeSpan window, int maxStarts, WatchdogArchive? archive = null)
    {
        if (string.IsNullOrWhiteSpace(scope) || stallAfter <= TimeSpan.Zero ||
            restartDelay <= TimeSpan.Zero || window < restartDelay || maxStarts <= 0)
            throw new ArgumentException("Expected a worker scope, positive intervals and a restart limit.");
        (this.scope, this.stallAfter, this.restartDelay, this.window, this.maxStarts) =
            (scope, stallAfter, restartDelay, window, maxStarts);
        if (archive == null) return;
        if (archive.Scope != scope || archive.Starts == null ||
            !archive.Starts.SequenceEqual(archive.Starts.Order()))
            throw new InvalidDataException("Invalid watchdog history.");
        starts.AddRange(archive.Starts);
        missingSince = archive.MissingSince;
    }

    public WatchdogDecision Observe(DateTimeOffset now, WorkerObservation worker)
    {
        if (worker.Stopped) return new(WatchdogAction.Stop);
        if (worker.NeedsReview || worker.Progress > now || missingSince > now ||
            starts.Count > 0 && starts[^1] > now)
            return new(WatchdogAction.Review);
        starts.RemoveAll(at => now - at >= window);
        if (worker.ProcessAlive || worker.LeaseHeld)
        {
            missingSince = null;
            var last = worker.Progress ?? (starts.Count == 0 ? null : (DateTimeOffset?)starts[^1]);
            if (last == null || now - last >= stallAfter) return new(WatchdogAction.Stalled);
            return new(worker.Progress == null || !worker.ProcessAlive || !worker.LeaseHeld
                ? WatchdogAction.Starting : WatchdogAction.Monitor);
        }
        missingSince ??= now;
        if (!worker.DependencyReady) return new(WatchdogAction.Wait);
        if (starts.Count >= maxStarts) return new(WatchdogAction.Review, starts[0] + window);
        var earliest = missingSince.Value + restartDelay;
        return now < earliest ? new(WatchdogAction.Wait, earliest) : new(WatchdogAction.Restart);
    }

    // Reserve and persist an attempt before launching. Recheck all external gates
    // and acquire the actual worker lease in the launched process.
    public bool TryReserve(DateTimeOffset now, WorkerObservation current)
    {
        if (Observe(now, current).Action != WatchdogAction.Restart) return false;
        starts.Add(now);
        missingSince = now;
        return true;
    }

    public WatchdogArchive Save() => new(scope, missingSince, [..starts]);
}

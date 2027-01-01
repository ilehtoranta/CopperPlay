using System.Text.Json;

namespace CopperPlay.Tests;

public class CampaignRecoveryTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    static readonly WorkerObservation Absent = new(false, false, null);
    static CampaignWatchdog Watch(WatchdogArchive? archive = null) =>
        new("worker", TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(10), TimeSpan.FromHours(1), 2, archive);

    [Theory]
    [InlineData(RecoveryFault.UnusableResponse, RecoveryAction.RetryConcise)]
    [InlineData(RecoveryFault.OutputLimit, RecoveryAction.RetryConcise)]
    [InlineData(RecoveryFault.RateLimit, RecoveryAction.Retry)]
    [InlineData(RecoveryFault.Connection, RecoveryAction.Retry)]
    [InlineData(RecoveryFault.ServiceUnavailable, RecoveryAction.Retry)]
    [InlineData(RecoveryFault.Quota, RecoveryAction.Review)]
    [InlineData(RecoveryFault.InvalidRequest, RecoveryAction.Review)]
    [InlineData(RecoveryFault.Authentication, RecoveryAction.Review)]
    [InlineData(RecoveryFault.InvalidCheckpoint, RecoveryAction.Review)]
    [InlineData(RecoveryFault.Unknown, RecoveryAction.Review)]
    public void RetriesOnlyKnownTransientFailures(RecoveryFault fault, RecoveryAction action)
    {
        var policy = new RecoveryPolicy();
        var incident = new RecoveryIncident(fault, ChargeState.Settled, 0, true);
        Assert.Equal(action, policy.Decide(incident).Action);
        Assert.False(policy.Decide(incident with { Charge = ChargeState.Unknown }).CanRetry);
        Assert.False(policy.Decide(incident with { Retries = 2 }).CanRetry);
        Assert.Equal(RecoveryAction.Stop, policy.Decide(incident with { Stopped = true }).Action);
        Assert.Equal(RecoveryAction.Stop, policy.Decide(incident with { CanAffordAttempt = false }).Action);
    }

    [Fact]
    public void BoundsBackoffWithoutShorteningServerDelay()
    {
        var p = new RecoveryPolicy(5, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20));
        var r = new RecoveryIncident(RecoveryFault.RateLimit, ChargeState.NotCharged, 1, true);
        Assert.Equal(10, p.Decide(r).Delay.TotalSeconds);
        Assert.Equal(20, p.Decide(r with { Retries = 4 }).Delay.TotalSeconds);
        Assert.Equal(18, p.Decide(r with { RetryAfter = TimeSpan.FromSeconds(18) }).Delay.TotalSeconds);
        Assert.False(p.Decide(r with { RetryAfter = TimeSpan.FromMinutes(1) }).CanRetry);
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Decide(r with { Retries = -1 }));
    }

    [Fact]
    public void MixedFailuresShareTheSameRetryLimit()
    {
        var policy = new RecoveryPolicy();
        var first = new RecoveryIncident(RecoveryFault.OutputLimit, ChargeState.Settled, 0, true);
        Assert.Equal(RecoveryAction.RetryConcise, policy.Decide(first).Action);
        var second = new RecoveryIncident(RecoveryFault.ServiceUnavailable, ChargeState.NotCharged, 1, true);
        Assert.Equal(TimeSpan.FromSeconds(10), policy.Decide(second).Delay);
        Assert.Equal(RecoveryAction.Review, policy.Decide(first with { Retries = 2 }).Action);
        Assert.False(new RecoveryPolicy(0).Decide(first).CanRetry);
    }

    [Fact]
    public void RefreshesOnlyChangedMetadataAndDropsRemovedNodes()
    {
        var old = new[] { new CheckpointStamp(0, 10, 2), new(1, 10, 2), new(2, 10, 2) };
        var initial = CheckpointIndex.Refresh("a", old, null, s => [(byte)s.Id, 0]);
        var page = CheckpointIndex.Encode("a", initial.Entries);
        var hot = CheckpointIndex.Refresh("a", old.Reverse(), page, _ => throw new Exception());
        Assert.False(hot.Changed);
        Assert.Equal(3, hot.Reused);
        Assert.Equal([2, 1, 0], hot.Entries.Select(e => e.Stamp.Id));
        var next = CheckpointIndex.Refresh("a",
            [old[2], old[1] with { Version = 11 }, new(3, 10, 2)], page,
            s => s.Id == 2 ? throw new Exception() : [(byte)s.Id, 1], parallelism: 2);
        Assert.True(next.Changed);
        Assert.Equal(1, next.Reused);
        Assert.Equal([2, 1, 3], next.Entries.Select(e => e.Stamp.Id));
        Assert.Equal(new byte[] { 1, 1 }, next.Entries[1].Metadata);
        var removed = CheckpointIndex.Refresh("a", [old[0]], page, _ => throw new Exception());
        Assert.True(removed.Changed);
        Assert.Single(removed.Entries);
    }

    [Fact]
    public void BadCacheIsDiscardedButMissingOrConflictingSourcesFail()
    {
        var stamp = new CheckpointStamp(3, 1, 1);
        var page = CheckpointIndex.Encode("a", [new(stamp, [9])]);
        var damaged = page.ToArray();
        damaged[5] ^= 1;
        foreach (var (scope, data) in new[] { ("b", page), ("a", damaged), ("a", page[..^1]) })
        {
            var fresh = CheckpointIndex.Refresh(scope, [stamp], data, _ => [7]);
            Assert.Equal(0, fresh.Reused);
            Assert.Equal(7, fresh.Entries[0].Metadata[0]);
        }
        Assert.Throws<InvalidDataException>(() => CheckpointIndex.Refresh("a", [stamp], null, _ => []));
        Assert.Throws<ArgumentException>(() => CheckpointIndex.Refresh("a", [stamp, stamp], page, _ => []));
        Assert.Throws<OperationCanceledException>(() =>
            CheckpointIndex.Refresh("a", [stamp], page, _ => [], cancel: new(true)));
    }

    [Fact]
    public void PageCanBeEmptiedAndRebuiltAfterCancellation()
    {
        var stamp = new CheckpointStamp(0, 1, 1);
        var data = CheckpointIndex.Encode("a", [new(stamp, [8])]);
        using var cts = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => CheckpointIndex.Refresh("a",
            [stamp with { Version = 2 }], data, _ => { cts.Cancel(); return [7]; }, cancel: cts.Token));
        var original = CheckpointIndex.Refresh("a", [stamp], data, _ => throw new Exception());
        Assert.Equal(8, original.Entries[0].Metadata.Single());
        var empty = CheckpointIndex.Refresh("a", [], data, _ => throw new Exception());
        Assert.True(empty.Changed);
        Assert.Empty(empty.Entries);
        Assert.Throws<ArgumentException>(() => CheckpointIndex.Refresh("a",
            [stamp with { Length = 64 * 1024 * 1024 + 1 }], null, _ => throw new Exception()));
    }

    [Fact]
    public void MissingWorkerGracePeriodSurvivesRestartAndRejectsFutureProgress()
    {
        var first = Watch();
        Assert.Equal(Now.AddSeconds(10), first.Observe(Now, Absent).EarliestStart);
        var restored = Watch(first.Save());
        Assert.False(restored.TryReserve(Now.AddSeconds(9), Absent));
        Assert.True(restored.TryReserve(Now.AddSeconds(10), Absent));
        var running = new WorkerObservation(true, true, Now.AddSeconds(11));
        Assert.Equal(WatchdogAction.Review, restored.Observe(Now.AddSeconds(10), running).Action);
        Assert.Equal(WatchdogAction.Monitor, restored.Observe(Now.AddSeconds(11), running).Action);
        Assert.False(restored.TryReserve(Now.AddMinutes(2), Absent));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LiveProcessOrLeaseAlonePreventsDuplicateStarts(bool alive, bool held)
    {
        var w = Watch();
        w.Observe(Now, Absent);
        var worker = new WorkerObservation(alive, held, Now);
        var later = Now.AddMinutes(5);
        Assert.Equal(WatchdogAction.Stalled, w.Observe(later, worker).Action);
        Assert.False(w.TryReserve(later, worker));
        Assert.False(w.TryReserve(later, Absent));
    }

    [Fact]
    public void SupervisorHonorsStopsDependenciesAndPersistentRestartLimits()
    {
        var w = Watch();
        var t = Now.AddSeconds(10);
        Assert.False(w.TryReserve(Now, Absent));
        Assert.False(w.TryReserve(t, Absent with { DependencyReady = false }));
        Assert.False(w.TryReserve(t, Absent with { NeedsReview = true }));
        Assert.False(w.TryReserve(t, Absent with { Stopped = true }));
        Assert.True(w.TryReserve(t, Absent));
        Assert.False(w.TryReserve(t, Absent));
        Assert.Equal(WatchdogAction.Starting, w.Observe(t, new(true, true, null)).Action);
        Assert.Equal(WatchdogAction.Monitor, w.Observe(t, new(true, true, t)).Action);
        Assert.False(w.TryReserve(t, Absent));
        Assert.True(w.TryReserve(t.AddSeconds(10), Absent));
        var archive = JsonSerializer.Deserialize<WatchdogArchive>(JsonSerializer.Serialize(w.Save()))!;
        var restored = Watch(archive);
        Assert.Equal(WatchdogAction.Review, restored.Observe(t.AddMinutes(5), Absent).Action);
        Assert.False(restored.TryReserve(t.AddMinutes(5), Absent));
        Assert.True(restored.TryReserve(t.AddHours(1), Absent));
        Assert.Throws<InvalidDataException>(() => Watch(archive with { Scope = "other" }));
    }
}

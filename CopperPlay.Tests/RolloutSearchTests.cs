namespace CopperPlay.Tests;

public sealed class RolloutSearchTests
{
    [Fact]
    public void ConfirmedSafetyOutranksSpeculationEvenWithEarlyStopping()
    {
        var search = new RolloutSearch<int>(0, 1);
        Rollout<int>[] menu = [
            new(1, 100, true) { Risk = StrategicRisk.Loss },
            new(2, 90, true) { Risk = StrategicRisk.Unknown },
            new(3, 80) { Risk = StrategicRisk.Unknown },
            new(4, -1)
        ];
        Assert.True(search.AdvanceWithRisk(4, (_, i) => menu[i], (_, _) => true, true));
        Assert.Equal(4, search.Current);
        Assert.True(search.Rewind());
        Assert.False(search.Advance(4, (_, i) => menu[i], (_, _) => true));
        Assert.True(search.AdvanceWithRisk(4, (_, i) => menu[i], (_, _) => true, true));
        Assert.Equal(3, search.Current);
        Assert.False(search.Terminal);
    }

    [Fact]
    public void InvalidRiskDoesNotMoveCursor()
    {
        var search = new RolloutSearch<int>(0, 1);
        Assert.Throws<InvalidDataException>(() => search.Advance(1,
            (_, _) => new(1, 10) { Risk = (StrategicRisk)99 }, (_, _) => true));
        Assert.Equal(0, search.Current);
    }

    [Fact]
    public void ReconsidersTheRunnerUpWithoutRepeatingDeadEnds()
    {
        var search = new RolloutSearch<int>(0, 3);
        List<int> tried = [];
        Rollout<int>? Simulate(int state, int i)
        {
            tried.Add(i);
            return i == 1 ? null : new(state + i + 1, i);
        }

        Assert.True(search.Advance(4, Simulate, (_, score) => score >= 2));
        Assert.Equal(3, search.Current);
        Assert.True(search.Rewind());
        Assert.True(search.Advance(4, Simulate, (_, _) => false));
        Assert.Equal(4, search.Current);
        Assert.True(search.Rewind());
        Assert.True(search.Advance(4, Simulate, (_, _) => false));
        Assert.Equal(1, search.Current);
        Assert.True(search.Rewind());
        Assert.False(search.Advance(4, Simulate, (_, _) => false));
        Assert.Equal(new[] { 0, 1, 2, 0, 3, 0 }, tried);
        Assert.Equal(6, search.Trials);
        Assert.Equal(3, search.Rewinds);
    }

    [Fact]
    public void TerminalWinsAndHistoryEvictsOldestState()
    {
        var search = new RolloutSearch<string>("a", 1);
        Assert.True(search.Advance(1, (_, _) => new("b", 1), (_, _) => false));
        Assert.True(search.Advance(3, (_, i) => new(i.ToString(), -i, i == 1), (_, _) => false));
        Assert.True(search.Terminal);
        Assert.Equal("1", search.Current);
        Assert.Throws<InvalidOperationException>(() => search.Advance(1, (_, _) => null, (_, _) => false));
        Assert.True(search.Rewind());
        Assert.False(search.Terminal);
        Assert.Equal("b", search.Current);
        Assert.False(search.Rewind());
    }

    [Fact]
    public void InterruptedEvaluationDoesNotCorruptTheMenu()
    {
        var search = new RolloutSearch<int>(0, 0);
        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => search.Advance(1,
            (_, _) => { cancel.Cancel(); return new(1, 42); }, (_, _) => true, cancel.Token));
        Assert.Equal(0, search.Current);
        Assert.Throws<InvalidDataException>(() =>
            search.Advance(1, (_, _) => new(1, double.NaN), (_, _) => false));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            search.Advance(65, (_, _) => null, (_, _) => false));
        Assert.True(search.Advance(64, (_, i) => i == 63 ? new(i, 0) : null, (_, _) => false));
        Assert.Equal(63, search.Current);
        Assert.False(search.Rewind());
    }
}

using System.Text.Json;
using CopperPlay.Survey;

namespace CopperPlay.Tests;

public class DependencyGraphTests
{
    static readonly string Scope = new('A', 64);
    static readonly HashSet<string> Controls = ["walk", "press"];
    static readonly InputSegment[] Inputs = [new(["walk"], 5, 0, 0), new(["press"], 2, 0, 0), new([], 8, 0, 0)];
    static DependencyOption At(int id, params string[] facts) => new(id, "west", "gate", "use", facts);
    static DependencyTrace Trace(bool enabled, string[] facts) =>
        new("start", ["approach", enabled ? "pressed" : "neutral", enabled ? "changed" : "same"], facts, facts, true);

    static DependencyTrial Test(DependencyGraph graph, DependencyOption option, params string[] after) =>
        graph.Probe(option, "start", "experiment", Inputs, 1, Controls, 60, (id, inputs) =>
        {
            bool enabled = inputs[1].Held.Length > 0;
            return Trace(enabled, enabled ? after : option.Facts);
        })!;

    [Fact]
    public void ReopensBlockedSiteAfterAcquisitionAndFindsItsSupplier()
    {
        var g = new DependencyGraph(Scope);
        Assert.Equal(DependencyResult.NoEffect, Test(g, At(1)).Result);
        g.Observe(new(2, "cave", "cache", "collect", []), 3, ["token"], "seen");
        var retry = Assert.Single(g.Rank([At(4), At(5, "token")]));
        Assert.True(retry.Retry);
        Assert.Equal(5, retry.Option.Source);
        var used = Test(g, retry.Option, "open");
        Assert.Equal(["token"], used.Removed);
        var path = g.Explain("open").ToArray();
        Assert.Equal(2, path.Length);
        Assert.Equal(["token"], path[0].Contrasted);
        Assert.Equal(3, path[1].Trial.Destination);
        Assert.Equal(DependencyResult.Observed, path[1].Trial.Result);
        var other = At(7, "token") with { Site = "east" };
        Assert.Equal(["open"], Assert.Single(g.Rank([other])).Predictions);
        Assert.Single(g.Producers("open"));
        Test(g, At(8, "lever"), "open", "lever");
        Assert.All(g.Producers("open"), link => Assert.Empty(link.Candidates));
    }

    [Fact]
    public void ConsumingAnItemDoesNotCreateAnUnlockAndUnstableEffectsAreInconclusive()
    {
        var g = new DependencyGraph(Scope);
        Assert.Empty(Test(g, At(1, "token")).Added);
        Assert.Empty(g.Explain("open"));
        var lead = Assert.Single(g.Rank([At(2, "token") with { Site = "east" }]));
        Assert.Empty(lead.Predictions);
        Assert.True(lead.Score < 0);
        foreach (int i in new[] {2,3,4})
        {
            var trial = g.Probe(At(i), "start", "test", Inputs, 1, Controls, 60, (_, inputs) =>
            {
                bool active = inputs[1].Held.Length > 0;
                var trace = Trace(active, active || i == 2 ? ["open"] : []);
                return trace with { Early = i == 3 ? [] : trace.Early, Reliable = i != 4 };
            });
            Assert.Equal(DependencyResult.Inconclusive, trial!.Result);
        }
        Assert.Empty(g.Producers("open"));
    }

    [Fact]
    public void EnforcesBudgetAndRejectsCrossCheckpointAndDivergentReplays()
    {
        var g = new DependencyGraph(Scope);
        int calls = 0;
        DependencyTrace Replay(int id, InputSegment[] inputs)
        {
            calls++;
            Assert.Equal(15, inputs.Sum(x => x.Fields));
            return Trace(inputs[1].Held.Length > 0, []) with { Origin = calls == 3 ? "wrong" : "start" };
        }
        Assert.Null(g.Probe(At(1), "start", "t", Inputs, 1, Controls, 59, Replay));
        Assert.Equal(0, calls);
        Assert.Throws<InvalidDataException>(() => g.Probe(At(1), "start", "t", Inputs, 1, Controls, 60, Replay));
        Assert.Throws<InvalidDataException>(() => g.Probe(At(1), "start", "t", Inputs, 1, Controls, 60,
            (_, plan) => Trace(true, []) with { Pictures = [plan[1].Held.Length.ToString(), "1", "2"] }));
        Assert.Empty(g.Trials);
    }

    [Fact]
    public void RoundTripsCyclesAndProtectsEvidence()
    {
        var g = new DependencyGraph(Scope);
        Test(g, At(1, "a"), "b");
        Test(g, At(2, "b"), "a");
        var saved = JsonSerializer.Deserialize<DependencyArchive>(JsonSerializer.Serialize(g.Save()))!;
        var restored = DependencyGraph.Restore(Scope, saved);
        saved.Trials[0].Added[0] = "altered";
        Assert.Equal(2, restored.Explain("b").Count());
        Assert.Single(restored.Explain("b", 1));
        Assert.Throws<InvalidDataException>(() => DependencyGraph.Restore(new string('C',64), saved));
        Assert.Throws<ArgumentException>(() => Test(restored, At(1, "a"), "b"));
    }
}

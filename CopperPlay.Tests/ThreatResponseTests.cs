using System.Text.Json;
using CopperPlay.Survey;

namespace CopperPlay.Tests;

public class ThreatResponseTests
{
    static readonly string Scope = new('D', 64);
    static readonly HashSet<string> Controls = ["walk", "jump", "aim", "fire"];
    static DefensePlan Plan(int id = 1, bool attack = false, int duration = 4) =>
        new(new(id, $"site-{id}", "turret", attack ? "shoot" : "hop", ["tool"]),
            attack ? DefenseKind.Counter : DefenseKind.Evade,
            [new(["walk"], 2, 0, 0), new(attack ? ["aim", "fire"] : ["jump"], duration, 0, 0),
             new([], 5, 0, 0), new([], 9, 0, 0)], 1, 1, 2, attack ? 1 : 0);

    static ThreatFrame[] Replay(int id, InputSegment[] inputs)
    {
        bool acted = inputs[1].Held.Length > 0;
        bool disabled = inputs[1].Held.Contains("fire");
        ThreatFrame start = new("origin", ThreatStatus.Present, 8, true, false, "tool");
        var after = start with { Picture = acted ? "active" : "idle", Ready = true,
            Threat = disabled ? ThreatStatus.Disabled : ThreatStatus.Present, Vitality = acted ? 8 : 6 };
        return [start, start with { Picture = "approach" }, after, after, after];
    }

    [Theory]
    [InlineData(true, DefenseOutcome.Neutralized)]
    [InlineData(false, DefenseOutcome.Avoided)]
    public void ContrastsOnlyTheInterventionAndPreservesTheWindow(bool attack, DefenseOutcome expected)
    {
        var search = new ThreatResponseSearch(Scope, Controls);
        var p = Plan(attack: attack);
        int calls = 0;
        var trial = search.Probe(p, "origin", 80, (id, inputs) =>
        {
            Assert.Equal(1, id);
            Assert.Equal("walk", inputs[0].Held.Single());
            Assert.Equal(4, inputs[1].Fields);
            Assert.Equal(20, inputs.Sum(i => i.Fields));
            Assert.Equal(calls++ % 2 == 0, inputs[1].Held.Length > 0);
            return Replay(id, inputs);
        }, 1)!;
        Assert.Equal(4, calls);
        Assert.Equal(expected, trial.Outcome);
        Assert.True(trial.Protected);
        Assert.Equal(2, trial.ControlLoss);
        Assert.Equal(80, search.Fields);
        Assert.Null(search.Probe(p, "origin", 80, Replay, 1));
        trial.Plan.Inputs[0].Held[0] = "changed";
        Assert.Equal("walk", search.Trials.Single().Plan.Inputs[0].Held.Single());
    }

    [Theory]
    [InlineData("lost", DefenseOutcome.Inconclusive)]
    [InlineData("resource", DefenseOutcome.ResourceLoss)]
    [InlineData("hit", DefenseOutcome.Damaged)]
    [InlineData("missing", DefenseOutcome.Inconclusive)]
    [InlineData("safe-control", DefenseOutcome.NoBenefit)]
    [InlineData("alignment", DefenseOutcome.Displaced)]
    [InlineData("vanished", DefenseOutcome.Avoided)]
    public void DoesNotInferNeutralizationFromAmbiguousOrCostlyResults(string reason, DefenseOutcome expected)
    {
        var search = new ThreatResponseSearch(Scope, Controls);
        var t = search.Probe(Plan(attack: true), "origin", 80, (id, inputs) =>
        {
            var f = Replay(id, inputs);
            if (reason == "lost") f[^2] = f[^2] with { Threat = ThreatStatus.Unknown };
            if (reason == "resource") f[^1] = f[^1] with { Resources = "empty" };
            if (reason == "hit") f[2] = f[2] with { Vitality = 5 };
            if (reason == "missing") f[2] = f[2] with { Vitality = null };
            if (reason == "alignment") f[^2] = f[^2] with { Ready = false };
            if (reason == "vanished") f[^1] = f[^1] with { Threat = ThreatStatus.Clear };
            if (reason == "safe-control")
                for (int i = 2; i < f.Length; i++) f[i] = f[i] with { Threat = ThreatStatus.Present, Vitality = 8 };
            return f;
        }, 1)!;
        Assert.Equal(expected, t.Outcome);
    }

    [Fact]
    public void RestoresTimingPreferencesButDoesNotTransferSafety()
    {
        var search = new ThreatResponseSearch(Scope, Controls);
        search.Probe(Plan(), "origin", 80, Replay);
        var data = JsonSerializer.Deserialize<DefenseArchive>(JsonSerializer.Serialize(search.Save()))!;
        var resumed = ThreatResponseSearch.Restore(Scope, Controls, data);
        var next = resumed.Next([Plan(), Plan(2, duration: 3), Plan(2)], 80)!;
        Assert.Equal(2, next.Option.Source);
        Assert.Equal(4, next.Inputs[1].Fields);
        Assert.Single(resumed.Trials);
        Assert.Throws<InvalidDataException>(() => ThreatResponseSearch.Restore(new string('F',64), Controls, data));
    }

    [Fact]
    public void LimitsWorkAndRejectsBadReplays()
    {
        var search = new ThreatResponseSearch(Scope, Controls);
        Assert.Null(search.Probe(Plan(), "origin", 79, Replay));
        Assert.Null(search.Probe(Plan(attack: true), "origin", 80, Replay));
        Assert.Equal(DefenseKind.Evade, search.Next([Plan(attack: true), Plan()], 80, 1)!.Kind);
        Assert.Throws<ArgumentException>(() => search.Probe(Plan() with { Count = 2 }, "origin", 80, Replay));
        Assert.Throws<InvalidDataException>(() => search.Probe(Plan(), "wrong", 80, Replay));
        Assert.Throws<InvalidDataException>(() => search.Probe(Plan(), "origin", 80, (id, inputs) =>
        {
            var f = Replay(id, inputs);
            if (inputs[1].Held.Length == 0) f[1] = f[1] with { Picture = "drift" };
            return f;
        }));
        int calls = 0;
        Assert.Throws<InvalidDataException>(() => search.Probe(Plan(), "origin", 80, (id, inputs) =>
        {
            var f = Replay(id, inputs);
            if (++calls == 4) f[^1] = f[^1] with { Picture = "drift" };
            return f;
        }));
        Assert.Throws<OperationCanceledException>(() => search.Probe(Plan(), "origin", 80, Replay, cancel: new(true)));
        Assert.Empty(search.Trials);
    }
}

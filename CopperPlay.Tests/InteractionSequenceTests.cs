using System.Text.Json;
using CopperPlay.Survey;

namespace CopperPlay.Tests;

public class InteractionSequenceTests
{
    static readonly string Scope = new('D', 64);
    static readonly HashSet<string> Controls = ["walk", "use", "enter"];
    static InputSegment Move(string input, int fields = 4) => new(input == "" ? [] : [input], fields, 0, 0);
    static IEnumerable<InteractionSequence> Menu(string site = "east", params string[] facts) =>
        InteractionSequenceSearch.Expand(new(7, site, "arch", "open", facts),
            [[Move("walk")], []], [Move("use"), Move("use", 8)], [[Move("enter"), Move("")]], Move("walk"));

    static PassageFrame[] Run(int id, InputSegment[] inputs)
    {
        Assert.Equal(7, id);
        bool used = false;
        var frames = new List<PassageFrame> { new("origin", "near", new(0, 0), true, true, new(true, false)) };
        for (int i = 0; i < inputs.Length; i++)
        {
            used |= inputs[i].Held.Contains("use");
            bool crossed = used && i >= inputs.Length - 3;
            bool moved = i == inputs.Length - 1 && inputs[i].Held.Contains("walk");
            frames.Add(new($"{i}/{used}/{crossed}/{moved}", crossed ? "far" : "near",
                new(moved ? 12 : 5, 0), true, true, new(true, used)));
        }
        return [..frames];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RepeatsActivationAndContrastsMovementBeforeTeachingAnotherSite(bool needsUse)
    {
        var search = new InteractionSequenceSearch(Scope, Controls);
        var attempt = Menu().ElementAt(1);
        int calls = 0;
        var trial = search.Probe(attempt, "origin", 144, (id, inputs) =>
        {
            calls++;
            if (!needsUse) inputs = [inputs[0], Move("use", 8), ..inputs[2..]];
            return Run(id, inputs);
        })!;
        Assert.Equal(6, calls);
        Assert.Equal(144, search.Fields);
        Assert.Equal(MechanismState.Verified, trial.Result.Response.State);
        Assert.Equal(needsUse ? PassageAccess.AfterActivation : PassageAccess.WithoutActivation, trial.Result.Access);
        var route = trial.Sequence.Route(trial.Result.Access);
        Assert.Equal(4, route.Length);
        Assert.Equal(needsUse, route[1].Held.Contains("use"));
        Assert.Equal(8, route[1].Fields);
        Assert.Equal("far", trial.Result.Destination);
        Assert.Null(search.Next(Menu(), 500));
        trial.Sequence.Inputs[1].Held[0] = "changed";
        var data = JsonSerializer.Deserialize<SequenceArchive>(JsonSerializer.Serialize(search.Save()))!;
        var resumed = InteractionSequenceSearch.Restore(Scope, Controls, data);
        Assert.Equal(8, resumed.Next(Menu("west"), 500)!.Inputs[1].Fields);
        Assert.Throws<InvalidDataException>(() => InteractionSequenceSearch.Restore(new string('F',64), Controls, data));
    }

    [Theory]
    [InlineData("unaligned")]
    [InlineData("ambiguous")]
    [InlineData("unsafe")]
    [InlineData("drift")]
    [InlineData("cut")]
    [InlineData("lost")]
    public void NoCreditForBadApproachSceneCutsOrUncontrolledMotion(string reason)
    {
        var search = new InteractionSequenceSearch(Scope, Controls);
        var trial = search.Probe(Menu().First(), "origin", 200, (id, inputs) =>
        {
            var f = Run(id, inputs);
            if (reason == "unaligned") f[1] = f[1] with { Aligned = false };
            if (reason == "ambiguous") f[^2] = f[^2] with { Zone = null };
            if (reason == "unsafe") f[^3] = f[^3] with { Safe = false };
            if (reason == "drift") f[^1] = f[^1] with { Actor = new(12, 0) };
            if (reason == "cut") f[^3] = f[^3] with { Zone = "near" };
            if (reason == "lost") f[^2] = f[^2] with { Actor = null };
            return f;
        })!;
        Assert.Equal(PassageAccess.Unknown, trial.Result.Access);
        Assert.Null(trial.Result.Destination);
        Assert.Null(trial.Result.ArrivalPicture);
        Assert.NotNull(search.Next(Menu(), 500));
    }

    [Fact]
    public void LosingSightOfPlayerDoesNotTeachAMiss()
    {
        var s = new InteractionSequenceSearch(Scope, Controls);
        var trial = s.Probe(Menu().First(), "origin", 120, (id, inputs) =>
        {
            var f = Run(id, [inputs[0], Move(""), ..inputs[2..]]);
            f[^2] = f[^2] with { Actor = null };
            return f;
        })!;
        Assert.Equal(MechanismState.Unknown, trial.Result.Response.State);
        var retry = Menu().First();
        Assert.NotNull(s.Next([retry with { Option = retry.Option with { Source = 11 } }], 120));
    }

    [Fact]
    public void TracksDelayedTemporaryAndRejectedSignalsSeparatelyFromInventory()
    {
        var tracker = new MechanismStateTracker();
        var off = new MechanismReading(true, false, Inventory: "item", Sound: "quiet");
        tracker.Observe(off, off);
        tracker.Observe(off, off);
        Assert.Equal(MechanismState.Unresponsive, tracker.Response.State);
        tracker.Observe(off with { Inventory = "empty", Sound = "click" }, off);
        Assert.Equal(MechanismState.Responsive, tracker.Response.State);
        Assert.Equal(2, tracker.Response.FirstResponse);
        Assert.Equal(MechanismCue.Inventory | MechanismCue.Sound, tracker.Response.Cues);
        tracker.Observe(off with { Enabled = true }, off);
        tracker.Observe(off with { Enabled = true }, off);
        Assert.Equal(MechanismState.Activated, tracker.Response.State);
        tracker.Observe(off, off);
        Assert.Equal(MechanismState.TemporarilyActivated, tracker.Response.State);
        var refusal = new MechanismStateTracker();
        refusal.Observe(off with { Rejected = true }, off);
        Assert.Equal(MechanismState.Rejected, refusal.Response.State);
    }

    [Fact]
    public void MissesAreSpecificToTheTestedTimingAndContext()
    {
        var s = new InteractionSequenceSearch(Scope, Controls);
        var first = Menu().First();
        var trial = s.Probe(first, "origin", 120, (id, inputs) =>
            Run(id, [inputs[0], Move(""), ..inputs[2..]]))!;
        Assert.Equal(80, s.Fields);
        Assert.Equal(PassageAccess.Stayed, trial.Result.Access);
        Assert.Null(s.Next([first], 120));
        Assert.NotNull(s.Next(Menu("east", "token"), 120));
        Assert.NotNull(s.Next(Menu(), 120));
        Assert.Null(s.Next(Menu(), 120, 1));
    }

    [Fact]
    public void ValidatesBudgetReplayAndSharedPrefixBeforeRecording()
    {
        var s = new InteractionSequenceSearch(Scope, Controls);
        var first = Menu().First();
        Assert.Null(s.Probe(first, "origin", 119, (_, _) => throw new Exception()));
        Assert.Throws<InvalidDataException>(() => s.Probe(first, "wrong", 120, Run));
        Assert.Throws<InvalidDataException>(() => s.Probe(first, "origin", 120, (id, inputs) =>
        {
            var f = Run(id, inputs);
            if (inputs[1].Held.Length == 0) f[1] = f[1] with { Picture = "fork" };
            return f;
        }));
        Assert.Throws<InvalidDataException>(() => s.Probe(first, "origin", 120, (id, inputs) =>
        {
            inputs[0] = Move("enter");
            return Run(id, inputs);
        }));
        Assert.Throws<OperationCanceledException>(() => s.Probe(first, "origin", 120, Run, cancel: new(true)));
        Assert.Empty(s.Trials);
    }
}

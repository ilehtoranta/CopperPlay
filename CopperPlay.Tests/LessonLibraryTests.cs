using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace CopperPlay.Tests;

public class LessonLibraryTests
{
    static string Key(int id) => id.ToString("X64");
    static readonly LessonContext Context = new(Key(1), Key(2), "Reach the exit");
    static readonly EpisodeLimits Limits = new(64, 64, 64, 8);
    static EpisodeSearch<int> Start(string conditions = "ready") => EpisodeSearch<int>.Start(new([], [], conditions));
    static Experiment<int> Move(int input) => new(input.ToString(), "exit", "short", [input]);
    static ColdSearch<int> Plan(EpisodeSearch<int> tree, LessonLibrary library, LessonContext? context = null) =>
        new(tree, new("opening"), library, context ?? Context, Key);

    static int Add(EpisodeSearch<int> tree, ColdSearch<int> plan, int parent, Experiment<int> move,
        ColdEvidence outcome, string picture = "end", int elapsed = 1)
    {
        int id = tree.Observe(new(parent, move, "try"),
            new(new([], [], "room"), [], [], [picture], elapsed, elapsed, 1));
        plan.Record(id, outcome);
        return id;
    }

    static bool Teach(LessonLibrary library, int action, bool success, string source)
    {
        var tree = Start();
        var plan = Plan(tree, library);
        int id = Add(tree, plan, 0, Move(action), success ? new("exit", Goal: true) : new("trap", Failure: "lost"));
        return plan.VerifyAndLearn(id, new(source, "Read final indicator"), _ => [new(action, "end")], () => true);
    }

    [Fact]
    public void ReopenedSuccessGuidesEachLegalDecisionAndStillNeedsFreshVerification()
    {
        var library = new LessonLibrary(Context.Scope);
        var tree = Start();
        var plan = Plan(tree, library);
        int fork = Add(tree, plan, 0, Move(1), new("fork"), "same");
        int win = Add(tree, plan, fork, Move(2), new("exit", Goal: true));
        var proof = new LessonProof("run/2", "Exit visible", "Stop if the gate is shut", "Try a faster opening");
        Assert.True(plan.VerifyAndLearn(win, proof, inputs =>
        {
            Assert.Equal(new[] { 1, 2 }, inputs);
            return [new(1, "same"), new(2, "end")];
        }, () => true));
        var saved = library.Encode();
        var restored = LessonLibrary.Open(saved, Context.Scope);
        var lesson = Assert.Single(restored.Find(Context));
        Assert.Equal(proof, lesson.Proof);
        Assert.True(lesson.Succeeded);
        Assert.Equal(2, lesson.Steps.Count);
        Assert.Equal(saved, restored.Encode());

        Experiment<int>[] Menu(int i) => [Move(9), Move(i + 1)];
        Assert.Equal("9", new ColdSearch<int>(Start(), new("opening")).Next(Limits, Menu)!.Action.Control);
        tree = Start();
        plan = Plan(tree, restored);
        Assert.Null(plan.Next(Limits with { Fields = 0 }, _ => throw new Exception()));
        var first = plan.Next(Limits, Menu)!;
        Assert.Equal("1", first.Action.Control);
        Assert.Equal("recall verified route", first.Reason);
        fork = Add(tree, plan, 0, first.Action, new("fork"), "same");
        var second = plan.Next(Limits, Menu)!;
        Assert.Equal(fork, second.Parent);
        Assert.Equal("2", second.Action.Control);
        Assert.False(plan.Evidence[plan.Best].Goal);
        win = Add(tree, plan, fork, second.Action, new("exit", Goal: true));
        Assert.False(plan.Verify(win, _ => ["same", "end"], () => false).Completed);
        Assert.Equal("9", Plan(Start(), restored).Next(Limits, _ => [Move(9)])!.Action.Control);
    }

    [Fact]
    public void ConfirmedFailureDemotesOnlyItsLastMoveAndAllowsAnExhaustedRetry()
    {
        var library = new LessonLibrary(Context.Scope);
        var tree = Start();
        var plan = Plan(tree, library);
        int fork = Add(tree, plan, 0, Move(1), new("fork"), "same");
        int lost = Add(tree, plan, fork, Move(2), new("trap", Failure: "death"));
        Assert.True(plan.VerifyAndLearn(lost, new("run/trap", "Death confirmed"), _ => [new(1, "same"), new(2, "end")], () => true));
        library = LessonLibrary.Open(library.Encode(), Context.Scope);
        Assert.Equal("death", Assert.Single(library.Find(Context)).Failure);
        tree = Start();
        plan = Plan(tree, library);
        Experiment<int>[] Menu(int i) => i == 0 ? [Move(1), Move(4)] : [Move(2), Move(3)];
        Assert.Equal("1", plan.Next(Limits, Menu)!.Action.Control);
        fork = Add(tree, plan, 0, Move(1), new("fork", 20), "same");
        var alternative = plan.Next(Limits, Menu)!;
        Assert.Equal("3", alternative.Action.Control);
        Add(tree, plan, fork, alternative.Action, new("blocked", Failure: "blocked"));
        var other = plan.Next(Limits, Menu)!;
        Assert.Equal("4", other.Action.Control);
        Add(tree, plan, 0, other.Action, new("closed", Failure: "closed"));
        var retry = plan.Next(Limits, Menu)!;
        Assert.Equal("2", retry.Action.Control);
        Assert.Equal("retry confirmed failure", retry.Reason);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EvidenceRequiresExactReplayAndAnIndependentVerdict(bool success)
    {
        var library = new LessonLibrary(Context.Scope);
        var tree = Start();
        var plan = Plan(tree, library);
        int id = Add(tree, plan, 0, Move(1), success ? new("exit", Goal: true) : new("trap", Failure: "lost"));
        var proof = new LessonProof("run/1", "Check outcome");
        foreach (ColdStep<int>[] replay in new ColdStep<int>[][] { [], [new(1, "wrong")], [new(2, "end")], [new(1, "end"), new(2, "extra")] })
            Assert.False(plan.VerifyAndLearn(id, proof, _ => replay, () => throw new Exception()));
        Assert.False(plan.VerifyAndLearn(id, proof, _ => [new(1, "end")], () => false));
        Assert.Empty(library.Find(Context));
        int checks = 0;
        Assert.True(plan.VerifyAndLearn(id, proof, _ => [new(1, "end")], () => ++checks == 1));
        Assert.Equal(1, checks);
        Assert.False(Teach(LessonLibrary.Open(library.Encode(), Context.Scope), 1, success, "run/1"));
    }

    [Fact]
    public void AppliedDurationsAndReleasesMustMatchEvenWhenEveryPictureMatches()
    {
        var library = new LessonLibrary(Context.Scope);
        var tree = EpisodeSearch<InputSegment>.Start(new([], [], "ready"));
        var plan = new ColdSearch<InputSegment>(tree, new("strip"), library, Context, SequenceSpec.Key);
        InputSegment[] route = [new(["right"], 12, 0, 0), new([], 3, 0, 0), new(["left"], 5, 0, 0)];
        string[] pictures = ["12", "12", "7"];
        int id = tree.Observe(new(0, new("cross", "marker", "20", route), "try"),
            new(new(["marker"], [], "done"), [], [], pictures, 20, 20, 1));
        plan.Record(id, new("finish", Goal: true));
        var proof = new LessonProof("strip/1", "Column 7 at tick 20");
        IEnumerable<ColdStep<InputSegment>> Replay(InputSegment[] applied) =>
            applied.Zip(pictures, (input, picture) => new ColdStep<InputSegment>(input, picture));
        Assert.False(plan.VerifyAndLearn(id, proof,
            _ => Replay([route[0] with { Fields = 13 }, route[1] with { Fields = 2 }, route[2]]),
            () => throw new Exception()));
        Assert.False(plan.VerifyAndLearn(id, proof, _ => Replay([route[0], new(["fire"], 3, 0, 0), route[2]]),
            () => throw new Exception()));
        Assert.True(plan.VerifyAndLearn(id, proof, Replay, () => true));
        Assert.Single(Assert.Single(library.Find(Context)).Steps);
    }

    [Fact]
    public void SuspicionsAndProgressAloneNeverTeach()
    {
        var library = new LessonLibrary(Context.Scope);
        var tree = Start();
        var plan = Plan(tree, library);
        foreach (var e in new[] { new ColdEvidence("possible", SuspectedStall: true),
            new ColdEvidence("gain", 100), new ColdEvidence("ambiguous", Failure: "loss", SuspectedStall: true) })
        {
            int id = Add(tree, plan, 0, Move(tree.Positions.Count), e);
            Assert.False(plan.VerifyAndLearn(id, new("run", "claim"), _ => throw new Exception(), () => true));
        }
        Assert.Empty(library.Find(Context));
    }

    [Fact]
    public void SamePictureDoesNotTransferAcrossHistoryOrTiming()
    {
        var library = new LessonLibrary(Context.Scope);
        var tree = Start();
        var plan = Plan(tree, library);
        int fork = Add(tree, plan, 0, Move(1), new("fork"), "same");
        int win = Add(tree, plan, fork, Move(2), new("exit", Goal: true));
        Assert.True(plan.VerifyAndLearn(win, new("s", "Exit"), _ => [new(1, "same"), new(2, "end")], () => true));
        foreach (var (action, picture, elapsed) in new[] {
            (Move(1) with { Inputs = [8] }, "same", 1), (Move(1), "different", 1),
            (Move(1), "same", 2), (Move(1) with { Timing = "late" }, "same", 1) })
        {
            tree = Start();
            plan = Plan(tree, library);
            Add(tree, plan, 0, action, new("fork", 10), picture, elapsed);
            Assert.Equal("3", plan.Next(Limits, i => i == 0 ? [] : [Move(3), Move(2)])!.Action.Control);
        }
    }

    [Fact]
    public void ContextAndInputIdentityAreRequiredAndConflictingResultsAbstain()
    {
        var library = new LessonLibrary(Context.Scope);
        Assert.True(Teach(library, 1, true, "one"));
        foreach (var other in new[] { Context with { Origin = Key(9) }, Context with { Objective = "Stay" } })
            Assert.Equal("2", Plan(Start(), library, other).Next(Limits, _ => [Move(2), Move(1)])!.Action.Control);
        Assert.Equal("2", Plan(Start("other"), library).Next(Limits, _ => [Move(2), Move(1)])!.Action.Control);
        Assert.Equal("2", Plan(Start(), library).Next(Limits, _ => [Move(2), Move(1) with { Inputs = [7] }])!.Action.Control);
        Assert.True(Teach(library, 1, true, "independent"));
        Assert.True(Teach(library, 1, false, "contradiction"));
        Assert.Equal("2", Plan(Start(), library).Next(Limits, _ => [Move(2), Move(1)])!.Action.Control);
        Assert.Equal("1", Plan(Start(), library).Next(Limits, _ => [Move(1), Move(2)])!.Action.Control);
    }

    [Fact]
    public void RejectsWrongScopeDamageAndMalformedEvenWithAnUpdatedChecksum()
    {
        var library = new LessonLibrary(Context.Scope);
        Assert.True(Teach(library, 1, true, "one"));
        var bytes = library.Encode();
        Assert.Throws<InvalidDataException>(() => LessonLibrary.Open(bytes, Key(9)));
        Assert.Throws<InvalidDataException>(() => Plan(Start(), library, Context with { Scope = Key(9) }));
        Assert.Throws<InvalidDataException>(() => LessonLibrary.Open([], Context.Scope));
        foreach (var change in new Action<JsonNode>[] {
            j => j["Version"] = 2,
            j => j["Lessons"]![0]!.AsObject().Remove("Failure"),
            j => j["Lessons"]![0]!["Steps"]![0]!["Inputs"] = "",
            j => j["Lessons"]![0]!["Steps"] = null,
            j => j["Lessons"]!.AsArray().Add(j["Lessons"]![0]!.DeepClone()) })
        {
            var json = JsonNode.Parse(bytes.AsSpan(32))!;
            change(json);
            var body = Encoding.UTF8.GetBytes(json.ToJsonString());
            Assert.Throws<InvalidDataException>(() => LessonLibrary.Open([.. SHA256.HashData(body), .. body], Context.Scope));
        }
        bytes[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => LessonLibrary.Open(bytes, Context.Scope));
    }

    [Fact]
    public void DirectTraceRequiresAnIndependentVerdictAndExactAppliedHistory()
    {
        var library = new LessonLibrary(Context.Scope);
        var controls = new HashSet<string> { "fire", "up" };
        var step = new DemonstrationStep(new(["fire", "up"], 3, 0, 0), Key(4));
        var edge = new ProgressEdge(Context.Origin, Key(3), Context.Objective, "Death", ProgressResult.Failed, [step]);
        var proof = new LessonProof("one", "Loss visible on replay");
        Assert.False(library.VerifyTrace(Context, proof, edge, controls, [step], () => false));
        foreach (var other in new[] { step with { Outcome = Key(5) },
            step with { Input = step.Input with { X = 1 } }, step with { Input = step.Input with { Fields = 2 } } })
            Assert.False(library.VerifyTrace(Context, proof, edge, controls, [other], () => throw new Exception()));
        Assert.False(library.VerifyTrace(Context, proof, edge with { Result = ProgressResult.Uncertain },
            controls, [step], () => true));
        Assert.True(library.VerifyTrace(Context, proof, edge, controls,
            [step with { Input = step.Input with { Held = ["up", "fire"] } }], () => true));
        var saved = Assert.Single(LessonLibrary.Open(library.Encode(), Context.Scope).Find(Context));
        Assert.Equal("Death", saved.Failure);
        Assert.Equal(LessonStep.FromTrace(step), Assert.Single(saved.Steps));
    }

    [Fact]
    public void FailureChurnCannotEvictSuccessfulDiscoveries()
    {
        var library = new LessonLibrary(Context.Scope);
        Assert.True(Teach(library, 1, true, "win"));
        for (int i = 0; i <= LessonLibrary.MaxPerOutcome; i++)
            Assert.True(Teach(library, i + 2, false, $"failure/{i}"));
        var lessons = LessonLibrary.Open(library.Encode(), Context.Scope).Find(Context);
        Assert.Equal(LessonLibrary.MaxPerOutcome + 1, lessons.Length);
        Assert.Single(lessons, l => l.Succeeded);
        Assert.DoesNotContain(lessons, l => l.Proof.Source == "failure/0");
    }
}

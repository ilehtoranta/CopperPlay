namespace CopperPlay.Tests;

public sealed class SafeProgressTests
{
    static string Key(int id) => id.ToString("X64");
    static readonly PracticePoint Origin = new(Key(1), 0, 100, null);
    static readonly string[][] Legal = [["a"], ["b"]];
    static PlanningBoundary At(PracticePoint p) => new(Key(0), 2, p.Field, p.Anchor);
    static PracticeJournal Journal(int margin = 10) =>
        new(Key(0), Key(9), Origin, 10, margin, new HashSet<string> { "a", "b" });

    static HorizonPlan? Choose(int?[] moves, int?[] waits, int budget = 100, int margin = 10,
        StrategicRisk risk = StrategicRisk.Safe, ProgressFollowup followup = ProgressFollowup.Neutral,
        bool stable = true, PracticePoint[]? path = null)
    {
        path ??= [Origin];
        var start = At(path[^1]);
        return Journal(margin).PlanProgress(start, path, [], Legal,
            Enumerable.Repeat(10, moves.Length).ToArray(), 2, budget, 5, 0, (source, seq) =>
            {
                int depth = (source.Fields - start.Fields) / 10;
                bool moving = depth == 0 ? seq.Any(p => p.Held.Length > 0) : source.State == Key(41);
                if (depth > 0)
                    Assert.Equal(followup == ProgressFollowup.Neutral, seq.All(p => p.Held.Length == 0));
                var end = source with { Fields = source.Fields + 10, State = Key(moving ? 41 : 42) };
                int? observed = (moving ? moves : waits)[depth];
                return new(source, end, moving && depth > 0 ? risk : StrategicRisk.Safe,
                    moving ? 99999 : -100, stable) { Progress = observed };
            }, followup).Plan;
    }

    [Fact]
    public void HighRewardAndAnEarlySpikeCannotBeatRetainedProgress()
    {
        var p = Choose([180, 95], [112, 111])!;
        Assert.All(p.First, x => Assert.Empty(x.Held));
        Assert.Equal(At(Origin) with { Fields = 10, State = Key(42) }, p.Expected);
        Assert.Equal(4, p.Trials);
        Assert.Equal(40, p.SimulatedFields);
        Assert.Equal(11L, p.Progress!.Gain);
        Assert.True(p.Progress.Advanced);
        Assert.Equal(10, p.Progress.ConfirmationFields);
        Assert.Equal("stable", p.Stop);
    }

    [Fact]
    public void NeverPaysForOneLateSpikeOrIgnoresAnIntermediateDip()
    {
        var p = Choose([140, 80, 140], [110, 110, 110], margin: 15)!;
        Assert.Equal(110, p.Progress!.Retained);
        Assert.Equal(20, p.Progress.ConfirmationFields);
        Assert.Equal(3, p.Depth);
        var spike = Choose([100, 160], [106, 106])!;
        Assert.Equal(106, spike.Progress!.Retained);
    }

    [Fact]
    public void SetupCanWinAfterTwoConfirmedLaterReadings()
    {
        var p = Choose([84, 121, 119], [100, 100, 100], followup: ProgressFollowup.Generated)!;
        Assert.Equal(3, p.Depth);
        Assert.Equal(119, p.Progress!.Retained);
        Assert.Equal(Key(41), p.Expected.State);
        Assert.Equal(10, p.Expected.Fields);
    }

    [Theory]
    [InlineData(StrategicRisk.Loss)]
    [InlineData(StrategicRisk.Unknown)]
    public void ADelayedHazardRejectsEvenTheStrongestProgress(StrategicRisk risk)
    {
        var p = Choose([180, 200], [90, 90], risk: risk)!;
        Assert.Equal(Key(42), p.Expected.State);
        Assert.False(p.Progress!.Advanced);
        Assert.Equal(-10L, p.Progress.Gain);
        Assert.Null(Choose([180, 200], [null, null], risk: risk));
    }

    [Fact]
    public void NoFabricatedZeroForMissingProgress()
    {
        Assert.Null(Choose([100, null], [null, 100]));
        Assert.Equal(-20, Choose([100, null], [-20, -20])!.Progress!.Retained);
    }

    [Fact]
    public void InsufficientCoverageAbstainsEvenWithStableLead()
    {
        Assert.Null(Choose([150], [100]));
        Assert.Null(Choose([150, 150], [100, 100], budget: 39));
        Assert.Null(Choose([150, 150], [100, 100], margin: 11));
        var p = Choose([100, 100, 100], [100, 100, 100], budget: 59)!;
        Assert.Equal("budget", p.Stop);
        Assert.Equal(40, p.SimulatedFields);
        Assert.False(p.Progress!.Advanced);
    }

    [Fact]
    public void ProlongedStallExploresNewTimingAndUsesExtraLookahead()
    {
        PracticePoint[] path = [Origin, new(Key(2), 10, 102, null), new(Key(3), 20, 101, null)];
        var p = Choose([160, 160, 110], [105, 105, 105], path: path)!;
        Assert.True(p.Progress!.StalledOnEntry);
        Assert.Empty(p.First[0].Held);
        Assert.NotEmpty(p.First[1].Held);
        Assert.Equal(3, p.Depth);
        Assert.Equal(110, p.Progress.Retained);
        var changed = Choose([160, 160, 110], [105, 105, 105],
            path: [Origin, path[1], path[2] with { Region = 1 }])!;
        Assert.False(changed.Progress!.StalledOnEntry);
        Assert.Equal(2, changed.Depth);
    }

    [Fact]
    public void AdvanceComparisonDoesNotOverflow()
    {
        var p = Choose([int.MaxValue, int.MaxValue], [int.MinValue, int.MinValue])!;
        Assert.True(p.Progress!.Advanced);
        Assert.Equal("stable", p.Stop);
    }

    [Fact]
    public void RejectsConfigurationErrorsAndMismatchedProbes()
    {
        var book = Journal();
        PracticedDecision Run(int gain, int drift, ProgressFollowup mode = ProgressFollowup.Neutral) =>
            book.PlanProgress(At(Origin), [Origin], [], Legal, [10, 10], 2, 40, gain, 0,
            (b, a) => new(b, b with { Fields = b.Fields + 10 + drift }, StrategicRisk.Safe, 0, true)
                { Progress = 101 }, mode);
        Assert.Throws<ArgumentException>(() => Run(0, 0));
        Assert.Throws<ArgumentException>(() => Run(1, 0, (ProgressFollowup)9));
        Assert.Throws<InvalidDataException>(() => Run(1, 1));
    }

    static HorizonPlan? Guard(int budget, StrategicRisk preferredRisk, List<int> durations,
        ProgressFollowup followup = ProgressFollowup.Neutral, int release = 150,
        bool rejectBoth = false)
    {
        return Journal().PlanProgress(At(Origin), [Origin], [], Legal, [10, 10, 10], 2,
            budget, 5, 0, (source, seq) =>
            {
                int duration = seq.Sum(s => s.Fields);
                durations.Add(duration);
                bool leading = source.Fields == 0 ? seq.Any(p => p.Held.Length > 0) : source.State == Key(41);
                var end = source with { Fields = source.Fields + duration, State = Key(leading ? 41 : 42) };
                if (duration != 10)
                {
                    Assert.All(seq, s => Assert.Empty(s.Held));
                    Assert.InRange(duration, 1, 120);
                    var risk = source.Fields >= 130 && (leading || rejectBoth) ? preferredRisk : StrategicRisk.Safe;
                    // Veto probes never contribute to objective ranking.
                    return new(source, end, risk, 777, false);
                }
                return new(source, end, StrategicRisk.Safe, 0, true) { Progress = leading ? 151 : 110 };
            }, followup, release).Plan;
    }

    [Theory]
    [InlineData(StrategicRisk.Loss)]
    [InlineData(StrategicRisk.Unknown)]
    public void DelayedVetoRequiresAnIndependentlyCheckedRunnerUp(StrategicRisk risk)
    {
        var durations = new List<int>();
        var plan = Guard(320, risk, durations)!;
        Assert.Equal(new[] { 10, 10, 10, 10, 120, 20, 120, 20 }, durations);
        Assert.Equal(320, plan.SimulatedFields);
        Assert.Equal(8, plan.Trials);
        Assert.Equal(10, plan.Expected.Fields);
        Assert.Equal(Key(42), plan.Expected.State);
        Assert.Equal(1, plan.Progress!.ReleaseVetoes);
        Assert.Equal(150, plan.Progress.ReleaseFields);
        Assert.Equal(110, plan.Progress.Retained);
        Assert.Null(Guard(319, risk, []));
        Assert.Null(Guard(320, risk, [], rejectBoth: true));
    }

    [Fact]
    public void GeneratedFollowupCannotCountAsAReleaseCheck()
    {
        var durations = new List<int>();
        var plan = Guard(190, StrategicRisk.Safe, durations, ProgressFollowup.Generated)!;
        Assert.Equal(new[] { 10, 10, 10, 10, 120, 30 }, durations);
        Assert.Equal(150, plan.Progress!.ReleaseFields);
        Assert.Equal(0, plan.Progress.ReleaseVetoes);
        Assert.Null(Guard(189, StrategicRisk.Safe, [], ProgressFollowup.Generated));
    }

    [Fact]
    public void CannotShortenReleaseToFitRemainingTime()
    {
        var durations = new List<int>();
        Assert.Null(Guard(179, StrategicRisk.Safe, durations));
        Assert.Equal(20, durations.Sum());
        Assert.Throws<ArgumentException>(() => Guard(5000, StrategicRisk.Safe, [], release: 961));
        Assert.Throws<ArgumentException>(() => Guard(5000, StrategicRisk.Safe, [], release: -1));
    }

    [Fact]
    public void ReleaseCheckIsReservedBeforeAnotherProgressWave()
    {
        var decision = Journal().PlanProgress(At(Origin), [Origin], [], Legal, [10, 10, 10],
            2, 60, 5, 0, (source, seq) =>
            {
                var end = source with { Fields = source.Fields + seq.Sum(s => s.Fields), State = Key(5) };
                return new(source, end, StrategicRisk.Safe, 1, false) { Progress = 101 };
            }, releaseCheck: 30);
        Assert.Equal("budget", decision.Plan!.Stop);
        Assert.Equal(60, decision.Plan.SimulatedFields);
        Assert.Equal(30, decision.Plan.Progress!.ReleaseFields);
        Assert.Equal(2, decision.Plan.Depth);
    }

    [Fact]
    public void VetoProbeRechecksStateAndCancellation()
    {
        PracticedDecision Run(bool drift)
        {
            using var cancel = new CancellationTokenSource();
            return Journal().PlanProgress(At(Origin), [Origin], [], Legal, [10, 10],
                2, 60, 5, 0, (source, seq) =>
                {
                    bool release = source.Fields == 20;
                    if (release && !drift) cancel.Cancel();
                    var end = source with
                    {
                        Fields = source.Fields + seq.Sum(s => s.Fields),
                        Revision = release && drift ? 3 : source.Revision
                    };
                    return new(source, end, StrategicRisk.Safe, 0, true) { Progress = 101 };
                }, releaseCheck: 30, cancel: cancel.Token);
        }
        Assert.Throws<InvalidDataException>(() => Run(true));
        Assert.Throws<OperationCanceledException>(() => Run(false));
    }

    [Fact]
    public void AStallPreservesBothTheRecalledMoveAndTheNeutralReference()
    {
        var book = Journal();
        PracticePoint[] p = [Origin, new(Key(2), 20, 100, null), new(Key(3), 30, 120, null),
            new(Key(4), 40, 120, null)];
        var frames = Enumerable.Range(0, 3).Select(_ => new CourseFrame(new int[96 * 64])).ToArray();
        var skill = new HorizonPlan([new(["b"], 10, 0, 0)], At(p[2]), 1, 1, 10, "stable");
        Assert.True(book.Observe(At(p[1]), skill, At(p[2]), frames, p, StrategicRisk.Safe, true));
        var seen = new List<InputSegment[]>();
        var decision = book.PlanProgress(At(p[1]), p[..2], frames, Legal, [10, 10], 3, 60, 5, 0,
            (source, seq) =>
            {
                if (source.Fields == 20) seen.Add(seq);
                bool unsafeHint = seq.Any(x => x.Held.Contains("b"));
                return new(source, source with { Fields = source.Fields + 10, State = Key(100 + seen.Count) },
                    unsafeHint ? StrategicRisk.Loss : StrategicRisk.Safe, 0, true) { Progress = 120 };
            });
        Assert.True(decision.Advice.Exact);
        Assert.True(decision.Plan!.Progress!.StalledOnEntry);
        Assert.Equal(3, seen.Count);
        Assert.Contains(seen, x => MacroDiversity.Distance(x, skill.First) == 0);
        Assert.Contains(seen, x => x.All(p => p.Held.Length == 0));
        Assert.Contains(seen, x => x.Length == 2 && x[0].Held.Length == 0 && x[1].Held.Contains("a"));
        Assert.True(MacroDiversity.Distance(decision.Plan.First, skill.First) > 0);
    }

    [Fact]
    public void ReleaseCheckDoesNotShortenLearnedDangerCoverage()
    {
        var book = Journal();
        PracticePoint[] Path(int n) => [Origin, new(Key(n), 10, 110, null), new(Key(n+1), 20, 120, null),
            new(Key(n+2), 30, 90, null), new(Key(n+3), 40, 90, null), new(Key(n+4), 60, 90, null)];
        foreach (int id in new[] { 10, 20 })
        {
            var p = Path(id);
            var choice = new HorizonPlan([new(["b"], 10, 0, 0)], At(p[3]), 1, 1, 10, "stable");
            Assert.True(book.Observe(At(p[2]), choice, At(p[3]), [], p, StrategicRisk.Loss, false));
        }
        var path = Path(30)[..3];
        var result = book.PlanProgress(At(path[^1]), path, [], Legal, [10, 10], 2, 500, 5, 0,
            (_, _) => throw new Exception("Insufficient horizon"), releaseCheck: 60);
        Assert.True(result.Advice.DangerLead > 10);
        Assert.Null(result.Plan);
    }

    [Fact]
    public void ShortDecisionsKeepTheWholeWindowAndRequireFreshFeedback()
    {
        var book = Journal();
        PracticePoint[] p = [Origin, new(Key(2), 20, 100, null)];
        int[] normal = [20, 10, 10];
        var schedule = book.ScheduleProgress(At(p[^1]), p, normal, 3, 161, 5, releaseCheck: 30);
        Assert.Equal(2, schedule.Decisions);
        Assert.Equal(new[] { 10, 10 }, schedule.Stages);
        Assert.Equal(80, schedule.Budget);
        Assert.Equal(20, schedule.Stages[0] * schedule.Decisions);
        Assert.True(schedule.Budget * schedule.Decisions <= 161);
        Assert.Equal(20, normal[0]);
        var old = At(p[^1]);
        var plan = book.PlanProgress(old, p, [], Legal, schedule.Stages, 3, schedule.Budget, 5, 0,
            (b, seq) => new(b, b with { Fields = b.Fields + seq.Sum(s => s.Fields), State = Key(5) },
                StrategicRisk.Safe, 0, true) { Progress = 115 }, releaseCheck: 30).Plan!;
        Assert.Equal(80, plan.SimulatedFields);
        Assert.Equal(30, plan.Expected.Fields);
        Assert.Equal(30, plan.Progress!.ReleaseFields);
        Assert.Throws<ArgumentException>(() => book.PlanProgress(plan.Expected, p, [], Legal,
            schedule.Stages, 3, schedule.Budget, 5, 1, (_, _) => throw new Exception()));
    }

    [Theory]
    [InlineData(20, 100, 159, 10)]
    [InlineData(21, 100, 500, 10)]
    [InlineData(20, 105, 500, 10)]
    [InlineData(20, 100, 500, 21)]
    public void NoSplitWithoutAStallAndBudgetForBothChecks(int move, int current, int budget, int margin)
    {
        PracticePoint[] p = [Origin, new(Key(2), 20, current, null)];
        int[] stages = [move, 10, 10];
        var schedule = Journal(margin).ScheduleProgress(At(p[^1]), p, stages, 3, budget, 5, releaseCheck: 30);
        Assert.Equal(1, schedule.Decisions);
        Assert.Equal(stages, schedule.Stages);
        Assert.NotSame(stages, schedule.Stages);
        Assert.Equal(budget, schedule.Budget);
    }

    [Fact]
    public void ScheduleHonoursLongMarginsAndRejectsMismatchedOrigins()
    {
        PracticePoint[] path = [Origin, new(Key(2), 20, 98, null)];
        var book = Journal(15);
        var schedule = book.ScheduleProgress(At(path[^1]), path, [20, 10, 10, 10], 2, 120, 4);
        Assert.Equal(2, schedule.Decisions);
        Assert.Equal(new[] { 10, 10, 10 }, schedule.Stages);
        Assert.Throws<ArgumentException>(() =>
            book.ScheduleProgress(At(Origin), path, [20, 10, 10], 2, 120, 4));
        Assert.Throws<ArgumentException>(() =>
            book.ScheduleProgress(At(path[^1]), path, [20, 3, 10], 2, 120, 4));
    }

    [Fact]
    public void ReplanningAtTheIntermediateStateCrossesTwoTimedGatesSafely()
    {
        var book = Journal();
        PracticePoint[] path = [Origin, new(Key(100), 20, 100, null)];
        var stages = new[] { 20, 10 };
        var schedule = book.ScheduleProgress(At(path[^1]), path, stages, 3, 160, 5, 30);

        // A held control must match the current gate. Waiting is safe at any
        // point. Each gate changes the required input after five ticks.
        HorizonSample Simulate(PlanningBoundary b, InputSegment[] move)
        {
            int value = Convert.ToInt32(b.State, 16);
            bool lost = false;
            foreach (var segment in move)
                for (int i = 0; i < segment.Fields; i++)
                {
                    if (segment.Held.Length == 0) continue;
                    string required = ((value - 100) / 5) switch { 0 or 3 => "a", _ => "b" };
                    if (!segment.Held.Contains(required)) lost = true;
                    if (!lost) value++;
                }
            var end = b with { Fields = b.Fields + move.Sum(s => s.Fields), State = Key(value) };
            return new(b, end, lost ? StrategicRisk.Loss : StrategicRisk.Safe, 0, true)
                { Progress = value };
        }
        var original = book.PlanProgress(At(path[^1]), path, [], Legal, stages, 3, 160, 5, 0,
            Simulate, releaseCheck: 30).Plan!;
        Assert.False(original.Progress!.Advanced);

        int cost = 0;
        for (int i = 0; i < schedule.Decisions; i++)
        {
            var start = At(path[^1]);
            var p = book.PlanProgress(start, path, [], Legal, schedule.Stages, 3, schedule.Budget,
                5, i, Simulate, releaseCheck: 30).Plan!;
            cost += p.SimulatedFields;
            var actual = Simulate(start, p.First);
            Assert.Equal(StrategicRisk.Safe, actual.Risk);
            Assert.Equal(p.Expected, actual.End);
            path = [..path, new(actual.End.State, actual.End.Fields, actual.Progress!.Value, null)];
        }
        Assert.Equal(40, path[^1].Field);
        Assert.Equal(120, path[^1].Height);
        Assert.True(cost <= 160);
    }
}

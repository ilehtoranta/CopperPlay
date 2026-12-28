namespace CopperPlay;

/// <summary>The common control used to check what happens after a move.</summary>
public enum ProgressFollowup { Neutral, Generated }

/// <summary>Observed lower bound at sampled boundaries, not a proof of future safety.</summary>
public sealed record ProgressAssessment(int Current, int Retained, int Final, int MinimumAdvance,
    int ConfirmationFields, bool StalledOnEntry)
{
    /// <summary>Verified neutral time following the first move.</summary>
    public int ReleaseFields { get; init; }
    public int ReleaseVetoes { get; init; }
    public long Gain => (long)Retained - Current;
    public bool Advanced => Gain >= MinimumAdvance;
}

internal sealed record ProgressSearch(int Current, int MinimumAdvance, int Margin, bool Stalled,
    ProgressFollowup Followup, int ReleaseCheck)
{
    public int Remaining(int elapsed) =>
        Math.Max(0, ReleaseCheck - (Followup == ProgressFollowup.Neutral ? elapsed : 0));

    // Never use the outcome of an extra safety probe as a progress measurement.
    public int? CheckRelease(PlanningBoundary first, PlanningBoundary last,
        Func<PlanningBoundary, InputSegment[], int, HorizonSample> run)
    {
        var source = Followup == ProgressFollowup.Neutral ? last : first;
        int left = Remaining(last.Fields - first.Fields);
        while (left > 0)
        {
            int span = Math.Min(left, 120);
            var check = run(source, [new([], span, 0, 0)], span);
            if (check.Risk != StrategicRisk.Safe) return null;
            source = check.End;
            left -= span;
        }
        return source.Fields - first.Fields;
    }

    // Use the nearest sample at or before the start of the confirmation window
    // and every subsequent observation. A final spike alone cannot raise this floor.
    public ProgressAssessment Assess(HorizonSample[] trace)
    {
        var last = trace[^1];
        int i = trace.Length - 1;
        int floor = last.Progress!.Value;
        while (i > 0 && last.End.Fields - trace[i].End.Fields < Margin)
        {
            i--;
            floor = Math.Min(floor, trace[i].Progress!.Value);
        }
        return new(Current, floor, last.Progress.Value, MinimumAdvance,
            last.End.Fields - trace[i].End.Fields, Stalled);
    }

    // Keep the neutral reference and any remembered proposal. Vary activation
    // timing in another slot instead of retrying the same hold on a plateau.
    public void Diversify(InputSegment[][] roots, string[] chord, int length, int variation, bool hinted)
    {
        if (!Stalled || chord.Length == 0 || roots.Length <= (hinted ? 2 : 1)) return;
        int delay = length / 4 * (1 + variation % 3);
        InputSegment[] challenger = [new([], delay, 0, 0), new([..chord], length - delay, 0, 0)];
        if (roots.All(p => MacroDiversity.Distance(p, challenger) > 0))
            roots[^2] = challenger;
    }
}

/// <summary>Repeat the decision process, not the chosen controls. Every decision
/// requires a fresh verified state. Budget is the per-decision limit.</summary>
public sealed record ProgressSchedule(int[] Stages, int Budget, int Decisions);

public sealed partial class PracticeJournal
{
    bool Stalled(PracticePoint[] path, int minimumAdvance)
    {
        var current = path[^1];
        var prior = path.Reverse().TakeWhile(p => p.Region == current.Region)
            .FirstOrDefault(p => current.Field - p.Field >= 2L * step);
        return prior != null && (long)current.Height - prior.Height < minimumAdvance;
    }

    /// <summary>For neutral follow-ups, shorten a stalled move to two closed-loop
    /// decisions if both can afford confirmation and at least one full safety check.
    /// The caller must replan on the actual intermediate state.</summary>
    public ProgressSchedule ScheduleProgress(PlanningBoundary start, PracticePoint[] path,
        int[] stages, int width, int budget, int minimumAdvance, int releaseCheck = 0)
    {
        if (start == null || !start.Valid() || start.Scope != scope || !ValidPath(path) ||
            !At(path[^1], start) || stages is not { Length: >= 1 and <= 8 } ||
            stages.Any(x => x is < 4 or > 120) || width is < 2 or > 8 || budget < 0 ||
            minimumAdvance < 1 || releaseCheck is < 0 or > 960)
            throw new ArgumentException("Invalid progress schedule.");

        ProgressSchedule Normal() => new([..stages], budget, 1);
        if (stages[0] < 8 || stages[0] % 2 != 0 || !Stalled(path, minimumAdvance)) return Normal();

        int move = stages[0] / 2;
        long required = (long)Math.Max(move, danger.EstimateLead(scope, path) ?? 0) + margin;
        int follow = 0, count = 1;
        while (count < stages.Length && move + follow < required)
            follow += stages[count++];
        int cost = width * (move + follow) + Math.Max(0, releaseCheck - follow);
        if (move + follow < required || budget / 2 < cost) return Normal();
        var shorter = stages[..count];
        shorter[0] = move;
        return new(shorter, budget / 2, 2);
    }

    /// <summary>Compare safe movements by sustained progress on the same scale as
    /// PracticePoint.Height. Supply a Progress reading on each safe probe and at
    /// least one follow-up stage covering the journal's notification margin.</summary>
    /// <remarks>Set releaseCheck to require safe survival for this many fields
    /// after releasing the first move. The extra probes only veto choices.</remarks>
    public PracticedDecision PlanProgress(PlanningBoundary start, PracticePoint[] path,
        IReadOnlyList<CourseFrame> views, string[][] legal, int[] stages, int width, int budget,
        int minimumAdvance, int variation, Func<PlanningBoundary,InputSegment[],HorizonSample> simulate,
        ProgressFollowup followup = ProgressFollowup.Neutral, int releaseCheck = 0,
        CancellationToken cancel = default)
    {
        if (stages is not { Length: > 0 } || minimumAdvance < 1 || !Enum.IsDefined(followup) ||
            releaseCheck is < 0 or > 960)
            throw new ArgumentException("Invalid progress configuration.");
        var advice = Recall(start, path, views, stages[0], legal);
        var current = path[^1];
        bool stalled = Stalled(path, minimumAdvance);
        var progress = new ProgressSearch(current.Height, minimumAdvance, margin, stalled, followup, releaseCheck);
        long minimum = (long)Math.Max(stages[0], advice.DangerLead ?? 0) + margin;
        var plan = AdaptiveContinuation.Search(start, controls, legal, stages, width, budget,
            minimumAdvance, variation, simulate, advice.Suggestion, cancel, minimum, progress);
        return new(advice, plan);
    }
}

namespace CopperPlay;

public sealed partial class PracticeJournal
{
    /// <summary>Reserve complete checks for promising moves and look for an
    /// active escape when ordinary progress planning cannot choose.</summary>
    public PracticedDecision PlanAdaptive(PlanningBoundary start, PracticePoint[] path,
        IReadOnlyList<CourseFrame> views, string[][] legal, int[] stages, int width, int budget,
        int minimumAdvance, int variation, Func<PlanningBoundary,InputSegment[],HorizonSample> simulate,
        int releaseCheck = 0, CancellationToken cancel = default)
    {
        if (stages is not {Length: >=1 and <=8} || stages.Any(n=>n is <4 or >120) ||
            width is <2 or >8 || budget<0 || variation<0 || minimumAdvance<1 ||
            releaseCheck is <0 or >960 || legal is not {Length: >=1 and <=32})
            throw new ArgumentException("Invalid adaptive search bounds.");
        ArgumentNullException.ThrowIfNull(simulate);
        cancel.ThrowIfCancellationRequested();
        int move = stages[0], spent = 0, calls = 0;
        var advice = Recall(start,path,views,move,legal);
        long minimum = Math.Max((long)move,advice.DangerLead ?? 0) + margin;
        long required = Math.Max(minimum,(long)move + releaseCheck);
        if (required > budget) return new(advice,null);

        HorizonSample Probe(PlanningBoundary from, InputSegment[] input)
        {
            cancel.ThrowIfCancellationRequested();
            int length = input.Sum(x=>x.Fields);
            if (length > budget-spent) throw new InvalidOperationException("Probe budget exceeded.");
            var copy = TransitionPlans.Copy(input);
            var s = simulate(from,copy);
            cancel.ThrowIfCancellationRequested();
            if (!TransitionPlans.Unchanged(input,copy) || s==null || s.Start!=from ||
                s.End==null || !s.End.Valid() || s.End.Scope!=start.Scope || s.End.Revision!=start.Revision ||
                s.End.Fields!=checked(from.Fields+length) || !Enum.IsDefined(s.Risk) || !double.IsFinite(s.Value))
                throw new InvalidDataException("Invalid adaptive probe.");
            spent+=length;
            calls++;
            return s;
        }

        bool warning = advice.DangerLead.HasValue;
        if (!warning)
        {
            var normal = PlanProgress(start,path,views,legal,stages,width,budget,minimumAdvance,
                variation,Probe,releaseCheck:releaseCheck,cancel:cancel);
            if (normal.Plan!=null || required>budget-spent) return normal;
        }

        // Screen at a common boundary. Reserve enough to follow at least
        // one branch all the way through both the warning and release.
        int follow = (int)required-move;
        int slots = Math.Min(width,(budget-spent-follow)/move);
        int offset = (variation%legal.Length + (warning ? 0 : 1))%legal.Length;
        var menu = legal.Skip(offset).Concat(legal.Take(offset)).ToArray();
        InputSegment[] seed = advice.Exact && warning && advice.Suggestion!=null
            ? advice.Suggestion : [new(menu[0],move/2,0,0),new(menu[menu.Length/2],move-move/2,0,0)];
        var candidates = MacroDiversity.Create(controls,menu,[seed],[],move,Math.Max(2,slots));
        var screened = new List<(InputSegment[] Move,HorizonSample Sample)>();
        foreach (var input in candidates.Take(slots))
        {
            var s = Probe(start,input);
            if (s.Risk==StrategicRisk.Safe && s.Progress.HasValue) screened.Add((input,s));
        }
        var policy = new ProgressSearch(path[^1].Height,minimumAdvance,margin,Stalled(path,minimumAdvance),
            ProgressFollowup.Neutral,releaseCheck);
        HorizonPlan? best = null;
        int rejected = 0;
        foreach (var (input,first) in screened.OrderByDescending(x=>x.Sample.Progress))
        {
            if (budget-spent<follow) break;
            List<HorizonSample> trace = [first];
            int left = follow;
            while (left>0)
            {
                int n = Math.Min(left,120);
                var s = Probe(trace[^1].End,[new([],n,0,0)]);
                if (s.Risk!=StrategicRisk.Safe || !s.Progress.HasValue) break;
                trace.Add(s);
                left-=n;
            }
            if (left>0) { rejected++; continue; }
            var evidence = policy.Assess(trace.ToArray()) with { ReleaseFields=follow };
            if (best==null || evidence.Retained>best.Progress!.Retained)
                best = new(TransitionPlans.Copy(input),first.End,trace.Count,calls,spent,
                    warning ? "danger" : "escape") { Progress=evidence };
        }
        if (best!=null) best=best with { Trials=calls, SimulatedFields=spent,
            Progress=best.Progress! with {ReleaseVetoes=rejected} };
        return new(advice,best);
    }
}

namespace CopperPlay;

public sealed partial class PracticeJournal
{
    // Ambiguous visual neighbours are experiments only. Keep room for a fresh control.
    List<InputSegment[]> Experiments(PlanningBoundary start, IReadOnlyList<CourseFrame> views,
        int move, string[][] legal, SkillAdvice advice, int limit)
    {
        var result = new List<InputSegment[]>();
        if (advice.Suggestion != null) result.Add(TransitionPlans.Copy(advice.Suggestion));
        if (result.Count >= limit || views.Count < 3 || skills.Count == 0 || advice.ContrastSupport>0)
            return result;
        var query = Describe(views);
        if (query[^1].Max()-query[^1].Min()<12 || query.All(x=>PlaceIndex.Distance(x,query[^1])<2))
            return result;
        Contrast(start,views,move,legal,advice.DangerLead,advice.RestartIndex,out var disputed);
        var ranked = skills.Where(x=>x.Move.Sum(p=>p.Fields)==move)
            .Select(x=>(Lesson:x,Error:x.Context.Zip(query,PlaceIndex.Distance).Max()))
            .Where(x=>x.Error<=24).OrderBy(x=>x.Error);
        foreach (var (lesson,_) in ranked)
        {
            var input = lesson.Move;
            if (disputed(input) || result.Any(x=>MacroDiversity.Distance(x,input)==0) ||
                input.Any(p=>p.Held.Length>0 && !legal.Any(c=>c.Order(StringComparer.Ordinal)
                    .SequenceEqual(p.Held.Order(StringComparer.Ordinal))))) continue;
            result.Add(TransitionPlans.Copy(input));
            if (result.Count>=limit) break;
        }
        return result;
    }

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
        var remembered = Experiments(start,views,move,legal,advice,Math.Min(2,width-1));
        if (!warning && remembered.Count==0)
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
        int tested=0, verified=0;
        var roots=remembered.Take(Math.Max(0,slots-1)).ToList();
        var fresh=candidates.Where(x=>!roots.Any(r=>MacroDiversity.Distance(r,x)==0)).ToArray();
        foreach (var input in roots.Concat(fresh).Take(slots))
        {
            if (roots.Contains(input)) tested++;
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
            bool learned = roots.Contains(input);
            if (learned) verified++;
            var evidence = policy.Assess(trace.ToArray()) with { ReleaseFields=follow };
            if (best==null || evidence.Retained>best.Progress!.Retained)
                best = new(TransitionPlans.Copy(input),first.End,trace.Count,calls,spent,
                    learned ? "skill" : warning ? "danger" : "escape") { Progress=evidence };
        }
        if (best!=null) best=best with { Trials=calls, SimulatedFields=spent,
            Progress=best.Progress! with {ReleaseVetoes=rejected} };
        return new(advice,best) { SkillProbes=tested, SkillVerified=verified };
    }
}

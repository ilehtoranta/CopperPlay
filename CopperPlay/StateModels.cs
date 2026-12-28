namespace CopperPlay;

// The two observation formats share the same dynamics and transfer rules.
internal sealed partial class StateModels(bool visual)
{
    static readonly double[] Retentions=[1,.75,0],MotionWeights=[0,.25,.5,.75,1];
    internal readonly record struct Sample(string Code,double Motion,bool Lower,byte[][] Frames);
    internal readonly record struct Rule(double Retention,double Weight,double Threshold)
    {
        public bool Lower(string code,double motion)=>ResponseState.Estimate(code,motion,Retention,Weight,Threshold).Lower;
    }

    readonly List<Sample> samples=[];
    internal IReadOnlyList<Sample> Samples=>samples;
    internal bool Inconsistent {get;private set;}

    internal string? Duplicate(string code,bool lower,byte[][] frames)
    {
        foreach(var sample in samples)
        {
            if(sample.Code!=code) continue;
            if(sample.Lower!=lower || !SameFrames(sample,frames)) Inconsistent=true;
            return Inconsistent ? "conflict" : "repeated";
        }
        return null;
    }

    internal static bool SameFrames(Sample sample,byte[][] frames)=>
        sample.Frames.Length==frames.Length &&
        sample.Frames.Zip(frames).All(pair=>pair.First.AsSpan().SequenceEqual(pair.Second));

    internal void Add(Sample sample)
    {
        samples.Add(sample);
        UpdateDonors();
    }

    // All thresholds in (left,right] explain the observations.
    (double Left,double Right) Interval(double retention,double weight)
    {
        double left=0,right=1;
        foreach(var s in samples)
        {
            double score=ResponseState.Estimate(s.Code,s.Motion,retention,weight,0).Score;
            if(s.Lower) left=Math.Max(left,score);
            else right=Math.Min(right,score);
        }
        return (left,right);
    }

    // Fit only when both outcomes are separated. Prefer a wide gap
    // across all distinct prefixes, not a vote by replay frequency.
    internal (Rule? Best,StateAverage? Average) Fit(string? code=null,double motion=0)
    {
        if(Inconsistent || !samples.Any(s=>s.Lower) || !samples.Any(s=>!s.Lower)) return default;
        Rule? best=null;
        double margin=0,higher=0,total=0;
        int models=0;
        foreach(double retention in Retentions)
        foreach(double weight in MotionWeights)
        {
            // Pure vision has the same score at every retention.
            if(weight>0 && !visual || weight==1 && retention!=1) continue;
            var (left,right)=Interval(retention,weight);
            if(right-left<=1e-9) continue;
            if(code!=null)
            {
                // Integrate over every still-compatible cutoff. The
                // width is also this model's weight in the average.
                double score=ResponseState.Estimate(code,motion,retention,weight,0).Score;
                higher+=Math.Clamp(score-left,0,right-left);
                total+=right-left;
                models++;
            }
            if(right-left<=margin+1e-9) continue;
            margin=right-left;
            best=new(retention,weight,(left+right)/2);
        }
        return (best,models==0 ? null : new StateAverage(models,higher/total));
    }

    readonly List<Rule> donors=[];
    internal int Remaining=>Inconsistent ? 0 : donors.Count;

    internal void Calibrate(ResponseState[] models,string? frame=null)
    {
        if(Inconsistent || samples.All(s=>s.Lower) || samples.All(s=>!s.Lower)) return;
        // Each origin gets one vote. A saved local fit can never
        // validate itself, even under a different source name.
        foreach(var group in models.GroupBy(m=>m.FirstFrame,StringComparer.OrdinalIgnoreCase))
        {
            if(string.Equals(group.Key,frame,StringComparison.OrdinalIgnoreCase)) continue;
            var rules=group.Select(m=>new Rule(m.Retention,m.MotionWeight,m.Threshold)).Distinct().ToArray();
            if(rules.Length!=1) continue;
            var rule=rules[0];
            if(rule.Weight>0 && !visual) continue;
            if(samples.All(s=>rule.Lower(s.Code,s.Motion)==s.Lower) && !donors.Contains(rule))
                donors.Add(rule);
        }
    }

    // Intermediate visual scores can represent unobserved control
    // states. Inside the gap the target supports a range of cutoffs,
    // including for the donor. Count that model just once.
    StateProjection Project(Rule donor,string code,double motion,StateAverage? average,bool extrapolated)
    {
        var direct=ResponseState.Estimate(code,motion,donor.Retention,donor.Weight,donor.Threshold);
        var point=new StateProjection(direct,0,direct.Lower ? 0 : 1);
        // Dense input rules were learned with uninterrupted holds. After a
        // release the filter still integrates momentum, but the original
        // cutoff has never been validated for that change in exposure.
        if(average is not {} pool || donor.Weight==0 && !code.Contains('-')) return point;
        // A clipped motion score can equal a reference even though the
        // query moved beyond it. Don't let that manufacture a decisive
        // visual vote for a rule learned at another fork.
        if(extrapolated && donor.Weight>0) return new(direct,pool.Models-1,pool.HigherFraction);
        var (left,right)=Interval(donor.Retention,donor.Weight);
        if(direct.Score<=left || direct.Score>=right) return point;

        return new(direct,pool.Models-1,pool.HigherFraction);
    }

    // Disagreement between sources defers to the target average.
    bool? Borrow(string code,double motion,StateAverage? average,bool extrapolated)
    {
        if(Remaining==0) return null;
        bool? lower=null;
        foreach(var donor in donors)
        {
            var vote=Project(donor,code,motion,average,extrapolated).Lower;
            if(vote==null || lower!=null && lower!=vote) return null;
            lower=vote;
        }
        return lower;
    }

    void UpdateDonors()
    {
        if(donors.Count==0) return;
        var latest=samples[^1];
        for(int i=donors.Count-1;i>=0;i--)
        {
            var rule=donors[i];
            if(rule.Lower(latest.Code,latest.Motion)==latest.Lower) continue;
            // A shifted visual cutoff is different from a reversed
            // ordering. Never change the source or refit on a guess.
            var (left,right)=Interval(rule.Retention,rule.Weight);
            if(rule.Weight==0 || right-left<=1e-9) donors.RemoveAt(i);
            else donors[i]=rule with {Threshold=(left+right)/2};
        }
    }

    internal StateTrial Decide(string code,double motion,bool extrapolated=false)
    {
        var (best,average)=Fit(code,motion);
        var borrowed=Borrow(code,motion,average,extrapolated);
        bool needTiming=best==null && borrowed==null;
        var window=ExtendedWindow(code) ?? (needTiming ? Window(code) : null);
        return new StateTrial("forecast",borrowed,best?.Lower(code,motion))
        {
            AveragedFallback=borrowed==null ? average?.Lower : null,
            Window=window,
            Timing=needTiming && window?.Lower==null ? Timing(code,motion) : null
        };
    }

    internal StateProjection[] Projections(string code,double motion,bool extrapolated=false)
    {
        var average=Fit(code,motion).Average;
        return donors.Select(rule=>Project(rule,code,motion,average,extrapolated)).ToArray();
    }
}

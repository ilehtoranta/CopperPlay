namespace CopperPlay;

public sealed record PaceObservation(double[] Picture,Indicator[] Bars)
{
    public byte[]? View {get;init;}
    // Same deadline on a private replay with only the final controls changed.
    public byte[]? AlternateView {get;init;}
    public double? GoalDistance {get;init;}
}

// Practice only. A faster approach to the same sequence of landmarks
// makes a control worth testing. It never labels a failed episode a win.
public sealed class NearMiss
{
    readonly List<Indicator[]> readings=[];
    readonly InputSegment[] controls;
    public double? AvoidableFields {get;private set;}
    public PaceFeedback Feedback {get;}=new();
    public string Section {get;}
    public PaceTrace? Gauge {get;private set;}

    public NearMiss(IEnumerable<PaceRun> runs,string section)
    {
        Section=section;
        var leaders=Journey.Leaders(runs,section)
            .OrderByDescending(l=>l.Lead*Math.Min(12,l.Support)).ToArray();
        // Keep recurring combinations intact, including sustained controls.
        // Do not copy isolated button presses or terminal inputs.
        controls=leaders.DistinctBy(l=>l.Source).SelectMany(l=>l.Path.SkipLast(1))
            .Select(a=>a.Input).Where(s=>s.Held.Length>0 && s.Fields>0)
            .GroupBy(s=>System.Text.Json.JsonSerializer.Serialize(s.Held.Order(StringComparer.Ordinal)))
            .Where(g=>g.Count()>=2).OrderByDescending(g=>g.Sum(s=>s.Fields))
            .Take(4).Select(g=>g.First()).ToArray();
    }

    public bool Supported=>controls.Length>=2;

    public void Observe(Indicator[] bars)
    {
        if(!Supported) return;
        readings.Add(bars);
        if(readings.Count>64) readings.RemoveAt(0);
        Gauge=PaceTrace.Learn(readings);
    }

    // Rollouts all start from the same private snapshot and use the same
    // sampling deadlines. Only the first pulse can differ from the proposal.
    public PracticeSearch? Search(InputSegment[] plan,int remaining,
        Func<InputSegment[],int[],PaceObservation[]> rollout,CancellationToken cancel=default)
    {
        AvoidableFields=null;
        if(Gauge is not {} gauge || plan.Length!=1 || !DemonstrationPolicy.Movable(plan[0]) ||
           plan[0].Fields is <2 or >InputMacro.MaxDuration ||
           !controls.Any(c=>DemonstrationPolicy.Same(c,plan[0])) ||
           gauge.Values[^1] is not long now || now<=0) return null;
        int horizon=Math.Min(remaining,Math.Clamp(plan[0].Fields*2,36,InputMacro.MaxDuration));
        if(horizon<18 || remaining<horizon+30) return null;
        int[] times=[horizon/3,2*horizon/3,horizon];
        InputSegment[] baseline=[plan[0] with {Fields=horizon}];
        cancel.ThrowIfCancellationRequested();
        var reference=rollout(baseline,times);
        double[]? Read(PaceObservation[] samples)
        {
            if(samples.Length!=times.Length) throw new InvalidDataException("Incomplete pace window.");
            var values=new double[times.Length];
            for(int i=0;i<values.Length;i++)
            {
                if(gauge.Read(samples[i].Bars) is not long value || value<0 || value>gauge.Extent)
                    return null;
                values[i]=(double)value/gauge.Extent;
            }
            return values;
        }
        var original=Read(reference);
        if(original==null) return null;
        double recent=readings.TakeLast(6).Select(b=>gauge.Read(b)).OfType<long>().Max()/(double)gauge.Extent;
        double entry=(double)now/gauge.Extent;
        var early=SustainedPace.Measure(entry,times,original);
        if(early.Mean>recent-.045 && original[^1]>recent-.045) return null;
        int extra=Math.Min(remaining-horizon,Math.Clamp(horizon,30,InputMacro.MaxDuration));
        int[] later=[horizon,horizon+extra/2,horizon+extra];
        var follow=controls[0] with {Fields=extra};
        int trials=1;
        double initial=early.Mean,best=initial;
        InputSegment[] winner=baseline;
        PaceObservation[]? idle=null;
        double[]? a=null;
        foreach(var control in controls.Where(c=>!DemonstrationPolicy.Same(c,plan[0])))
        foreach(int duration in new[]{Math.Max(1,plan[0].Fields/3),Math.Min(times[0],plan[0].Fields)}.Distinct())
        {
            cancel.ThrowIfCancellationRequested();
            InputSegment[] trial=[control with {Fields=duration},baseline[0] with {Fields=horizon-duration}];
            var samples=rollout(trial,times);
            trials++;
            var values=Read(samples);
            if(values==null || values[2]<original[2] || values[1]+values[2]<=original[1]+original[2]) continue;
            var errors=samples.Zip(reference,(x,y)=>Journey.Error(x.Picture,y.Picture)).ToArray();
            if(errors.Any(e=>!double.IsFinite(e) || e>.065) || errors[^1]>.04) continue;
            // Validate every promising pulse under the same continuation.
            // Sample the join twice to catch nondeterministic replays.
            if(idle==null)
            {
                cancel.ThrowIfCancellationRequested();
                idle=rollout([..baseline,follow],later);
                trials++;
                a=Read(idle);
                if(a==null || a[0]!=original[^1]) return null;
                initial=best=Combined(original,a).Mean;
            }
            cancel.ThrowIfCancellationRequested();
            var changed=rollout([..trial,follow],later);
            trials++;
            var b=Read(changed);
            if(b==null || b[0]!=values[^1] || b[2]<a![2] || b[1]+b[2]<=a[1]+a[2] ||
               changed.Zip(idle,(x,y)=>Journey.Error(x.Picture,y.Picture)).Any(e=>!(e<=.05))) continue;
            var combined=Combined(values,b);
            double score=combined.Mean-errors.Average();
            if(score<=best+.0000001 || score<=initial+.025) continue;
            best=score;
            winner=trial;
            AvoidableFields=new SustainedPace(combined.Fields,initial).LostFieldsAt(combined.Mean);
        }
        return new(winner,initial,best,trials,idle==null ? horizon : horizon+extra);

        SustainedPace Combined(double[] first,double[] tail)=>SustainedPace.Measure(entry,
            [..times,later[1],later[2]],[..first,tail[1],tail[2]]);
    }
}

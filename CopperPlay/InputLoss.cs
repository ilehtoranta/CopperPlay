namespace CopperPlay;

// A local contrast, not a learned penalty for pressing a particular key.
public sealed record InputLoss(int LowerPath,string ChangedControl,bool HeldOnLower,
    int Onset,int Through,double MinimumLoss);

public sealed record InputLossStudy(InputLoss Loss,string RescueControl,int PulseFields,
    int LastSuccessfulStart,int FirstFailedStart,int LastTestedStart,int Rollouts,
    int? AudioOnset,int? AudioRecognized,string? SupportedObjective)
{
    public LossContinuation? Continuation {get;init;}
}

// Both prefixes are replayed with the same supplied continuation. Null
// means that neither the isolated loss nor a stable alternative was seen.
public sealed record LossContinuation(bool? Reproduced,double LargestDeficit,int? CueOnset);

// One private rollout. Keep neither pixels nor audio. The optional outcome
// must be independent normalized objective progress, oriented higher is better.
public sealed class InputLossProbe(string? objective=null)
{
    internal readonly List<double?> Pace=[];
    internal readonly List<double?> Outcome=[];
    readonly List<double?> texture=[];
    internal string? Objective=>objective;

    public void Add(double? pace,ReadOnlySpan<short> stereo=default,double? progress=null)
    {
        if(stereo.Length%2!=0) throw new ArgumentException("Expected interleaved stereo.");
        Pace.Add(pace);
        Outcome.Add(progress);
        // Channel-wise difference energy relative to signal energy. A
        // change in volume alone should not suggest an interaction.
        double energy=0,detail=0;
        for(int i=2;i<stereo.Length;i++)
        {
            double value=stereo[i],change=value-stereo[i-2];
            energy+=value*value;
            detail+=change*change;
        }
        texture.Add(stereo.Length>=256 && energy>0 ? Math.Sqrt(detail/energy) : null);
    }

    // Recognition takes two fields. Never count an event discovered at
    // or after the decline as a warning. A missing stream cannot vote.
    internal int? CueBefore(int onset)
    {
        if(texture.Take(onset-1).Any(t=>t==null)) return null;
        for(int k=5;k+1<onset-1;k++)
        {
            double median=texture.GetRange(k-5,5).Order().ElementAt(2)!.Value;
            if(median>0 && texture[k]>=2.5*median && texture[k+1]>=2.5*median) return k+1;
        }
        return 0;
    }
}

public static partial class ObjectAttribution
{
    // Screen for a sustained decline after release, even if no isolated
    // object survived tracking. A gain on the alternative alone is insufficient.
    static InputLoss? FindInputLoss(AttributionTrial trial,PlaceEffect effect)
    {
        if(!EncounterMemory.Valid(effect) || trial.Paths.Length!=4 ||
           !trial.Times.SequenceEqual(ObservationFields(effect.First.Fields)) ||
           trial.Paths.Any(p=>p.Length!=trial.Times.Length || p.Any(s=>s.Pace is not (>=0 and <=1))))
            return null;
        var a=effect.First.Held;
        var b=effect.Second.Held;
        var difference=a.Except(b).Concat(b.Except(a)).ToArray();
        if(difference.Length!=1 || a.Distinct().Count()!=a.Length || b.Distinct().Count()!=b.Length) return null;
        var times=trial.Times;
        double At(int arm,int i)=>trial.Paths[arm][i].Pace!.Value;
        int k=0;
        while(k<times.Length && Math.Abs(At(0,k)-At(1,k))<MaterialLoss) k++;
        if(k<1 || k==times.Length || times[k]<=effect.First.Fields) return null;
        int lower=At(0,k)<At(1,k) ? 0 : 1;
        int end=Array.FindLastIndex(times,t=>t<=times[k]+PenaltyHorizon);
        if(times[end]-times[k]<4) return null;
        double entry=At(lower,k-1),loss=1;
        for(int i=k;i<=end;i++)
            loss=Math.Min(loss,Math.Min(entry,At(1-lower,i))-At(lower,i));
        if(loss<MaterialLoss) return null;
        return new(lower,difference[0],(lower==0 ? a : b).Contains(difference[0]),times[k],times[end],loss);
    }

    // Reproduce the two holds from a common fork. Then cross each prefix
    // with the shared controls, each singleton and each omission. Finally
    // change only the timing of the isolated pulse, keeping its dose fixed.
    public static InputLossStudy? StudyInputLoss(AttributionTrial trial,PlaceEffect effect,
        Func<InputSegment[],int[],InputLossProbe> sample,InputSegment[]? continuation=null,
        CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        if(FindInputLoss(trial,effect) is not {} loss) return null;
        var arms=new[]{effect.First,effect.Second};
        string[] shared=arms[0].Held.Intersect(arms[1].Held).Order(StringComparer.Ordinal).ToArray();
        int n=effect.First.Fields,end=loss.Through;
        int latest=Math.Min(12,loss.Onset-2*n-1);
        if(shared.Length is <1 or >4 || latest<3) return null;
        List<InputSegment> tail=[];
        if(continuation!=null)
        {
            int needed=end-n;
            foreach(var segment in continuation)
            {
                if(segment is not {Fields:>=1 and <=InputMacro.MaxDuration,X:0,Y:0,
                    Held.Length:<=InputMacro.MaxHeld} || segment.Held.Any(string.IsNullOrWhiteSpace) ||
                    segment.Held.Distinct().Count()!=segment.Held.Length)
                    throw new ArgumentException("Invalid held control.",nameof(continuation));
                int take=Math.Min(needed,segment.Fields);
                tail.Add(segment with {Fields=take,Held=[..segment.Held]});
                needed-=take;
                if(needed==0) break;
            }
            if(needed!=0) throw new ArgumentException("Incomplete continuation.",nameof(continuation));
        }
        var times=Enumerable.Range(1,end).ToArray();
        List<(InputSegment[] Plan,PenaltyTrace Trace,int? Cue)> rows=[];
        List<(int Lower,int Other,bool Failed)> pairs=[];
        int Run(int arm,InputSegment[] plan,bool replay=false)
        {
            int prior=rows.FindIndex(r=>CommonFields(r.Plan,plan)==end);
            if(prior>=0) return prior;
            cancel.ThrowIfCancellationRequested();
            var probe=sample(plan.Select(s=>s with {Held=[..s.Held]}).ToArray(),[..times]);
            cancel.ThrowIfCancellationRequested();
            if(probe==null || probe.Pace.Count!=end || probe.Pace.Any(x=>x is not (>=0 and <=1)) ||
               (probe.Objective==null ? probe.Outcome.Any(x=>x!=null) :
                 string.IsNullOrWhiteSpace(probe.Objective) || probe.Outcome.Any(x=>x is not (>=0 and <=1))))
                throw new InvalidDataException("Invalid input-loss observation.");
            var trace=new PenaltyTrace([..probe.Pace],probe.Objective,probe.Objective==null ? null : [..probe.Outcome]);
            foreach(var r in rows)
            {
                int common=CommonFields(r.Plan,plan);
                if(r.Trace.Objective!=trace.Objective ||
                   !r.Trace.Pace.Take(common).SequenceEqual(trace.Pace.Take(common)) ||
                   trace.Outcome is {} outcome && !r.Trace.Outcome!.Take(common).SequenceEqual(outcome.Take(common)))
                    throw new InvalidDataException("Incompatible input-loss histories.");
            }
            if(replay)
                for(int k=0;k<trial.Times.Length && trial.Times[k]<=end;k++)
                    if(trace.Pace[trial.Times[k]-1]!=trial.Paths[arm][k].Pace)
                        throw new InvalidDataException("Recorded loss did not reproduce.");
            rows.Add((plan,trace,probe.CueBefore(loss.Onset)));
            return rows.Count-1;
        }

        bool? Pair(string[] keys,int delay=0)
        {
            int Observe(int arm)
            {
                List<InputSegment> plan=[arms[arm]];
                if(delay>0) plan.Add(new([],delay,0,0));
                if(keys.Length>0) plan.Add(new(keys,n,0,0));
                plan.Add(new([],end-plan.Sum(s=>s.Fields),0,0));
                return Run(arm,plan.ToArray(),keys.Length==0);
            }
            int x=Observe(loss.LowerPath),y=Observe(1-loss.LowerPath);
            foreach(var pair in pairs) if(pair.Lower==x) return pair.Failed;
            bool? failed=Decline(rows[x].Trace.Pace,rows[y].Trace.Pace,loss.Onset);
            if(failed.HasValue) pairs.Add((x,y,failed.Value));
            return failed;
        }

        if(Pair([])!=true || Pair(shared)!=false) return null;
        string? rescue=null;
        foreach(string key in shared)
        {
            bool? alone=Pair([key]),without=Pair(shared.Where(k=>k!=key).ToArray());
            if(alone==null || without==null || alone==without) return null;
            if(alone==true) continue;
            if(rescue!=null) return null;
            rescue=key;
        }
        if(rescue==null) return null;
        int firstFailure=0;
        for(int delay=1;delay<=latest;delay++)
        {
            bool? failed=Pair([rescue],delay);
            if(failed==null || failed==false && firstFailure!=0) return null;
            if(failed==true && firstFailure==0) firstFailure=n+delay+1;
        }
        // At least two successes and two failures in the equal-dose sweep.
        if(firstFailure<n+3 || firstFailure>n+latest) return null;
        int? cue=rows[0].Cue;
        if(cue is not >0 || pairs.Any(p=>rows[p.Other].Cue!=0 ||
           rows[p.Lower].Cue!=(p.Failed ? cue : 0))) cue=null;
        string? objective=rows[0].Trace.Objective;
        if(objective!=null && (CopiesGauge(rows.Select(r=>r.Trace).ToArray()) ||
           pairs.Any(p=>Decline(rows[p.Lower].Trace.Outcome!,rows[p.Other].Trace.Outcome!,loss.Onset,
               objective:true)!=p.Failed))) objective=null;
        LossContinuation? review=null;
        if(continuation!=null)
        {
            int lower=loss.LowerPath;
            var actual=rows[Run(lower,[arms[lower],..tail])];
            var alternative=rows[Run(1-lower,[arms[1-lower],..tail])];
            var x=actual.Trace.Pace;
            var y=alternative.Trace.Pace;
            review=new(Decline(x,y,loss.Onset),Math.Max(0,x.Zip(y,(a,b)=>b!.Value-a!.Value).Max()),actual.Cue);
        }
        return new(loss,rescue,n,firstFailure-1,firstFailure,n+latest+1,rows.Count,cue,cue+1,objective)
            {Continuation=review};
    }

    // A matched pair must either remain close to the common entry or
    // reproduce a sustained absolute and relative loss. Shared damage,
    // early differences, ambiguous drifts and gains on the other arm veto.
    static bool? Decline(double?[] lower,double?[] other,int onset,bool objective=false)
    {
        int first=0;
        while(first<lower.Length && Math.Abs(lower[first]!.Value-other[first]!.Value)<MaterialLoss) first++;
        if(other.Any(x=>x<other[0]-MaterialLoss)) return null;
        if(first==lower.Length) return lower.Any(x=>x<lower[0]-MaterialLoss) ? null : false;
        if(first<1 || (objective ? first<onset-1 || first>lower.Length-5 : first!=onset-1)) return null;
        for(int i=first;i<lower.Length;i++)
            if(lower[first-1]-lower[i]<MaterialLoss || other[i]-lower[i]<MaterialLoss) return null;
        return true;
    }
}

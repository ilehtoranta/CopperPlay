namespace CopperPlay;

// Each archive belongs to one fork and one dense observation schedule.
// Compare alternatives on the original clock, including their release tails.
public sealed record TimingRecording(InputSegment[] Plan,EncounterSample[] Path);
public sealed record TimingCheck(InputSegment[] Plan,string Source,double? Mean,double? Exit);
public sealed record TimingSelection(double Baseline,double Final,TimingCheck[] Checks,TimingCheck? Winner,
    TransitionPractice? Alternative)
{
    public string? Source {get;init;}

    // Export only the measured active plan. The neutral observation tail
    // is not part of the command to splice into a recorded continuation.
    public TimingEdit? Propose(int step)=>step>=0 && Winner!=null && !string.IsNullOrWhiteSpace(Source)
        ? new(step,Source,TransitionPlans.Copy(Winner.Plan)) : null;
}

public static class TimingSearch
{
    // Keep an adjustment bound to the exact input, including later switches
    // and pauses. A preference is between neighbours, not over the incumbent.
    internal static InputSegment[]? Adjust(InputSegment[] plan,int edge,bool later)
    {
        int elapsed=0;
        for(int i=0;i<plan.Length-1;i++)
        {
            elapsed+=plan[i].Fields;
            if(elapsed!=edge) continue;
            int delta=later ? 1 : -1;
            int a=plan[i].Fields+delta,b=plan[i+1].Fields-delta;
            if(a is <1 or >InputMacro.MaxDuration || b is <1 or >InputMacro.MaxDuration) return null;
            var copy=TransitionPlans.Copy(plan);
            copy[i]=copy[i] with {Fields=a};
            copy[i+1]=copy[i+1] with {Fields=b};
            return copy;
        }
        return null;
    }

    // Only the best archived challenger gets another study. Reserve room
    // for recovery, and require a replay before accepting any improvement.
    public static TimingSelection? Select(PlaceEffect place,int[] marks,EncounterSample[] baseline,
        IEnumerable<TimingRecording> recordings,InputSegment[]? candidate,TransitionPractice practice,
        Func<InputSegment[],EncounterSample[],TransitionPractice?> study,
        Func<InputSegment[],int[],EncounterSample[]> replay,CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        if(!EncounterMemory.Valid(place)) return null;
        int n=place.First.Fields;
        var times=EncounterProbe.Deadlines(n);
        if(!marks.SequenceEqual(ObjectAttribution.ObservationFields(n))) return null;
        int[] indices=times.Select(t=>Array.IndexOf(marks,t)).ToArray();
        (double Mean,double Exit)? Score(EncounterSample[] samples)
        {
            if(samples.Length!=times.Length || samples.Any(s=>s?.Pace is not (>=0 and <=1))) return null;
            var values=samples.Select(s=>s.Pace!.Value).ToArray();
            return (SustainedPace.Measure(place.Entry,times,values).Mean,values[^1]);
        }
        if(Score(baseline) is not {} original) return null;
        var first=place.First;
        var second=place.Second;
        string? Key(InputSegment[] plan)
        {
            if(plan.Length==0 || plan.Length>InputMacro.MaxSegments ||
                plan.Any(p=>p.Fields is <1 or >InputMacro.MaxDuration || !DemonstrationPolicy.Movable(p))) return null;
            int fields=plan.Sum(p=>p.Fields);
            if(fields>times[^1]) return null;
            var key=TransitionPlans.Encode(plan,first,second,fields)?.TrimEnd('-');
            return key is {Length:>0} && key.Length<=times[^2] ? key : null;
        }
        InputSegment[] Decode(string key)=>TransitionPlans.Plan(key,first,second);
        var tested=new HashSet<string>{new('1',n),new('0',n)};
        List<TimingCheck> checks=[];
        TimingCheck? winner=null;
        void Check(InputSegment[]? plan,string source)
        {
            if(plan==null || Key(plan) is not {} key || !tested.Add(key)) return;
            cancel.ThrowIfCancellationRequested();
            var path=replay(Decode(key.PadRight(times[^1],'-')),[..times]);
            cancel.ThrowIfCancellationRequested();
            var score=Score(path);
            TimingCheck check=new(Decode(key),source,score?.Mean,score?.Exit);
            checks.Add(check);
            if(score is {} value && value.Mean>(winner?.Mean??original.Mean)+1e-9 &&
                value.Exit>=original.Exit && Journey.Error(path[^1].Scene,baseline[^1].Scene)<=.065)
                winner=check;
        }
        Check(candidate,"switch");
        Check(practice.PreferredPlan,"timing");
        TimingRecording? best=null;
        double bestMean=original.Mean;
        foreach(var record in recordings)
        {
            cancel.ThrowIfCancellationRequested();
            if(record.Path.Length!=marks.Length || record.Plan.Sum(p=>p.Fields)!=times[^1] ||
                Key(record.Plan) is not {} code || tested.Contains(code) ||
                !code.Contains('1') || !code.Contains('0')) continue;
            var sample=indices.Select(i=>record.Path[i]).ToArray();
            if(Score(sample) is not {} score || score.Exit<original.Exit ||
                score.Mean<=bestMean+1e-9 || Journey.Error(sample[^1].Scene,baseline[^1].Scene)>.065) continue;
            bestMean=score.Mean;
            best=record;
        }
        TransitionPractice? alternative=null;
        if(best!=null)
        {
            string key=Key(best.Plan)!;
            int duration=key.Length;
            if(duration!=n)
            {
                Check([first with {Fields=duration}],"duration");
                Check([second with {Fields=duration}],"duration");
            }
            Check(best.Plan,"archive");
            cancel.ThrowIfCancellationRequested();
            alternative=study(TransitionPlans.Copy(best.Plan),best.Path);
            cancel.ThrowIfCancellationRequested();
            Check(alternative?.PreferredPlan,"archive timing");
        }
        return new(original.Mean,original.Exit,checks.ToArray(),winner,alternative){Source=place.Source};
    }
}

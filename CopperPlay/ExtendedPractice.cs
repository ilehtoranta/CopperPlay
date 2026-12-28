namespace CopperPlay;

public sealed partial class ContrastTransfer
{
    // Opt in only when the private checkpoint can run past Confirmation.
    // The usual budgets apply at Through. The extra budget pays for all
    // attempts at Through+1 and Through+2, including unreadable outcomes.
    public TransitionPractice? PracticeAcrossHorizons(InputSegment[] target,int[] times,
        EncounterSample[] prefix,int budget,Func<InputSegment[],int[],EncounterSample[]> sample,
        InputSegment[][] available,int freshBudget,Func<InputSegment[],int[],EncounterSample[]> freshSample,
        int extensionBudget,CancellationToken cancel=default)
    {
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(freshSample);
        ArgumentOutOfRangeException.ThrowIfNegative(extensionBudget);
        var practice=PracticeTransitions(target,times,prefix,budget,sample,available,freshBudget,freshSample,cancel);
        if(practice==null || extensionBudget==0 || practice.Window is {Lower:not null,FromExtendedPractice:false} ||
            Read(target,times,prefix) is not {} p)
            return practice;
        if(models.DurationTest(p.Code) is not {} test)
        {
            var compared=CompareTiming(practice,p.Code,extensionBudget,freshSample,cancel);
            return compared.LaterHigher is bool later
                ? compared with {PreferredPlan=TimingSearch.Adjust(target,compared.DelayedTiming[0].Edge,later)}
                : compared;
        }

        List<TransitionTrial> trials=[..practice.Trials];
        foreach(var (code,expected) in test.Probes())
        {
            cancel.ThrowIfCancellationRequested();
            if(models.ExtendedOutcome(code) is bool known)
            {
                if(expected!=null && known!=expected) break;
                continue;
            }
            if(extensionBudget==0 || code.StartsWith(p.Code,StringComparison.Ordinal)) break;
            extensionBudget--;
            int shift=code.Length-Through;
            var deadlines=ExtendedDeadlines(shift);
            var plan=TransitionPlans.Plan(code.PadRight(deadlines[^1],'-'),high,low);
            var request=TransitionPlans.Copy(plan);
            int[] requestedTimes=[..deadlines];
            var path=freshSample(request,requestedTimes);
            cancel.ThrowIfCancellationRequested();
            bool? actual=path!=null && deadlines.SequenceEqual(requestedTimes) &&
                TransitionPlans.Unchanged(plan,request) && ValidExtension(path) ? Reading(path) : null;
            trials.Add(new(plan,new(actual==null ? "unknown" : "measured",ActualLower:actual))
                {Fresh=true,ExtendedThrough=code.Length});
            if(actual==null) break;
            models.RecordExtended(code,actual.Value);
            if(expected!=null && actual!=expected) break;
        }
        var forecast=models.Decide(p.Code,p.Motion,p.Extrapolated);
        return practice with {After=forecast.PredictedLower,Trials=trials.ToArray(),
            Window=forecast.Window,Stop=forecast.Window?.Lower!=null ? "supported" : practice.Stop};
    }

    int[] ExtendedDeadlines(int shift)
    {
        int[] deadlines=[..marks];
        for(int i=deadlines.Length-3;i<deadlines.Length;i++) deadlines[i]+=shift;
        return deadlines;
    }

    bool ValidExtension(EncounterSample[] path)
    {
        if(path.Length!=marks.Length) return false;
        for(int i=0;i<marks.Length-2;i++)
            if(!ValidScene(path[i],higher[i].Length)) return false;
        return path[0].Scene.AsSpan().SequenceEqual(higher[0]);
    }
}

internal sealed partial class StateModels
{
    // A longer observation is not a label for its shorter prefix. Keep
    // evidence keyed by the full input at the actual observation horizon.
    Dictionary<string,bool>? longer;
    internal bool? ExtendedOutcome(string code)=>
        longer!=null && longer.TryGetValue(code,out bool value) ? value : null;
    internal void RecordExtended(string code,bool lower)=>(longer??=[]).Add(code,lower);

    internal readonly record struct DurationContrast(string Target,int Edge,bool Inside)
    {
        internal IEnumerable<(string Code,bool? Expected)> Probes()
        {
            char a=Target[0],b=Target[^1];
            int end=Target.Length+1;
            // Keep the later neighbour's switch. Extend only the second
            // hold, then take one field away at the same longer horizon.
            string full=new string(a,Edge+1).PadRight(end,b);
            yield return (full,Inside);
            yield return (full[..^2]+"-"+b,!Inside);
            // Isolate the first hold without the second input. Require
            // the crossing at exactly the disputed duration.
            yield return (new string(a,Edge).PadRight(end,'-'),Inside);
            yield return (new string(a,Edge-1).PadRight(end,'-'),!Inside);
            // Optional control pair. Restore the missing active field
            // after a gap and compare with an uninterrupted longer hold.
            yield return (full+b,Inside);
            yield return (full[..^1]+"-"+b,null);
        }
    }

    internal DurationContrast? DurationTest(string target)
    {
        if(visual || Remaining!=0 || Inconsistent || target[0]=='-' || target[^1]=='-' ||
            target[0]==target[^1]) return null;
        int edge=RunEnd(target,0);
        if(edge<2 || edge+2>=target.Length || RunEnd(target,edge)!=target.Length) return null;
        char a=target[0],b=target[^1];
        bool inside=a=='0';
        string gap=target[..^2]+"-"+b;
        bool early=false,late=false,interrupted=false;
        foreach(var s in samples)
        {
            if(s.Code==target) return null;
            if(ExposureOf(s,a,b) is {} row)
            {
                if(s.Lower==inside) return null;
                early|=row.First==edge-1 && row.Held==target.Length-edge+1;
                late|=row.First==edge+1 && row.Held==target.Length-edge-1;
                interrupted|=s.Code==gap;
            }
            else if(s.Code[0]==a)
            {
                int held=RunEnd(s.Code,0);
                if(s.Code.AsSpan(held).IndexOfAnyExcept('-')<0 &&
                    (held>=edge)!=(s.Lower==inside)) return null;
            }
        }
        return early && late && interrupted ? new(target,edge,inside) : null;
    }

    SwitchWindow? ExtendedWindow(string target)
    {
        if(longer==null || DurationTest(target) is not {} test) return null;
        bool? tolerated=null;
        foreach(var (code,expected) in test.Probes())
        {
            bool? value=ExtendedOutcome(code);
            if(value==null && code.Length>target.Length+1) break;
            if(expected!=null && value!=expected) return null;
            if(expected==null) tolerated=value==test.Inside;
        }
        int k=test.Edge;
        return new SwitchWindow(k,k,k,k,test.Inside,k,false,tolerated!=false)
            {FromExtendedPractice=true,InterruptionTolerated=tolerated};
    }
}

namespace CopperPlay;

// Deltas are later switch minus earlier switch on the same observation clock.
// These are measurements of the alternatives, never a label for the target.
public sealed record TimingContrast(int Edge,int Through,double FirstGap,double ConfirmationGap)
{
    public bool? LaterHigher=>FirstGap>=.025 && ConfirmationGap>=.025 ? true :
        FirstGap<=-.025 && ConfirmationGap<=-.025 ? false : null;
}

internal sealed partial class StateModels
{
    // Move one boundary only. Keep the order, every other change and any
    // release tail fixed. A one-field pulse cannot be shortened on both sides.
    internal static IEnumerable<(int Edge,string Early,string Late)> TimingPairs(string target)
    {
        for(int i=2;i+1<target.Length;i++)
        {
            if(target[i]==target[i-1] || target[i-2]!=target[i-1] || target[i]!=target[i+1]) continue;
            yield return (i,target[..(i-1)]+target[i]+target[i..],target[..i]+target[i-1]+target[(i+1)..]);
        }
    }
}

public sealed partial class ContrastTransfer
{
    // One study owns a single fork and one observation schedule per length.
    // Store readings, not classifications relative to a different clock.
    Dictionary<string,(double First,double Last)>? delayed;

    TransitionPractice CompareTiming(TransitionPractice practice,string target,int budget,
        Func<InputSegment[],int[],EncounterSample[]> sample,CancellationToken cancel)
    {
        if(models.Inconsistent || models.Samples.Any(s=>s.Code==target)) return practice;
        var unknown=practice.Trials.Where(t=>t.Outcome.Status=="unknown").Select(t=>Code(t.Plan)).ToHashSet();
        bool? Label(string code)
        {
            foreach(var s in models.Samples)
                if(s.Code==code) return s.Lower;
            return null;
        }
        // Prefer a measured disagreement. If one side could not be
        // classified, compare both sides directly on the delayed clock.
        var pairs=StateModels.TimingPairs(target).Select(pair=>
        {
            var a=Label(pair.Early);
            var b=Label(pair.Late);
            int rank=a!=null && b!=null ? (a!=b ? 1 : 0) :
                unknown.Contains(pair.Early) || unknown.Contains(pair.Late) ? 2 : 0;
            return (pair,rank);
        }).Where(x=>x.rank>0).OrderBy(x=>x.rank);
        var selected=pairs.FirstOrDefault();
        if(selected.rank==0) return practice;

        List<TransitionTrial> trials=[..practice.Trials];
        List<TimingContrast> contrasts=[];
        for(int shift=1;shift<=2;shift++)
        {
            cancel.ThrowIfCancellationRequested();
            // The input prefix changes before Through on both arms.
            // Continue the final state, including any neutral tail.
            string Extend(string s)=>s.PadRight(Through+shift,s[^1]);
            string early=Extend(selected.pair.Early),late=Extend(selected.pair.Late);
            int Cost(string code)=>delayed?.ContainsKey(code)==true ? 0 : 1;
            if(Cost(early)+Cost(late)>budget) break;
            (double First,double Last)? ReadArm(string code)
            {
                if(delayed!=null && delayed.TryGetValue(code,out var known)) return known;
                var deadlines=ExtendedDeadlines(shift);
                var plan=TransitionPlans.Plan(code.PadRight(deadlines[^1],'-'),high,low);
                budget--;
                var path=sample(TransitionPlans.Copy(plan),[..deadlines]);
                cancel.ThrowIfCancellationRequested();
                bool valid=ValidExtension(path) && path[^2]?.Pace is >=0 and <=1 && path[^1]?.Pace is >=0 and <=1;
                trials.Add(new(plan,new(valid ? "paired" : "unknown")) {Fresh=true,ExtendedThrough=code.Length});
                if(!valid) return null;
                return (delayed??=[])[code]=(path[^2].Pace!.Value,path[^1].Pace!.Value);
            }
            if(ReadArm(early) is not {} a || ReadArm(late) is not {} b) break;
            contrasts.Add(new(selected.pair.Edge,Through+shift,b.First-a.First,b.Last-a.Last));
        }
        return practice with {Trials=trials.ToArray(),DelayedTiming=contrasts.ToArray()};
    }
}

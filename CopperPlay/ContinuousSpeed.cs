namespace CopperPlay;

public sealed record SpeedBatch(int InitialFields,int BestFields,int Attempts,int Improvements,bool Exhausted);

public sealed partial class PracticeJournal
{
    // One separate speed record keeps all four independently learned routes available.
    sealed record SearchState(RouteStep[] Best,int Next);
    SearchState? speed;

    static int Length(RouteStep[] steps)=>steps.Sum(s=>Duration(s.Move));

    IEnumerable<PracticeEdit> Edits(RouteStep[] route)
    {
        int last=LastActive(route);
        for(int back=0;back<=last;back++) yield return new(back);
        for(int back=0;back<=last;back++)
        {
            int length=Duration(route[last-back].Move);
            if(length>=8) yield return new(back,Trim:Math.Max(1,length/4));
            for(int i=0;i<winners.Count;i++)
            {
                if(winners[i].Confirmations==0 || LastActive(winners[i].Steps)<back) continue;
                if(last-back+1<route.Length) yield return new(back,2,i,back);
            }
            if(length>4) yield return new(back,Trim:1);
        }
    }

    /// <summary>Recheck the seed, then spend at most budget edits on strict speed gains.
    /// The host must reset verification at the origin and retain verified prefix snapshots.</summary>
    public SpeedBatch? OptimizeSpeed(PlanningBoundary start,int budget,
        Func<PlanningBoundary,InputSegment[],RouteObservation> probe,
        Func<PlanningBoundary,InputSegment[],RouteObservation> verify,
        CancellationToken cancel=default)
    {
        if(budget is <1 or >256) throw new ArgumentOutOfRangeException(nameof(budget));
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(verify);
        cancel.ThrowIfCancellationRequested();
        if(start==null || !start.Valid() || start.Scope!=scope || !At(origin,start)) return null;
        var seed=winners.Where(w=>w.Confirmations>0).MinBy(w=>Length(w.Steps));
        var state=speed;
        if(seed!=null && (state==null || Length(seed.Steps)<Length(state.Best)))
            state=new(seed.Steps,0);
        if(state==null) return null;

        // Isolate ConfirmRoute's bookkeeping from the original route collection.
        var scratch=new PracticeJournal(scope,objective,origin,step,margin,controls);
        if(!scratch.ConfirmRoute(start,state.Best,PracticeResult.Completed,(b,m)=>{
            cancel.ThrowIfCancellationRequested();
            var observation=verify(b,m);
            cancel.ThrowIfCancellationRequested();
            return observation;
        })) return null;
        speed=state;
        int initial=Length(state.Best),attempts=0,gains=0;
        var edits=Edits(state.Best).ToArray();
        while(attempts<budget && state.Next<edits.Length)
        {
            cancel.ThrowIfCancellationRequested();
            scratch.winners.Clear();
            scratch.winners.AddRange(winners);
            scratch.winners.Add(new(state.Best,1));
            var result=scratch.TryShortcut(start,winners.Count,edits[state.Next],probe,verify,cancel);
            attempts++;
            if(result==null) state=state with {Next=state.Next+1};
            else
            {
                state=new(result.Steps,0);
                gains++;
                edits=Edits(state.Best).ToArray();
            }
            speed=state;
        }
        return new(initial,Length(state.Best),attempts,gains,state.Next>=edits.Length);
    }

    public RouteStep[]? SpeedRecord()=>speed?.Best.Select(s=>
        new RouteStep(TransitionPlans.Copy(s.Move),s.End)).ToArray();
}

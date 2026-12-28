namespace CopperPlay;

public enum PracticeResult { Unknown, Loss, Completed }
public sealed record RouteStep(InputSegment[] Move, string End);
public sealed record RouteObservation(PlanningBoundary End, PracticeResult Result);

public sealed partial class PracticeJournal
{
    // Keep up to four distinct routes. A stored path is only a proposal for a fresh private replay.
    sealed record Winner(RouteStep[] Steps,int Confirmations);
    readonly List<Winner> winners=[];
    public int RouteConfirmations=>winners.Sum(x=>x.Confirmations);
    public int RouteCount=>winners.Count;

    public static PracticeResult Classify(bool confirmedGoal,bool confirmedLoss)=>
        confirmedGoal==confirmedLoss ? PracticeResult.Unknown :
        confirmedGoal ? PracticeResult.Completed : PracticeResult.Loss;

    bool ValidRoute(RouteStep[]? steps)=>steps is {Length:>0 and <=512} &&
        steps.All(x=>x!=null && GameMemoryScope.Valid(x.End) &&
            InputMacro.Valid(x.Move,controls,8,120) && x.Move.All(m=>m.X==0 && m.Y==0)) &&
        steps.SkipLast(1).All(x=>Duration(x.Move)>=4) &&
        (long)origin.Field+steps.Sum(x=>x.Move.Sum(p=>p.Fields))<=int.MaxValue;

    public bool ConfirmRoute(PlanningBoundary start, RouteStep[] steps, PracticeResult observed,
        Func<PlanningBoundary,InputSegment[],RouteObservation> replay)
    {
        if(observed!=PracticeResult.Completed || start==null || !start.Valid() ||
            start.Scope!=scope || !At(origin,start) || !ValidRoute(steps)) return false;
        var copy=steps.Select(x=>new RouteStep(TransitionPlans.Copy(x.Move),x.End)).ToArray();
        var cursor=start;
        for(int i=0;i<copy.Length;i++)
        {
            var step=copy[i];
            var request=TransitionPlans.Copy(step.Move);
            var expected=cursor with {State=step.End,Fields=cursor.Fields+step.Move.Sum(p=>p.Fields)};
            var result=replay(cursor,request);
            if(result==null || result.End!=expected || !TransitionPlans.Unchanged(step.Move,request) ||
                result.Result!=(i==copy.Length-1?PracticeResult.Completed:PracticeResult.Unknown)) return false;
            cursor=expected;
        }
        int index=winners.FindIndex(x=>x.Steps.Length==copy.Length &&
            x.Steps.Zip(copy).All(p=>p.First.End==p.Second.End &&
                TransitionPlans.Unchanged(p.First.Move,p.Second.Move)));
        if(speed!=null && (index<0 || winners[index].Confirmations==0)) speed=speed with {Next=0};
        if(index>=0) winners[index]=new(copy,Math.Min(1000000,winners[index].Confirmations+1));
        else if(winners.Count<4) winners.Add(new(copy,1));
        else
        {
            int stale=winners.FindIndex(x=>x.Confirmations==0);
            if(stale>=0) winners[stale]=new(copy,1);
        }
        return true;
    }

    public bool RecheckRoute(PlanningBoundary start,Func<PlanningBoundary,InputSegment[],RouteObservation> replay,
        int index=0)
    {
        if(index<0 || index>=winners.Count || start==null || !start.Valid() ||
            start.Scope!=scope || !At(origin,start)) return false;
        if(ConfirmRoute(start,winners[index].Steps,PracticeResult.Completed,replay)) return true;
        if(speed!=null) speed=speed with {Next=0};
        winners[index]=winners[index] with {Confirmations=0};
        return false;
    }
}

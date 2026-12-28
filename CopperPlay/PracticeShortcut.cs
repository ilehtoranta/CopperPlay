namespace CopperPlay;

/// <summary>Zero-based offsets back from the final active move. Without a donor,
/// remove the window or shorten its first move by Trim fields.</summary>
public sealed record PracticeEdit(int Back,int Remove=1,int? Donor=null,int DonorBack=0,int Trim=0);
public sealed record PracticeImprovement(int OriginalFields,int Fields,RouteStep[] Steps);

public sealed partial class PracticeJournal
{
    static int Duration(InputSegment[] move)=>move.Sum(s=>s.Fields);
    static int LastActive(RouteStep[] route)=>Array.FindLastIndex(route,s=>s.Move.Any(m=>m.Held.Length>0));

    static InputSegment[] Cut(InputSegment[] move,int fields)
    {
        List<InputSegment> output=[];
        foreach(var m in move)
        {
            if(fields<=0) break;
            output.Add(m with {Fields=Math.Min(fields,m.Fields),Held=[..m.Held]});
            fields-=m.Fields;
        }
        return output.ToArray();
    }

    /// <summary>Try one bounded speed improvement. Probe must restore the exact supplied
    /// checkpoint. Verify independently from the origin. Neither callback may operate
    /// on the live game. A completed probe can stop inside its final macro.</summary>
    public PracticeImprovement? TryShortcut(PlanningBoundary start,int index,PracticeEdit edit,
        Func<PlanningBoundary,InputSegment[],RouteObservation> probe,
        Func<PlanningBoundary,InputSegment[],RouteObservation> verify,
        CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        Winner? Get(int i)=>i>=0 && i<winners.Count && winners[i].Confirmations>0 ? winners[i] : null;
        if(start==null || !start.Valid() || start.Scope!=scope || !At(origin,start) ||
            Get(index) is not {} source || edit==null || edit.Back is <0 or >511 ||
            edit.Remove is <1 or >8 || edit.DonorBack is <0 or >511 || edit.Trim is <0 or >120)
            return null;
        var route=source.Steps;
        int at=LastActive(route)-edit.Back;
        if(at<0 || at+edit.Remove>route.Length) return null;
        var moves=route.Select(s=>s.Move).ToList();
        moves.RemoveRange(at,edit.Remove);
        if(edit.Donor is int donor)
        {
            if(edit.Trim!=0 || donor==index || Get(donor) is not {} other) return null;
            int pos=LastActive(other.Steps)-edit.DonorBack;
            if(pos<0) return null;
            var move=other.Steps[pos].Move;
            if(edit.Remove==1 && TransitionPlans.Unchanged(move,route[at].Move)) return null;
            moves.Insert(at,move);
        }
        else if(edit.Trim>0)
        {
            int length=Duration(route[at].Move)-edit.Trim;
            if(edit.Remove!=1 || length<4) return null;
            moves.Insert(at,Cut(route[at].Move,length));
        }

        int original=route.Sum(x=>Duration(x.Move));
        int prefix=route.Take(at).Sum(x=>Duration(x.Move));
        var cursor=start with {Fields=start.Fields+prefix,State=at==0?start.State:route[at-1].End};
        List<RouteStep> steps=[..route.Take(at)];
        // Keep the remaining observation window even when a deletion shortened the inputs.
        for(int i=at;steps.Count<512;i++)
        {
            cancel.ThrowIfCancellationRequested();
            int left=start.Fields+original-1-cursor.Fields;
            if(left<1) return null;
            InputSegment[] move=i<moves.Count ? moves[i] : [new([],Math.Min(left,120),0,0)];
            if(Duration(move)>left) move=Cut(move,left);
            var request=TransitionPlans.Copy(move);
            var s=probe(cursor,request);
            cancel.ThrowIfCancellationRequested();
            if(s?.End==null || !s.End.Valid() || !TransitionPlans.Unchanged(move,request) ||
                s.End.Scope!=start.Scope || s.End.Revision!=start.Revision ||
                s.Result is not (PracticeResult.Unknown or PracticeResult.Completed)) return null;
            int elapsed=s.End.Fields-cursor.Fields;
            if(elapsed<1 || elapsed>Duration(move) ||
                ((elapsed<4 || elapsed!=Duration(move)) && s.Result!=PracticeResult.Completed)) return null;
            steps.Add(new(Cut(move,elapsed),s.End.State));
            cursor=s.End;
            if(s.Result!=PracticeResult.Completed) continue;
            var candidate=steps.ToArray();
            if(!ConfirmRoute(start,candidate,PracticeResult.Completed,(b,m)=>{
                cancel.ThrowIfCancellationRequested();
                var result=verify(b,m);
                cancel.ThrowIfCancellationRequested();
                return result;
            })) return null;
            return new(original,cursor.Fields-start.Fields,
                candidate.Select(x=>new RouteStep(TransitionPlans.Copy(x.Move),x.End)).ToArray());
        }
        return null;
    }
}

namespace CopperPlay;

// Reconstruct the plan from archived facts on the selected route. A different
// sibling never inherits the plan, and a rewind needs no mutable undo log.
public sealed record Subgoal(int Origin, string Control, string Target, string Effect,
    string? Claim, int Attempts, int? Reached);

public sealed record RoutePlan(Subgoal? Pending, Subgoal? Milestone, int StepsSinceChange, int Advances);

public sealed partial class EpisodeSearch<T>
{
    private const int Horizon=6;

    public RoutePlan Plan(int index)
    {
        if((uint)index>=Positions.Count) throw new ArgumentOutOfRangeException(nameof(index));
        return Plans(index)[index];
    }

    private RoutePlan[] Plans(int last)
    {
        var plans=new RoutePlan[last+1];
        plans[0]=new(null,null,0,0);
        for(int i=1;i<=last;i++)
        {
            var n=Positions[i];
            var parent=Positions[n.Parent];
            var prior=plans[n.Parent];
            var a=n.Action!;
            if(n.Review!=null || n.Result.SceneChange)
            {
                plans[i]=plans[0];
                continue;
            }
            if(a.RestoresControl) { plans[i]=prior; continue; }

            var pending=prior.Pending;
            var proposal=parent.Advice.FirstOrDefault(h=>h.Control==a.Control && h.Target==a.Target &&
                h.Effect!="response" && (h.Timing==null || h.Timing==a.Timing));
            if(proposal!=null && (pending==null || pending.Control!=a.Control ||
                pending.Target!=a.Target || pending.Effect!=proposal.Effect))
                pending=new(n.Parent,a.Control,a.Target,proposal.Effect,proposal.Objective,0,null);

            bool test=pending!=null && pending.Control==a.Control && pending.Target==a.Target;
            if(test) pending=pending! with {Attempts=pending.Attempts+1};
            bool reached=test && n.Effects.Contains(pending!.Effect);
            var milestone=prior.Milestone;
            // Keep the most recent distinct causal step. Repeating the
            // same effect at the same target cannot renew the entire budget.
            bool change=n.Effects.Length>0 && (milestone==null ||
                milestone.Control!=a.Control || milestone.Target!=a.Target || !n.Effects.Contains(milestone.Effect));
            if(reached)
            {
                milestone=pending! with {Reached=i};
                pending=null;
            }
            else if(change)
                milestone=new(n.Parent,a.Control,a.Target,n.Effects[0],null,1,i);
            if(pending!=null && (pending.Attempts>=2 || n.Depth-Positions[pending.Origin].Depth>=Horizon))
                pending=null;
            plans[i]=new(pending,milestone,change ? 0 : prior.StepsSinceChange+1,
                prior.Advances+(change ? 1 : 0));
        }
        return plans;
    }
}

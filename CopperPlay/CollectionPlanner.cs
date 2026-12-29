namespace CopperPlay;

// Each candidate is a full input sequence from the same exact checkpoint.
// Counts are independently verified pickups in that trial, not points or
// cumulative progress from other branches. Locations may be incomplete.
public sealed record CollectionTrial(string Origin,string Trace,StrategicRisk Risk,
    int Pickups,PixelPoint[] Confirmed,long NewPixels);
public sealed record CollectionPlan(InputSegment[] Inputs,CollectionTrial Replay,int Simulations);
public sealed record CollectionTarget(PixelPoint Position,PickupSite? Item);

public static class CollectionPlanner
{
    // Unknown territory remains a search objective when the checklist is
    // empty. The host can exclude already tried or unsafe frontier points.
    public static CollectionTarget? Next(MapArea area,PixelPoint from,string? kind=null,
        IReadOnlySet<PixelPoint>? excluded=null)
    {
        bool Available(PixelPoint p)=>excluded?.Contains(p)!=true;
        var item=area.Items.Route(from,kind).FirstOrDefault(s=>Available(s.Position));
        if(item!=null) return new(item.Position,item);
        int size=area.CellSize;
        PixelPoint Center(PixelPoint cell)=>new(checked(cell.X*size+size/2),checked(cell.Y*size+size/2));
        long Distance(PixelPoint p)=>Math.Abs((long)from.X-p.X)+Math.Abs((long)from.Y-p.Y);
        var cells=area.Cells.Select(c=>c.Cell).ToHashSet();
        IEnumerable<PixelPoint> Edges()
        {
            foreach(var (x,y) in cells)
                foreach(var other in new PixelPoint[]{new(x-1,y),new(x+1,y),new(x,y-1),new(x,y+1)})
                    if(!cells.Contains(other)) yield return Center(other);
        }
        var next=area.Frontiers().Where(f=>!f.Visible).Select(f=>Center(f.Toward))
            .Where(Available).MinBy(Distance)??Edges().Where(Available).MinBy(Distance);
        return next==null ? null : new(next,null);
    }

    // A verified plan is a proposal. Commit only after matching the host
    // checkpoint. The final simulation is reserved for an independent replay.
    public static CollectionPlan? Search(string origin,IReadOnlySet<string> controls,
        IEnumerable<InputSegment[]> proposals,int simulations,int maxFields,
        Func<InputSegment[],CollectionTrial> simulate,PixelPoint? target=null,
        CancellationToken cancel=default)
    {
        if(string.IsNullOrWhiteSpace(origin) || simulations<2 || maxFields<1)
            throw new ArgumentException("Expected a checkpoint and a replay budget.");
        int used=0;
        CollectionTrial Run(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            var inputs=TransitionPlans.Copy(plan);
            var result=simulate(inputs);
            used++;
            cancel.ThrowIfCancellationRequested();
            if(!TransitionPlans.Unchanged(plan,inputs) || result==null || result.Origin!=origin ||
                string.IsNullOrWhiteSpace(result.Trace) || result.Pickups<0 || result.NewPixels<0 ||
                result.Confirmed==null || result.Confirmed.Any(p=>p==null) ||
                result.Confirmed.Length>result.Pickups || result.Confirmed.Distinct().Count()!=result.Confirmed.Length)
                throw new InvalidDataException("Invalid collection trial.");
            return result with { Confirmed=[..result.Confirmed] };
        }

        InputSegment[]? best=null;
        CollectionTrial? winner=null;
        var high=(0,false,0L,int.MinValue);
        foreach(var proposal in proposals.Take(simulations-1))
        {
            if(!InputMacro.Valid(proposal,controls,InputMacro.MaxSegments,maxFields))
                throw new ArgumentException("Invalid collection input.");
            var trial=Run(proposal);
            if(trial.Risk!=StrategicRisk.Safe || trial.Pickups==0 && trial.NewPixels==0) continue;
            var score=(trial.Pickups,target!=null && trial.Confirmed.Contains(target),
                trial.NewPixels,-proposal.Sum(s=>s.Fields));
            if(score.CompareTo(high)<=0) continue;
            high=score;
            best=TransitionPlans.Copy(proposal);
            winner=trial;
        }
        if(best==null || winner==null) return null;
        var replay=Run(best);
        if(!replay.Confirmed.SequenceEqual(winner.Confirmed) ||
            (replay with { Confirmed=winner.Confirmed })!=winner)
            throw new InvalidDataException("Collection replay diverged.");
        return new(best,replay,used);
    }
}

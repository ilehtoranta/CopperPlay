namespace CopperPlay;

// All points are in the current raster. Offset connects views of the same map.
// Landmarks remain hypotheses, even when a route reaches their approach cell.
public sealed record SpatialPlan(string Map,string Target,PixelPoint Offset,PixelPoint Origin,
    PixelPoint Drift,PixelPoint Goal,PixelPoint? Barrier,PixelPoint[] Stages)
{
    public static SpatialPlan? Create(string map,string target,PixelPoint offset,PixelPoint drift,
        PixelPoint goal,PixelPoint origin,OpenRoute? route)
    {
        if(route==null) return null;
        var stages=route.Waypoints.Where(p=>!Exploration.Nearby(origin,p,3)).ToList();
        if(route.TargetCellReached && !route.Truncated && !stages.Contains(goal)) stages.Add(goal);
        if(stages.Count==0 && route.DirectObstruction is {} wall) stages.Add(wall);
        return stages.Count==0 ? null : new(map,target,offset,origin,drift,goal,route.DirectObstruction,[..stages]);
    }

    internal static double Distance(PixelPoint a,PixelPoint b)
    {
        double x=(double)a.X-b.X,y=(double)a.Y-b.Y;
        return Math.Sqrt(x*x+y*y);
    }

    // Score the displacement relative to the omitted input, not natural drift.
    // A changed obstacle merits a new survey but is not proof of passage.
    public double Gain(WorldChange change)
    {
        double gain=0;
        if(change.Actual is {} a && change.Omitted is {} b)
            gain=Math.Clamp((Distance(b,Stages[0])-Distance(a,Stages[0]))/12,-1,1);
        if(Barrier!=null && change.Edit!=null && Exploration.Nearby(Barrier,change.Edit,12)) gain+=.5;
        return gain;
    }
}

public sealed partial class RouteMap
{
    public SpatialPlan? Synthesize(View view,string target,PixelPoint origin,PixelPoint drift,
        IReadOnlyList<ObjectiveCandidate> candidates,SpatialPlan? previous=null)
    {
        PixelPoint Local(PixelPoint p)=>new(p.X+previous!.Offset.X-view.Offset.X,p.Y+previous.Offset.Y-view.Offset.Y);
        bool retain=previous!=null && previous.Map==view.Map &&
            Exploration.Nearby(Local(previous.Origin),origin,48) && !Exploration.Nearby(Local(previous.Goal),origin,8);
        // Prefer continuing an observed approach, but allow another destination
        // when the landmark vanishes or its approach becomes unreachable.
        foreach(var c in candidates.OrderByDescending(c=>retain && Exploration.Nearby(Local(previous!.Goal),c.Position,16))
            .ThenByDescending(c=>(long)(c.Approach.X-origin.X)*drift.X+(long)(c.Approach.Y-origin.Y)*drift.Y>0))
        {
            if(Exploration.Nearby(c.Position,origin,8)) continue;
            var route=Plan(origin,c.Approach)?.Open;
            if(SpatialPlan.Create(view.Map,target,view.Offset,drift,c.Position,origin,route) is {} plan)
                return plan;
        }
        return null;
    }
}

public sealed record WorldChange(PixelPoint? Actual,PixelPoint? Omitted,PixelPoint? Edit)
{
    public bool Paired => Actual!=null && Omitted!=null;
}

// Accumulate only delayed, unmasked, camera-aligned residuals. Reject diffuse
// regions rather than averaging unrelated changes into an imaginary object.
public sealed class ChangeRegions
{
    private sealed class Region
    {
        private readonly HashSet<(int X,int Y)> points=[];
        private bool overflow;
        public void Add(int u,int v)
        {
            if(points.Count>=4096) overflow=true;
            else points.Add((u,v));
        }
        public void Intersect(Region other)
        {
            overflow|=other.overflow;
            points.IntersectWith(other.points);
        }
        public PixelPoint? Centre(int minimum,PixelPoint? origin)
        {
            if(overflow || points.Count<minimum) return null;
            int count=0,left=int.MaxValue,top=int.MaxValue,right=0,bottom=0;
            long x=0,y=0;
            foreach(var (u,v) in points)
            {
                if(origin!=null && (Math.Abs((long)origin.X-u)>80 || Math.Abs((long)origin.Y-v)>80)) continue;
                count++; x+=u; y+=v;
                left=Math.Min(left,u); top=Math.Min(top,v); right=Math.Max(right,u); bottom=Math.Max(bottom,v);
            }
            return count>=minimum && right-left<=48 && bottom-top<=48
                ? new((int)(x/count),(int)(y/count)) : null;
        }
    }
    private readonly Region actual=new(),omitted=new(),edit=new();
    public void Add(int x,int y,int initial,int mid,int end,int controlMid,int controlEnd)
    {
        if(mid==end && controlMid==controlEnd)
        {
            if(end!=controlEnd) edit.Add(x,y);
            return;
        }
        if(end==controlEnd) return;
        if(controlEnd==initial) actual.Add(x,y);
        if(end==initial) omitted.Add(x,y);
    }
    // Intersect before computing centres. Omitting the first input may also
    // change a distant display panel that the second omission leaves intact.
    public void Intersect(ChangeRegions other)
    {
        actual.Intersect(other.actual);
        omitted.Intersect(other.omitted);
        edit.Intersect(other.edit);
    }
    public WorldChange Read(bool motion,bool structure,PixelPoint? origin=null)
    {
        var a=actual.Centre(4,origin);
        var b=omitted.Centre(4,origin);
        bool paired=motion && a!=null && b!=null && !Exploration.Nearby(a,b,1);
        return new(paired ? a : null,paired ? b : null,structure ? edit.Centre(16,origin) : null);
    }
}

public sealed record OutcomeModel(int Trials,int Localized,double ExpectedGain,double RepeatPenalty);

public sealed partial class EpisodeSearch<T>
{
    public SpatialPlan? Focus(int index,string target) =>
        Positions[index].Routes.FirstOrDefault(r=>r.Target==target);

    public double Progress(int index)
    {
        var n=Positions[index];
        return n.Action!=null && n.Result.Change is {} change && !n.Result.SceneChange &&
            n.Review==null && !n.Action.RestoresControl && n.Effects.Length>0
            ? Focus(n.Parent,n.Action.Target)?.Gain(change) ?? 0 : 0;
    }

    private static bool Similar(SpatialPlan a,SpatialPlan b) =>
        a.Map==b.Map && Math.Sign(a.Drift.X)==Math.Sign(b.Drift.X) &&
        Math.Sign(a.Drift.Y)==Math.Sign(b.Drift.Y) &&
        Math.Abs((long)a.Origin.X+a.Offset.X-b.Origin.X-b.Offset.X)<=48 &&
        Math.Abs((long)a.Origin.Y+a.Offset.Y-b.Origin.Y-b.Offset.Y)<=48;

    public OutcomeModel Forecast(int index,Experiment<T> action) =>
        Forecast(index,action,Positions.Skip(1).Where(n=>n.Action!.Control==action.Control));

    private OutcomeModel Forecast(int index,Experiment<T> action,IEnumerable<Position<T>> history)
    {
        var plan=Focus(index,action.Target);
        if(action.RestoresControl) return new(0,0,0,0);
        if(plan==null)
        {
            // A menu can alternate between two responsive selections while
            // no object is visible. Penalize only a repeated exact pair on
            // this route. A different target or timing is a new experiment.
            Experiment<T>? latest=null,next=null;
            int repeats=0,length=0;
            for(int p=index;p>0 && length<8;p=Positions[p].Parent)
            {
                var step=Positions[p];
                if(step.Result.SceneChange || step.Review!=null || step.Effects.Length>0) break;
                if(step.Action!.RestoresControl) continue;
                if(length>=2 && SameIntent(next!,action) && SameIntent(step.Action,latest!)) repeats++;
                latest??=step.Action;
                next=step.Action;
                length++;
            }
            return new(0,0,0,Math.Min(6,3*repeats));
        }
        int trials=0,localized=0;
        double total=0;
        foreach(var n in history)
        {
            var a=n.Action!;
            if(a.RestoresControl || a.Timing!=action.Timing || n.Result.SceneChange || n.Review!=null ||
                Focus(n.Parent,a.Target) is not {} prior || !Similar(plan,prior)) continue;
            trials++;
            if(n.Result.Change is not {} c || n.Effects.Length==0) continue;
            PixelPoint? Translate(PixelPoint? point) => point==null ? null :
                new(point.X-prior.Origin.X+plan.Origin.X,point.Y-prior.Origin.Y+plan.Origin.Y);
            if(c.Actual==null && c.Edit==null) continue;
            localized++;
            total+=plan.Gain(new(Translate(c.Actual),Translate(c.Omitted),Translate(c.Edit)));
        }

        // Repeating a failed action after the same preceding input is stronger
        // evidence than a lone miss. Recovery steps are transparent to this test.
        double penalty=0;
        string? previous=null;
        for(int p=index,steps=0;p>0 && steps<8;p=Positions[p].Parent)
        {
            var n=Positions[p];
            if(n.Result.SceneChange || n.Review!=null || Progress(p)>.2) break;
            if(n.Action!.RestoresControl) continue;
            steps++;
            previous??=n.Action.Control;
            if(n.Action.Control!=action.Control || n.Action.Timing!=action.Timing ||
                Focus(n.Parent,n.Action.Target) is not {} past || !Similar(plan,past)) continue;
            int k=n.Parent;
            while(k>0 && Positions[k].Action!.RestoresControl) k=Positions[k].Parent;
            penalty+=k>0 && Positions[k].Action!.Control==previous ? 3 : 1;
        }
        return new(trials,localized,total/(trials+1),Math.Min(6,penalty));
    }
}

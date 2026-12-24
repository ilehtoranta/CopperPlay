namespace CopperPlay;

// Dense comparisons keep their original foreground IDs. Only continue a
// measured identity from the previous observation. A missing position
// cannot seed another match, and a fragment cannot create a new identity.
public static class TrackContinuity
{
    static bool Same(ObjectTrack a,ObjectTrack b)=>a.Color==b.Color && a.X==b.X && a.Y==b.Y &&
        a.Width==b.Width && a.Height==b.Height && a.Area==b.Area;

    static double Cost(ObjectTrack a,ObjectTrack b,double elapsed)
    {
        if(a.Color!=b.Color || a.Missing!=0 || b.Missing!=0 || a.Samples<2 ||
           a.Area>3L*b.Area || b.Area>3L*a.Area) return double.PositiveInfinity;
        double sx=(double)b.Width/a.Width,sy=(double)b.Height/a.Height;
        double fill=b.Area/(a.Area*sx*sy);
        if(sx/sy is <.62 or >1.62 || fill is <.65 or >1.55 ||
           System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>6) return double.PositiveInfinity;
        double x=b.X-a.X,y=b.Y-a.Y;
        double dx=x-a.Dx*elapsed,dy=y-a.Dy*elapsed;
        double rx=Math.Clamp(a.Width*.4,4,16),ry=Math.Clamp(a.Height*.4,4,16);
        // Permit a pause as well as a constant-velocity continuation.
        double Error(double u,double v)=>Math.Max(Math.Abs(u)/rx,Math.Abs(v)/ry);
        double error=Math.Min(Error(dx,dy),Error(x,y));
        if(Math.Max(a.Width,a.Height)>4*Math.Min(a.Width,a.Height))
        {
            if(Math.Abs(dx)>4 || Math.Abs(dy)>2)
                if(Math.Abs(x)>2 || Math.Abs(y)>1) return double.PositiveInfinity;
        }
        return error<=1 ? error+.25*Math.Abs(Math.Log(sx/sy))+.25*Math.Abs(Math.Log(fill))
            : double.PositiveInfinity;
    }

    public static void Extend(EncounterSample[] path,IReadOnlyList<ObjectTrack[]> detections,int[] times)
    {
        if(path.Length!=detections.Count || times.Length!=path.Length ||
           times.Where((t,i)=>t<1 || i>0 && t<=times[i-1]).Any()) throw new ArgumentException();
        var original=path.Select(s=>s.Additional.Length).ToArray();
        for(int i=1;i<path.Length;i++)
        {
            var current=path[i];
            var prior=path[i-1].Objects.Concat(path[i-1].Additional).Where(o=>o.Missing==0).ToArray();
            var measured=current.Objects.Concat(current.Additional).Where(o=>o.Missing==0).ToArray();
            var elapsed=(times[i]-times[i-1])/(double)(times[i-1]-(i>1?times[i-2]:0));
            List<(ObjectTrack old,ObjectTrack part,double cost)> options=[];
            foreach(var b in detections[i].Skip(64))
            {
                if(b.Id!=0 || measured.Any(o=>Same(o,b))) continue;
                foreach(var a in prior)
                {
                    double cost=Cost(a,b,elapsed);
                    if(double.IsFinite(cost)) options.Add((a,b,cost));
                }
            }
            List<ObjectTrack> extra=[];
            foreach(var (a,b,cost) in options)
            {
                if(measured.Any(o=>o.Id==a.Id) ||
                   options.Count(m=>(m.old.Id==a.Id || m.part==b) && m.cost<=cost+.2)!=1) continue;
                extra.Add(b with {Id=a.Id,Samples=a.Samples+1,FirstColor=a.FirstColor??a.Color,
                    PreviousColor=a.PreviousColor,Dx=b.X-a.X,Dy=b.Y-a.Y});
            }
            if(extra.Count>0) path[i]=current with {Additional=[..current.Additional,..extra]};
        }

        // Do not turn a single unconfirmed fragment into a contact. Require
        // another measured continuation or a compatible foreground return.
        for(int i=1;i<path.Length;i++)
        {
            var frame=path[i];
            if(frame.Additional.Length==original[i]) continue;
            bool Confirmed(ObjectTrack o)
            {
                if(path[i-1].Additional.Skip(original[i-1]).Any(a=>a.Id==o.Id)) return true;
                if(i+1==path.Length) return false;
                var next=path[i+1];
                double dt=(times[i+1]-times[i])/(double)(times[i]-times[i-1]);
                return next.Objects.Concat(next.Additional).Any(b=>b.Id==o.Id && double.IsFinite(Cost(o,b,dt)));
            }
            path[i]=frame with {Additional=frame.Additional.Where((o,j)=>j<original[i] || Confirmed(o)).ToArray()};
        }
    }
}
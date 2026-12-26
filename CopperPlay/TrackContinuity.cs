namespace CopperPlay;

// Dense comparisons keep their original foreground IDs. Only continue a
// measured identity from the previous observation. A missing position
// cannot seed another match, and a fragment cannot create a new identity.
public static partial class TrackContinuity
{
    static bool Same(ObjectTrack a,ObjectTrack b)=>a.Color==b.Color && a.X==b.X && a.Y==b.Y &&
        a.Width==b.Width && a.Height==b.Height && a.Area==b.Area;

    static double Cost(ObjectTrack a,ObjectTrack b,double elapsed)
    {
        if(a.Color!=b.Color || a.Missing!=0 || b.Missing!=0 || a.Samples<2 ||
           a.Area>3L*b.Area || b.Area>3L*a.Area) return double.PositiveInfinity;
        double sx=(double)b.Width/a.Width,sy=(double)b.Height/a.Height;
        double fill=b.Area/(a.Area*sx*sy);
        bool horizontal=a.Width>=a.Height;
        bool strip=b.RecoveryOnly && Math.Max(a.Width,a.Height)>4*Math.Min(a.Width,a.Height);
        // A one-pixel change in thickness can dominate the aspect ratio
        // of a thin region. Require stable length and consistent fill.
        if(strip && ((horizontal ? sx : sy) is <.75 or >1.33 ||
                     (horizontal ? sy : sx) is <.5 or >2)) return double.PositiveInfinity;
        if((!strip && (sx/sy is <.62 or >1.62)) || fill is <.65 or >1.55 ||
           System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>6) return double.PositiveInfinity;
        double x=b.X-a.X,y=b.Y-a.Y;
        double dx=x-a.Dx*elapsed,dy=y-a.Dy*elapsed;
        double rx=Math.Clamp(a.Width*.4,4,16),ry=Math.Clamp(a.Height*.4,4,16);
        // Permit a pause as well as a constant-velocity continuation.
        double Error(double u,double v)=>Math.Max(Math.Abs(u)/rx,Math.Abs(v)/ry);
        double error=Math.Min(Error(dx,dy),Error(x,y));
        if(strip)
        {
            // Compare corresponding ends as well as centres when a
            // segment grows or shrinks. Keep the cross-axis gate tight.
            double shift=Math.Abs((horizontal ? b.Width-a.Width : b.Height-a.Height)*.5);
            bool Aligned(double u,double v)
            {
                double along=Math.Abs(horizontal ? u : v);
                return Math.Abs(horizontal ? v : u)<=2 &&
                    (along<=4 || Math.Abs(along-shift)<=2);
            }
            if(!Aligned(dx,dy) && !Aligned(x,y)) return double.PositiveInfinity;
        }
        else if(Math.Max(a.Width,a.Height)>4*Math.Min(a.Width,a.Height))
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
        for(int i=0;i<path.Length;i++)
            path[i]=path[i] with {ClearanceDetections=detections[i]};
        if(detections.Any(frame=>frame.Any(o=>o.Regions!=null)))
            detections=detections.Select(frame=>frame.Select(o=>o.WithoutRegions()).ToArray()).ToArray();
        var original=path.Select(s=>s.Additional.Length).ToArray();
        for(int i=1;i<path.Length;i++)
        {
            var current=path[i];
            var prior=path[i-1].Objects.Concat(path[i-1].Additional).Where(o=>o.Missing==0).ToArray();
            var measured=current.Objects.Concat(current.Additional).Where(o=>o.Missing==0).ToArray();
            var elapsed=(times[i]-times[i-1])/(double)(times[i-1]-(i>1?times[i-2]:0));
            List<(ObjectTrack old,ObjectTrack part,double cost,bool high)> options=[];
            var frame=detections[i];
            for(int rank=0;rank<frame.Length;rank++)
            {
                var b=frame[rank];
                if(b.Id!=0 || b.Detached || measured.Any(o=>Same(o,b))) continue;
                foreach(var a in prior)
                {
                    double cost=Cost(a,b,elapsed);
                    if(!double.IsFinite(cost)) continue;
                    options.Add((a,b,cost,rank<64 && !b.RecoveryOnly));
                }
            }
            // High-ranked detections already failed ordinary association.
            // Accept a stationary repeat or require a measured return on
            // the next sample. Neither case bridges an unobserved frame.
            bool Corroborated(ObjectTrack a,ObjectTrack b)
            {
                if(a.Samples<3) return false;
                bool extended=path[i-1].Additional.Skip(original[i-1]).Contains(a);
                bool stationary=Same(a,b) && a.Shape==b.Shape;
                if(i+1==path.Length) return stationary && extended;
                var next=path[i+1];
                var back=next.Objects.Concat(next.Additional.Take(original[i+1]))
                    .FirstOrDefault(t=>t.Continues(a));
                if(back==null)
                    return stationary && (extended ||
                        detections[i+1].Count(o=>!o.Detached && Same(o,b) && o.Shape==b.Shape)==1 &&
                        !next.Objects.Concat(next.Additional).Any(o=>o.Missing==0 && Same(o,b)));

                if(back.Samples<a.Samples || !extended && back.Samples==a.Samples ||
                   back.Color!=b.Color) return false;
                // The returning assignment must support the intermediate
                // geometry and position, including along a thin object's
                // narrow axis. Interpolation only rejects raw detections.
                double fraction=(times[i]-times[i-1])/(double)(times[i+1]-times[i-1]);
                bool Between(int x,int y,int z,int span)=>
                    Math.Abs(y-(x+fraction*(z-x)))<=Math.Clamp(span*.15,1.5,4);
                return Between(a.X,b.X,back.X,b.Width) && Between(a.Y,b.Y,back.Y,b.Height) &&
                    Between(a.Width,b.Width,back.Width,b.Width) &&
                    Between(a.Height,b.Height,back.Height,b.Height) &&
                    Math.Abs(b.Area-back.Area)<=back.Area*.35 &&
                    System.Numerics.BitOperations.PopCount((uint)(b.Shape^back.Shape))<=4;
            }
            List<ObjectTrack> extra=[];
            foreach(var (a,b,cost,high) in options)
            {
                if(measured.Any(o=>o.Id==a.Id) ||
                   options.Count(m=>(m.old.Id==a.Id || m.part==b) && m.cost<=cost+.2)!=1 ||
                   high && !Corroborated(a,b)) continue;
                extra.Add(b with {Id=a.Id,RecoveryOnly=false,Samples=a.Samples+1,FirstColor=a.FirstColor??a.Color,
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
                var back=next.Objects.Concat(next.Additional).FirstOrDefault(b=>b.Id==o.Id && b.Missing==0);
                if(back==null) return false;
                // The next recovered measurement already passed the mutual
                // match using its raw segment class before assignment.
                if(next.Additional.Skip(original[i+1]).Contains(back)) return true;
                if(!double.IsFinite(Cost(o,back,dt))) return false;

                // One-frame recovery between two established observations:
                // reject an isolated change in thickness on repeated thin
                // components, where similar parallel strips can alias.
                var prior=path[i-1].Objects.Concat(path[i-1].Additional)
                    .First(a=>a.Id==o.Id && a.Missing==0);
                bool Stable(int first,int current,int last)=>
                    first!=last || Math.Abs(first-current)<=first*.2;
                return Stable(prior.Width,o.Width,back.Width) && Stable(prior.Height,o.Height,back.Height);
            }
            path[i]=frame with {Additional=frame.Additional.Where((o,j)=>j<original[i] || Confirmed(o)).ToArray()};
        }
        ContinueMotion(path,detections,times);
        ResolveOcclusions(path,detections,times,original);
        RecoverMoving(path,detections,times,original);
    }
}

namespace CopperPlay;

public static partial class TrackContinuity
{
    // Match a measured exit to an unassigned run after the live tracker
    // has expired. Time is measured in fields, not observation indices.
    static void RecoverMoving(EncounterSample[] path,IReadOnlyList<ObjectTrack[]> detections,
        int[] times,int[] original)
    {
        if(path.Length<13) return;
        var seen=path.Select(s=>s.Objects.Concat(s.Additional).Where(t=>t.Missing==0).ToArray()).ToArray();
        Dictionary<int,int> last=[];
        for(int i=0;i<seen.Length;i++)
            foreach(var o in seen[i]) last[o.Id]=i;

        static bool Similar(ObjectTrack a,ObjectTrack b)
        {
            if(a.Color!=b.Color || a.Shape==0 || b.Shape==0) return false;
            double x=(double)b.Width/a.Width,y=(double)b.Height/a.Height;
            return x is >=.8 and <=1.25 && y is >=.8 and <=1.25 &&
                b.Area/(a.Area*x*y) is >=.8 and <=1.25 &&
                System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))<=3;
        }
        static bool Near(ObjectTrack a,ObjectTrack b)=>a.Color==b.Color &&
            Math.Abs(a.X-b.X)<=Math.Clamp(a.Width*.5,5,24) &&
            Math.Abs(a.Y-b.Y)<=Math.Clamp(a.Height*.5,5,24) &&
            b.Width>=a.Width*.55 && b.Width<=a.Width*1.8 &&
            b.Height>=a.Height*.5 && b.Height<=a.Height*2;

        ObjectTrack? Anchor(int k,int id)=>path[k].Objects.Concat(path[k].Additional.Take(original[k]))
            .FirstOrDefault(t=>t.Id==id && t.Missing==0 && !t.Detached);
        var runs=new List<(ObjectTrack Old,int Start,List<ObjectTrack> Parts)>();
        for(int i=2;i+10<path.Length;i++)
        foreach(var a in seen[i])
        {
            if(a.Samples<4 || last[a.Id]!=i || Anchor(i,a.Id)==null ||
               Anchor(i-2,a.Id) is not {} p || Anchor(i-1,a.Id) is not {} q ||
               !Similar(a,p) || !Similar(a,q) || seen[i].Any(o=>o.Id!=a.Id && Near(a,o))) continue;
            double dx=a.X-p.X,dy=a.Y-p.Y;
            if(dx*dx+dy*dy<4) continue;
            double dt=times[i]-times[i-2];
            bool Fits(ObjectTrack b,int k)
            {
                double ratio=(times[k]-times[i])/dt;
                return Math.Abs(b.X-a.X-ratio*dx)<=Math.Clamp(a.Width*.2,2,6) &&
                    Math.Abs(b.Y-a.Y-ratio*dy)<=Math.Clamp(a.Height*.2,2,6);
            }
            if(!Fits(q,i-1) || (q.X-p.X)*dx+(q.Y-p.Y)*dy<0 ||
               (a.X-q.X)*dx+(a.Y-q.Y)*dy<0) continue;
            var fit=new MotionFit(a,dx,dy,times[i],dt);
            // Preserve a supported uniform continuation. Broader hypotheses
            // still compete with every candidate in the original search.
            for(int pass=0;pass<2;pass++)
            {
                bool adaptive=pass==1;
                List<ObjectTrack> parts=[];
                int start=0;
                bool departed=false;
                for(int k=i+1;k<path.Length;k++)
                {
                    if(parts.Count==0 && k-i>25) break;
                    ObjectTrack? b=null;
                    bool ambiguous=false;
                    foreach(var o in detections[k])
                    {
                        if(!(Similar(a,o) && Fits(o,k)) &&
                           !(adaptive && fit.Plausible(o,times[k]))) continue;
                        if(b!=null) {ambiguous=true;break;}
                        b=o;
                    }
                    if(ambiguous) break;
                    if(b==null)
                    {
                        if(parts.Count!=0)
                        {
                            departed=adaptive && detections[k].Any(t=>Near(parts[^1],t));
                            break;
                        }
                        continue;
                    }
                    if(k-i<8 || b.Detached || b.Id!=0 || b.Missing!=0 ||
                       seen[k].Any(t=>Near(b,t)) || detections[k].Any(t=>!Same(b,t) && Near(b,t))) break;
                    if(parts.Count==0) start=k;
                    else
                    {
                        var prev=parts[^1];
                        double delta=(times[k]-times[k-1])/dt;
                        if(!adaptive && (Math.Abs(b.X-prev.X-delta*dx)>2 || Math.Abs(b.Y-prev.Y-delta*dy)>2) ||
                           (b.X-prev.X)*dx+(b.Y-prev.Y)*dy<0) break;
                    }
                    parts.Add(b);
                }
                if(parts.Count<3) continue;
                var first=parts[0];var end=parts[^1];
                double ux=end.X-first.X,uy=end.Y-first.Y;
                double scale=(times[start+parts.Count-1]-times[start])/dt;
                if(dx*ux+dy*uy<=0) continue;
                if(adaptive)
                {
                    if(departed || !fit.Predicts(parts,times,start))
                    {
                        int n=fit.ExitLength(parts,times,start);
                        if(n==0) continue;
                        parts.RemoveRange(n,parts.Count-n);
                    }
                }
                else if(Math.Abs(ux-scale*dx)>2 || Math.Abs(uy-scale*dy)>2) continue;
                runs.Add((a,start,parts));
                break;
            }
        }
        foreach(var (a,start,parts) in runs)
        {
            // Reject both claims if any part of their runs overlaps.
            if(runs.Any(r=>r.Old.Id!=a.Id && r.Parts.Where((t,n)=>
                r.Start+n>=start && r.Start+n<start+parts.Count && Same(t,parts[r.Start+n-start])).Any())) continue;
            for(int n=0;n<parts.Count;n++)
            {
                var b=parts[n];var prev=parts[Math.Max(0,n-1)];
                var measured=b with {Id=a.Id,RecoveryOnly=false,Samples=a.Samples+n+1,
                    FirstColor=a.FirstColor??a.Color,PreviousColor=a.PreviousColor,
                    Dx=b.X-prev.X,Dy=b.Y-prev.Y};
                var frame=path[start+n];
                path[start+n]=frame with {Additional=[..frame.Additional,measured]};
            }
        }
    }
}

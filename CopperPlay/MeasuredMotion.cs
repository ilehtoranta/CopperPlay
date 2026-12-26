namespace CopperPlay;

public static partial class TrackContinuity
{
    // A parallel fragment outside the strip length gate cannot explain
    // the same observation. Require a clear gap and a stable full-length
    // measurement. Overlaps and similar-length neighbours still veto it.
    static bool SeparateFragment(ObjectTrack anchor,ObjectTrack match,ObjectTrack other)
    {
        bool horizontal=anchor.Width>anchor.Height;
        int Length(ObjectTrack o)=>horizontal ? o.Width : o.Height;
        int Depth(ObjectTrack o)=>horizontal ? o.Height : o.Width;
        int Across(ObjectTrack o)=>horizontal ? o.Y : o.X;
        int length=Length(anchor);
        if(length<=4*Depth(anchor) || Length(match)<.9*length || Length(match)>1.1*length ||
           Length(other)>=.8*Math.Min(length,Length(match)) || other.Detached) return false;
        int Start(ObjectTrack o)=>Across(o)-(Depth(o)-1)/2;
        return Start(match)+Depth(match)<Start(other) || Start(other)+Depth(other)<Start(match);
    }

    // Match a short sequence of raw measurements after ordinary tracking
    // stopped. A repeated display is evidence of position but not a new
    // velocity estimate. Never generate a position from the prediction.
    static void ContinueMotion(EncounterSample[] path,IReadOnlyList<ObjectTrack[]> detections,int[] times)
    {
        if(path.Length<5) return;
        var frames=path.Select(s=>s.Objects.Concat(s.Additional).Where(o=>o.Missing==0).ToList()).ToArray();
        var counts=frames.Select(s=>s.Count).ToArray();
        for(int i=3;i<path.Length;i++)
        {
            var current=frames[i];
            var byColor=detections[i].ToLookup(o=>o.Color);
            var options=new List<(ObjectTrack Track,ObjectTrack Part,double Cost)>();
            foreach(var a in frames[i-1])
            {
                if(a.Samples<4 || a.Detached) continue;
                var prev=frames[i-2].Find(o=>o.Continues(a));
                var old=frames[i-3].Find(o=>o.Continues(a));
                if(prev==null || old==null || prev.Color!=a.Color || old.Color!=a.Color) continue;
                bool paused=Same(a,prev);
                var from=paused ? old : prev;
                int k=paused ? i-2 : i-1;
                double ratio=(double)(times[i]-times[i-1])/(times[k]-times[k-1]);
                double dx=(a.X-from.X)*ratio,dy=(a.Y-from.Y)*ratio;
                foreach(var b in byColor[a.Color])
                {
                    if(b.Id!=0 || b.Detached || b.Missing!=0) continue;
                    double sx=(double)b.Width/a.Width,sy=(double)b.Height/a.Height;
                    double fill=b.Area/(a.Area*sx*sy);
                    if(sx is <.5 or >2 || sy is <.5 or >2 || fill is <.7 or >1.43 ||
                       System.Numerics.BitOperations.PopCount((uint)(a.Shape^b.Shape))>4) continue;
                    // Thin components may expand across the short axis.
                    bool strip=Math.Max(a.Width,a.Height)>4*Math.Min(a.Width,a.Height);
                    if(strip ? (a.Width>a.Height?sx:sy) is <.8 or >1.25 :
                       sx is <.72 or >1.4 || sy is <.72 or >1.4) continue;
                    double x=b.X-a.X,y=b.Y-a.Y;
                    double Error(double u,double v)=>Math.Max(Math.Abs(u)/Math.Clamp(a.Width*.24,3,18),
                        Math.Abs(v)/Math.Clamp(a.Height*.24,3,18));
                    double motion=Math.Min(Error(x,y),Math.Min(Error(x-dx,y-dy),Error(x-dx*.5,y-dy*.5)));
                    if(motion>1 || Math.Abs(x)>Math.Clamp(a.Width*.5,8,32) ||
                       Math.Abs(y)>Math.Clamp(a.Height*1.5,8,32)) continue;
                    options.Add((a,b,motion+.4*(Math.Abs(Math.Log(sx))+Math.Abs(Math.Log(sy))+Math.Abs(Math.Log(fill)))));
                }
            }
            foreach(var (a,b,cost) in options)
            {
                // Also veto plausible neighbours that failed the motion model.
                // Parallel features can follow different animation phases.
                bool Rival(ObjectTrack o)=>o.Color==a.Color && !Same(o,b) &&
                    Math.Abs(o.X-a.X)<=Math.Clamp(a.Width*.4,6,32) &&
                    Math.Abs(o.Y-a.Y)<=Math.Clamp(a.Height*.4,6,32) &&
                    o.Width>=a.Width*.55 && o.Width<=a.Width*1.8 &&
                    o.Height>=a.Height*.45 && o.Height<=a.Height*2.2 && !SeparateFragment(a,b,o);
                if(current.Exists(o=>o.Id==a.Id || Same(o,b)) || byColor[a.Color].Any(Rival) ||
                   options.Count(m=>(m.Track.Id==a.Id || Same(m.Part,b)) && m.Cost<=cost+.3)!=1) continue;
                current.Add(b with {Id=a.Id,RecoveryOnly=false,Samples=a.Samples+1,
                    FirstColor=a.FirstColor??a.Color,PreviousColor=a.PreviousColor,Dx=b.X-a.X,Dy=b.Y-a.Y});
            }
        }

        // Publish only contiguous runs with at least two distinct measured
        // positions. A conflicting foreground return invalidates the run.
        for(int i=3;i<frames.Length-1;i++)
        foreach(var first in frames[i].Skip(counts[i]))
        {
            if(frames[i-1].Skip(counts[i-1]).Any(o=>o.Id==first.Id)) continue;
            var last=first;
            int end=i+1;
            bool moved=false;
            for(;end<frames.Length;end++)
            {
                var next=frames[end].Skip(counts[end]).FirstOrDefault(o=>o.Id==first.Id);
                if(next==null) break;
                moved|=next.X!=last.X || next.Y!=last.Y;
                last=next;
            }
            if(!moved) continue;
            if(end<frames.Length && frames[end].Find(o=>o.Id==first.Id) is {} back &&
               !double.IsFinite(Cost(last,back,(double)(times[end]-times[end-1])/(times[end-1]-times[end-2])))) continue;
            for(int j=i;j<end;j++)
                path[j]=path[j] with {Additional=[..path[j].Additional,frames[j].First(o=>o.Id==first.Id)]};
        }
    }
}
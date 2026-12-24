namespace CopperPlay;

public static class EncounterProbe
{
    public const int Features=10+3*3*3;

    static double Gap(ObjectTrack a,ObjectTrack b)=>Math.Max(
        2d*Math.Abs(a.X-b.X)/(a.Width+b.Width),2d*Math.Abs(a.Y-b.Y)/(a.Height+b.Height));

    // Predict the closest approach from recent track motion. Sample a local
    // colour grid around the projected encounter, including its surroundings.
    public static Encounter? Find(VisualMemory view,int[] pixels,int width,int elapsed,double pace,double change)=>
        Candidates(view,pixels,width,elapsed,pace,change).FirstOrDefault();

    public static Encounter[] Candidates(VisualMemory view,int[] pixels,int width,int elapsed,double pace,double change)
    {
        if(width<=0 || pixels.Length==0 || pixels.Length%width!=0 || elapsed<=0 ||
           !double.IsFinite(pace) || pace<0 || pace>1 || !double.IsFinite(change) || Math.Abs(change)>1) return [];
        int height=pixels.Length/width;
        var objects=view.Objects.Where(o=>o.Missing==0 && o.Samples>=2 && o.Width>0 && o.Height>0)
            .OrderBy(o=>o.Color).ThenBy(o=>o.Id).ToArray();
        List<(double Time,Encounter Pair)> candidates=[];
        for(int i=0;i<objects.Length;i++)
        for(int j=i+1;j<objects.Length;j++)
        {
            var a=objects[i];var b=objects[j];
            if(Gap(a,b)<=1.2 || a.Color==b.Color && a.Area==b.Area) continue;
            double x=b.X-a.X,y=b.Y-a.Y,vx=b.Dx-a.Dx,vy=b.Dy-a.Dy;
            double speed=vx*vx+vy*vy;
            if(speed==0) continue;
            double t=-(x*vx+y*vy)/speed;
            if(t<=0 || t*elapsed>60 ||
               Math.Abs(x+t*vx)>.75*(a.Width+b.Width) || Math.Abs(y+t*vy)>.75*(a.Height+b.Height)) continue;
            int cx=(int)Math.Round((a.X+b.X+t*(a.Dx+b.Dx))/2);
            int cy=(int)Math.Round((a.Y+b.Y+t*(a.Dy+b.Dy))/2);
            if(cx<0 || cx>=width || cy<0 || cy>=height) continue;
            var context=new List<double>{pace,change,x/width,y/height,
                a.Dx*10d/elapsed/width,a.Dy*10d/elapsed/height,b.Dx*10d/elapsed/width,b.Dy*10d/elapsed/height,
                (a.Width+b.Width)/(double)width,(a.Height+b.Height)/(double)height};
            if(context.Any(v=>Math.Abs(v)>4)) continue;
            int radius=Math.Max(3,Math.Max(width,height)/12);
            for(int dy=-1;dy<=1;dy++)
            for(int dx=-1;dx<=1;dx++)
            {
                double r=0,g=0,blue=0;
                for(int u=-1;u<=1;u++)
                for(int v=-1;v<=1;v++)
                {
                    int colour=pixels[Math.Clamp(cy+dy*radius+v,0,height-1)*width+Math.Clamp(cx+dx*radius+u,0,width-1)];
                    r+=(colour>>16)&255;g+=(colour>>8)&255;blue+=colour&255;
                }
                context.AddRange([r/2295,g/2295,blue/2295]);
            }
            candidates.Add((t,new(a.Id,b.Id,a.Color,b.Color,context.ToArray())));
        }
        return candidates.OrderBy(c=>c.Time).Take(12).Select(c=>c.Pair).ToArray();
    }

    internal static double SweptGap(double px,double py,double x,double y)
    {
        double gap=Math.Max(Math.Abs(x),Math.Abs(y));
        double dx=px-x,dy=py-y;
        if(!double.IsFinite(dx+dy) || Math.Max(Math.Abs(dx),Math.Abs(dy))>4) return gap;
        // Minima of max(|x|,|y|) occur at endpoints or x=±y.
        double At(double t)=>t is >0 and <1 ? Math.Max(Math.Abs(x+t*dx),Math.Abs(y+t*dy)) : gap;
        return Math.Min(gap,Math.Min(At((y-x)/(dx-dy)),At((-y-x)/(dx+dy))));
    }

    // Match the time of closest approach on both paths. A missing track
    // cannot establish avoidance. Tracks can merge after an observed pass.
    static bool? Approach(Encounter pair,EncounterSample[] first,EncounterSample[] second)
    {
        // A fast pass may fall between samples. Test the relative motion
        // segment against the unit box in normalized track coordinates.
        // Never bridge a missing observation or a large association jump.
        (double X,double Y) Offset(EncounterSample s)
        {
            var a=s.Objects.FirstOrDefault(o=>o.Id==pair.First && o.Missing==0);
            var b=s.Objects.FirstOrDefault(o=>o.Id==pair.Second && o.Missing==0);
            if(a==null || b==null || (a.Color!=pair.ColourA && a.FirstColor!=pair.ColourA && a.PreviousColor!=pair.ColourA) ||
                (b.Color!=pair.ColourB && b.FirstColor!=pair.ColourB && b.PreviousColor!=pair.ColourB))
                return (double.NaN,double.NaN);
            return (2d*(a.X-b.X)/(a.Width+b.Width),2d*(a.Y-b.Y)/(a.Height+b.Height));
        }
        double Separation(EncounterSample[] path,int index)
        {
            var (x,y)=Offset(path[index]);
            double gap=Math.Max(Math.Abs(x),Math.Abs(y));
            if(index==0 || !double.IsFinite(gap)) return gap;
            var (px,py)=Offset(path[index-1]);
            return SweptGap(px,py,x,y);
        }
        for(int i=0;i<4;i++)
        {
            double x=Separation(first,i),y=Separation(second,i);
            if(!double.IsFinite(x) || !double.IsFinite(y)) return null;
            if(Math.Min(x,y)>1) continue;
            if(Math.Max(x,y)<1.25) return null;
            // Do not call a later observed overlap on the other route a bypass.
            var other=x<y ? second : first;
            for(int later=i+1;later<other.Length;later++)
                if(Separation(other,later)<=1) return null;
            return x<y;
        }
        return null;
    }

    public static int[] Deadlines(int n)
    {
        if(n is <3 or >60) throw new ArgumentOutOfRangeException(nameof(n));
        int recovery=Math.Clamp(n*2,36,120);
        return [n/3,2*n/3,n,n+recovery/4,n+recovery/2,n+recovery];
    }

    public static RouteEffect? Compare(string section,string source,Encounter pair,InputSegment proposed,
        InputSegment other,int remaining,Func<InputSegment[],int[],EncounterSample[]> rollout,
        CancellationToken token=default)
    {
        int n=proposed.Fields;
        if(pair.Context.Length!=Features || pair.Context.Any(v=>!double.IsFinite(v)) || pair.Context[0] is <0 or >1 ||
           n is <3 or >60 || n!=other.Fields || proposed.Held.Length==0 || other.Held.Length==0 ||
            !DemonstrationPolicy.Movable(proposed) || !DemonstrationPolicy.Movable(other) ||
            DemonstrationPolicy.Same(proposed,other)) return null;
        int[] times=Deadlines(n);
        int recovery=times[^1]-n;
        if(remaining<times[^1]) return null;
        EncounterSample[] Run(InputSegment a)
        {
            token.ThrowIfCancellationRequested();
            return rollout([a,new([],recovery,0,0)],[..times]);
        }
        var x=Run(proposed);
        var y=Run(other);
        token.ThrowIfCancellationRequested();
        if(x.Length!=times.Length || y.Length!=times.Length ||
           x.Concat(y).Any(s=>s.Pace is not double p || !double.IsFinite(p) || p<0 || p>1) ||
           !(Journey.Error(x[^1].Scene,y[^1].Scene)<=.065)) return null;
        var approach=Approach(pair,x,y);
        if(approach==null) return null;
        double[] Pace(EncounterSample[] s)=>s.Select(i=>i.Pace!.Value).ToArray();
        var a=Pace(x);var b=Pace(y);
        if(!approach.Value) { (a,b)=(b,a);(proposed,other)=(other,proposed); }
        double Mean(double[] values)=>SustainedPace.Measure(pair.Context[0],times,values).Mean;
        return new(section,source,pair.ColourA,pair.ColourB,pair.Context,proposed,other,
            a[2]-b[2],a[^1]-b[^1],Mean(a)-Mean(b));
    }
}

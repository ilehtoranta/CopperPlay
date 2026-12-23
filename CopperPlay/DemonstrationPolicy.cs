namespace CopperPlay;

// A frame describes the state AFTER the corresponding demonstration input.
// Donors are indices into the verified route, never new device commands.
public sealed record Correction(int At,int Perturbation,int Response,byte[] Observed,double Baseline,double Corrected);
public sealed record PolicyDecision(int Donor,double Error,bool Correcting);
public sealed record DemonstrationPolicy(string Route,int Start,byte[][] Frames,Correction[] Lessons,int[][]? Finish=null,
    PaceTrace? Pace=null,int Version=1)
{
    public PointerTarget[] Targets {get;init;}=[];
    public const int Width=32,Height=20,Size=Width*Height;
    public const int Trials=12;

    public const int FinishWidth=256,FinishHeight=160;
    public InputSegment? FollowThrough(PerformanceMemory route,int[] pixels,int elapsed)
    {
        if(Finish==null || elapsed>=InputMacro.MaxDuration || elapsed<0 ||
           route.Steps.Length-Start<4) return null;
        var last=route.Steps[^1].Input;
        if(!Movable(last) || !route.Steps[^3..].All(s=>Movable(s.Input) && Same(last,s.Input)) ||
           RouteRefinement.PreservesDetail(Finish[0],Finish[1],Finish[2],pixels,FinishWidth)) return null;
        return last with {Fields=Math.Min(last.Fields,InputMacro.MaxDuration-elapsed)};
    }

    public static byte[] Encode(int[] pixels,int width,int height)
    {
        if(width%Width!=0 || height%Height!=0 || width<=0 || height<=0 ||
            pixels.Length!=checked(width*height)) throw new ArgumentException();
        var result=new byte[Size];
        int w=width/Width,h=height/Height;
        for(int i=0;i<Size;i++)
        {
            long sum=0;
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int p=pixels[(i/Width*h+y)*width+i%Width*w+x];
                sum+=(p&255)+((p>>8)&255)+((p>>16)&255);
            }
            result[i]=(byte)(sum/(3*w*h));
        }
        return result;
    }

    public static double Distance(byte[] a,byte[] b)
    {
        if(a.Length!=Size || b.Length!=Size) throw new ArgumentException();
        double total=0;
        for(int i=0;i<Size;i++) total+=(a[i]-b[i])*(a[i]-b[i]);
        return Math.Sqrt(total/Size)/255;
    }

    public static bool Same(InputSegment a,InputSegment b)=>a.Held.Order().SequenceEqual(b.Held.Order());
    public static bool Movable(InputSegment a)=>a.X==0 && a.Y==0;

    public static int[] Controls(PerformanceMemory route,int start)=>route.Steps
        .Select((s,i)=>(s.Input,i)).Skip(start).Where(p=>Movable(p.Input))
        .GroupBy(p=>string.Join("+",p.Input.Held.Order())).OrderByDescending(g=>g.Count())
        .Take(4).Select(g=>g.First().i).ToArray();

    public static int[] Sites(PerformanceMemory route,int start)
    {
        var controls=Controls(route,start);
        if(controls.Length<2) return [];
        return Enumerable.Range(start,Math.Max(0,route.Steps.Length-start-4))
            .Where(i=>route.Steps[i].Input.Fields>=4 &&
                route.Steps[i..(i+4)].All(s=>Movable(s.Input)) &&
                controls.Any(c=>Same(route.Steps[c].Input,route.Steps[i].Input)) &&
                Same(route.Steps[i].Input,route.Steps[i+1].Input)).ToArray();
    }

    public static int[] TrainingSites(int[] sites)=>sites.Where((_,i)=>i%2==0)
        .Chunk(Math.Max(1,(sites.Length+2*Trials-1)/(2*Trials))).Select(g=>g[0]).Take(Trials).ToArray();

    // Nearest-neighbor imitation uses both appearance and recent change.
    // Exclude the current neighborhood when measuring transfer to a held-out state.
    public int? Imitate(byte[] previous,byte[] current,int exclude=-100)
    {
        var nearest=Enumerable.Range(1,Math.Max(0,Frames.Length-2))
            .Where(i=>Math.Abs(i+Start-exclude)>2)
            .Select(i=>(Index:i+Start+1,Error:Distance(Frames[i],current)+.5*Distance(Frames[i-1],previous)))
            .OrderBy(x=>x.Error).FirstOrDefault();
        return nearest.Index>0 && nearest.Error<=.14 ? nearest.Index : null;
    }

    // Estimate small image translations by projecting the residual onto
    // symmetric spatial gradients. Both axes are in thumbnail pixels.
    static (double X,double Y) Shift(byte[] reference,byte[] view)
    {
        double xx=0,yy=0,xy=0,xt=0,yt=0;
        for(int y=1;y<Height-1;y++)
        for(int x=1;x<Width-1;x++)
        {
            int k=y*Width+x;
            int dx=reference[k+1]-reference[k-1]+view[k+1]-view[k-1];
            int dy=reference[k+Width]-reference[k-Width]+view[k+Width]-view[k-Width];
            int dt=4*(reference[k]-view[k]);
            xx+=dx*dx;
            yy+=dy*dy;
            xy+=dx*dy;
            xt+=dx*dt;
            yt+=dy*dt;
        }
        double ridge=.01*(xx+yy)+1;
        xx+=ridge;
        yy+=ridge;
        double det=xx*yy-xy*xy;
        return ((xt*yy-yt*xy)/det,(yt*xx-xt*xy)/det);
    }

    int Trim(PerformanceMemory route,int next,byte[] previous,byte[] current)
    {
        var planned=route.Steps[next].Input;
        int local=next-1-Start;
        var now=Shift(Frames[local],current);
        var before=Shift(Frames[local-1],previous);
        static double Length((double X,double Y) v)=>Math.Sqrt(v.X*v.X+v.Y*v.Y);
        static double Dot((double X,double Y) a,(double X,double Y) b)=>a.X*b.X+a.Y*b.Y;
        double magnitude=Length(now);
        if(magnitude<.05 || magnitude>.5 || Length(before)<.05 ||
           Dot(now,before)<.8*magnitude*Length(before)) return next;

        // Only trim a short pulse. Require reciprocal experiments that
        // moved the image in opposite directions from the same baseline.
        int candidate=next;
        foreach(var lesson in Lessons)
        {
            var baseline=route.Steps[lesson.At].Input;
            if(lesson.Corrected>=.85*lesson.Baseline || planned.Fields*3>baseline.Fields ||
               !Movable(baseline) || !Same(planned,route.Steps[lesson.Perturbation].Input)) continue;
            var expected=Frames[lesson.At-Start];
            var effect=Shift(expected,lesson.Observed);
            if(Length(effect)<.01 || Dot(now,effect)<.8*magnitude*Length(effect)) continue;
            foreach(var inverse in Lessons)
            {
                if(inverse.At!=lesson.At || inverse.Response!=lesson.Perturbation ||
                   inverse.Perturbation!=lesson.Response || inverse.Corrected>=.85*inverse.Baseline) continue;
                var opposite=Shift(expected,inverse.Observed);
                if(Length(opposite)<.01 || Dot(effect,opposite)>-.8*Length(effect)*Length(opposite)) continue;
                if(candidate!=next && !Same(route.Steps[candidate].Input,baseline)) return next;
                candidate=lesson.At;
            }
        }
        return candidate;
    }

    public PolicyDecision? Decide(PerformanceMemory route,int next,byte[] current,InputSegment last,byte[]? previous=null)
    {
        int i=next-1;
        if(i<Start || next>=route.Steps.Length || !Movable(last) ||
           !Movable(route.Steps[next].Input)) return null;
        var target=Frames[i-Start];
        double error=Distance(target,current);
        if(error>.125)
        {
            // A short timing offset can put a transition on the opposite
            // side of the current hold. Require a matching pair nearby.
            if(previous==null) return null;
            int local=i-Start;
            bool matched=false;
            for(int j=Math.Max(1,local-4);j<=Math.Min(Frames.Length-1,local+4);j++)
                if(Distance(Frames[j],current)<.095 && Distance(Frames[j-1],previous)<.095)
                    matched=true;
            if(!matched) return null;
            return new(next,error,false);
        }
        int donor=next;
        double best=double.PositiveInfinity;
        foreach(var lesson in Lessons)
        {
            if(lesson.Corrected>=lesson.Baseline*.85 ||
                !Same(route.Steps[i].Input,route.Steps[lesson.At].Input) ||
                !Same(route.Steps[next].Input,route.Steps[lesson.At+1].Input) ||
                !Same(last,route.Steps[lesson.Perturbation].Input)) continue;
            var expected=Frames[lesson.At-Start];
            double appearance=Distance(expected,target);
            double scale=(double)last.Fields/route.Steps[lesson.At].Input.Fields;
            if(appearance>.12 || scale<.5 || scale>2) continue;
            double residual=0;
            for(int k=0;k<Size;k++)
            {
                double d=(current[k]-target[k])-(lesson.Observed[k]-expected[k]);
                residual+=d*d;
            }
            double distance=Math.Sqrt(residual/Size)/255;
            if(distance>.085) continue;
            double score=distance+appearance*.25+.02*Math.Abs(Math.Log(scale))+
                .015*lesson.Corrected/lesson.Baseline;
            if(score<best) (best,donor)=(score,lesson.Response);
        }
        // A truncated input can leave the picture between demonstration
        // samples. Transfer only a response independently confirmed at
        // separate sites with the same baseline and reciprocal controls.
        if(donor==next && previous==null && last.Fields<route.Steps[i].Input.Fields &&
           last.Fields*2>=route.Steps[i].Input.Fields && !Same(last,route.Steps[i].Input) &&
           Same(route.Steps[i].Input,route.Steps[next].Input))
        {
            int site=-1,response=-1;
            foreach(var l in Lessons)
            {
                if(l.Corrected>=l.Baseline*.85 || !Same(last,route.Steps[l.Perturbation].Input) ||
                   !Same(route.Steps[i].Input,route.Steps[l.At].Input) ||
                   !Lessons.Any(r=>r.At==l.At && r.Perturbation==l.Response &&
                       r.Response==l.Perturbation && r.Corrected<r.Baseline*.85)) continue;
                if(site<0) (site,response)=(l.At,l.Response);
                else if(!Same(route.Steps[response].Input,route.Steps[l.Response].Input))
                {
                    donor=next;
                    break;
                }
                else if(site!=l.At) donor=response;
            }
        }
        if(donor==next && previous!=null && i>Start && Lessons.Length>=2 &&
           error<.08 && Distance(Frames[i-Start-1],previous)<.08 && Same(last,route.Steps[i].Input))
            donor=Trim(route,next,previous,current);
        // For visual drift without an input error, accept imitation only if a
        // different two-picture context is substantially closer than the script.
        if(donor==next && previous!=null && i>Start && error>.04 && Same(last,route.Steps[i].Input) &&
           Imitate(previous,current,i) is int similar && Movable(route.Steps[similar].Input) &&
           !Same(route.Steps[similar].Input,route.Steps[next].Input))
        {
            double observed=Distance(Frames[similar-Start-1],current)+.5*Distance(Frames[similar-Start-2],previous);
            double scripted=error+.5*Distance(Frames[i-Start-1],previous);
            if(observed<.5*scripted && similar+1<route.Steps.Length &&
               Same(route.Steps[similar].Input,route.Steps[similar+1].Input)) donor=similar;
        }
        return new(donor,error,donor!=next);
    }
}

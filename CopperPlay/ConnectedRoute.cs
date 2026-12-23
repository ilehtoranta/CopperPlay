namespace CopperPlay;

public sealed record SectionPlan(int[] Durations,int[] Donors);
public sealed record PaceSample(MotionEstimate Motion,double? Gauge=null);
public sealed record RouteTrial(SectionResult Result,double FirstError,PaceSample[] Pace);

public static partial class RouteRefinement
{
    public const int Span=2*Width;

    public static IEnumerable<SectionPlan> Plans(PerformanceMemory route,int start)
    {
        var inputs=route.Steps[start..(start+Span)].Select(s=>s.Input).ToArray();
        int[] identity=Enumerable.Range(0,Span).ToArray();
        bool Different(int i,int j)=>!inputs[i].Held.Order().SequenceEqual(inputs[j].Held.Order());
        // Move a transition earlier or later. Every replacement comes from
        // this verified neighborhood, including neutral and combined inputs.
        var swaps=(from i in identity from j in new[]{i-1,i+1}
                   where j>=0 && j<Span && Different(i,j)
                   orderby inputs[i].Fields,Math.Abs(i-Width)
                   select (i,j)).ToArray();
        int[] shorter=inputs.Select(s=>s.Fields).ToArray();
        foreach(int offset in new[]{0,Width})
        {
            int longest=identity.Skip(offset).Take(Width).MaxBy(i=>shorter[i]);
            shorter[longest]-=Math.Max(1,shorter[longest]/8);
        }
        yield return new(shorter,identity);
        var left=swaps.Where(p=>p.i<Width).Take(2).ToArray();
        var right=swaps.Where(p=>p.i>=Width).Take(2).ToArray();
        foreach(var (i,j) in left.Concat(right))
        {
            var donors=identity.ToArray();
            donors[i]=j;
            yield return new(shorter,donors);
        }
        foreach(var a in left)
        foreach(var b in right)
        {
            var donors=identity.ToArray();
            donors[a.i]=a.j;
            donors[b.i]=b.j;
            yield return new(shorter,donors);
        }
        // Keep a conservative alternative if advancing both transitions loses the join.
        var mild=inputs.Select(s=>s.Fields).ToArray();
        for(int i=0;i<Span;i++) if(shorter[i]!=mild[i]) mild[i]--;
        if(!mild.SequenceEqual(shorter)) yield return new(mild,identity);
    }

    public static bool Connected(PerformanceMemory route,int[] windows,int start)=>
        windows.Contains(start) && windows.Contains(start+Width) &&
        route.Steps[start..(start+Span)].Select(s=>string.Join("+",s.Input.Held.Order())).Distinct().Skip(1).Any();

    // Global image error can hide a small new overlay. Look for high-contrast
    // details appearing on an otherwise unchanged, uniform background.
    public static bool PreservesDetail(int[] earlier,int[] previous,int[] finish,int[] candidate,int width)
    {
        if(width<=0 || finish.Length%width!=0 || earlier.Length!=finish.Length ||
           previous.Length!=finish.Length || candidate.Length!=finish.Length) throw new ArgumentException();
        int expected=0,matched=0;
        for(int y=0;y+8<=finish.Length/width;y+=8)
        for(int x=0;x+16<=width;x+=16)
        {
            int color=previous[y*width+x],stable=0,background=0,detail=0,same=0;
            for(int j=y;j<y+8;j++)
            for(int i=j*width+x;i<j*width+x+16;i++)
            {
                if(earlier[i]!=color || previous[i]!=color) continue;
                stable++;
                if(finish[i]==color) background++;
                else if(Distance(finish[i],color)>120)
                {
                    detail++;
                    if(Distance(finish[i],candidate[i])<60) same++;
                }
            }
            if(stable>=124 && background>=64 && detail>=6)
            {
                expected+=detail;
                matched+=same;
            }
        }
        return expected<20 || matched*2>=expected;

        static int Distance(int a,int b)=>Math.Abs((a&255)-(b&255))+
            Math.Abs(((a>>8)&255)-((b>>8)&255))+Math.Abs(((a>>16)&255)-((b>>16)&255));
    }

    public static double Sustained(PaceSample[] reference,PaceSample[] actual,int[] fields)
    {
        if(reference.Length<Span || actual.Length!=reference.Length || fields.Length!=reference.Length) throw new ArgumentException();
        double Section(int start)
        {
            double total=0,weight=0;
            int samples=0;
            for(int i=start;i<Math.Min(start+Width,fields.Length);i++)
            {
                var a=reference[i].Motion;
                var b=actual[i].Motion;
                double change;
                if(reference[i].Gauge is >0 and {} before && actual[i].Gauge is >=0 and {} after)
                    change=(after-before)/before;
                else if(a.Reliable && b.Reliable && !a.Scrolling && !b.Scrolling &&
                        a.Stability>=.25 && a.Speed>0)
                {
                    double alignment=(a.X*b.X+a.Y*b.Y)/Math.Max(.001,a.Speed*b.Speed);
                    change=b.Speed*b.Stability/(a.Speed*a.Stability)-1;
                    if(alignment<0) change=Math.Min(change,alignment);
                }
                else continue;
                samples++;
                weight+=fields[i];
                total+=fields[i]*Math.Clamp(change,-.5,.5);
            }
            return samples>=2 ? total/weight : 0;
        }
        double x=Section(0),y=Section(Width);
        double score=.7*Math.Min(x,y)+.3*Math.Max(x,y);
        if(fields.Length>Span)
        {
            // Penalize lost momentum after handing back to the untouched controls.
            score+=.5*Math.Min(0,Section(Span));
            if(reference[^1].Gauge is >0 and {} initial && actual[^1].Gauge is >=0 and {} end &&
                end<initial*.8) return -.5;
        }
        return score;
    }

    private static bool ConfirmMomentum(PaceSample[] reference,PaceSample[] actual)
    {
        if(reference.Length<Span+2) return false;
        int confirmed=0;
        for(int i=Span;i<reference.Length;i++)
        {
            var a=reference[i];
            var b=actual[i];
            if(a.Gauge is >0 and {} before && b.Gauge is >=0 and {} after)
            {
                if(after<.9*before) return false;
                confirmed++;
            }
            else if(a.Motion is {Reliable:true,Scrolling:false,Stability:>=.5,Speed:>0} x &&
                    b.Motion is {Reliable:true,Scrolling:false,Stability:>=.5} y)
            {
                if(y.Speed<.9*x.Speed || x.X*y.X+x.Y*y.Y<0) return false;
                confirmed++;
            }
        }
        return confirmed>=2;
    }

    public static RouteEdit? SearchConnected(PerformanceMemory route,string key,int start,RouteTrial baseline,
        Func<SectionPlan,RouteTrial> evaluate,CancellationToken cancel=default)
    {
        if(!Connected(route,Windows(route,0),start)) throw new ArgumentOutOfRangeException(nameof(start));
        var fields=route.Steps[start..(start+baseline.Pace.Length)].Select(s=>s.Input.Fields).ToArray();
        int original=fields.Take(Span).Sum();
        RouteEdit? best=null;
        double high=double.NegativeInfinity;
        foreach(var plan in Plans(route,start))
        {
            cancel.ThrowIfCancellationRequested();
            var trial=evaluate(plan);
            var r=trial.Result;
            if(!(trial.FirstError is >=0 and <=.16 && r.JoinError is >=0 and <=.16 &&
                 r.FollowError is >=0 and <=.16 && r.FinalError is >=0 and <=.12)) continue;
            double pace=Sustained(baseline.Pace,trial.Pace,fields);
            if(pace<-.12) continue;
            double gain=(original-plan.Durations.Sum())/(double)original;
            int changes=plan.Donors.Where((d,i)=>d!=i).Count();
            if(changes>0 && !ConfirmMomentum(baseline.Pace,trial.Pace)) continue;
            double score=gain+.3*pace-.015*changes-.08*(trial.FirstError+r.JoinError+r.FollowError+3*r.FinalError);
            if(score>high)
            {
                high=score;
                best=new(key,start,plan.Durations,r.Finish,plan.Donors);
            }
        }
        return best;
    }
}

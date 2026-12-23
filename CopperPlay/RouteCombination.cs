namespace CopperPlay;

public sealed record CombinedRoute(string First,string Second,InputSegment[] Plan,int Switch,
    double[] Join,double[] Target,InputSegment[] OriginalA,InputSegment[] OriginalB,int Saving)
{
    public int Fields=>Plan.Sum(p=>p.Fields);
}

public sealed partial class PartialProgress
{
    // Do not fill holes in sampled history by extending the previous input.
    private static InputSegment[]? Stretch(PaceAnchor[] route,int start,int end)
    {
        List<InputSegment> result=[];
        for(int i=start;i<end;i++)
        {
            var a=route[i];
            if(a.Input.X!=0 || a.Input.Y!=0 || a.Fields+a.Input.Fields!=route[i+1].Fields) return null;
            result.Add(a.Input);
        }
        return result.ToArray();
    }

    public CombinedRoute? Combine(string section,double[] picture,MotionModel? model=null,MotionTrace? trace=null)
    {
        var routes=Runs.Where(r=>r.Section==section)
            .Select(r=>(Run:r,Start:Match(r.Anchors,picture,model,trace))).Where(r=>r.Start>=0).ToArray();
        CombinedRoute? best=null;
        foreach(var (first,a) in routes)
        foreach(var (second,b) in routes)
        {
            if(first.Id==second.Id) continue;
            var x=first.Anchors;
            var y=second.Anchors;
            if(Distance(x[a].Picture,y[b].Picture)>.026) continue;
            for(int i=a+1;i<x.Length;i++)
            {
                int lead=x[i].Fields-x[a].Fields;
                if(lead>180) break;
                if(lead<12 || Distance(x[a].Picture,x[i].Picture)<.035) continue;
                int j=Match(y,x[i].Picture,model,model==null ? null : MotionTrace.Before(x,i));
                if(j<=b || y[j].Fields-y[b].Fields-lead<8 || y[j].Fields-y[b].Fields>3*lead ||
                    Distance(y[b].Picture,y[j].Picture)<.035) continue;
                for(int k=j+1;k<y.Length;k++)
                {
                    int tail=y[k].Fields-y[j].Fields;
                    if(lead+tail>240) break;
                    if(tail<12 || Distance(y[j].Picture,y[k].Picture)<.035 ||
                        Distance(y[b].Picture,y[k].Picture)<.035) continue;
                    int l=Match(x,y[k].Picture);
                    if(l<=i || x[l].Fields-x[i].Fields>3*tail ||
                        Distance(x[i].Picture,x[l].Picture)<.035 || Distance(x[a].Picture,x[l].Picture)<.035) continue;
                    int saving=Math.Min(x[l].Fields-x[i].Fields-tail,y[j].Fields-y[b].Fields-lead);
                    if(saving<8 || saving<=(best?.Saving??0) || i-a+k-j>InputMacro.MaxSegments) continue;
                    var left=Stretch(x,a,l);
                    var right=Stretch(y,b,k);
                    if(left==null || right==null) continue;
                    InputSegment[] plan=[..left.Take(i-a),..right.Skip(j-b)];
                    if(Equivalent(plan,left) || Equivalent(plan,right)) continue;
                    best=new(first.Id,second.Id,plan,lead,y[j].Picture,y[k].Picture,left,right,saving);
                }
            }
        }
        return best;
    }

    private static bool Equivalent(InputSegment[] plan,InputSegment[] other)
    {
        int i=0,left=other[0].Fields;
        foreach(var input in plan)
        {
            int remaining=input.Fields;
            while(remaining>0)
            {
                if(!ResponseMemory.Same(input,other[i])) return false;
                int take=Math.Min(left,remaining);
                remaining-=take;
                left-=take;
                if(left==0 && i+1<other.Length) left=other[++i].Fields;
                else if(left==0) left=int.MaxValue;
            }
        }
        return true;
    }

    // The donor switch can be early or late for the live state. Move only
    // that boundary and keep total elapsed time and the other inputs fixed.
    public static CombinedRoute? Refine(CombinedRoute route,InputSegment[] proposal,
        Func<InputSegment[],int[],double[][]> rollout,CancellationToken cancel=default)
    {
        if(Check(route,proposal,rollout,cancel)) return route;
        int elapsed=0;
        for(int i=0;i<route.Plan.Length-1;i++)
        {
            elapsed+=route.Plan[i].Fields;
            if(elapsed!=route.Switch) continue;
            var a=route.Plan[i];
            var b=route.Plan[i+1];
            if(ResponseMemory.Same(a,b)) break;
            int delta=Math.Max(1,Math.Min(a.Fields,b.Fields)/3);
            foreach(int d in new[]{-delta,delta})
            {
                if(a.Fields+d is <1 or >InputMacro.MaxDuration || b.Fields-d is <1 or >InputMacro.MaxDuration) continue;
                var plan=route.Plan.ToArray();
                plan[i]=a with {Fields=a.Fields+d};
                plan[i+1]=b with {Fields=b.Fields-d};
                var adjusted=route with {Plan=plan,Switch=route.Switch+d};
                if(Check(adjusted,proposal,rollout,cancel)) return adjusted;
            }
            break;
        }
        return null;
    }

    // Reproduce the join from the actual current state. Compare all four
    // futures at equal times, never by loading the donor's hidden state.
    public static bool Check(CombinedRoute route,InputSegment[] proposal,
        Func<InputSegment[],int[],double[][]> rollout,CancellationToken cancel=default)
    {
        if(proposal.Length==0 || proposal.Any(s=>s.X!=0 || s.Y!=0) || Equivalent(route.Plan,proposal)) return false;
        int horizon=route.Fields;
        double[][] Observe(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            List<InputSegment> inputs=[];
            int left=horizon;
            foreach(var input in plan)
            {
                int n=Math.Min(input.Fields,left);
                inputs.Add(input with {Fields=n});
                left-=n;
                if(left==0) break;
            }
            while(left>0)
            {
                int n=Math.Min(InputMacro.MaxDuration,left);
                inputs.Add(inputs[^1] with {Fields=n});
                left-=n;
            }
            var frames=rollout(inputs.ToArray(),[route.Switch,horizon]);
            if(frames.Length!=2) throw new InvalidDataException("Incomplete route comparison.");
            return frames;
        }
        var actual=Observe(route.Plan);
        double error=Distance(route.Target,actual[1]);
        if(!(Distance(route.Join,actual[0])<=.026 && error<=.026)) return false;
        foreach(var control in new[]{proposal,route.OriginalA,route.OriginalB})
            if(!(error+.004<Distance(route.Target,Observe(control)[1]))) return false;
        return true;
    }
}

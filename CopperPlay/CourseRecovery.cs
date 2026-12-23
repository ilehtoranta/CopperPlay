namespace CopperPlay;

// A two-hold edit always preserves total time. The second observation
// therefore has the same deadline for all the alternatives.
public sealed record CourseEdit(int At,int Donor,int Shift);
public sealed record CourseScore(double Error,int Delay,double Cost);
public static class CourseRecovery
{
    public const int Window=9;
    public const int Stride=4;

    public static IEnumerable<CourseEdit> Candidates(PerformanceMemory route,int at,int[] donors)
    {
        var a=route.Steps[at].Input;
        var b=route.Steps[at+1].Input;
        if(!DemonstrationPolicy.Movable(a) || !DemonstrationPolicy.Movable(b)) yield break;
        foreach(int donor in donors.Prepend(at).Distinct())
        {
            var c=route.Steps[donor].Input;
            if(!DemonstrationPolicy.Movable(c) || donor!=at && DemonstrationPolicy.Same(c,a)) continue;
            if(donor!=at) yield return new(at,donor,0);
            if(DemonstrationPolicy.Same(c,b)) continue;
            foreach(int shift in new[]{-Math.Max(1,a.Fields/4),Math.Max(1,b.Fields/4),-a.Fields*2/3}.Distinct())
                if(shift!=0 && a.Fields+shift is >0 and <=InputMacro.MaxDuration &&
                   b.Fields-shift is >0 and <=InputMacro.MaxDuration)
                    yield return new(at,donor,shift);
        }
    }

    public static InputSegment Input(PerformanceMemory route,int index,CourseEdit? edit)
    {
        var input=route.Steps[index].Input;
        if(edit==null) return input;
        if(index==edit.At) return input with {Held=route.Steps[edit.Donor].Input.Held,Fields=input.Fields+edit.Shift};
        return index==edit.At+1 ? input with {Fields=input.Fields-edit.Shift} : input;
    }

    // Never trade a growing delay for a more similar individual picture.
    public static CourseEdit? Select(PerformanceMemory route,int at,int[] donors,bool initial,
        Func<CourseEdit?,CourseScore> evaluate)
    {
        var baseline=evaluate(null);
        if(!initial && baseline.Cost<=.008) return null;
        CourseEdit? winner=null;
        double best=baseline.Cost;
        foreach(var edit in Candidates(route,at,donors))
        {
            var score=evaluate(edit);
            if(score.Cost+.001<best && score.Cost<baseline.Cost*.95 &&
                score.Delay<=baseline.Delay && score.Error<baseline.Error*1.1)
                (winner,best)=(edit,score.Cost);
        }
        return winner;
    }

    // Estimate lost progress from several ordered observations. A single
    // similar frame (or an unchanging scene) cannot establish a delay.
    public static CourseScore Evaluate(PerformanceMemory route,DemonstrationPolicy policy,int start,
        IReadOnlyList<byte[]> views,IReadOnlyList<long?>? readings=null)
    {
        int n=views.Count;
        if(n<3 || start<policy.Start || start+n>route.Steps.Length) throw new ArgumentException();
        double Distance(int i,int lag)=>DemonstrationPolicy.Distance(views[i],policy.Frames[start+i-policy.Start-lag]);
        double total=0,weight=0;
        for(int i=1;i<n;i++)
        {
            double w=(i+1)*route.Steps[start+i].Input.Fields;
            total+=w*Distance(i,0);
            weight+=w;
        }
        double error=total/weight;
        int first=Math.Max(1,n-5),delay=0;
        double best=Enumerable.Range(first,n-first).Average(i=>Distance(i,0));
        for(int lag=1;lag<=Math.Min(8,start+first-policy.Start);lag++)
        {
            double sum=0;
            int votes=0;
            for(int i=first;i<n;i++)
            {
                double d=Distance(i,lag);
                sum+=d;
                if(d+.003<Distance(i,0)) votes++;
            }
            double mean=sum/(n-first);
            if(votes<3 || mean>=best*.85) continue;
            best=mean;
            delay=route.Steps[(start+n-lag)..(start+n)].Sum(s=>s.Input.Fields);
        }
        // Penalize lost pace and abnormal freezes where the reference is moving.
        double expected=0,observed=0;
        for(int i=2;i<n;i++)
        {
            expected+=DemonstrationPolicy.Distance(policy.Frames[start+i-policy.Start],policy.Frames[start+i-1-policy.Start]);
            observed+=DemonstrationPolicy.Distance(views[i],views[i-1]);
        }
        double cost=error+.0007*delay+Math.Max(0,expected-observed)/(n-2)*.35;
        if(policy.Pace!=null && readings!=null)
        {
            if(readings.Count!=n) throw new ArgumentException("Expected one reading per observation.");
            int losses=0;
            double deficit=0;
            for(int i=1;i<n;i++)
            {
                double loss=policy.Pace.Deficit(start+i-policy.Start,readings[i]);
                if(loss>0) losses++;
                deficit+=loss;
            }
            if(losses>=2) cost+=.18*deficit/(n-1);
        }
        return new(error,delay,cost);
    }
}

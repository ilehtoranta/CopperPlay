namespace CopperPlay;

// A shift is a sustained departure from the current picture, not an outcome label.
public sealed record ChangeForecast(double Probability,int Sources,int LeadFields,
    InputSegment? SuccessfulExample,int FailedExamples)
{
    public bool Warn=>Sources>=2 && Probability>=.65;

    public InputSegment[] Feedback(InputSegment[] plan)
    {
        if(!Warn || plan.Any(p=>p.X!=0 || p.Y!=0)) return plan;
        int left=LeadFields/2;
        List<InputSegment> result=[];
        foreach(var part in plan)
        {
            if(left<=0) break;
            result.Add(part with {Fields=Math.Min(left,part.Fields)});
            left-=part.Fields;
        }
        return result.ToArray();
    }
}

public sealed class AnticipatoryControl
{
    public const int Lead=60;
    private sealed record Example(double[] Context,bool Shift,InputSegment Input,bool Success);
    private readonly List<Example[]> episodes=[];
    public double Threshold {get;}
    public double BaseRate {get;}

    // Sample by elapsed fields so different macro lengths share a time scale.
    private static double[]? Sample(IReadOnlyList<ControlTransition> steps,int boundary,int offset)
    {
        int i=offset<0 ? boundary-1 : boundary;
        int left=Math.Abs(offset);
        while(i>=0 && i<steps.Count)
        {
            var step=steps[i];
            int length=step.Input.Fields;
            if(left<=length)
            {
                double t=offset<0 ? 1-left/(double)length : left/(double)length;
                return step.Next.Select((v,k)=>step.State[k]+t*(v-step.State[k])).ToArray();
            }
            left-=length;
            i+=offset<0 ? -1 : 1;
        }
        return null;
    }

    private static double[] Context(double[] past,double[] middle,double[] now)=>
        [..now,..now.Select((v,i)=>v-middle[i]),..middle.Select((v,i)=>v-past[i])];

    private static double Distance(double[] a,double[] b)=>a.Length!=b.Length ?
        double.PositiveInfinity : ControlKnowledge.Change(a,b)/Math.Sqrt(a.Length);

    private static double? Departure(IReadOnlyList<ControlTransition> steps,int boundary)
    {
        if(boundary<1 || boundary>=steps.Count) return null;
        var near=Sample(steps,boundary,Lead);
        var far=Sample(steps,boundary,2*Lead);
        if(near==null || far==null) return null;
        var now=steps[boundary-1].Next;
        return Math.Min(Distance(now,near),Distance(now,far));
    }

    public AnticipatoryControl(TrajectoryControl model)
    {
        var samples=model.Runs.Select(run=>Enumerable.Range(1,run.Steps.Length).Select(i=>
        {
            var past=Sample(run.Steps,i,-Lead);
            var d=Departure(run.Steps,i);
            if(past==null || d==null) return null;
            return new {Features=Context(past,Sample(run.Steps,i,-Lead/2)!,run.Steps[i-1].Next),
                Distance=d.Value,run.Steps[i].Input,run.Success};
        }).Where(x=>x!=null).Select(x=>x!).ToArray()).ToArray();
        var distances=samples.SelectMany(r=>r).Select(x=>x.Distance).ToArray();
        if(distances.Length==0) return;
        Threshold=ControlKnowledge.Median(distances);
        foreach(var run in samples.Where(r=>r.Length>0))
            episodes.Add(run.Select(x=>new Example(x.Features,x.Distance>Threshold,x.Input,x.Success)).ToArray());
        BaseRate=episodes.Average(r=>r.Average(e=>e.Shift ? 1d : 0d));
    }

    public bool? ObservedShift(IReadOnlyList<ControlTransition> steps,int boundary)=>
        Departure(steps,boundary) is double d ? d>Threshold : null;

    public static double[]? Recent(IReadOnlyList<ControlTransition> history)
    {
        int n=history.Count;
        var past=Sample(history,n,-Lead);
        return past==null ? null : Context(past,Sample(history,n,-Lead/2)!,history[^1].Next);
    }

    public ChangeForecast? Predict(IReadOnlyList<ControlTransition> history)
    {
        var context=Recent(history);
        if(context==null || episodes.Count<2) return null;
        // Only the nearest analogue from each independent trajectory gets a vote.
        var matches=episodes.Select(run=>run.Select(e=>(Example:e,D:Distance(context,e.Context)))
            .MinBy(x=>x.D)).Where(x=>x.D<=.075).OrderBy(x=>x.D).Take(6).ToArray();
        if(matches.Length<2) return null;
        double mass=0,votes=0;
        foreach(var m in matches)
        {
            double weight=Math.Exp(-m.D/.03);
            mass+=weight;
            if(m.Example.Shift) votes+=weight;
        }
        if(mass<.5) return null;
        var example=matches.Select(x=>x.Example).FirstOrDefault(e=>e.Shift && e.Success &&
            e.Input.X==0 && e.Input.Y==0);
        return new((votes+BaseRate*.5)/(mass+.5),matches.Length,Lead,example?.Input,
            matches.Count(x=>x.Example.Shift && !x.Example.Success));
    }
}

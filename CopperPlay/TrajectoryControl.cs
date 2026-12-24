namespace CopperPlay;

// State contains a picture summary and its change since the preceding input.
public sealed record ControlTransition(double[] State,InputSegment Input,double[] Next);
public sealed record ControlTrajectory(string Id,bool Success,ControlTransition[] Steps);
public sealed record ControlPrediction(InputSegment Input,double[] ExpectedChange,double Outcome,
    double Uncertainty,int Successes,int Failures,bool MotionAdjusted=false);

public sealed class TrajectoryControl
{
    public const int Horizon=600;
    public EncounterMemory Encounters {get;init;}=new();
    public AdjustmentMemory Adjustments {get;init;}=new();
    public PaceMemory Pace {get;init;}=new();
    public PartialProgress Progress {get;init;}=new();
    public ResponseMemory Responses {get;init;}=new();
    public List<ControlTrajectory> Runs {get;init;}=[];

    public static double[] State(double[] current,double[]? previous)
    {
        if(previous!=null && previous.Length!=current.Length) throw new ArgumentException();
        return [..current,..current.Select((v,i)=>previous==null ? 0 : v-previous[i])];
    }

    public bool Learn(string id,bool success,IReadOnlyList<ControlTransition> history)
    {
        if(history.Count==0 || string.IsNullOrEmpty(id) || Runs.Any(r=>r.Id==id)) return false;
        int n=history.Count,fields=0;
        while(n>0 && fields<Horizon && history.Count-n<64)
        {
            var step=history[--n];
            if(step.Input.Fields<=0 || step.State.Length!=2*step.Next.Length || step.Next.Length==0 ||
                step.State.Concat(step.Next).Any(v=>!double.IsFinite(v))) throw new ArgumentException();
            fields+=step.Input.Fields;
        }
        Runs.Add(new(id,success,history.Skip(n).ToArray()));
        if(Runs.Count(r=>r.Success==success)>16) Runs.Remove(Runs.First(r=>r.Success==success));
        return true;
    }

    private static string Key(InputSegment a)=>System.Text.Json.JsonSerializer.Serialize(
        a with {Held=a.Held.Order(StringComparer.Ordinal).ToArray()});

    public ControlPrediction[] Predict(double[] state,MotionModel? motion=null,MotionTrace? trace=null)
    {
        var picture=state[..(state.Length/2)];
        // At most one vote per episode per action. Long runs cannot outvote
        // short runs merely by repeating an input.
        var samples=Runs.SelectMany(run=>
        {
            int age=0;
            return run.Steps.Reverse().Select(step=>
            {
                int delay=age;
                age+=step.Input.Fields;
                double distance=step.State.Length==state.Length ?
                    Math.Sqrt(step.State.Zip(state,(a,b)=>(a-b)*(a-b)).Average()) : double.PositiveInfinity;
                return new {Step=step,Distance=distance,Weight=Math.Exp(-delay/(Horizon/2d)-distance/.04),run.Success};
            }).Where(x=>x.Distance<=.10).GroupBy(x=>Key(x.Step.Input)).Select(g=>g.MaxBy(x=>x.Weight)!);
        });
        return samples.GroupBy(x=>Key(x.Step.Input)).Select(group=>
        {
            var nearest=group.OrderByDescending(x=>x.Weight).Take(8).ToArray();
            double mass=nearest.Sum(x=>x.Weight);
            double Weighted(Func<ControlTransition,double> f)=>nearest.Sum(x=>x.Weight*f(x.Step))/mass;
            // Shrink the predicted endpoint toward the current scene. With
            // few matches, a full displacement from another start overshoots.
            var delta=Enumerable.Range(0,state.Length/2)
                .Select(i=>(Weighted(s=>s.Next[i])-state[i])*mass/(1+mass)).ToArray();
            var forecast=trace==null ? null : motion?.Predict(picture,trace,nearest[0].Step.Input);
            if(forecast!=null) delta=forecast;
            double scatter=Math.Sqrt(Weighted(s=>delta.Select((d,i)=>Math.Pow(s.Next[i]-s.State[i]-d,2)).Average()));
            double uncertainty=Math.Min(1,1/(1+mass)+scatter);
            return new ControlPrediction(nearest[0].Step.Input,delta,
                nearest.Sum(x=>(x.Success?1:-1)*x.Weight)/(1+mass),uncertainty,
                nearest.Count(x=>x.Success),nearest.Count(x=>!x.Success),forecast!=null);
        }).OrderByDescending(p=>p.Outcome).ThenBy(p=>p.Uncertainty).ToArray();
    }

    // Only shorten an existing hold. Never insert an unfamiliar control.
    public static bool NeedsFeedback(ControlPrediction[] predictions,InputSegment proposed)
    {
        var match=predictions.FirstOrDefault(p=>Key(p.Input)==Key(proposed));
        if(match==null)
        {
            var shorter=predictions.Where(p=>p.Input.Fields<proposed.Fields &&
                Key(p.Input with {Fields=proposed.Fields})==Key(proposed)).ToArray();
            if(shorter.Any(p=>p.Failures>0) && shorter.All(p=>p.Input.Fields*2<=proposed.Fields))
                return true;
        }
        return match is {Failures:>=2,Outcome:<-.35} ||
            match is {Failures:>0,Outcome:<-.2} && predictions.Any(p=>p.Outcome>.2);
    }
}
namespace CopperPlay;

// All three scores come from the same origin, horizon and outcome model.
public sealed record ResponseTrial(string Source,double[] Context,InputSegment Held,InputSegment Pulse,
    double Continue,double Early,double Delayed)
{
    public double Advantage=>Early-Math.Max(Continue,Delayed);
}

public sealed record ResponseAdvice(InputSegment Pulse,int Sources,double Advantage,int Wins,bool NearestWon)
{
    public bool Act=>Wins>=2 && Wins*2>Sources && NearestWon && Advantage>.025;
}

public sealed class ResponseMemory
{
    public const int Limit=128;
    public List<ResponseTrial> Trials {get;init;}=[];

    public static bool Same(InputSegment a,InputSegment b)=>
        a.X==0 && a.Y==0 && b.X==0 && b.Y==0 && a.Held.Order().SequenceEqual(b.Held.Order());

    public static InputSegment? Select(InputSegment held,InputSegment[] proposal,ResponseTrial[] current,
        ResponseAdvice? advice)
    {
        if(proposal.Length==0 || !proposal.All(p=>Same(p,held))) return null;
        var local=current.Where(t=>Same(t.Held,held)).MaxBy(t=>t.Advantage);
        if(local!=null) return local.Advantage>.025 ? local.Pulse : null;
        return advice is {Act:true} ? advice.Pulse : null;
    }

    public bool Learn(ResponseTrial sample)
    {
        if(Trials.Any(t=>t.Source==sample.Source && Same(t.Pulse,sample.Pulse))) return false;
        Trials.Add(sample);
        if(Trials.Count>Limit) Trials.RemoveAt(0);
        return true;
    }

    public ResponseAdvice? Recall(double[] context,InputSegment held)
    {
        var nearby=Trials.Where(t=>Same(t.Held,held) && t.Context.Length==context.Length)
            .Select(t=>(Trial:t,Distance:ControlKnowledge.Change(t.Context,context)/Math.Sqrt(context.Length)))
            .Where(x=>x.Distance<=.035).OrderBy(x=>x.Distance);
        return nearby.GroupBy(x=>System.Text.Json.JsonSerializer.Serialize(x.Trial.Pulse.Held.Order()))
            .Select(g=>
            {
                var votes=g.DistinctBy(x=>x.Trial.Source).Take(5).ToArray();
                double Weight(double d)=>Math.Exp(-d/.015);
                double gain=votes.Sum(v=>Weight(v.Distance)*v.Trial.Advantage)/votes.Sum(v=>Weight(v.Distance));
                // No automatic override on a single win or a conflicting nearest observation.
                int wins=votes.Count(v=>v.Trial.Advantage>.025);
                return new ResponseAdvice(votes[0].Trial.Pulse,votes.Length,gain,wins,votes[0].Trial.Advantage>.025);
            }).OrderByDescending(a=>a.Act).ThenByDescending(a=>a.Advantage).FirstOrDefault();
    }
}

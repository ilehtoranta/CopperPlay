namespace CopperPlay;

// A matched observation compares a control with omission at the same origin
// and duration. It measures responsiveness, never the desirability of an action.
public sealed record ResponseProbe(string Source,Motor Motor,double Change);
public sealed record ControlSkill(Motor Motor,double Response,ResponseProbe[] Evidence);
public sealed record Promotion(bool Accepted,string Reason,double CandidateError=0,double BaselineError=0)
{
    // Null for incomplete, reused or otherwise inadmissible control evidence.
    public bool? ProcedureOutcome {get;init;}
}

public static class SkillPromotion
{
    public const int Training=2, Validation=3;
    public const int Batch=Training+Validation;

    public static Promotion Evaluate(ResponseProbe[] probes,ControlSkill? prior,out ControlSkill? result)
    {
        result=null;
        if(probes.Length!=Batch || probes.Any(p=>p.Motor!=probes[0].Motor || !double.IsFinite(p.Change) ||
            p.Change<0 || string.IsNullOrEmpty(p.Source)) || probes.Select(p=>p.Source).Distinct().Count()!=Batch)
            return new(false,"Need independent matched observations of one control");
        var motor=probes[0].Motor;
        if(prior!=null && (prior.Motor!=motor ||
            probes.Any(p=>prior.Evidence.Any(e=>e.Source==p.Source))))
            return new(false,"Previously used evidence");
        var train=probes[..Training];
        var checks=probes[Training..];
        if(train.Any(p=>p.Change<=1e-6)) return new(false,"No repeated effect over omission") {ProcedureOutcome=false};
        double predicted=train.Average(p=>p.Change);
        double baseline=prior?.Response??0;
        // Score the frozen prediction before admitting any validation samples.
        // Require agreement across starts so one large change cannot dominate.
        static double Error(double value,IEnumerable<ResponseProbe> cases)=>
            cases.Average(p=>Math.Abs(value-p.Change));
        double loss=Error(predicted,checks),old=Error(baseline,checks);
        if(loss>=old || loss>=Error(0,checks) ||
           checks.Count(p=>Math.Abs(predicted-p.Change)<Math.Min(p.Change,Math.Abs(baseline-p.Change)))<2)
            return new(false,"No repeatable improvement",loss,old) {ProcedureOutcome=false};
        if(prior!=null && Error(predicted,prior.Evidence.Skip(Training))>Error(baseline,prior.Evidence.Skip(Training)))
            return new(false,"Prior response regressed",loss,old);
        result=new(motor,predicted,probes.ToArray());
        return new(true,"Improved matched response",loss,old) {ProcedureOutcome=true};
    }

    public static Promotion Dynamics(SkillMemory candidate,SkillMemory baseline,Experience[] checks,Experience[] retained)
    {
        if(checks.Length<8 || checks.Select(x=>x.Source).Distinct().Count()!=checks.Length)
            return new(false,"Insufficient independent checks");
        var training=candidate.Recent.Concat(candidate.Retained).Concat(baseline.Recent).Concat(baseline.Retained)
            .Select(x=>x.Source).ToHashSet();
        if(checks.Any(x=>training.Contains(x.Source) || retained.Any(r=>r.Source==x.Source)))
            return new(false,"Overlapping evidence");
        static double Error(SkillMemory model,IEnumerable<Experience> samples)=>samples.Average(x=>
            SkillMemory.Distance(model.Predict(x.Start,x.Trace,x.Input).Picture,x.End));
        // Compare like actions. A frequent input cannot drown out the others.
        double Loss(SkillMemory model)=>checks.GroupBy(x=>x.Input).Average(g=>Error(model,g));
        double loss=Loss(candidate),old=Loss(baseline);
        if(!double.IsFinite(loss) || !(loss<old)) return new(false,"No dynamics improvement",loss,old);
        if(retained.GroupBy(x=>x.Input).Any(g=>Error(candidate,g)>Error(baseline,g)))
            return new(false,"Prior dynamics regressed",loss,old);
        return new(true,"Improved dynamics",loss,old);
    }
}
using System.Text.Json;
using System.Security.Cryptography;
namespace CopperPlay;

// A reusable short option, not a game route. The observation tail is spent on
// every matched branch, including controls, to distinguish a transient effect
// from a useful result after release.
public sealed record SequenceSpec(InputSegment[] Segments,int SettleFields)
{
    public const int MaxPhases=4,MaxActiveFields=120,MaxSettleFields=60;
    public int ActiveFields=>Segments.Sum(s=>s.Fields);
    public static InputSegment Copy(InputSegment s)=>s with{Held=s.Held.Order(StringComparer.Ordinal).ToArray()};
    public static string Key(InputSegment s)=>JsonSerializer.Serialize(Copy(s));
    private static string ControlKey(InputSegment s)=>Key(s with{Fields=1});
    public SequenceSpec Copy()=>new(Segments.Select(Copy).ToArray(),SettleFields);
    public bool Valid(IReadOnlySet<string> controls)=>Segments is {Length:>=2 and <=MaxPhases} &&
        SettleFields is >=1 and <=MaxSettleFields && InputMacro.Valid(Segments,controls,MaxPhases,MaxActiveFields) &&
        Segments.Select(ControlKey).Distinct().Count()>=2;
    public string Id()=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Copy())));
    public SequenceArm[] Arms(IReadOnlySet<string> controls){
        if(!Valid(controls))throw new InvalidDataException("Invalid short sequence");
        var arms=new List<SequenceArm>();var seen=new HashSet<string>();
        void Add(string name,InputSegment[] active){
            var plan=active.Select(Copy).Append(new([],SettleFields,0,0)).ToArray();
            if(plan.Sum(s=>s.Fields)!=ActiveFields+SettleFields||!InputMacro.Valid(plan,controls,MaxPhases+1,ActiveFields+SettleFields))throw new InvalidDataException("Unequal sequence clock");
            if(seen.Add(JsonSerializer.Serialize(plan)))arms.Add(new(name,plan));
        }
        Add("candidate",Segments);Add("neutral",[new([],ActiveFields,0,0)]);
        Add("reverse",Segments.Reverse().ToArray());
        int i=0;foreach(var input in Segments.GroupBy(ControlKey).Select(g=>g.First())){Add("single-"+i++,[input with{Fields=ActiveFields}]);}
        return arms.ToArray();
    }
}
public sealed record SequenceArm(string Name,InputSegment[] Plan);
// Progress is a declared, independently grounded goal metric, higher is better.
// Safety is an observable criterion. Visual motion magnitude is not itself reward.
public sealed record SequenceOutcome(int Fields,double Progress,bool Safe,double[][] PhaseContext,string Digest);
public sealed record SequenceArmResult(string Arm,SequenceOutcome Outcome);
public sealed record SequenceEvidence(string Scope,string Metric,string Anchor,double[] Context,SequenceSpec Spec,SequenceArmResult[] Results)
{
    public static bool ContextValid(double[]? x)=>x is {Length:SensoryInput.FeatureCount}&&x.All(v=>double.IsFinite(v)&&Math.Abs(v)<=4);
    public bool Valid(IReadOnlySet<string> controls){
        if(!GameMemoryScope.Valid(Scope)||!GameMemoryScope.Valid(Anchor)||string.IsNullOrWhiteSpace(Metric)||Metric.Length>160||!ContextValid(Context)||Spec==null||!Spec.Valid(controls)||Results==null)return false;
        var arms=Spec.Arms(controls);
        if(arms.Length!=Results.Length||Results.Length<3)return false;
        for(int i=0;i<Results.Length;i++){
            var r=Results[i];var o=r?.Outcome;
            if(r==null||r.Arm!=arms[i].Name||o==null||o.Fields!=arms[i].Plan.Sum(s=>s.Fields)||!double.IsFinite(o.Progress)||Math.Abs(o.Progress)>1e9||!GameMemoryScope.Valid(o.Digest)||o.PhaseContext?.Length!=arms[i].Plan.Length||!o.PhaseContext.All(ContextValid))return false;
        }
        return Results.GroupBy(r=>r.Outcome.Digest).All(g=>g.Select(r=>(r.Outcome.Progress,r.Outcome.Safe)).Distinct().Count()==1);
    }
    public SequenceOutcome Candidate=>Results[0].Outcome;
    public double Margin=>Candidate.Progress-Math.Max(0,Results.Skip(1).Where(r=>r.Outcome.Safe).Select(r=>r.Outcome.Progress).DefaultIfEmpty(0).Max());
    public SequenceEvidence Copy()=>this with{Context=Context.ToArray(),Spec=Spec.Copy(),Results=Results.Select(r=>r with{Outcome=r.Outcome with{PhaseContext=r.Outcome.PhaseContext.Select(c=>c.ToArray()).ToArray()}}).ToArray()};
}
public static class SequenceExperiment
{
    // Host must fork the same independent origin for every arm. Anchor identity
    // is supplied by the host; engine state and game-specific evaluators remain outside this library.
    public static SequenceEvidence Run(string scope,string metric,string anchor,double[] context,SequenceSpec spec,
        IReadOnlySet<string> controls,Func<SequenceArm,SequenceOutcome> evaluate,CancellationToken cancel=default){
        ArgumentNullException.ThrowIfNull(evaluate);var results=new List<SequenceArmResult>();
        foreach(var arm in spec.Arms(controls)){cancel.ThrowIfCancellationRequested();results.Add(new(arm.Name,evaluate(arm)));}
        var evidence=new SequenceEvidence(scope,metric,anchor,context,spec,results.ToArray());
        return evidence.Valid(controls)?evidence.Copy():throw new InvalidDataException("Invalid or unmatched outcome evidence");
    }
    // Mine bounded adjacent windows; never carry an entire input history across scenes.
    public static SequenceSpec[] Candidates(IEnumerable<InputSegment> recent,IReadOnlySet<string> controls,int settleFields=24,int limit=16){
        if(limit is <1 or >64)throw new ArgumentOutOfRangeException(nameof(limit));
        var history=recent.TakeLast(32).Select(SequenceSpec.Copy).ToArray();var found=new List<SequenceSpec>();var ids=new HashSet<string>();
        for(int end=history.Length;end>=2&&found.Count<limit;end--)
            for(int len=2;len<=SequenceSpec.MaxPhases&&len<=end&&found.Count<limit;len++){
                var candidate=new SequenceSpec(history[(end-len)..end],settleFields);
                if(candidate.Valid(controls)&&ids.Add(candidate.Id()))found.Add(candidate.Copy());
            }
        return found.ToArray();
    }
}
public sealed record LearnedSequence(string Scope,string Metric,SequenceSpec Spec,SequenceEvidence[] Evidence,double MinimumMargin)
{
    public int IndependentStarts=>Evidence.Length;
}
public sealed record SequenceAssessment(bool Promoted,string Reason,int Samples,double MinimumMargin=0);
public sealed record SequenceVeto(string Metric,string SpecId,string Anchor);
public sealed class SequenceMemory
{
    public const int MaxEvidence=128,Training=2,Validation=2,Required=Training+Validation;
    public string Scope{get;init;}="";
    public List<SequenceEvidence> Trials{get;init;}=[];
    public List<SequenceVeto> VisualTies{get;init;}=[];
    public List<SequenceVeto> UncertainStarts{get;init;}=[];
    public bool Valid(IReadOnlySet<string> controls)=>GameMemoryScope.Valid(Scope)&&Trials is {Count:<=MaxEvidence}&&Trials.All(e=>e!=null&&e.Scope==Scope&&e.Valid(controls))&&
        Trials.Select(e=>(e.Metric,e.Spec.Id(),e.Anchor)).Distinct().Count()==Trials.Count&&
        ValidVisits(VisualTies)&&ValidVisits(UncertainStarts);
    private static bool ValidVisits(List<SequenceVeto> list)=>list is {Count:<=MaxEvidence}&&
        list.All(v=>v!=null&&!string.IsNullOrWhiteSpace(v.Metric)&&v.Metric.Length<=160&&GameMemoryScope.Valid(v.SpecId)&&GameMemoryScope.Valid(v.Anchor))&&
        list.Distinct().Count()==list.Count;
    internal bool AlreadyReviewed(string metric,SequenceSpec spec,string anchor)=>
        Trials.Any(e=>e.Metric==metric&&e.Spec.Id()==spec.Id()&&e.Anchor==anchor)||
        VisualTies.Contains(new(metric,spec.Id(),anchor))||UncertainStarts.Contains(new(metric,spec.Id(),anchor));
    internal void RecordUncertain(string metric,SequenceSpec spec,string anchor,IReadOnlySet<string> controls)
    {
        if(!Valid(controls)||!spec.Valid(controls)||!GameMemoryScope.Valid(anchor)||string.IsNullOrWhiteSpace(metric)||metric.Length>160)
            throw new InvalidDataException("Invalid inconclusive visual review.");
        var visit=new SequenceVeto(metric,spec.Id(),anchor);
        if(UncertainStarts.Contains(visit))return;
        if(UncertainStarts.Count==MaxEvidence)UncertainStarts.RemoveAt(0);
        UncertainStarts.Add(visit);
    }
    internal bool Tied(string metric,SequenceSpec spec)=>VisualTies.Any(v=>v.Metric==metric&&v.SpecId==spec.Id());
    internal SequenceAssessment RecordVisualTie(string metric,SequenceSpec spec,string anchor,IReadOnlySet<string> controls)
    {
        if(!Valid(controls)||!spec.Valid(controls)||!GameMemoryScope.Valid(anchor)||string.IsNullOrWhiteSpace(metric)||metric.Length>160)
            throw new InvalidDataException("Invalid matched visual tie.");
        var veto=new SequenceVeto(metric,spec.Id(),anchor);
        if(!VisualTies.Contains(veto))
        {
            if(VisualTies.Count==MaxEvidence)VisualTies.RemoveAt(0);
            VisualTies.Add(veto);
        }
        return new(false,"Candidate visually indistinguishable from a simpler control",Group(metric,spec).Length);
    }
    private SequenceEvidence[] Group(string metric,SequenceSpec spec)=>Trials.Where(e=>e.Metric==metric&&e.Spec.Id()==spec.Id()).ToArray();
    private static SequenceAssessment Assess(SequenceEvidence[] samples,double margin){
        if(!double.IsFinite(margin)||margin<=0)throw new ArgumentOutOfRangeException(nameof(margin));
        if(samples.Any(e=>!e.Candidate.Safe))return new(false,"Candidate unsafe in matched evidence",samples.Length);
        if(samples.Length<Required)return new(false,"Need two training and two independent validation origins",samples.Length);
        // Evaluate the first two training starts before the held-out starts;
        // a single spectacular result cannot hide a failure against a control.
        double min=samples.Min(e=>e.Margin);
        if(samples.Take(Training).Any(e=>e.Margin<margin)||samples.Skip(Training).Any(e=>e.Margin<margin))return new(false,"Did not exceed best safe control consistently",samples.Length,min);
        return new(true,"Repeated useful effect over all safe controls",samples.Length,min);
    }
    public SequenceAssessment Learn(SequenceEvidence evidence,IReadOnlySet<string> controls,double margin){
        if(!double.IsFinite(margin)||margin<=0)throw new ArgumentOutOfRangeException(nameof(margin));
        if(!Valid(controls)||evidence.Scope!=Scope||!evidence.Valid(controls))throw new InvalidDataException("Wrong scope or invalid sequence evidence");
        var same=Group(evidence.Metric,evidence.Spec);
        if(Tied(evidence.Metric,evidence.Spec))return new(false,"Matched visual tie prevents promotion",same.Length);
        if(same.Any(e=>e.Anchor==evidence.Anchor))return new(false,"Duplicate origin, not additional evidence",same.Length);
        if(Trials.Count==MaxEvidence)Trials.RemoveAt(0);
        Trials.Add(evidence.Copy());return Assess(Group(evidence.Metric,evidence.Spec),margin);
    }
    internal static double Distance(double[] a,double[] b)=>Math.Sqrt(SkillMemory.Distance(a,b)/a.Length);
    public LearnedSequence? Recall(string scope,string metric,double[] context,IReadOnlySet<string> controls,double margin,double radius=.10){
        if(scope!=Scope||!SequenceEvidence.ContextValid(context)||!Valid(controls)||!double.IsFinite(radius)||radius<=0||radius>.25||!double.IsFinite(margin)||margin<=0)return null;
        var matches=Trials.Where(e=>e.Metric==metric&&!Tied(e.Metric,e.Spec)).GroupBy(e=>e.Spec.Id()).Select(g=>g.ToArray()).Select(g=>(Evidence:g,Result:Assess(g,margin),Distance:g.Min(e=>Distance(e.Context,context))));
        var good=matches.Where(x=>x.Result.Promoted&&x.Distance<=radius).OrderByDescending(x=>x.Result.MinimumMargin/(x.Evidence[0].Spec.ActiveFields+x.Evidence[0].Spec.SettleFields)).ThenBy(x=>x.Distance).FirstOrDefault();
        return good.Evidence==null?null:new(Scope,metric,good.Evidence[0].Spec.Copy(),good.Evidence.Select(e=>e.Copy()).ToArray(),good.Result.MinimumMargin);
    }
}
// Caller supplies a monotonically changing attempt identity, not a screenshot
// hash. A similar-looking reset must never resume an old sequence phase.
public sealed class SequenceExecution
{
    private readonly SequenceEvidence reference;private readonly InputSegment[] phases;private readonly string epoch;private readonly double radius;private int index;
    public bool Aborted{get;private set;}public bool Complete{get;private set;}
    public SequenceExecution(LearnedSequence skill,string scope,string metric,string attempt,double[] current,IReadOnlySet<string> controls,double radius=.10){
        if(skill is null||skill.Scope!=scope||skill.Metric!=metric||string.IsNullOrWhiteSpace(attempt)||!SequenceEvidence.ContextValid(current)||!skill.Spec.Valid(controls)||skill.Evidence is not {Length:>=SequenceMemory.Required}||!double.IsFinite(radius)||radius<=0||radius>.25)throw new InvalidDataException("Invalid option or attempt");
        if(skill.Evidence.Any(e=>!e.Valid(controls)||e.Scope!=scope||e.Metric!=metric||e.Spec.Id()!=skill.Spec.Id()||!e.Candidate.Safe)||skill.Evidence.Select(e=>e.Anchor).Distinct().Count()!=skill.Evidence.Length||!double.IsFinite(skill.MinimumMargin)||skill.MinimumMargin<=0||skill.Evidence.Any(e=>e.Margin<skill.MinimumMargin))throw new InvalidDataException("Unverified option");
        reference=skill.Evidence.MinBy(e=>SequenceMemory.Distance(e.Context,current))!.Copy();this.radius=radius;epoch=attempt;phases=skill.Spec.Arms(controls)[0].Plan;Aborted=SequenceMemory.Distance(reference.Context,current)>radius;
    }
    public InputSegment? Next(string attempt,double[] observed,bool safe){
        if(Aborted||Complete)return null;
        if(!safe||attempt!=epoch||!SequenceEvidence.ContextValid(observed)||SequenceMemory.Distance(index==0?reference.Context:reference.Candidate.PhaseContext[index-1],observed)>radius){Aborted=true;return null;}
        if(index==phases.Length){Complete=true;return null;}
        return SequenceSpec.Copy(phases[index++]);
    }
}



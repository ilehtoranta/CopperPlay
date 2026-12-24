namespace CopperPlay;

// Device names are opaque to the learner. A different duration is a separate experiment.
public sealed record Motor(string Input, int Fields);
public sealed record Experience(string Source, double[] Start, double[] Trace, Motor Input, double[] End);
public sealed record Hypothesis(string Aim, string Prediction, string Reconsider, double[]? Example,
    int Support = 0, int Against = 0);
public sealed record ForecastStep(Motor Input, double[] Picture, double Uncertainty);
public interface ISensoryModel
{
    ForecastStep Predict(double[] now, double[] trace, Motor motor);
    void Learn(Experience observed);
}

// Summarize contrast at multiple locations without a palette, sprite or HUD template.
public static class SensoryInput
{
    public const int FeatureCount=13;
    public static double[] Encode(int[] rgb, int width, int height, double loudness = 0)
    {
        if(width < 4 || height < 4 || rgb.Length != checked(width*height))
            throw new ArgumentException("Invalid raster");
        var vector=new double[FeatureCount];
        for(int band=0;band<4;band++)
        {
            double mass=0, x1=0, x2=0;
            for(int y=band*height/4;y<(band+1)*height/4;y++)
            for(int x=0;x<width;x++)
            {
                int p=rgb[y*width+x];
                double value=((p&255)+(p>>8&255)+(p>>16&255))/765.0;
                double u=(2.0*x+1)/width-1;
                mass+=value;
                x1+=value*u;
                x2+=value*u*u;
            }
            vector[band*3]=x1/Math.Max(.001,mass);
            vector[band*3+1]=x2/Math.Max(.001,mass);
            vector[band*3+2]=mass*4/rgb.Length;
        }
        vector[^1]=loudness;
        return vector;
    }
}

// Local dynamics with a recurrent velocity trace. Recent and older examples have
// separate capacity so a change of controls does not erase the old mapping.
public sealed class SkillMemory : ISensoryModel
{
    public int Version {get;init;}=1;
    public List<CourseLesson> CourseLessons {get;init;}=[];
    public ControlKnowledge Controls {get;init;}=new();
    public List<Experience> Recent {get;init;}=[];
    public List<Experience> Retained {get;init;}=[];
    public int Updates {get;set;}
    public Dictionary<string,double> Errors {get;init;}=[];
    public Dictionary<string,double> Improvement {get;init;}=[];
    public Dictionary<string,double> Activity {get;init;}=[];
    public Dictionary<string,int> Counts {get;init;}=[];

    public static double Distance(double[] a,double[] b)
    {
        if(a.Length!=b.Length) throw new InvalidDataException("Incompatible sensory representation.");
        double total=0;
        for(int i=0;i<a.Length;i++) total+=(a[i]-b[i])*(a[i]-b[i]);
        return total;
    }

    public void Learn(Experience sample)
    {
        if(Recent.Any(x=>x.Source==sample.Source) || Retained.Any(x=>x.Source==sample.Source)) return;
        var predicted=Predict(sample.Start,sample.Trace,sample.Input);
        double loss=Distance(predicted.Picture,sample.End);
        var key=sample.Input.ToString();
        double old=Errors.GetValueOrDefault(key,loss);
        Improvement[key]=.85*Improvement.GetValueOrDefault(key)+.15*(old-loss);
        Errors[key]=.8*old+.2*loss;
        // Estimate how much future sensory variation remains after choosing
        // each input. Only count contiguous observations, never sibling probes.
        if(Recent.LastOrDefault() is {} previous && previous.End.SequenceEqual(sample.Start))
        {
            string prior=previous.Input.ToString();
            int n=Counts[prior]=Counts.GetValueOrDefault(prior)+1;
            double oldActivity=Activity.GetValueOrDefault(prior);
            Activity[prior]=oldActivity+(Math.Sqrt(Distance(sample.Start,sample.End))-oldActivity)/Math.Min(n,128);
        }
        Recent.Add(sample);
        Updates++;
        if(Recent.Count<=128) return;
        var archived=Recent[0];
        Recent.RemoveAt(0);
        // Deterministic reservoir sampling. The update number is the random state.
        int seen=Updates-128;
        int slot=Retained.Count<512 ? Retained.Count : new Random(seen).Next(seen);
        if(slot==Retained.Count && slot<512) Retained.Add(archived);
        else if(slot<512) Retained[slot]=archived;
    }

    public ForecastStep Predict(double[] now,double[] trace,Motor motor)
    {
        var nearest=new PriorityQueue<Experience,double>();
        foreach(var x in Recent.Concat(Retained))
        {
            if(x.Input!=motor) continue;
            double d=Distance(x.Start,now)+4*Distance(x.Trace,trace);
            nearest.Enqueue(x,-d);
            if(nearest.Count>6) nearest.Dequeue();
        }
        var result=now.ToArray();
        if(nearest.Count==0) return new(motor,result,1);
        double weight=0;
        var delta=new double[now.Length];
        foreach(var (x,priority) in nearest.UnorderedItems)
        {
            double w=1/(.0001-priority);
            weight+=w;
            for(int i=0;i<delta.Length;i++) delta[i]+=w*(x.End[i]-x.Start[i]);
        }
        for(int i=0;i<delta.Length;i++) result[i]+=delta[i]/weight;
        return new(motor,result,1/(1+weight));
    }

    // Inverse policy learned from reached observations, including failed attempts.
    public Motor? Recall(double[] now,double[] trace,double[] target,Motor[] allowed) =>
        Recent.Concat(Retained).Where(x=>allowed.Contains(x.Input))
            .MinBy(x=>Distance(x.Start,now)+4*Distance(x.Trace,trace)+Distance(x.End,target))?.Input;
}

public sealed class Navigation
{
    public CourseTracking Course {get;set;}=new();
    public RecoveryState Recovery {get;init;}=new();
    public SkillMemory Memory {get;init;}=new();
    // Only the active Navigation observes this evidence. Transferring Memory alone
    // must not make any physical input look as if it was tried in a new game.
    public SkillMemory LocalMemory {get;init;}=new();
    public string? GameScope {get;init;}
    // A title-level identity can be shared across control configurations.
    public string? ProcedureScope {get;init;}
    public GeneralLearningMemory GeneralMemory {get;set;}=new();

    public LearningProcedure ProcedureFor(Motor control)
    {
        // Only this game's committed local observations classify a candidate.
        var samples=LocalMemory.Recent.Concat(LocalMemory.Retained);
        if(samples.Any(x=>x.Input==control)) return LearningProcedure.RecheckControl;
        return samples.Any(x=>x.Input.Input==control.Input) ?
            LearningProcedure.VaryDuration : LearningProcedure.DiscoverControl;
    }
    public double[] Trace {get;set;}=[];
    public Hypothesis? Aim {get;set;}
    public List<Hypothesis> History {get;init;}=[];
    public int Decisions {get;set;}
    public int LastAdvice {get;set;}=-1;
    // Test alternative input bindings against identical sensory histories.
    // These are session-local. A remapping never rewrites the older skill.
    public Dictionary<string,Motor> Bindings {get;init;}=[];
    public Dictionary<string,double> Evidence {get;init;}=[];
    public List<ForecastStep> Alternatives {get;set;}=[];
    public int Rebindings {get;set;}
    public double Surprise {get;set;}
    public string? LastEvidence {get;set;}
    public List<double[]> Views {get;init;}=[];

    public string? Consultation(string evidence)
    {
        if(evidence==LastEvidence) return null;
        if(LastAdvice<0) return "Infer a testable aim from the current observation";
        int elapsed=Decisions-LastAdvice;
        if(elapsed>=3 && (Aim is {Against:>=3} || Surprise>.1))
            return "Reconsider a contradicted prediction";
        return elapsed >= (Aim?.Example==null ? 6 : 16) ? "Compare new observations to the proposed aim" : null;
    }

    public void Propose(Hypothesis hypothesis,string evidence)
    {
        if(Aim!=null) History.Add(Aim);
        Aim=hypothesis;
        LastEvidence=evidence;
        LastAdvice=Decisions;
    }

    public static double[] Advance(double[] trace,double[] before,double[] after)
    {
        var result=new double[before.Length];
        for(int i=0;i<result.Length;i++) result[i]=.25*trace[i]+.75*(after[i]-before[i]);
        return result;
    }

    public ForecastStep Choose(double[] now,Motor[] controls,ISensoryModel? model=null)
    {
        if(controls.Length==0) throw new ArgumentException("No device inputs.");
        if(Trace.Length==0) Trace=new double[now.Length];
        model??=Memory;
        var raw=controls.Select(m=>model.Predict(now,Trace,m)).ToArray();
        Alternatives=raw.Where(x=>x.Uncertainty<1).ToList();
        var byInput=raw.ToDictionary(c=>c.Input);
        foreach(var m in controls)
            if(Bindings.TryGetValue(m.ToString(),out var bound) && !byInput.ContainsKey(bound))
                Bindings.Remove(m.ToString());
        Motor Meaning(Motor m)=>Bindings.GetValueOrDefault(m.ToString(),m);
        var choices=raw.Select(c=>byInput.TryGetValue(Meaning(c.Input),out var f) ?
            f with {Input=c.Input} : c).ToArray();
        var target=Aim?.Example;
        if(Course.Select(controls,Memory) is {} correction)
            return choices.First(c=>c.Input==correction);
        if((Recovery.Window.Count>=7 || Recovery.Remaining.Count>0 || Recovery.Cooldown>0) &&
            Recovery.Select(Memory.Controls,now,controls,target==null,Decisions) is {} physical)
            return choices.First(c=>c.Input==physical);
        if(target==null || choices.All(c=>c.Uncertainty==1) || choices.Any(c=>c.Uncertainty==1) && Decisions<Math.Min(6,controls.Length))
        {
            // Imported predictions are useful hypotheses, but their confidence and
            // selection counts cannot stand in for observations of this physical
            // device in the current navigation. A prior may break a tie in favour
            // of a predicted effect; it cannot demote an untested input.
            var procedurePreferences=GameMemoryScope.Valid(ProcedureScope??GameScope) && GeneralMemory.Observations.Count>0 ?
                Enum.GetValues<LearningProcedure>().ToDictionary(p=>p,p=>GeneralMemory.Preference(ProcedureScope??GameScope,p)) : null;
            return choices
                .OrderByDescending(c=>LocalMemory.Predict(now,Trace,c.Input).Uncertainty+
                    LocalMemory.Improvement.GetValueOrDefault(c.Input.ToString())-
                    .02*LocalMemory.Recent.Count(x=>x.Input==c.Input)-.00001*c.Input.Fields)
                .ThenByDescending(c=>procedurePreferences?.GetValueOrDefault(ProcedureFor(c.Input))??0)
                .ThenByDescending(c=>ControlKnowledge.Change(now,c.Picture)).First();
        }
        var recalled=Memory.Recall(now,Trace,target,controls);
        // Prefer distinctive, repeatable changes when several predictions
        // otherwise preserve the same example equally well.
        // Receding horizon, entirely within the learned model.
        return choices.Where(c=>c.Uncertainty<1).MinBy(c=>
        {
            double loss=SkillMemory.Distance(c.Picture,target);
            var nextTrace=Advance(Trace,now,c.Picture);
            double best=choices.Where(x=>x.Uncertainty<1).OrderBy(x=>SkillMemory.Distance(x.Picture,target))
                .Take(6).Min(x=>SkillMemory.Distance(model.Predict(c.Picture,nextTrace,Meaning(x.Input)).Picture,target));
            double change=Math.Min(.035,SkillMemory.Distance(now,c.Picture));
            var activity=Memory.Activity.GetValueOrDefault(Meaning(c.Input).ToString());
            return (loss+.7*best)*(Meaning(c.Input)==recalled ? .95 : 1)+.01*c.Uncertainty-.35*change-.45*activity;
        })!;
    }

    public void Observe(string source,double[] now,ForecastStep forecast,double[] after)
    {
        if(Trace.Length==0) Trace=new double[now.Length];
        Recovery.Record(Memory.Controls,source,forecast.Input,now,after);
        Surprise=SkillMemory.Distance(forecast.Picture,after);
        var key=forecast.Input.ToString();
        var meaning=Bindings.GetValueOrDefault(key,forecast.Input);
        var competitor=Alternatives.Where(x=>x.Input.Fields==forecast.Input.Fields && x.Input!=meaning)
            .MinBy(x=>SkillMemory.Distance(x.Picture,after));
        bool disputed=false;
        if(competitor!=null && Memory.Updates>=64)
        {
            double alternative=SkillMemory.Distance(competitor.Picture,after);
            var pair=key+"=>"+competitor.Input;
            double odds=Evidence.GetValueOrDefault(pair)*.8+(Surprise-alternative)/(Surprise+alternative+.00001);
            Evidence[pair]=odds;
            disputed=alternative<Surprise*.4 && Surprise>2*Memory.Errors.GetValueOrDefault(meaning.ToString());
            if(odds>1.3 && disputed)
            {
                var other=Alternatives.FirstOrDefault(x=>Bindings.GetValueOrDefault(x.Input.ToString(),x.Input)==competitor.Input);
                if(other!=null) Bindings[other.Input.ToString()]=meaning;
                Bindings[key]=competitor.Input;
                Evidence.Clear();
                Rebindings++;
            }
        }
        LocalMemory.Learn(new(source,now,Trace,forecast.Input,after));
        Memory.Learn(new(source,now,Trace,Bindings.GetValueOrDefault(key,forecast.Input),after));
        Trace=Advance(Trace,now,after);
        if(Aim?.Example is {} target)
        {
            double gain=SkillMemory.Distance(now,target)-SkillMemory.Distance(after,target);
            if(gain>.00001) Aim=Aim with {Support=Aim.Support+1};
            if(gain<-.00001) Aim=Aim with {Against=Aim.Against+1};
        }
        Views.Add(now);
        if(Views.Count>6) Views.RemoveAt(0);
        Decisions++;
    }
}

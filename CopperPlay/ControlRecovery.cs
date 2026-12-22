namespace CopperPlay;

// Physical controls stay separate from the model's tentative input bindings.
// Sustained responses are evidence to retry an input, never a success signal.
public sealed record ControlEffect(string Source,Motor Motor,double Change);
public sealed record RecoveryExample(string Source,double[] Start,Motor[] Steps,double[] End);
public sealed class ControlKnowledge
{
    public List<ControlSkill> Validated {get;init;}=[];
    public List<ControlEffect> Effects {get;init;}=[];
    public List<ControlEffect> Contrasts {get;init;}=[];
    public List<RecoveryExample> Recoveries {get;init;}=[];

    public static double Change(double[] a,double[] b)
    {
        // Audio can accompany a response but a loud sound alone cannot
        // demonstrate a return to visual control.
        if(a.Length!=b.Length) throw new InvalidDataException("Incompatible sensory representation.");
        double sum=0;
        for(int i=0;i<a.Length;i++)
            if(a.Length!=SensoryInput.FeatureCount || i<a.Length-1) sum+=(a[i]-b[i])*(a[i]-b[i]);
        return Math.Sqrt(sum);
    }

    internal static double Median(IEnumerable<double> observations)
    {
        var sorted=observations.Order().ToArray();
        return sorted.Length==0 ? 0 : sorted[(sorted.Length-1)/2];
    }

    internal bool Remember(ControlEffect effect,bool comparison=false)
    {
        var list=comparison ? Contrasts : Effects;
        if(list.Any(e=>e.Source==effect.Source)) return false;
        list.Add(effect);
        // Keep evidence for infrequent controls when one action dominates.
        if(list.Count>512)
        {
            var common=list.GroupBy(e=>e.Motor).MaxBy(g=>g.Count())!;
            list.Remove(common.First());
        }
        return true;
    }

    public void Compare(string source,Motor motor,double[] outcome,double[] omitted)=>
        Remember(new(source,motor,Change(outcome,omitted)),true);

    internal IEnumerable<(Motor Motor,double Strength)> Rank()
    {
        var comparisons=Contrasts.ToLookup(e=>e.Motor);
        foreach(var skill in Validated)
            if(comparisons[skill.Motor].Count()<2)
                yield return (skill.Motor,skill.Response);
        foreach(var group in Effects.Concat(Contrasts).Select(e=>e.Motor).Distinct())
        {
            var probes=comparisons[group].ToArray();
            if(probes.Length<2 && Validated.Any(s=>s.Motor==group)) continue;
            if(probes.Length>=2)
            {
                double response=Median(probes.Select(p=>p.Change));
                if(response>1e-6) yield return (group,response);
                continue;
            }
            var observations=Effects.Where(e=>e.Motor==group).ToArray();
            if(observations.Length<4) continue;
            double signal=Median(observations.Select(e=>e.Change));
            if(signal>1e-6) yield return (group,signal*observations.Length/(observations.Length+6));
        }
    }
}

public sealed class RecoveryState
{
    public List<ControlEffect> Window {get;init;}=[];
    public List<double[]> Starts {get;init;}=[];
    public List<Motor> Candidate {get;init;}=[];
    public List<Motor> Remaining {get;init;}=[];
    public List<Motor> Failed {get;init;}=[];
    public double[]? Origin {get;set;}
    public double Reference {get;set;}
    public double Floor {get;set;}
    public int Attempts {get;set;}
    public int Restorations {get;set;}
    public int Cooldown {get;set;}
    public Motor? LastRestored {get;set;}

    public void Record(ControlKnowledge knowledge,string source,Motor motor,double[] before,double[] after)
    {
        var effect=new ControlEffect(source,motor,ControlKnowledge.Change(before,after));
        if(Window.Any(e=>e.Source==source)) return;
        bool independent=knowledge.Remember(effect);
        Window.Add(effect);
        Starts.Add(before);
        if(Window.Count>16) Window.RemoveAt(0);
        if(Starts.Count>16) Starts.RemoveAt(0);
        if(Cooldown>0) Cooldown--;
        if(Origin==null)
        {
            // Hindsight also captures recoveries discovered during ordinary
            // exploration, including preparation with a different input.
            if(independent && Cooldown==0 && Window.Count==16 && Starts.Count==16)
            {
                double quiet=ControlKnowledge.Median(Window.Take(6).Select(e=>e.Change));
                double active=ControlKnowledge.Median(Window.Skip(8).Select(e=>e.Change));
                if(active>Math.Max(1e-6,quiet*3) &&
                    Window.Take(6).Count(e=>e.Change<active/3)>=5 &&
                    Window.Skip(8).All(e=>e.Change>active*.25) &&
                    Window.Skip(6).Take(2).Any(e=>e.Change<=active*.25) &&
                    ControlKnowledge.Change(Starts[6],after)>active)
                    Save(knowledge,source,Starts[6],Window.Skip(6).Select(e=>e.Motor).ToArray(),after);
            }
            return;
        }
        if(Remaining.Count==0 || Remaining[0]!=motor) { Reset(); return; }
        Remaining.RemoveAt(0);
        Candidate.Add(motor);
        // Compare two nonoverlapping windows to the pre-intervention floor.
        // A brief flash or a single transition cannot confirm a recovery.
        double threshold=Math.Max(Floor*2,Reference*.15);
        if(Candidate.Count>=8 && ControlKnowledge.Median(Window.TakeLast(4).Select(e=>e.Change))>threshold &&
            ControlKnowledge.Median(Window.TakeLast(8).Take(4).Select(e=>e.Change))>threshold)
        {
            if(independent) Save(knowledge,source,Origin,Candidate.ToArray(),after);
            LastRestored=motor;
            Restorations++;
            Cooldown=Candidate.Count;
            Failed.Clear();
            Reset();
        }
        else if(Remaining.Count==0)
        {
            Failed.Add(Candidate[0]);
            Reset();
        }
    }

    private static void Save(ControlKnowledge knowledge,string source,double[] start,Motor[] steps,double[] after)
    {
        if(knowledge.Recoveries.Any(x=>x.Source==source)) return;
        knowledge.Recoveries.Add(new(source,start,steps,after));
        if(knowledge.Recoveries.Count>32) knowledge.Recoveries.RemoveAt(0);
    }

    private void Reset()
    {
        Origin=null;
        Candidate.Clear();
        Remaining.Clear();
    }

    public Motor? Select(ControlKnowledge knowledge,double[] now,Motor[] menu,bool exploring,int decisions)
    {
        if(Remaining.Count>0)
        {
            if(menu.Contains(Remaining[0])) return Remaining[0];
            Reset();
        }
        if(Cooldown>0 && LastRestored!=null && menu.Contains(LastRestored))
        {
            if(Window.TakeLast(4).Any(x=>x.Change>Reference*.15)) return LastRestored;
            Cooldown=0;
        }
        var strengths=knowledge.Rank().Where(p=>menu.Contains(p.Motor)).OrderByDescending(p=>p.Strength).ToArray();
        if(strengths.Length==0) return null;
        var best=strengths[0];
        double typical=ControlKnowledge.Median(Window.TakeLast(7).Select(x=>x.Change));
        bool stalled=Window.Count>=7 && typical<best.Strength*.3;
        if(!stalled)
        {
            if(Window.Count>=7 && typical>best.Strength*.6) Failed.Clear();
            // Periodically leave room for exploration even with prior knowledge.
            return exploring && decisions%5!=4 ? best.Motor : null;
        }
        var known=knowledge.Recoveries.Where(r=>r.Steps.Length>0 && !Failed.Contains(r.Steps[0]) &&
            r.Steps.All(menu.Contains) && ControlKnowledge.Change(r.Start,now)<=Math.Max(best.Strength,
                ControlKnowledge.Change(r.Start,r.End)*.25))
            .MinBy(r=>SkillMemory.Distance(now,r.Start));
        var retry=strengths.FirstOrDefault(p=>!Failed.Contains(p.Motor)).Motor;
        if(known==null && retry==null)
        {
            // Unconstrained curiosity can immediately pick the failed
            // control again. Give another input a turn before reopening it.
            var alternative=menu.Where(m=>!Failed.Contains(m))
                .MinBy(m=>Window.Count(x=>x.Motor==m));
            Failed.Clear();
            return alternative;
        }
        Floor=typical;
        Reference=best.Strength;
        Origin=now;
        Attempts++;
        // Use the duration of a previously sustained response to bound a
        // trial. Re-evaluate after every input, including a learned sequence.
        if(known!=null) Remaining.AddRange(known.Steps);
        else
        {
            int run=0,longest=0;
            foreach(var e in knowledge.Effects)
            {
                run=e.Motor==retry && e.Change>Reference*.15 ? run+1 : 0;
                longest=Math.Max(longest,run);
            }
            Remaining.AddRange(Enumerable.Repeat(retry!,Math.Clamp(longest,8,24)));
        }
        return Remaining[0];
    }
}
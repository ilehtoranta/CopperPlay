namespace CopperPlay;

// The caller retains the actual simulator. A node number denotes an exact input
// history, never an address, a hash of the screen or the simulator's hidden state.
public sealed record Experiment<T>(string Control, string Target, string Timing, T[] Inputs)
{
    // The host has measured a missing input method after this exact setup.
    public bool RestoresControl { get; init; }
    public Hold? Hold { get; init; }
    public ControlWindow? Window { get; init; }
}
public sealed record Prediction(string Control, string Target, string Effect, string Reason, string? Timing = null, string? Objective = null);
public sealed record ControlEvidence(string Control,string[] Labels,string[] Effects,int Trials,int Unresponsive)
{
    public string Target { get; init; } = "";
}
public sealed record ObjectiveEvidence(string Target,string Effect,string Claim,int Support,int Contradictions)
{
    public string Control { get; init; } = "";
    public string? Timing { get; init; }
}
public sealed record Observation(string[] Visible, string[] Objectives, string Conditions);
public sealed record TrialResult(Observation After, string[] Compared, string[] Activation,
    string[] Pictures, int Elapsed, int Simulated, int Copies, bool SceneChange = false)
{
    public CameraMotion Camera { get; init; }
    public WorldChange? Change { get; init; }
    public SoundCue[] Sounds { get; init; }=[];
}
public sealed record Position<T>(int Parent, Experiment<T>? Action, TrialResult Result,
    string[] Effects, int Depth, int Time, string Reason)
{
    // Surveyed menu awaiting advice. Only Choices is available for expansion.
    public Experiment<T>[]? PendingChoices { get; set; }
    public Experiment<T>[]? Choices { get; set; }
    public SpatialPlan[] Routes { get; set; } = [];
    public OutcomeModel? PriorForecast { get; init; }
    public Prediction[] Advice { get; set; } = [];
    public string? Review { get; set; }
    public bool Consulted { get; set; }
    public string? ReviewEvidence { get; set; }
    public int SurveyFields { get; set; }
    public ControlPreview[] Previews { get; set; } = [];
    public VisualMemory? Visual { get; set; }
}

public sealed record EpisodeLimits(int Transitions, int Fields, int Nodes, int Depth);
public sealed record ExperimentRequest<T>(int Parent, Experiment<T> Action, string Reason);
public sealed record EpisodeStop(string Reason, int Transitions, int Fields);

public enum Review { Incomplete, Uncertain, Complete }

public static class Completion
{
    // Reviewers must cite at least one actual frame. No advice is a verdict.
    public static bool Verified(bool replayMatched, Review review, int frames, int[] references) =>
        replayMatched && review == Review.Complete && frames >= 2 && references.Length > 0 &&
        references.All(i => i >= 0 && i < frames);
}

// Incremental search across disposable attempts. Expansion, advice and review
// can be interrupted between decisions without committing anything in the host.
public sealed partial class EpisodeSearch<T>
{
    public List<Position<T>> Positions { get; init; } = [];
    public int Transitions => Positions.Sum(n => n.Result.Copies+n.Previews.Length);
    public int Fields => Positions.Sum(n => n.Result.Simulated+n.SurveyFields);

    public static EpisodeSearch<T> Start(Observation observation) => new()
    {
        Positions = { new(-1,null,new(observation,[],[],[],0,0,0),[],0,0,"origin") }
    };

    public IEnumerable<Position<T>> Route(int index)
    {
        var path = new Stack<Position<T>>();
        for (;index>0;index=Positions[index].Parent) path.Push(Positions[index]);
        return path;
    }

    public static bool SameIntent(Experiment<T> a, Experiment<T> b) =>
        a.Control==b.Control && a.Target==b.Target && a.Timing==b.Timing;

    public int Observe(ExperimentRequest<T> request, TrialResult result)
    {
        var parent=Positions[request.Parent];
        if (result.Copies<1 || result.Elapsed<1 || result.Simulated<result.Elapsed ||
            result.Pictures.Length!=request.Action.Inputs.Length ||
            Positions.Any(n => n.Parent==request.Parent && SameIntent(n.Action!,request.Action)))
            throw new InvalidOperationException("Invalid or repeated experiment.");
        // Changes shared by both branches are time effects. Activation evidence
        // alone (selection, label, spent resource) cannot prove a world effect.
        var effects=result.After.Visible.Except(result.Compared).Except(result.Activation).ToArray();
        var forecast=Forecast(request.Parent,request.Action);
        Positions.Add(new(request.Parent,request.Action,result,effects,parent.Depth+1,
            checked(parent.Time+result.Elapsed),request.Reason)
            { PriorForecast=Focus(request.Parent,request.Action.Target)==null && forecast.RepeatPenalty==0 ? null : forecast });
        return Positions.Count-1;
    }

    private static bool Responsive(Position<T> p) => p.Result.Activation.Length>0 || p.Effects.Length>0;
    private static bool Observed(Position<T> p,string effect) => p.Effects.Contains(effect) ||
        effect=="response" && p.Result.Activation.Length>0;

    // A silent test refutes a predicted response. It cannot disprove a
    // downstream effect that required an activation we never detected.
    private static bool Testable(Position<T> p,string effect) =>
        effect=="response" || p.Result.Activation.Length>0;

    public (int Support,int Against) Evidence(int index, Experiment<T> action,string effect)
    {
        var samples=Positions.Skip(1).Where(p=>SameIntent(p.Action!,action) &&
            Positions[p.Parent].Result.After.Conditions==Positions[index].Result.After.Conditions);
        return (samples.Count(s=>Observed(s,effect)),
            samples.Count(s=>!Observed(s,effect) && Testable(s,effect)));
    }

    // A proposed landmark role can survive a change of view. A prediction
    // earns support only from the precise experiment that tested it.
    public ObjectiveEvidence[] Objectives(int? index=null) => ObjectivesByContext()
        .Where(x=>index==null || x.Conditions==Positions[index.Value].Result.After.Conditions)
        .Select(x=>x.Evidence).ToArray();

    private IEnumerable<(string Conditions,ObjectiveEvidence Evidence)> ObjectivesByContext() =>
        Positions.SelectMany((p,i)=>p.Advice.Select(h=>(i,h,p.Result.After.Conditions)))
        .GroupBy(pair=>(pair.h.Control,pair.h.Target,pair.h.Timing,pair.h.Effect,pair.Conditions))
        .Select(group=>
        {
            var tests=group.SelectMany(pair=>Positions.Where(n=>n.Parent==pair.i &&
                n.Action!.Control==pair.h.Control && n.Action.Target==pair.h.Target &&
                (pair.h.Timing==null || n.Action.Timing==pair.h.Timing))).Distinct();
            var evidence=tests.GroupBy(n=>n.Parent).ToArray();
            bool Hit(Position<T> p)=>Observed(p,group.Key.Effect);
            return (group.Key.Conditions,new ObjectiveEvidence(group.Key.Target,group.Key.Effect,
                group.First().h.Objective ?? group.First().h.Reason,
                evidence.Count(g=>g.Any(Hit)),
                evidence.Count(g=>!g.Any(Hit) && g.Any(t=>Testable(t,group.Key.Effect))))
                { Control=group.Key.Control,Timing=group.Key.Timing });
        });

    // Retain conflicting labels. Text from a single noisy OCR reading is
    // evidence for the adviser, never an executable control mapping.
    public ControlEvidence[] Controls() => Positions.Skip(1).GroupBy(p=>(p.Action!.Control,p.Action.Target))
        .Select(group=>new ControlEvidence(group.Key.Control,
            group.SelectMany(p=>p.Result.Activation).Where(a=>a.StartsWith("label ",StringComparison.Ordinal))
                .Distinct().Take(6).ToArray(),
            group.SelectMany(p=>p.Effects).Distinct().Take(12).ToArray(),group.Count(),
            group.Count(p=>!Responsive(p))) { Target=group.Key.Target }).ToArray();

    public bool Candidate(int index)
    {
        var node=Positions[index];
        return node.Review==null && (node.Result.SceneChange ||
            node.Result.After.Objectives.Intersect(node.Result.After.Visible).Any());
    }

    public EpisodeStop? Limit(EpisodeLimits bounds) =>
        Positions.Count>=bounds.Nodes ? new("state limit",Transitions,Fields) :
        Transitions>=bounds.Transitions ? new("transition limit",Transitions,Fields) :
        Fields>=bounds.Fields ? new("simulation limit",Transitions,Fields) : null;

    // Activation helps discover controls, but even a different highlight or
    // OCR value on each step must not reset the search for a world effect.
    private const int StallWindow=4;
    private int[] Stalls()
    {
        var counts=new int[Positions.Count];
        for(int i=1;i<Positions.Count;i++)
        {
            var n=Positions[i];
            bool novel=n.Effects.Length>0;
            if(novel)
            {
                var facts=n.Effects.ToHashSet();
                for(int p=n.Parent;p>0 && facts.Count>0;p=Positions[p].Parent)
                {
                    facts.ExceptWith(Positions[p].Effects);
                }
                novel=facts.Count>0;
            }
            if(!novel) counts[i]=counts[n.Parent]+(n.Action!.RestoresControl ? 0 : 1);
        }
        return counts;
    }

    // Revisit a fork with an untried alternative. Prefer the parent of a
    // working input that disappeared from the stalled branch's menu.
    private int Rewind(int[] stalls,ILookup<int,Position<T>> children)
    {
        int tip=Positions.Count-1;
        if(stalls[tip]<StallWindow) return -1;
        var menu=Positions[Positions[tip].Parent].Choices;
        int fallback=-1;
        for(int id=tip;id>0;id=Positions[id].Parent)
        {
            var child=Positions[id];
            int parent=child.Parent;
            if(!Responsive(child) || stalls[parent]>=StallWindow ||
                Positions[parent].Choices is not { Length:>0 } choices) continue;
            var untried=choices.Where(a=>!children[parent].Any(c=>SameIntent(a,c.Action!))).ToArray();
            if(untried.Length==0) continue;
            if(menu!=null && !menu.Any(a=>a.Control==child.Action!.Control) &&
                untried.Any(a=>a.Control==child.Action!.Control)) return parent;
            if(stalls[id]==0) return parent;
            if(fallback<0) fallback=parent;
        }
        return fallback;
    }

    // The host can supply a lazy menu. A null action requests observations at
    // an unexpanded position. Never merge histories on visual resemblance.
    public int Next(EpisodeLimits limits, out ExperimentRequest<T>? request) =>
        Next(limits,out request,a=>a.Control);

    // Group alternative targets and timings by the actual input control.
    // A host can exclude navigation, waits and setup by returning null.
    public int Next(EpisodeLimits limits, out ExperimentRequest<T>? request,
        Func<Experiment<T>,string?> identify)
    {
        request=null;
        if (Limit(limits)!=null) return -1;
        var tip=Positions[^1];
        if((tip.Action?.RestoresControl==true || tip.Reason==RecoveryReason) &&
            tip.Choices==null && tip.Depth<limits.Depth &&
            tip.Review!=nameof(Review.Complete)) return Positions.Count-1;

        var actions=Positions.Skip(1).Where(p=>!p.Action!.RestoresControl).ToArray();
        var controls=actions.ToLookup(p=>identify(p.Action!));
        // Reserve one decision in three for the best available untested
        // control, even on a previously expanded or lower-scoring branch.
        bool explore=actions.Length%3==2;
        ExperimentRequest<T>? probe=null;
        double probeValue=double.NegativeInfinity;
        var children=Positions.Skip(1).ToLookup(n => n.Parent);
        var consequences=Consequences();
        bool followRetry=tip.Reason==RecoveryReason && consequences.Any(f=>
            f.Observed==Positions.Count-1 && f.Direction>0);
        if(Recover(limits.Depth,consequences,children) is {} retry)
        {
            request=retry;
            return retry.Parent;
        }
        var outcomes=consequences.GroupBy(f=>f.Event)
            .ToDictionary(g=>g.Key,g=>Math.Sign(g.Sum(f=>f.Direction)));
        var learned=outcomes.GroupBy(pair=>
        {
            var a=Positions[pair.Key].Action!;
            return (a.Control,a.Target,a.Timing);
        }).ToDictionary(g=>g.Key,g=>
        {
            var votes=g.GroupBy(p=>Positions[p.Key].Parent).Select(f=>Math.Sign(f.Sum(p=>p.Value))).ToArray();
            return Math.Abs(votes.Sum())>=2 ? Math.Sign(votes.Sum()) : 0;
        });
        var plans=Plans(Positions.Count-1);
        var sounds=Sounds(consequences);
        var mechanisms=actions.ToLookup(p=>p.Action!.Control);
        var stalls=Stalls();
        int rewind=Rewind(stalls,children);
        var known=Positions.SelectMany(p => p.Effects).GroupBy(s=>s)
            .ToDictionary(g=>g.Key,g=>g.Count());
        // Keep different histories even if they look alike. Prefer the
        // earliest arrival for a repeated effect, then revisit the rest.
        Position<T> Source(Position<T> n) => n.Action?.RestoresControl==true ? Positions[n.Parent] : n;
        (int,bool,string) Arrival(Position<T> n) =>
            (n.Depth,n.Action?.RestoresControl==true,string.Join("|",Source(n).Effects));
        var earliest=Positions.Where(n=>n.Choices is not {Length:0})
            .GroupBy(Arrival)
            .ToDictionary(g=>g.Key,g=>g.Min(n=>n.Time));
        var roles=ObjectivesByContext().ToLookup(x=>(x.Evidence.Control,x.Evidence.Target,x.Conditions),x=>x.Evidence);
        var observations=Positions.Skip(1).ToLookup(t=>(t.Action!.Control,t.Action.Target,t.Action.Timing,
            Positions[t.Parent].Result.After.Conditions));
        double best=double.NegativeInfinity;
        int choice=-1;
        for(int i=0;i<Positions.Count;i++)
        {
            var n=Positions[i];
            if (n.Depth>=limits.Depth || n.Review==nameof(Review.Complete)) continue;
            var tried=children[i].ToArray();
            var plan=plans[i];
            // Give an unexpanded continuation several ordinary decisions
            // to reveal delayed consequences. Preserve time-sensitive
            // alternatives and return to normal ranking at the horizon.
            bool extend=plan.Milestone!=null && plan.StepsSinceChange<Horizon && tried.Length==0;
            // A setup may separate a useful effect from its next decision.
            // Once recovery exposes new controls, continue the effect there.
            // The old fallback menu remains available, without the same
            // novelty bonus a second time.
            bool restored=tried.Any(t=>t.Action!.RestoresControl && t.Choices!=null &&
                t.Choices.Any(a=>!a.RestoresControl && n.Choices?.Any(b=>b.Control==a.Control)!=true));
            double novelty=restored ? 0 : Source(n).Effects.Sum(e=>1.0/known[e]);
            double score=(novelty>0 ? 2+Math.Min(4,novelty*3) : 0)+Math.Min(n.Depth,8)*.16
                -tried.Length*1.35-(n.Review!=null ? 4 : 0);
            if(extend) score+=6+Math.Min(plan.Advances,4)-plan.StepsSinceChange*.45;
            if(!restored) score+=Progress(n.Action?.RestoresControl==true ? n.Parent : i)*5;
            score+=outcomes.GetValueOrDefault(i)*3;
            if(followRetry && i==Positions.Count-1) score+=8;
            if(!restored && n.Review==null && n.Action?.RestoresControl!=true)
                score+=sounds.Bias(n.Result.Sounds,n.Result.Elapsed);
            // Finish a short rollout before trying every sibling at the
            // same depth. Coverage turns, exhausted menus and the horizon
            // still release the search to other branches.
            if(extend && i==Positions.Count-1 && plan.StepsSinceChange>0) score+=9;
            if(!extend && stalls[i]>=StallWindow) score-=Math.Min(8,stalls[i]);
            if(i==rewind && plans[^1].StepsSinceChange>=Horizon) score+=6;
            if(restored) score-=3;
            if(!extend && earliest.TryGetValue(Arrival(n),out int fastest) && n.Time>fastest)
                score-=8;
            if(i>0 && !Responsive(n) && !n.Action!.RestoresControl)
            {
                score-=.75;
                if(Positions[n.Parent].Action is { } prior && SameIntent(n.Action!,prior)) score-=3;
            }
            if (n.Choices==null)
            {
                if(score>best) (best,choice,request)=(score,i,null);
                continue;
            }
            if(n.Choices.Length==0) continue;
            foreach(var a in n.Choices)
            {
                if(tried.Any(t=>SameIntent(t.Action!,a))) continue;
                var hypotheses=n.Advice.Where(h=>h.Control==a.Control && h.Target==a.Target &&
                    (h.Timing==null || h.Timing==a.Timing)).ToArray();
                var attempts=tried.Where(t=>t.Action!.Control==a.Control && t.Action.Target==a.Target).ToArray();
                var expected=n.Result.After.Objectives.Concat(hypotheses.Select(h=>h.Effect))
                    .Where(e=>e!="response").Distinct();
                var priorTests=observations[(a.Control,a.Target,a.Timing,n.Result.After.Conditions)];
                bool supported=priorTests.Any(t=>t.Effects.Intersect(expected).Any());
                var target=roles[(a.Control,a.Target,n.Result.After.Conditions)]
                    .Where(g=>g.Timing==null || g.Timing==a.Timing);
                bool informative=target.Any(g=>g.Contradictions==0 && g.Support==0);
                bool unlikely=target.Any() && target.All(g=>g.Contradictions>g.Support);
                // Failed mechanisms on the same landmark inform other branches
                // only under matching observed conditions.
                bool silent=!a.RestoresControl && priorTests.Count()>=2 && !priorTests.Any(Responsive);
                bool refuted=hypotheses.Any(h=>!priorTests.Any(t=>Observed(t,h.Effect)) &&
                    priorTests.Count(t=>Testable(t,h.Effect))>=2);
                bool contradicted=attempts.Length>=2 && hypotheses.Length>0 &&
                    !attempts.Any(t=>hypotheses.Any(h=>Observed(t,h.Effect)));
                var key=a.RestoresControl ? null : identify(a);
                var history=controls[key];
                bool unseen=key!=null && !history.Any();
                bool worldPrediction=hypotheses.Any(h=>h.Effect!="response");
                bool pursue=plan.Pending is { } goal && goal.Control==a.Control && goal.Target==a.Target;
                var value=score+(supported ? 4 : a.RestoresControl ? 3 : 0)
                    +(worldPrediction ? 2 : hypotheses.Length>0 ? .8 : 0)
                    +(informative ? .6 : 0)-(unlikely ? 2 : 0)
                    -(contradicted || refuted || silent ? 5 : 0)-attempts.Length*.6;
                if(unseen) value+=.5;
                value+=learned.GetValueOrDefault((a.Control,a.Target,a.Timing))*2;
                var forecast=Forecast(i,a,mechanisms[a.Control]);
                value+=forecast.ExpectedGain*7-forecast.RepeatPenalty;
                var preview=a.Hold==null ? null : n.Previews.FirstOrDefault(p=>p.Control==a.Control && p.Target==a.Target);
                if(preview!=null)
                {
                    value+=preview.Advantage;
                    value+=sounds.Bias(preview.Sounds,a.Hold!.Fields);
                    if(a.Hold!.Fields>preview.Feedback) value-=4;
                    else if(a.Hold.Fields==preview.Feedback && preview.Advantage>0) value+=1;
                }
                if(a.Window is {} window && !silent && !refuted && preview?.Assessment is not ("unstable" or "scroll only" or "background"))
                    value+=window.Priority;
                if(pursue && !silent && !refuted) value+=3;
                if(extend && key!=null && history.Any(t=>t.Action!.Timing==a.Timing && t.Effects.Length>0) &&
                    a.Control!=plan.Milestone!.Control) value+=1.5;
                if(extend && plan.StepsSinceChange>0 && Source(n).Effects.Length==0 &&
                    key!=null && Source(n).Action is { } recent && identify(recent)==key) value-=2;
                else if(key!=null && history.Count()>=3 && !history.Any(t=>t.Effects.Length>0))
                    value-=Math.Min(3,history.Count(t=>t.Result.Activation.Length>0)*.35);
                // When a bottom-up probe already achieved this effect,
                // allocate the next test to another mechanism first.
                if(attempts.Any(t=>t.Effects.Length>0 && t.Choices is not {Length:0})) value-=2;
                if(n.Action is { } priorAction && SameIntent(a,priorAction) && n.Effects.Length==0) value-=2;
                // Fallbacks remain ordinary candidates after a successful
                // repair, but cannot take the reserved exploration turn
                // away from the restored menu.
                if(explore && unseen && !restored && value>probeValue)
                {
                    probeValue=value;
                    probe=new(i,a,"sample untested control");
                }
                if(value<=best) continue;
                string reason=forecast.ExpectedGain>.15 ? "advance toward waypoint" :
                    a.Window is {Priority:>0} w && !silent && !refuted ? w.Mode+" control" :
                    pursue ? "pursue route subgoal" :
                    extend ? "extend promising sequence" :
                    i==rewind ? "return to productive fork" :
                    a.RestoresControl ? "recover measured control" :
                    supported ? "retest observed effect" :
                    attempts.Length>0 ? "vary timing or aim" :
                    hypotheses.Length>0 ? "test prediction" :
                    informative ? "distinguish competing objectives" :
                    unseen ? "sample untested control" :
                    tried.Length>0 ? "switch after comparison" : "explore continuation";
                (best,choice,request)=(value,i,new(i,a,reason));
            }
        }
        if(probe!=null && !followRetry && request?.Action.RestoresControl!=true)
        {
            request=probe;
            return probe.Parent;
        }
        return choice;
    }
}

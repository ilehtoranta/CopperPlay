using System.Text.Json;
using Xunit.Abstractions;

namespace CopperPlay.Tests;

public sealed class EpisodeSearchTests(ITestOutputHelper log)
{
    private static readonly EpisodeLimits Limits=new(512,4096,257,12);

    // A test-only relay panel. The hidden wiring, resource costs and clock
    // are never part of a CopperPlay position or prediction.
    private sealed record State(int Stage,int Charge,int Time,bool Lost);
    private sealed record Press(int Button,int Delay);
    private sealed class Panel
    {
        private readonly int[] wiring;
        private readonly int window, neutral, goal, deadline, charge;
        private readonly bool moving, scarce, decoy, delayed;
        private readonly int[] layout;
        internal readonly State Start;
        internal readonly Experiment<Press>[] Buttons;
        internal Panel(int family,int seed)
        {
            var random=new Random(seed);
            moving=family is 3 or 5;
            scarce=family is 4 or 5;
            decoy=family is 1 or 5;
            goal=random.Next(2,20);
            delayed=family is 2 or 5;
            layout=random.GetItems(new[]{17,31,43,59,73,91},3);
            neutral=family is 2 or 5 ? random.Next(1,3) : 1;
            window=moving ? random.Next(3) : 0;
            wiring=Enumerable.Range(0,family==5?6:4).Select(_=>random.Next(3)).ToArray();
            if(delayed) wiring[neutral+1]=wiring[neutral];
            deadline=wiring.Length+window+(moving ? 0 : 2);
            charge=scarce?wiring.Length:10;
            Start=new(0,charge,0,false);
            Buttons=Enumerable.Range(0,3).SelectMany(b=>Enumerable.Range(0,moving?3:1)
                .Select(d=>new Experiment<Press>($"switch {b}",$"pad {layout[b]}",$"+{d}",[new(b,d)]))).ToArray();
        }
        internal bool Won(State s) => !s.Lost && s.Stage==wiring.Length;
        internal State Advance(State s,Press input)
        {
            int time=s.Time+input.Delay+1;
            if(input.Button<0) return s with {Time=time};
            if(s.Lost || Won(s)) throw new InvalidOperationException();
            bool timed=moving && s.Stage==wiring.Length-1;
            bool hit=wiring[s.Stage]==input.Button && (!timed || time==deadline);
            int next=s.Stage+(hit?1:0);
            int energy=s.Charge-1;
            bool lost=time>deadline || next<wiring.Length &&
                (energy==0 || time==deadline || !hit && (decoy || !scarce));
            return new(next,energy,time,lost);
        }

        internal Observation See(State s)
        {
            string target=$"lamp {goal}";
            var facts=new List<string> { $"charge {s.Charge}",$"clock {s.Time}" };
            if(s.Lost) facts.Add("panel dark");
            else if(Won(s)) facts.Add(target);
            else if(s.Stage>0 && s.Stage!=neutral) facts.Add($"gate {s.Stage}");
            if(decoy && !s.Lost) facts.Add($"lamp {goal+1}");
            if(moving && !s.Lost) facts.Add($"marker {s.Time%3}");
            return new(facts.ToArray(),[target],string.Join(',',facts));
        }

        internal Experiment<Press>[] Legal(State s) => s.Lost || Won(s) ? [] : Buttons;

        // Test-side feasibility check, never passed to the solver.
        internal void CheckFeasible()
        {
            var state=Start;
            for(int i=0;i<wiring.Length;i++)
                state=Advance(state,new(wiring[i],i==wiring.Length-1 ? window : 0));
            Assert.True(Won(state));
        }
    }

    private static string Render(Observation o)=>string.Join("|",o.Visible);
    private static int Solve(Panel panel)
    {
        panel.CheckFeasible();
        var states=new List<State>{panel.Start};
        var engine=EpisodeSearch<Press>.Start(panel.See(panel.Start));
        int switches=0;
        while(engine.Limit(Limits)==null)
        {
            int i=engine.Next(Limits,out var request);
            if(i<0) break;
            var parent=states[i];
            if(request==null)
            {
                var node=engine.Positions[i];
                node.Choices=panel.Legal(parent);
                // A fixed, fallible suggestion. No access to the wiring.
                if(i==0)
                {
                    var first=node.Choices[0];
                    node.Advice=[new(first.Control,first.Target,node.Result.After.Objectives[0],"test closest pad")];
                }
                continue;
            }
            var press=request.Action.Inputs.Single();
            var child=panel.Advance(parent,press);
            var baseline=panel.See(panel.Advance(parent,press with {Button=-1}));
            var after=panel.See(child);
            int elapsed=child.Time-parent.Time;
            string[] activation=after.Visible.Where(f=>f.StartsWith("charge ")).ToArray();
            int id=engine.Observe(request,new(after,baseline.Visible,activation,[Render(after)],elapsed,2*elapsed,2));
            if(i!=states.Count-1) switches++;
            states.Add(child);
            if(!engine.Candidate(id)) continue;
            var replay=panel.Start;
            foreach(var step in engine.Route(id))
            {
                replay=panel.Advance(replay,step.Action!.Inputs.Single());
                Assert.Equal(step.Result.Pictures[0],Render(panel.See(replay)));
            }
            Assert.True(panel.Won(replay));
            if(engine.Positions.Any(n=>n.Result.After.Visible.Contains("panel dark"))) Assert.True(switches>0);
            Assert.True(engine.Positions[id].Depth>=4);
            Assert.Contains(engine.Route(id),n=>n.Effects.Length==0);
            Assert.InRange(engine.Transitions,1,Limits.Transitions);
            Assert.InRange(engine.Fields,1,Limits.Fields);
            return engine.Transitions;
        }
        throw new InvalidOperationException($"Exhausted after {engine.Transitions} transitions");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void UnseenTimedChallenges(int family)
    {
        int seed=int.Parse(Environment.GetEnvironmentVariable("COPPERPLAY_TEST_SEED")??"2026");
        for(int variant=0;variant<4;variant++)
        {
            int number=seed+family*100+variant;
            var result=Solve(new(family,number));
            log.WriteLine($"family {family}, seed {number}, {result} transitions");
        }
    }

    [Fact]
    public void CoverageSamplesEveryControlDespiteManyTargetsAndPersistentAdvice()
    {
        var obs=new Observation([],["goal"],"view");
        var engine=EpisodeSearch<int>.Start(obs);
        var root=engine.Positions[0];
        root.Choices=Enumerable.Range(0,12).SelectMany(control=>Enumerable.Range(0,9)
            .Select(target=>new Experiment<int>("button",$"{control}/{target}","now",[control])))
            .Prepend(new("wait","none","now",[-1])).ToArray();
        root.Advice=root.Choices.Skip(1).Take(9).Select(a=>new Prediction(a.Control,a.Target,
            "motion","one appealing control")).ToArray();
        static string? Id(Experiment<int> a)=>a.Control=="wait" ? null : a.Inputs[0].ToString();
        var seen=new HashSet<string>();
        for(int i=1;i<=36 && seen.Count<12;i++)
        {
            if(i==6) engine=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(engine))!;
            Assert.Equal(0,engine.Next(Limits,out var action,Id));
            bool fresh=Id(action!.Action) is { } key && seen.Add(key);
            if(i%3==0) Assert.True(fresh);
            int child=engine.Observe(action,new(obs,[],["highlight "+i],["picture"],1,2,2));
            engine.Positions[child].Choices=[];
        }
        Assert.Equal(12,seen.Count);
    }

    [Fact]
    public void WorldChangeOutranksNewInterfaceReadingsEvenAfterARecovery()
    {
        var obs=new Observation([],["goal"],"view");
        var engine=EpisodeSearch<int>.Start(obs);
        Experiment<int> button=new("button","one","now",[1]);
        var second=button with { Target="two" };
        engine.Positions[0].Choices=[button,second];
        int ui=engine.Observe(new(0,button,"test"),new(obs,[],["counter +1","label"],["a"],1,2,2));
        int world=engine.Observe(new(0,second,"test"),new(obs with {Visible=["path"]},[],[],["b"],1,2,2));
        engine.Positions[ui].Choices=[button];
        engine.Positions[ui].Advice=[new("button","one","response","count again")];
        var repair=new Experiment<int>("scan","restore","now",[3]) {RestoresControl=true};
        engine.Positions[world].Choices=[repair,new("fallback","other","now",[4])];
        engine.Positions[world].Advice=[new("fallback","other","motion","try this instead")];
        int restored=engine.Observe(new(world,repair,"repair"),new(obs,[],[],["c"],1,2,2));
        Assert.Equal(restored,engine.Next(Limits,out var survey));
        Assert.Null(survey);
        engine.Positions[restored].Choices=[second];
        Assert.Equal(restored,engine.Next(Limits,out var next));
        Assert.Equal(second,next!.Action);
        Assert.Empty(engine.Positions[ui].Effects);
    }

    [Fact]
    public void ChangingInterfaceTextCannotKeepAStalledBranchAlive()
    {
        var obs=new Observation([],["goal"],"same");
        var engine=EpisodeSearch<int>.Start(obs);
        int tip=0;
        for(int i=0;i<5;i++)
        {
            Experiment<int> a=new("button","readout","now",[1]);
            engine.Positions[tip].Choices=i==0 ? [a,a with {Target="other"}] : [a];
            tip=engine.Observe(new(tip,a,"test"),new(obs,[],["label "+i],["image"],1,2,2));
        }
        Assert.Equal(0,engine.Next(Limits,out var next));
        Assert.Equal("return to productive fork",next!.Reason);
        Assert.Equal("other",next.Action.Target);
    }

    [Fact]
    public void SilenceRefutesResponseButNotAnUnactivatedMechanism()
    {
        var obs=new Observation([],["goal"],"ready");
        var engine=EpisodeSearch<int>.Start(obs);
        var root=engine.Positions[0];
        Experiment<int> press=new("dial","apply","quick",[1]);
        var other=press with { Target="cancel" };
        root.Choices=[press,other];
        root.Advice=[new("dial","apply","response","lights up"),
            new("dial","apply","response","same prediction"),
            new("dial","apply","motion","moves a part")];
        engine.Observe(new(0,press,"test"),new(obs,[],[],["a"],1,2,2));
        engine.Observe(new(0,other,"test"),new(obs,[],["highlight"],["b"],1,2,2));
        Assert.Equal((0,1),engine.Evidence(0,press,"response"));
        Assert.Equal((0,0),engine.Evidence(0,press,"motion"));
        Assert.Equal((1,0),engine.Evidence(0,other,"response"));
        Assert.Equal(1,engine.Objectives().Single(o=>o.Effect=="response").Contradictions);
        Assert.Equal(0,engine.Objectives().Single(o=>o.Effect=="motion").Contradictions);
        Assert.Equal(1,engine.Controls().Single(c=>c.Target=="apply").Unresponsive);
        Assert.Equal(0,engine.Controls().Single(c=>c.Target=="cancel").Unresponsive);
    }

    [Theory]
    [InlineData("ready","quick","dial",false)]
    [InlineData("armed","quick","dial",true)]
    [InlineData("ready","slow","dial",true)]
    [InlineData("ready","quick","lever",true)]
    public void RepeatedSilenceOutweighsAdviceOnlyForMatchingTests(
        string conditions,string timing,string control,bool shouldRetry)
    {
        var obs=new Observation([],["goal"],"ready");
        var engine=EpisodeSearch<int>.Start(obs);
        Experiment<int> press=new("dial","apply","quick",[1]);
        var current=press with { Control=control,Timing=timing };
        int parent=0;
        for(int i=0;i<2;i++)
        {
            var setup=new Experiment<int>("setup",i.ToString(),"direct",[2]);
            var n=engine.Positions[parent];
            n.Choices=[press,setup];
            int failed=engine.Observe(new(parent,press,"probe"),new(obs,[],[],["a"],1,2,2));
            engine.Positions[failed].Choices=[];
            parent=engine.Observe(new(parent,setup,"setup"),
                new(obs with { Conditions=i==0 ? "ready":conditions },[],["selection"],["b"],1,2,2));
        }
        var tip=engine.Positions[parent];
        tip.Choices=[current,new("other","alternative","now",[3])];
        tip.Advice=[new(control,"apply","response","try again",timing)];
        Assert.Equal(parent,engine.Next(Limits,out var next));
        Assert.Equal(shouldRetry,next!.Action==current);
    }

    [Fact]
    public void AMeasuredRecoveryCanBeatSpeculativeFallbackAndRemainReplayable()
    {
        var obs=new Observation([],["signal"],"lost");
        var engine=EpisodeSearch<int>.Start(obs);
        var root=engine.Positions[0];
        root.Choices=[new("remote","try","now",[1]),new("scan","restore","now",[2]) { RestoresControl=true }];
        root.Advice=[new("remote","try","response","guess")];
        var restored=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(engine))!;
        restored.Next(Limits,out var next);
        Assert.True(next!.Action.RestoresControl);
        int visible=restored.Observe(next,new(obs with {Conditions="visible"},[],[],["a"],1,2,2));
        Assert.False(restored.Candidate(visible));
        restored.Positions[visible].Choices=[new("panel","apply","now",[3])];
        restored.Positions[visible].Advice=[new("panel","apply","signal","try measured panel")];
        Assert.Equal(visible,restored.Next(Limits,out var use));
        int end=restored.Observe(use!,new(obs with { Visible=["signal"] },[],[],["b"],1,2,2));
        Assert.True(restored.Candidate(end));
        Assert.Equal(new[]{2,3},restored.Route(end).SelectMany(n=>n.Action!.Inputs));
    }

    [Fact]
    public void AutonomousSearchEscapesAResponsiveDeadEndAndRecoversAnotherPanel()
    {
        // The simulator hides which panel can be recovered. The other
        // keeps acknowledging input, but its visible state never advances.
        var obs=new Observation([],["complete"],"start");
        var engine=EpisodeSearch<int>.Start(obs);
        var states=new List<int>{0};
        static int Advance(int state,int input)=>(state,input) switch
        {
            (0,1)=>1, (0,2)=>2, (2,3)=>3, (3,4)=>4, _=>state
        };
        var limits=Limits with { Nodes=24 };
        while(engine.Limit(limits)==null)
        {
            int i=engine.Next(limits,out var request);
            Assert.True(i>=0);
            int state=states[i];
            if(request==null)
            {
                var p=engine.Positions[i];
                var fallback=new Experiment<int>("remote","confirm","now",[5]);
                p.Choices=state switch
                {
                    0=>[new("panel","A","now",[1]),new("panel","B","now",[2])],
                    1=>[fallback],
                    2=>[fallback,new("scan","relocate","now",[3]) { RestoresControl=true }],
                    _=>[new("panel","confirm","now",[4])]
                };
                if(state is 1 or 2) p.Advice=[new("remote","confirm","response","guess")];
                continue;
            }
            int input=request.Action.Inputs.Single();
            int next=Advance(state,input);
            states.Add(next);
            string[] visible=next==4 ? ["complete"] : [];
            string[] activation=input==3 ? [] : ["response"];
            string view=next switch { 1 or 2=>"obscured",3=>"recovered",_=>"terminal" };
            int id=engine.Observe(request,new(new(visible,obs.Objectives,view),[],activation,[view],1,2,2));
            if(!engine.Candidate(id)) continue;
            Assert.Contains(engine.Positions,p=>p.Reason=="return to productive fork");
            var route=engine.Route(id).ToArray();
            Assert.Contains(route,p=>p.Action!.RestoresControl);
            Assert.Equal(4,route.SelectMany(p=>p.Action!.Inputs).Aggregate(0,Advance));
            return;
        }
        Assert.Fail("The search stayed on a dead branch.");
    }

    [Fact]
    public void RepeatedHighlightsDoNotHideAStallAfterLosingAnInputMethod()
    {
        var obs=new Observation([],["goal"],"view");
        var engine=EpisodeSearch<int>.Start(obs);
        var root=engine.Positions[0];
        root.Choices=[new("panel","first","now",[1]),new("panel","alternative","now",[2])];
        int tip=engine.Observe(new(0,root.Choices[0],"test"),new(obs,[],["selection"],["a"],1,2,2));
        for(int i=0;i<7;i++)
        {
            var node=engine.Positions[tip];
            node.Choices=[new("remote","button "+i,"now",[3]),new("remote","other","now",[4])];
            tip=engine.Observe(new(tip,node.Choices[0],"test"),new(obs,[],["response"],["b"],1,2,2));
        }
        var restored=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(engine))!;
        Assert.Equal(0,restored.Next(Limits,out var next));
        Assert.Equal("alternative",next!.Action.Target);
        Assert.Equal("return to productive fork",next.Reason);
        Assert.Equal(9,restored.Positions.Count);
    }

    [Fact]
    public void ContradictedLandmarkLosesPriorityEvenWhenAdviceIsReworded()
    {
        var obs=new Observation([],["scene"],"same");
        var search=EpisodeSearch<int>.Start(obs);
        var root=search.Positions[0];
        root.Choices=[new("tap","left","early",[1]),new("tap","left","late",[2]),new("tap","right","early",[3])];
        root.Advice=[new("tap","left","motion","first proposal"),new("tap","left","motion","reworded")];
        int child=search.Observe(new(0,root.Choices[0],"test"),new(obs,[],["selection"],["a"],1,2,2));
        search.Positions[child].Choices=[];
        Assert.Equal(1,Assert.Single(search.Objectives()).Contradictions);
        search.Next(Limits,out var next);
        Assert.Equal("right",next!.Action.Target);
    }

    [Fact]
    public void AlignOnlyUniqueConsistentFeatures()
    {
        Landmark[] marks=[new("a",new(16,24)),new("b",new(32,32)),new("c",new(48,48))];
        var original=View.Align(null,marks,"a");
        var shifted=View.Align(original,marks.Select(m=>m with {At=new(m.At.X+32,m.At.Y)}).ToArray(),"b");
        Assert.Equal(original.Identity(new(16,24)),shifted.Identity(new(48,24)));
        Assert.Equal("unmatched",View.Align(original,marks[..2],"unmatched").Map);
        Assert.Equal("duplicate",View.Align(original,[..marks,marks[0]],"duplicate").Map);
    }

    [Fact]
    public void AlternativeTimingAndContextAreNotInterchangeable()
    {
        var before=new Observation([],["opening"],"ready");
        var engine=EpisodeSearch<int>.Start(before);
        Experiment<int> press=new("button","moving target","early",[1]);
        var late=press with { Timing="late",Inputs=[2] };
        engine.Positions[0].Choices=[press,late];
        var failed=engine.Observe(new(0,press,"test"),new(before with {Visible=["highlight","timer"]},
            ["timer"],["highlight"],["a"],1,2,2));
        Assert.Empty(engine.Positions[failed].Effects);
        Assert.False(engine.Candidate(failed));
        Assert.Throws<InvalidOperationException>(()=>engine.Observe(new(0,press with { Inputs=[9] },"renamed"),
            engine.Positions[failed].Result));
        engine.Positions[failed].Choices=[];
        var restored=JsonSerializer.Deserialize<EpisodeSearch<int>>(JsonSerializer.Serialize(engine))!;
        Assert.Equal(0,restored.Next(Limits,out var next));
        Assert.Equal("late",next!.Action.Timing);
        int hit=restored.Observe(next,new(before with {Visible=["opening"],Conditions="spent"},[],[],["b"],2,4,2));
        Assert.True(restored.Candidate(hit));
        Assert.Equal((1,0),restored.Evidence(0,late,"opening"));
        Assert.Equal((0,0),restored.Evidence(hit,late,"opening"));
        Assert.Equal((0,1),restored.Evidence(0,press,"opening"));
        Assert.NotNull(restored.Limit(Limits with {Transitions=4}));
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("timeout")]
    [InlineData("transition")]
    [InlineData("score")]
    [InlineData("selection")]
    [InlineData("decoy")]
    [InlineData("occluded")]
    [InlineData("partial")]
    public void AmbiguousEndingCannotPublishAReplay(string ending)
    {
        var before=new Observation(["start"],["signal"],"initial");
        var engine=EpisodeSearch<int>.Start(before);
        bool unclear=ending is "occluded" or "partial" or "transition";
        string[] visible=ending switch
        {
            "selection"=>["selected"],
            "score"=>["score +1"],
            "decoy"=>["signal", "wrong destination"],
            "partial"=>["signal", "remaining 2"],
            _=>[ending]
        };
        var id=engine.Observe(new(0,new("press","pad","direct",[1]),"possible win"),
            new(before with {Visible=visible},[],[],["image"],1,2,2,ending=="transition"));
        var independent=unclear ? Review.Uncertain : Review.Incomplete;
        var export=engine.Candidate(id) && Completion.Verified(true,independent,2,[1]);
        Assert.False(export);
    }

    [Theory]
    [InlineData(false,Review.Complete,2,1)]
    [InlineData(true,Review.Incomplete,2,1)]
    [InlineData(true,Review.Uncertain,2,1)]
    [InlineData(true,Review.Complete,0,0)]
    [InlineData(true,Review.Complete,1,0)]
    [InlineData(true,Review.Complete,2,-1)]
    [InlineData(true,Review.Complete,2,2)]
    [InlineData(true,Review.Complete,2,null)]
    public void InconclusiveOrFailedReplayIsNeverVerified(bool matched,Review result,int frames,int? cited)
        => Assert.False(Completion.Verified(matched,result,frames,cited==null?[]:[cited.Value]));
}

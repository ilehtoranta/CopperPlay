namespace CopperPlay.Tests;

public sealed class RouteProgressTests
{
    static readonly int[] Deadlines=Enumerable.Range(1,20).Select(i=>24*i).ToArray();
    static byte[] Frame(int index)
    {
        var random=new Random(index);
        return RouteProgress.Encode(Enumerable.Range(0,384).Select(_=>random.Next(1<<24)).ToArray(),24,16);
    }
    static PaceObservation[] Sample(int offset,int speed)=>Deadlines.Select((_,i)=>
        new PaceObservation([.1],[new("horizontal",1,1,100,6,50+i*7%23+speed)])
        {View=Frame(Math.Clamp(i+offset,0,19))}).ToArray();
    static InputSegment[] Inputs()=>Deadlines.Select((_,i)=>new InputSegment([i%2==0?"a":"b"],24,0,0)).ToArray();

    [Fact]
    public void ExtendsTemporaryLeadThroughUnseenScenes()
    {
        var plan=Inputs();
        var result=SectionSearch.Optimize(plan,16,0,(p,t)=>
        {
            bool shortcut=p[1].Fields<plan[1].Fields;
            bool completes=shortcut && p[10].Held[0]=="b";
            return t.Select((_,i)=>new PaceObservation([shortcut && i>=3 ? .9 : .1],[])
                {GoalDistance=100-i-(shortcut && i>=3 && (i<10 || completes) ? 4 : 0)}).ToArray();
        });
        var winner=Assert.IsType<SectionScore>(result.Winner);
        Assert.Equal("frontier",winner.Strategy);
        var parent=result.Trials[winner.ParentTrial!.Value];
        Assert.False(parent.Accepted);
        Assert.Equal(240,parent.Progress!.FrontierFields);
        Assert.Equal(4d,winner.Progress!.DistanceGain);
        Assert.Equal(plan.Skip(16),result.Plan.Skip(16));
        Assert.Equal(480,result.Plan.Sum(a=>a.Fields));
    }

    [Fact]
    public void VisualLeadCanGuideExplorationWithoutGauge()
    {
        var plan=Inputs();
        var result=SectionSearch.Optimize(plan,16,0,(p,t)=>
        {
            bool ahead=p[1].Fields<plan[1].Fields;
            var samples=Sample(ahead?1:0,0);
            return samples.Select((o,i)=>o with {Bars=[],
                View=i<3 ? Frame(i) : ahead && i>=10 && p[10].Held[0]=="a" ? Frame(100+i) : o.View}).ToArray();
        });
        Assert.Equal("frontier",result.Winner!.Strategy);
        Assert.InRange(result.Trials.Count(t=>t.Strategy=="frontier"),1,4);
        Assert.False(result.Trials[result.Winner.ParentTrial!.Value].Accepted);
    }

    [Fact]
    public void LandmarkProbeCanLeaveAndRejoinTheRoute()
    {
        var plan=Inputs();
        var result=SectionSearch.Optimize(plan,16,0,(p,t)=>
        {
            bool shortcut=p[8].Held[0]=="b" && p[9].Held[0]=="b" && p[6].Held[0]=="a";
            return Sample(shortcut?1:0,0).Select((o,i)=>o with {Bars=[],
                Picture=[shortcut && i>=8 && i<14 ? .9 : .1],
                View=i<8 ? Frame(i) : shortcut && i<14 ? Frame(i+100) : o.View}).ToArray();
        });
        Assert.Equal("landmark",result.Winner!.Strategy);
        Assert.True(result.Winner.Progress!.Advances);
    }

    [Fact]
    public void CannotEditFrozenSuffixEvenIfLeadAppearsThere()
    {
        var plan=Inputs();
        var result=SectionSearch.Optimize(plan,8,0,(p,t)=>
        {
            Assert.Equal(plan.Skip(8),p.Skip(8));
            return t.Select((_,i)=>new PaceObservation([.1],[])
                {GoalDistance=100-i-(p[1].Fields<24 && i>=12 && i<=16 ? 2 : 0)}).ToArray();
        });
        Assert.Contains(result.Trials,t=>t.Strategy=="frontier" && t.Boundary==7);
        Assert.Null(result.Winner);
    }

    [Fact]
    public void RepeatedFramesCannotSeedLandmarkExploration()
    {
        var result=SectionSearch.Optimize(Inputs(),16,0,(p,t)=>
            t.Select(_=>new PaceObservation([.1],[]){View=Frame(1)}).ToArray());
        Assert.Null(result.Winner);
        Assert.DoesNotContain(result.Trials,t=>t.Strategy is "landmark" or "frontier");
    }

    [Fact]
    public void EarlierLandmarksBeatFasterGauge()
    {
        var plan=Inputs();
        int n=0;
        var result=SectionSearch.Optimize(plan,16,0,(p,t)=>
            p==plan?Sample(0,0):++n==1?Sample(1,-10):Sample(0,10));
        Assert.Equal(24,result.Winner!.Progress!.LeadFields);
        Assert.True(result.Winner.GainFields<0);
        Assert.All(result.Trials.Skip(1),t=>Assert.False(t.Accepted));
    }

    [Fact]
    public void RejectsWrongDirectionRepeatedViewsAndDivergentFinish()
    {
        var reference=Sample(0,0);
        var behind=RouteProgress.Measure(reference,Sample(-1,15),Deadlines)!;
        Assert.False(behind.Advances);
        Assert.True(behind.LeadFields<0);
        var repeating=reference.Select((o,i)=>o with {View=Frame(i%2)}).ToArray();
        Assert.False(RouteProgress.Measure(repeating,repeating,Deadlines)!.Advances);
        var off=Sample(1,15);
        for(int i=17;i<20;i++) off[i]=off[i] with {View=Frame(100+i)};
        Assert.False(RouteProgress.Measure(reference,off,Deadlines)!.Aligned);
        off[^1]=off[^1] with {View=null};
        Assert.False(RouteProgress.Measure(reference,off,Deadlines)!.Aligned);
    }

    [Fact]
    public void LocalDepartureOverridesAnOtherwiseConsistentLead()
    {
        var before=Sample(0,0);
        var after=Sample(1,10);
        // Only a small region changes, preserving the global scene match.
        for(int y=6;y<9;y++)
        for(int x=8;x<11;x++)
            after[^1].View![3*(y*24+x)]^=128;
        var evidence=RouteProgress.Measure(before,after,Deadlines)!;
        Assert.True(evidence.LeadFields>0);
        Assert.True(evidence.FinishError>.08);
        Assert.False(evidence.Advances);
    }

    [Fact]
    public void MeasuredObjectiveDistanceWorksWithoutGaugeAndOverridesVisualLead()
    {
        var plan=Inputs();
        int n=0;
        var result=SectionSearch.Optimize(plan,16,0,(p,t)=>
        {
            int trial=n++;
            return Sample(trial==1?1:0,0).Select((o,i)=>o with
                {Bars=[],GoalDistance=100-i+(i<10?0:trial==1?4:trial==2?-3:0)}).ToArray();
        });
        Assert.False(result.Trials[0].Accepted);
        Assert.Equal(3d,result.Winner!.Progress!.DistanceGain);
    }
}

using System.Text.Json;
using CopperPlay;

public sealed class ControlRecoveryTests
{
    private static readonly Motor Learned=new("opaque-17",4), Other=new("opaque-41",4);
    private static readonly Motor[] Menu=[Other,Learned];

    private static Navigation Stalled()
    {
        var nav=new Navigation();
        for(int i=0;i<20;i++) nav.Observe("moving/"+i,[i],new(Learned,[i+1],0),[i+1]);
        for(int i=0;i<8;i++) nav.Observe("quiet/"+i,[20],new(Other,[20],0),[20]);
        return nav;
    }

    [Fact]
    public void DelayedResponseSurvivesRestartAndTransfersWithoutRoute()
    {
        var agent=Stalled();
        double x=20;
        for(int i=0;i<14;i++)
        {
            var choice=agent.Choose([x],Menu);
            Assert.Equal(Learned,choice.Input);
            double next=i<6 ? x : x+1;
            agent.Observe("try/"+i,[x],choice,[next]);
            x=next;
            if(i==4) agent=JsonSerializer.Deserialize<Navigation>(JsonSerializer.Serialize(agent))!;
        }
        Assert.Equal(1,agent.Recovery.Restorations);
        var saved=Assert.Single(agent.Memory.Controls.Recoveries);
        var fresh=new Navigation {Memory=JsonSerializer.Deserialize<SkillMemory>(JsonSerializer.Serialize(agent.Memory))!};
        Assert.Empty(fresh.Views);
        for(int i=0;i<7;i++) fresh.Observe("new/"+i,[20.2],new(Other,[20.2],0),[20.2]);
        Assert.Equal(Learned,fresh.Choose([20.2],Menu).Input);
        Assert.Equal(saved.Steps,fresh.Recovery.Remaining);
    }

    [Fact]
    public void IsolatedFlashesDoNotProveRecoveryAndFailuresPermitAlternatives()
    {
        var agent=Stalled();
        double x=20;
        for(int i=0;i<20;i++)
        {
            var choice=agent.Choose([x],Menu);
            double next=i%8==4 ? 100 : 20;
            agent.Observe("flash/"+i,[x],choice,[next]);
            x=next;
        }
        Assert.Empty(agent.Memory.Controls.Recoveries);
        Assert.Contains(Learned,agent.Recovery.Failed);
        Assert.Equal(Other,agent.Choose([x],Menu).Input);
    }

    [Fact]
    public void MatchedOmissionDiscountsSceneryAndRepeatedSources()
    {
        var memory=new ControlKnowledge();
        for(int i=0;i<10;i++)
        {
            memory.Compare("common/"+i,Other,[100+i],[100+i]);
            memory.Compare("same",Learned,[1],[0]);
        }
        var state=new RecoveryState();
        Assert.Null(state.Select(memory,[0],Menu,true,0));
        memory.Compare("second",Learned,[1],[0]);
        Assert.Equal(Learned,state.Select(memory,[0],Menu,true,0));
        Assert.Null(state.Select(memory,[0],[Other],true,0));
    }

    [Fact]
    public void SpontaneousMultiInputRecoveryIsReusedOnlyInSimilarSituations()
    {
        var knowledge=new ControlKnowledge();
        var state=new RecoveryState();
        for(int i=0;i<8;i++) state.Record(knowledge,"stop/"+i,Other,[0],[0]);
        for(int i=0;i<8;i++) state.Record(knowledge,"go/"+i,Learned,[i],[i+1]);
        var example=Assert.Single(knowledge.Recoveries);
        Assert.Equal(Other,example.Steps[0]);
        Assert.Equal(Learned,example.Steps[^1]);
        foreach(double position in new[]{.1,100})
        {
            var fresh=new RecoveryState();
            for(int i=0;i<7;i++) fresh.Record(knowledge,$"test/{position}/{i}",Other,[position],[position]);
            var first=fresh.Select(knowledge,[position],Menu,true,7);
            Assert.Equal(position<1 ? Other : Learned,first);
            if(position<1)
            {
                fresh.Record(knowledge,"prepare",Other,[position],[position]);
                fresh.Record(knowledge,"prepare2",Other,[position],[position]);
                Assert.Equal(Learned,fresh.Select(knowledge,[position],Menu,true,9));
            }
        }
    }

    [Fact]
    public void PureAudioChangesDoNotEstablishVisualControl()
    {
        var knowledge=new ControlKnowledge();
        var state=new RecoveryState();
        var quiet=new double[SensoryInput.FeatureCount];
        var loud=quiet.ToArray();
        loud[^1]=1;
        for(int i=0;i<12;i++) state.Record(knowledge,i.ToString(),Learned,quiet,loud);
        Assert.Null(state.Select(knowledge,quiet,Menu,true,12));
    }

    [Fact]
    public void PhysicalInputsSurviveChangedHypothesesAndBindings()
    {
        var nav=new Navigation();
        nav.Bindings[Learned.ToString()]=Other;
        for(int i=0;i<8;i++) nav.Observe("physical/"+i,[i],new(Learned,[i+1],0),[i+1]);
        nav.Propose(new("new","test","change",null),"e");
        Assert.All(nav.Memory.Controls.Effects,e=>Assert.Equal(Learned,e.Motor));
        Assert.Equal(Learned,nav.Choose([8],Menu).Input);
    }
}
using CopperPlay;
using System.Text.Json;

public sealed class LocalExplorationTests
{
    private static readonly Motor Familiar=new("opaque-17",4), Novel=new("opaque-41",4);
    private static readonly Motor[] Menu=[Familiar,Novel];

    private static SkillMemory Prior()
    {
        var memory=new SkillMemory();
        for(int i=0;i<8;i++)
            memory.Learn(new($"old/{i}",[0],[0],Familiar,[0]));
        return memory;
    }

    [Fact]
    public void TransferCannotStartRecoveryWithoutCurrentEvidence()
    {
        var memory=Prior();
        memory.Controls.Compare("old-a",Familiar,[1],[0]);
        memory.Controls.Compare("old-b",Familiar,[1],[0]);
        var agent=new Navigation {Memory=memory};
        Assert.Equal(Novel,agent.Choose([0],[Novel,Familiar]).Input);
        Assert.Empty(agent.Recovery.Window);
        Assert.Equal(0,agent.Recovery.Attempts);
    }

    [Fact]
    public void TransferredPredictionCanBreakATieButDoesNotCountAsAnObservation()
    {
        var memory=new SkillMemory();
        memory.Learn(new("old/positive",[0],[0],Familiar,[1]));
        var agent=new Navigation {Memory=memory};
        var chosen=agent.Choose([0],[Novel,Familiar]);
        Assert.Equal(Familiar,chosen.Input);
        Assert.Empty(agent.LocalMemory.Recent);
        agent.Observe("here/0",[0],chosen,[0]);
        Assert.Single(agent.LocalMemory.Recent);
        Assert.Equal(Novel,agent.Choose([0],[Novel,Familiar]).Input);
    }
    [Fact]
    public void PriorFamiliarityDoesNotSuppressFirstLocalProbe()
    {
        var prior=Prior();
        var agent=new Navigation { Memory=prior };
        // Same input order, duration, and observable context. Prior-only familiarity
        // is not evidence that the physical control was measured in this game.
        Assert.Equal(new Navigation().Choose([0],Menu).Input,agent.Choose([0],Menu).Input);
        Assert.Equal(Familiar,agent.Choose([0],Menu).Input);
        Assert.Equal(8,prior.Updates);
        agent.Observe("new/0",[0],agent.Choose([0],Menu),[1]);
        Assert.Equal(Novel,agent.Choose([1],Menu).Input);
    }

    [Fact]
    public void LocalMeasurementsSurviveNavigationCheckpointButNotSkillTransfer()
    {
        var agent=new Navigation {Memory=Prior()};
        var first=agent.Choose([0],Menu);
        agent.Observe("new/0",[0],first,[1]);
        var restored=JsonSerializer.Deserialize<Navigation>(JsonSerializer.Serialize(agent))!;
        var expected=agent.Choose([1],Menu);
        var actual=restored.Choose([1],Menu);
        Assert.Equal(expected.Input,actual.Input);
        Assert.Equal(expected.Picture,actual.Picture);
        Assert.Equal(expected.Uncertainty,actual.Uncertainty);
        Assert.Equal(Novel,restored.Choose([1],Menu).Input);
        var transferred = JsonSerializer.Deserialize<SkillMemory>(JsonSerializer.Serialize(agent.Memory))!;
        var fresh=new Navigation {Memory=transferred};
        Assert.Equal(Familiar,fresh.Choose([0],Menu).Input);
    }
}


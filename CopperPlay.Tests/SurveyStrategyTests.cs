using CopperPlay.Survey;

namespace CopperPlay.Tests;

public class SurveyStrategyTests
{
    sealed class Game : IInteractionAdapter
    {
        public int Width => 128;
        public int Height => 80;
        public int Grid => 16;
        public string Scope => new('A',64);
        public string? HorizontalMove(int direction) => null;
        public bool Tried(Sample n, Exit e, Sample child) => child.Input == e.Goal.Move;
        public string Guide(Sample n, Exit e, int attempt) => e.Goal.Move;
        public IEnumerable<InteractionAction> Actions(Sample n,ObjectPatch p,IReadOnlyList<HudReading> hud) => [];
    }
    readonly CheckpointExplorer survey = new(new Game());
    readonly InteractionExplorer learner;
    public SurveyStrategyTests() => learner = new(survey);

    void Add(int id,int parent=-1,int x=20,int inventory=0,bool safe=true,int area=1,string key="east",string move="R")
    {
        var sample = new Sample(id,parent,area,0,0,new(x,30),safe,"","R",
            [new(key,new("edge",100,30,move,key=="east"?30:2))]);
        survey.Add(sample);
        learner.Observe(SurveyObservation.Capture(learner.World,sample,new int[128*80],128,
            [HudReading.Slot("slot",[inventory],1)],null,null));
    }

    [Fact]
    public void DirectedLinksKeepWitnessesAndExcludeUnsafeConnections()
    {
        Add(1); Add(2,1,40); Add(3,2,70); Add(4,1,40); Add(5,3,95,safe:false); Add(6,5,110);
        var map = learner.Topology();
        Assert.Equal(4,map.CellCount);
        Assert.Equal(2,map.ComponentCount);
        Assert.Equal(2,map.LinkCount);
        Assert.Equal(2,Assert.Single(map.Outgoing(1)).Observations);
        Assert.Equal([2,3],map.Route(1,3)!.Select(e=>e.Destination));
        Assert.Null(map.Route(3,1));
        Assert.Null(map.Route(3,6));
        Assert.Null(map.At(5));
        Assert.Equal(1,map.Activity(3).Unsafe);
        Assert.Equal(2,map.At(4)!.Id);
    }

    [Fact]
    public void StagnationDemotesWithoutBanningAndResetsOnDiscovery()
    {
        Add(1);
        for(int i=2;i<=5;i++)Add(i,i-1);
        Add(6,5);
        Add(7,area:7,key:"other");
        var menu=learner.Strategy();
        Assert.True(menu.Map.Activity(1).Saturated);
        Assert.Equal("other",menu.Brief.Options.First().Key);
        Assert.True(menu.Brief.Options.Last().Saturated);
        Add(8,6,55);
        Assert.False(learner.Topology().Activity(1).Saturated);
        Add(9,8,55,inventory:1);
        var map=learner.Topology();
        Assert.NotEqual(map.At(8)!.Inventory,map.At(9)!.Inventory);
        Assert.Equal(0,map.Activity(9).Attempts);
        Assert.NotNull(map.Route(1,9));
    }

    sealed class Advisor : ISurveyAdvisor
    {
        public Task<SurveyDecision> RankAsync(SurveyBrief brief,CancellationToken cancel) =>
            Task.FromResult(new SurveyDecision(brief.Scope,brief.Revision,[2,1]));
    }

    [Fact]
    public async Task DecisionsAreScopedValidatedAndRecheckedBeforeDelivery()
    {
        Add(1); Add(2,area:2,key:"other");
        var menu=learner.Strategy();
        var brief=menu.Brief;
        var answer=new SurveyDecision(brief.Scope,brief.Revision,[2,1]);
        Assert.Equal(2,(await menu.ConsultAsync(new Advisor()))!.Source.Id);
        Assert.Null(menu.Resolve(answer with { Revision="stale" }));
        Assert.Null(menu.Resolve(answer with { Scope="different" }));
        Assert.Null(menu.Resolve(answer with { Ranking=[1,1] }));
        Assert.Null(menu.Resolve(answer with { Ranking=[1,3] }));
        Assert.Null(menu.Resolve(answer with { Ranking=[] }));
        Assert.Equal(1,menu.Resolve(answer,c=>c.Source.Id!=2)!.Source.Id);
        survey.Record(new(2,"other","R",1,2));
        Assert.Equal(1,menu.Resolve(answer)!.Source.Id);
        Assert.Null(learner.Strategy().Resolve(answer));
        Assert.Throws<ArgumentOutOfRangeException>(()=>learner.Strategy(33));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>
            menu.ConsultAsync(new Advisor(),cancellationToken:new(true)));
    }

    [Fact]
    public void FallbackDiversifiesRecentOrdersAndRespectsHostExclusions()
    {
        Add(1,key:"previous");
        Add(2,area:2);
        Add(3,area:3,key:"west",move:"L");
        survey.Record(new(1,"previous","R",1,3));
        var menu=learner.Strategy();
        Assert.Equal(3,menu.Recommend()!.Source.Id);
        Assert.Equal(2,menu.Recommend(c=>c.Exit.Goal.Move=="R")!.Source.Id);
        Assert.Null(menu.Recommend(_=>false));
    }

    [Fact]
    public void FreshAlternativesRemainWhenAnOfferedPatternBecomesSaturated()
    {
        Add(1);
        Add(2,area:2,key:"other");
        var menu=learner.Strategy();
        var b=menu.Brief;
        // Other starts repeatedly try the same visual pattern. The original source
        // remains eligible in the underlying survey but its pattern has gone stale.
        Add(3,area:3);
        for(int i=4;i<=7;i++) Add(i,i-1,area:3);
        Assert.Contains(learner.Movement(),c=>c.Source.Id==1);
        Assert.Equal(2,menu.Resolve(new(b.Scope,b.Revision,[1,2]))!.Source.Id);
        Assert.Null(menu.Resolve(new(b.Scope,b.Revision,[1])));
    }

    [Fact]
    public void RepeatedLinksDoNotCountAsNewAndUnsafeVisitsDoNotProveTravel()
    {
        Add(1);
        for(int i=2;i<=6;i++) Add(i,1,55);
        Add(7,1,100,safe:false);
        var map=learner.Topology();
        Assert.Equal(new ExplorationSaturation(6,1,5,1),map.Activity(1));
        Assert.Equal(5,Assert.Single(map.Links).Observations);
        Assert.Null(map.At(7));
    }

    [Fact]
    public void RestoreRebuildsTheSameMenuAndGraph()
    {
        Add(1); Add(2,1,42); Add(3,area:3,key:"other");
        var copy=InteractionExplorer.Restore(CheckpointExplorer.Restore(new Game(),survey.Save()),learner.Save());
        Assert.Equal(learner.Strategy().Brief.Revision,copy.Strategy().Brief.Revision);
        Assert.Equal(learner.Topology().Links.ToArray(),copy.Topology().Links.ToArray());
    }
}

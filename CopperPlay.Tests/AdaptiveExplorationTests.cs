using System.Text.Json;
using static CopperPlay.ExplorationMode;

namespace CopperPlay.Tests;

public class AdaptiveExplorationTests
{
    static readonly string Scope=new('A',64),Other=new('B',64);
    static AdaptiveExploration Create()=>new(Scope,96,64);
    static readonly EpisodeLimits Limit=new(25,800,40,4);
    static CheckpointPlanner Search()=>new(Scope,["x","y"],new("room",[]),"initial",
        [new("get",null,["key"])],3);
    static CheckpointMove Move(string name,string button,int length=4)=>
        new(name,[],[new([button],length,0,0),new([],3,0,0)]);

    static int[] Scene(int dx=0,int seed=1)
    {
        var noise=new Random(seed);
        var row=Enumerable.Range(0,128*64).Select(_=>noise.Next(0xffffff)).ToArray();
        return Enumerable.Range(0,96*64).Select(i=>row[i/96*128+i%96+dx]).ToArray();
    }

    static void Scroll(AdaptiveExploration p,int id,int idle=0,int active=16)
    {
        string origin=id.ToString();
        p.Observe(Scope,Scene(),new(origin,32,Scene(idle)),new(origin,32,Scene(active)));
    }

    static void Fact(AdaptiveExploration p,int id)
    {
        string origin=id.ToString();
        p.Observe(Scope,Scene(),new(origin,32,Scene(),new("room",["tool"])),
            new(origin,32,Scene(),new("room",["lamp"])));
    }

    [Fact]
    public void RequiresIndependentEvidenceAndDiscountsCoasting()
    {
        var p=Create();
        for(int i=0;i<5;i++) Scroll(p,1,6);
        Assert.Single(p.Save().Votes);
        Assert.Equal(Fallback,p.Mode);
        Scroll(p,2,6);
        Assert.Equal(Fallback,p.Mode);
        Scroll(p,3,6);
        Assert.Equal(Spatial,p.Mode);
        for(int i=4;i<10;i++) Scroll(p,i,12,12);
        Assert.Equal(Fallback,p.Mode);
        Assert.Equal(6,p.Save().Votes.Length);
    }

    [Fact]
    public void FallsBackOnAmbiguityAndSwitchesAsEvidenceChanges()
    {
        var p=Create();
        for(int i=0;i<3;i++) Scroll(p,i);
        Assert.Equal(Spatial,p.Mode);
        for(int i=3;i<6;i++) Fact(p,i);
        Assert.Equal(Fallback,p.Mode);
        Fact(p,6);
        Assert.Equal(State,p.Mode);
        for(int i=7;i<=8;i++)
            p.Observe(Scope,Scene(),new(i.ToString(),8,Scene(1),new("room",["b","a"])),
                new(i.ToString(),8,Scene(1),new("room",["a","b"])));
        Assert.Equal(Fallback,p.Mode);
    }

    [Fact]
    public void LocalResponsesMustMoveAcrossTheScreen()
    {
        var p=Create();
        for(int i=0;i<4;i++)
        {
            var before=Scene(0,i+3);
            var idle=Scene(0,i+7);
            var active=(int[])idle.Clone();
            Array.Fill(active,0,96*31+(i==3 ? 70 : 20),7);
            p.Observe(Scope,before,new(i.ToString(),30,idle),new(i.ToString(),30,active));
            Assert.Equal(i==3 ? ExplorationMode.Encounter : Fallback,p.Mode);
        }
        Assert.Equal(ExplorationMode.Encounter,Resume(p).Mode);
    }

    [Fact]
    public void DetectsControlledCourseShiftAcrossAnimatedScenes()
    {
        int[] Road(int dx,int t)=>Enumerable.Range(0,96*64).Select(i=>
            Math.Abs(i%96-48-dx)<20 ? 0x997722+t*0x010101 : 0x3344aa).ToArray();
        var p=Create();
        for(int i=0;i<4;i++)
            p.Observe(Scope,Road(0,0),new(i.ToString(),32,Road(0,1)),
                new(i.ToString(),32,Road(i%2==0 ? 8 : -8,1)));
        Assert.Equal(Course,p.Mode);
        var search=Search();
        CheckpointView v=new("bend",[]);
        Assert.True(search.StepAdaptive(Limit,(_,_)=>[Move("steer","x")],
            (_,_)=>new("initial",["a","b"],v,v),p));
        Assert.True(search.StepAdaptive(Limit,(_,_)=>[Move("coast","y"),Move("steer","x")],
            (_,plan)=>
            {
                Assert.Equal("x",plan[0].Held.Single());
                return new("b",["c","d"],null,null);
            },Resume(p)));
    }

    [Fact]
    public void MismatchedInputsAndBadArchivesCannotAffectSelection()
    {
        var p=Create();
        ExplorationSample a=new("one",16,Scene());
        Assert.Throws<ArgumentException>(()=>p.Observe(Other,Scene(),a,a));
        Assert.Throws<ArgumentException>(()=>p.Observe(Scope,Scene(),a,a with {Fields=8}));
        Assert.Throws<ArgumentException>(()=>p.Observe(Scope,Scene(),a,a with {Origin="two"}));
        Assert.Throws<ArgumentException>(()=>p.Observe(Scope,Scene(),a,a with {Scene=[]}));
        Assert.Empty(p.Save().Votes);
        Scroll(p,0);
        var data=p.Save();
        Assert.Throws<InvalidDataException>(()=>AdaptiveExploration.Restore(Other,data));
        Assert.Throws<InvalidDataException>(()=>AdaptiveExploration.Restore(Scope,
            data with {Votes=[data.Votes[0],data.Votes[0]]}));
        Assert.Throws<InvalidDataException>(()=>AdaptiveExploration.Restore(Scope,
            data with {Votes=[new("a",ExplorationMode.Encounter)]}));
        Assert.Throws<InvalidDataException>(()=>AdaptiveExploration.Restore(Scope,
            data with {Results=[new((ExplorationMode)98,"move",true)]}));
    }

    static AdaptiveExploration Resume(AdaptiveExploration p)=>AdaptiveExploration.Restore(Scope,
        JsonSerializer.Deserialize<ExplorationArchive>(JsonSerializer.Serialize(p.Save()))!);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlySpatialModeUsesTheCoverageGrid(bool spatial)
    {
        var p=Create();
        for(int i=0;i<3;i++)
            if(spatial) Scroll(p,i); else Fact(p,i);
        var world=new WorldCoverage(Scope,"room",96,64,16);
        world.Start(Scope,0,"initial",Scene(),new(0,0));
        var search=Search();
        Assert.True(search.StepAdaptive(Limit,(_,mode)=>
        {
            Assert.Equal(spatial ? Spatial : State,mode);
            return [Move("go","x"),Move("go","y")];
        },(_,inputs)=>
        {
            Assert.Equal(spatial ? "y" : "x",inputs[0].Held.Single());
            return new("initial",["a","b"],null,null);
        },p,world,(_,m)=>
        {
            Assert.True(spatial);
            return new(m.Inputs[0].Held.Single()=="x" ? 0 : 100,0);
        }));
        Assert.Null(search.Solution);
        Assert.False(Assert.Single(p.Save().Results).Novel);
    }

    [Fact]
    public void StalledStrategyYieldsToOrdinarySearchAcrossResume()
    {
        var p=Create();
        var search=Search();
        for(int i=0;i<3;i++) Fact(p,i);
        foreach(var mode in new[]{State,State,State,Fallback,Fallback,State})
        {
            Assert.True(search.StepAdaptive(Limit,(_,actual)=>
            {
                Assert.Equal(mode,actual);
                return [Move("go","x",4+search.Count)];
            },(_,_)=>new("initial",["a","b"],null,null),p));
            p=Resume(p);
        }
        Assert.Equal(6,search.Simulations);
    }

    [Fact]
    public void PromotesUntriedInteractionsOnlyAfterExactReplay()
    {
        var search=Search();
        var p=Create();
        for(int i=0;i<3;i++) Fact(p,i);
        CheckpointView v=new("room",["tool"]);
        Assert.True(search.StepAdaptive(Limit,(_,_)=>[Move("pull","x")],
            (_,_)=>new("initial",["a","b"],v,v),p));
        Assert.True(Assert.Single(p.Save().Results).Novel);
        Assert.Equal(2,search.Simulations);
        Assert.True(search.StepAdaptive(Limit,(_,_)=>[Move("pull","x"),Move("turn","y")],
            (id,plan)=>
            {
                Assert.Equal(1,id);
                Assert.Equal("y",plan[0].Held.Single());
                return new("b",["c","d"],null,null);
            },p));
        Assert.Null(search.Solution);
    }

    [Fact]
    public void StateSearchSharesTrialCountsAcrossPlacesWithEquivalentFacts()
    {
        var p=Create();
        var search=Search();
        for(int i=0;i<3;i++) Fact(p,i);
        foreach(int id in new[]{1,2})
        {
            CheckpointView v=new("location"+id,id==1 ? [] : ["tool"]);
            Assert.True(search.Step(Limit,n=>n.Id==0 ? [Move("go",id==1 ? "x" : "y")] : [],
                (_,_)=>new("initial",["a","end"+id],v,v)));
        }
        Assert.True(search.StepAdaptive(Limit,(_,_)=>[Move("try","x")],(id,_)=>
        {
            Assert.Equal(2,id);
            return new("end2",["a","b"],null,null);
        },p));
    }

    [Fact]
    public void RejectsUnrelatedPoliciesAndScenesBeforeSimulation()
    {
        var search=Search();
        bool Step(AdaptiveExploration policy,WorldCoverage? map=null)=>search.StepAdaptive(Limit,
            (_,_)=>throw new Exception(),(_,_)=>throw new Exception(),policy,map);
        Assert.Throws<ArgumentException>(()=>Step(new(Other,96,64)));
        Assert.Throws<ArgumentException>(()=>Step(Create(),new(Scope,"room",128,64,16)));
        Assert.Throws<ArgumentException>(()=>Step(Create(),new(Other,"room",96,64,16)));
        Assert.Equal(0,search.Simulations);
    }

    [Fact]
    public void FallbackAndInvalidReplaysPreserveSearchRules()
    {
        var p=Create();
        var search=Search();
        for(int i=0;i<3;i++) Fact(p,i);
        IEnumerable<CheckpointMove> Menu(CheckpointNode _,ExplorationMode mode)=>
            mode==Fallback ? [Move("get","x")] : [Move("get","y") with {Requires=["missing"]}];
        CheckpointView v=new("room",["key"]);
        int calls=0;
        Assert.False(search.StepAdaptive(Limit with {Transitions=1},Menu,(_,_)=>throw new Exception(),p));
        Assert.Throws<InvalidDataException>(()=>search.StepAdaptive(Limit,Menu,
            (_,_)=>new("initial",["a",(++calls).ToString()],v,v),p));
        Assert.Empty(p.Save().Results);
        Assert.Equal(0,search.Count);
        Assert.True(search.StepAdaptive(Limit,Menu,(_,_)=>new("initial",["a","b"],v,v),p));
        Assert.Equal(Fallback,Assert.Single(p.Save().Results).Mode);
        Assert.Equal(1,search.Solution);
    }
}

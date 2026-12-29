using System.Text.Json;

namespace CopperPlay.Tests;

public class WorldCoverageTests
{
    static readonly string Scope=new('A',64),Other=new('B',64);
    static WorldCoverage Create()=>new(Scope,"room",96,64,16);
    static int[] Scene(int x=0,int y=0)
    {
        var noise=new Random(123);
        var world=Enumerable.Range(0,256*256).Select(_=>noise.Next(64)).ToArray();
        return Enumerable.Range(0,96*64).Select(i=>world[(96+y+i/96)*256+96+x+i%96]).ToArray();
    }

    [Fact]
    public void ScrollsAcrossBranchesAndClosesALoopWithoutCountingSceneryAsTravel()
    {
        var map=Create();
        var start=Scene();
        var next=Scene(16,-8);
        Array.Fill(next,200,170,8);
        map.Start(Scope,0,"start",start,new(0,0));
        Assert.Equal(24,map.Cells.Count());
        Assert.True(map.Track(Scope,0,1,"right",[start,next],new(1,7)));
        Assert.Equal(new PixelPoint(16,-8),map.ViewAt(1).Offset);
        Assert.Equal(new CoverageCell(new(1,-1),1,1),map.At(1,new(1,7)));
        Assert.Equal(new CoverageCell(new(1,0),2,0),map.At(1,new(0,8)));
        int area=map.Cells.Count();
        Assert.True(map.Track(Scope,1,2,"back",[next,start],new(0,0)));
        Assert.True(map.Track(Scope,0,3,"sibling",[start,next],null));
        Assert.Equal(area,map.Cells.Count());
        Assert.Equal(new CoverageCell(new(0,0),2,2),map.At(2,new(0,0)));
        Assert.Equal(new CoverageCell(new(1,-1),2,1),map.At(0,new(16,-1)));
        Assert.Contains(new CoverageFrontier(new(0,0),new(-1,0),false),map.Frontiers());
        Assert.Contains(new CoverageFrontier(new(0,0),new(1,0),true),map.Frontiers());
    }

    [Fact]
    public void StaticCameraWithAnimationGivesNoPlayerEvidence()
    {
        var map=Create();
        var still=Scene();
        var animated=Scene();
        Array.Fill(animated,100,1234,100);
        map.Start(Scope,0,"start",still,null);
        Assert.True(map.Track(Scope,0,1,"still",[still,animated],null));
        Assert.Equal(new PixelPoint(0,0),map.ViewAt(1).Offset);
        Assert.All(map.Cells,c=>Assert.Equal((2,0),(c.Views,c.Visits)));
        Assert.Empty(map.Frontiers());
    }

    [Fact]
    public void UncertainOrInterruptedLinksNeverPublishPartialProgress()
    {
        var map=Create();
        var start=Scene();
        var next=Scene(-12,10);
        map.Start(Scope,0,"start",start,null);
        Assert.False(map.Track(Scope,0,1,"cut",[start,next,Scene(60,70)],new(2,2)));
        Assert.False(map.Track(Scope,0,1,"short",[start],null));
        Assert.Throws<InvalidDataException>(()=>map.Track(Scope,0,1,"wrong",[next,start],null));
        Assert.Throws<OperationCanceledException>(()=>map.Track(Scope,0,1,"stop",[start,next],null,new(true)));
        Assert.Throws<ArgumentException>(()=>map.Track(Other,0,1,"wrong",[start,next],null));
        Assert.Single(map.Anchors);
        Assert.All(map.Cells,c=>Assert.Equal(1,c.Views));
        Assert.True(map.Track(Scope,0,1,"end",[start,next,Scene(-24,20)],null));
        Assert.Equal(new PixelPoint(-24,20),map.ViewAt(1).Offset);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void RejectsBlankAndRepeatingPatterns(int period)
    {
        var map=Create();
        var tiled=Enumerable.Range(0,96*64).Select(i=>i%period+period*(i/96%period)).ToArray();
        map.Start(Scope,0,"start",tiled,null);
        Assert.False(map.Track(Scope,0,1,"alias",[tiled,tiled],null));
        Assert.Single(map.Anchors);
    }

    [Fact]
    public void SharesExistingLandmarkCoordinatesAndRejectsUnrelatedMaps()
    {
        var map=Create();
        Landmark[] Features(int x)=>[new("a",new(x,11)),new("b",new(x,31)),new("c",new(x,50))];
        var start=View.Align(null,Features(50),"room");
        var next=View.Align(start,Features(30),"fresh");
        map.Observe(Scope,0,null,"start",start,new(51,10));
        map.Observe(Scope,2,0,"end",next,new(31,10));
        Assert.Equal(2,map.At(0,new(51,10)).Visits);
        Assert.Throws<ArgumentException>(()=>map.Observe(Scope,3,2,"cut",View.Align(next,[],"fresh"),null));
        Assert.Throws<ArgumentException>(()=>map.Observe(Scope,3,2,"offscreen",next,new(96,10)));
        Assert.Throws<ArgumentException>(()=>map.Observe(Scope,2,0,"again",next,null));
        Assert.Equal(2,map.Anchors.Count());
    }

    [Fact]
    public void RestoresScopedCoverageAndContinuesFromKnownRaster()
    {
        var map=Create();
        map.Start(Scope,0,"origin",Scene(),new(10,10));
        Assert.True(map.Track(Scope,0,2,"end",[Scene(),Scene(20,0)],new(30,10)));
        var data=JsonSerializer.Deserialize<CoverageArchive>(JsonSerializer.Serialize(map.Save()))!;
        var resumed=WorldCoverage.Restore(Scope,"room",data);
        Assert.Equal(map.Cells,resumed.Cells);
        Assert.Equal(map.Frontiers(),resumed.Frontiers());
        Assert.True(resumed.Track(Scope,2,3,"third",[Scene(20,0),Scene(40,0)],null));
        Assert.Throws<InvalidDataException>(()=>WorldCoverage.Restore(Other,"room",data));
        Assert.Throws<InvalidDataException>(()=>WorldCoverage.Restore(Scope,"elsewhere",data));
        data.Anchors[1]=data.Anchors[1] with {Parent=1};
        Assert.Throws<ArgumentException>(()=>WorldCoverage.Restore(Scope,"room",data));
    }

    static readonly EpisodeLimits Limit=new(12,100,10,3);
    static CheckpointPlanner Search()=>new(Scope,["left","right"],new("room",[]),"initial",
        [new("get",null,["key"])],3);
    static CheckpointMove Move(string button,string target="seek")=>
        new(target,[],[new([button],4,0,0),new([],3,0,0)]);

    [Fact]
    public void OptionalHintsRankUnseenThenUnvisitedWithoutOverridingEvidenceOrGoals()
    {
        var map=Create();
        var menu=new[]{Move("left"),Move("right")};
        string First(int x,int y)
        {
            var search=Search();
            string chosen="";
            Assert.True(search.StepWithCoverage(Limit,_=>menu,(_,input)=>
            {
                chosen=input[0].Held.Single();
                return new("initial",["a","b"],null,null);
            },map,(_,m)=>new(m.Inputs[0].Held.Single()=="left" ? x : y,0)));
            Assert.Null(search.Solution);
            Assert.Single(search.Map);
            return chosen;
        }
        Assert.Equal("left",First(0,100));
        map.Start(Scope,0,"initial",Scene(),null);
        Assert.Equal("left",First(0,100));
        map=Create();
        map.Start(Scope,0,"initial",Scene(),new(0,0));
        Assert.Equal("right",First(0,16));
        Assert.Equal("right",First(16,100));
        menu[0]=Move("left","get");
        Assert.Equal("left",First(0,100));
        menu[0]=menu[0] with {Requires=["missing"]};
        Assert.Equal("right",First(100,0));
        map=Create();
        map.Start(Scope,0,"stale",Scene(),new(0,0));
        Assert.Throws<InvalidDataException>(()=>First(0,100));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PrefersLessVisitedOrLessViewedRestartAcrossSemanticStates(bool player)
    {
        var map=Create();
        var search=Search();
        map.Start(Scope,0,"initial",Scene(),player ? new(0,0) : null);
        foreach(int id in new[]{1,2})
        {
            CheckpointView view=new("room",[$"item{id}"]);
            Assert.True(search.Step(Limit,n=>n.Id==0 ? [Move(id==1 ? "left" : "right")] : [],
                (_,_)=>new("initial",["action",$"end{id}"],view,view)));
            int dx=!player && id==2 ? 40 : 0;
            Assert.True(map.Track(Scope,0,id,$"end{id}",[Scene(),Scene(dx,0)],
                player ? new(id==1 ? 0 : 20,0) : null));
        }
        Assert.True(search.StepWithCoverage(Limit,_=>[Move("right")],(id,_)=>
        {
            Assert.Equal(2,id);
            return new("end2",["a","b"],null,null);
        },map));
    }
}

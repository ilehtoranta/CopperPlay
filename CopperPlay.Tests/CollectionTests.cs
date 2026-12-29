using System.Text.Json;

namespace CopperPlay.Tests;

public class CollectionTests
{
    static readonly string Scope=new('A',64);
    static readonly PixelPoint Coin=new(21,19);
    static readonly PickupView View=new(Coin,"round","Coin");
    static readonly PickupScan Found=new([View]),Gone=new([]),Paid=new([],new("Coin",1,Coin,8));
    static int[] Scene(int origin=0)
    {
        var random=new Random(831);
        var world=Enumerable.Range(0,128*64).Select(_=>random.Next(0x1000000)).ToArray();
        return Enumerable.Range(0,96*64).Select(i=>world[128*(i/96)+i%96+origin]).ToArray();
    }
    static AutoMapper Map()=>new(Scope,96,64){Collect=true};

    [Fact]
    public void TrackingIsOptionalAndDoesNotAffectTheMosaic()
    {
        var off=new AutoMapper(Scope,96,64);
        var on=Map();
        foreach(var x in new[]{0,6,12,6,0})
        {
            var scan=new PickupScan([View with { Center=new(Coin.X-x,Coin.Y) }]);
            Assert.Equal(off.Capture(Scene(x),pickups:scan),on.Capture(Scene(x),pickups:scan));
        }
        Assert.Empty(off.Current!.Items.Sites);
        Assert.Null(off.Save().Areas[0].Collection);
        Assert.Equal(5,Assert.Single(on.Current!.Items.Sites).Sightings);
        Assert.Equal(off.Current.Render().Argb,on.Current.Render().Argb);
    }

    [Fact]
    public void DiscoveryNeedsAlignedFramesAndNamingTransfersAcrossRevisits()
    {
        var a=Map();
        var scene=new int[96*64];
        for(int y=16;y<21;y++)
        for(int x=17;x<22;x++) scene[y*96+x]=123;
        a.Capture(scene);
        Assert.Empty(a.Current!.Items.Sites);
        a.Capture(scene);
        var site=Assert.Single(a.Current.Items.Sites);
        Assert.Equal(PickupState.Unidentified,site.State);
        a.Current.Items.Identify(site.Position,"Gem");
        var b=AutoMapper.Restore(Scope,JsonSerializer.Deserialize<AutoMapArchive>(JsonSerializer.Serialize(a.Save()))!);
        Assert.True(b.Collect);
        b.Capture(scene,pickups:new([new(new(60,40),site.Shape)]));
        Assert.Equal(2,b.Current!.Items.Route(new(0,0),"Gem").Count());
        Assert.Single(a.Current.Items.Sites);
    }

    [Fact]
    public void CounterAndContinuedAbsenceCreditOnlyTheActiveRun()
    {
        var a=Map();
        a.Capture(Scene(),pickups:Found);
        a.Capture(Scene(),pickups:Paid);
        var book=a.Current!.Items;
        Assert.Single(book.Route(Coin));
        a.Capture(Scene(),pickups:Gone);
        Assert.Equal(PickupProof.Counter,Assert.Single(book.Sites).Proof);
        Assert.Empty(book.Route(Coin));
        var b=AutoMapper.Restore(Scope,a.Save());
        Assert.Equal(PickupState.Collected,Assert.Single(b.Current!.Items.Sites).State);
        b.StartRun();
        Assert.Equal(PickupProof.None,Assert.Single(b.Current.Items.Route(Coin)).Proof);
        Assert.Empty(book.Route(Coin));
    }

    [Theory]
    [InlineData("ambiguous")]
    [InlineData("reappears")]
    [InlineData("masked")]
    [InlineData("cut")]
    [InlineData("disappears")]
    [InlineData("no contact")]
    public void RejectsInconclusivePickups(string reason)
    {
        var map=Map();
        map.Capture(Scene(),pickups:reason=="ambiguous" ? new([View,View with { Center=new(27,20) }]) : Found);
        map.Capture(Scene(),pickups:reason switch
        {
            "disappears"=>Gone,"no contact"=>new([],new("Coin",1,new(80,40),6)),_=>Paid
        });
        var next=Scene();
        if(reason=="masked") next[Coin.Y*96+Coin.X]=AutoMapper.Masked;
        if(reason=="cut") map.Capture(new int[96*64]);
        map.Capture(next,pickups:reason=="reappears" ? Found : Gone);
        map.Capture(Scene(),pickups:Gone);
        Assert.All(map.Current!.Items.Sites,s=>Assert.Equal(PickupProof.None,s.Proof));
    }

    [Fact]
    public void RouteDefersMissesAndSkipsUnreachableAndCollectedSites()
    {
        var map=Map();
        map.Capture(Scene(),pickups:new([View,new(new(61,23),"other","Gem")]));
        var book=map.Current!.Items;
        Assert.Equal(Coin,book.Route(Coin).First().Position);
        book.Mark(Coin,PickupState.Missed);
        Assert.Equal("Gem",book.Route(Coin).First().Kind);
        book.Mark(Coin,PickupState.Unreachable);
        Assert.Single(book.Route(Coin));
        book.Mark(Coin,PickupState.Collected);
        Assert.Equal(PickupProof.Manual,book.Sites.Single(s=>s.Position==Coin).Proof);
        map.Capture(Scene(),newArea:true,pickups:Found);
        Assert.Equal(PickupProof.None,Assert.Single(map.Current!.Items.Sites).Proof);
        var archive=map.Save();
        archive.Areas[0].Collection!.Sites[0]=book.Sites.First() with { Position=new(-200,0) };
        Assert.Throws<InvalidDataException>(()=>AutoMapper.Restore(Scope,archive));
    }

    [Fact]
    public void ConfirmTheEntireSignalAfterBlinkingCandidatesReturn()
    {
        var a=Map();
        var b=Map();
        var second=View with { Center=new(27,20) };
        var both=new PickupScan([View,second]);
        var returned=new PickupScan([second]);
        a.Capture(Scene(),pickups:both);
        b.Capture(Scene(),pickups:both);
        a.Capture(Scene(),pickups:Paid);
        b.Capture(Scene(),pickups:new([],new("Coin",2,Coin,8)));
        a.Capture(Scene(),pickups:returned);
        b.Capture(Scene(),pickups:returned);
        Assert.Equal(Coin,Assert.Single(a.Current!.Items.Sites,s=>s.Proof==PickupProof.Counter).Position);
        Assert.All(b.Current!.Items.Sites,s=>Assert.Equal(PickupProof.None,s.Proof));
    }

    [Fact]
    public void EmptyChecklistTargetsUnknownTerrainAndAllowsManualAdditions()
    {
        var a=Map();
        a.Capture(Scene(),pickups:Gone);
        var area=a.Current!;
        var edge=CollectionPlanner.Next(area,Coin)!;
        Assert.Null(edge.Item);
        Assert.False(area.Contains(edge.Position));
        Assert.NotEqual(edge,CollectionPlanner.Next(area,Coin,excluded:new HashSet<PixelPoint>{edge.Position}));
        Assert.Throws<ArgumentException>(()=>area.AddItem(edge.Position,"Gem"));
        area.AddItem(Coin,"Gem");
        Assert.Equal("Gem",CollectionPlanner.Next(area,Coin)!.Item!.Kind);
        area.Items.Mark(Coin,PickupState.Collected);
        Assert.Equal(edge,CollectionPlanner.Next(area,Coin));
    }

    [Fact]
    public void PlannerReservesReplayAndRejectsUnsafeOrDivergingBranches()
    {
        InputSegment[][] menu=[[new([],1,0,0)],[new([],2,0,0)],[new([],3,0,0)],[new([],4,0,0)]];
        CollectionTrial Trial(InputSegment[] plan)
        {
            int n=plan[0].Fields;
            return new("root",n.ToString(),n==3 ? StrategicRisk.Loss : StrategicRisk.Safe,n,[],0);
        }
        var best=CollectionPlanner.Search("root",new HashSet<string>(),menu,4,10,Trial);
        Assert.Equal(2,best!.Replay.Pickups);
        Assert.Equal(4,best.Simulations);
        int call=0;
        Assert.Throws<InvalidDataException>(()=>CollectionPlanner.Search("root",new HashSet<string>(),
            menu,2,10,p=>Trial(p) with { Trace=(++call).ToString() }));
        Assert.Null(CollectionPlanner.Search("root",new HashSet<string>(),menu,2,10,
            p=>Trial(p) with { Risk=StrategicRisk.Unknown }));
    }
}

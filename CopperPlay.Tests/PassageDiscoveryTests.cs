using System.Text.Json;

namespace CopperPlay.Tests;

public class PassageDiscoveryTests
{
    const ExplorationMode Spatial=ExplorationMode.Spatial;
    static readonly string Scope=new('A',64);
    static readonly string[] Controls=["left","right","up","down","fire"];
    static PassageDiscovery Create()=>new(Scope,"room",128,96,Controls);
    static readonly PassageSite Site=new("checkpoint",new(100,50),new(175,98),PassageClue.Wall,1,"tile",.8);
    static PassageProbe Probe()=>new(Site,[new(["right"],16,0,0)]);
    static int[] Texture()
    {
        var random=new Random(31);
        return Enumerable.Range(0,128*96).Select(i=>random.Next(0x1000000)).ToArray();
    }
    static PassageTrace Run(string origin,InputSegment[] inputs)
    {
        int[] pixels=Texture();
        var frames=new List<PassageSample>();
        for(int i=0;i<=4;i++)
        {
            var next=(int[])pixels.Clone();
            bool moved=i>0 && inputs[0].Held.Length>0;
            if(moved)
                for(int y=39;y<57;y++)Array.Fill(next,34567,y*128+20,94);
            frames.Add(new(i*4,next,new(moved?12+i*22:12,48)));
        }
        return new(origin,true,[..frames]);
    }

    [Fact]
    public void SpatialCluesRequireAnApproachAndRetainWorldCoordinates()
    {
        var study=Create();
        int[] pixels=Texture();
        for(int y=0;y<96;y++)Array.Fill(pixels,1,y*128,84);
        var wall=Assert.Single(study.Scan(Spatial,"point",new(-32,0),pixels,new(64,48),new(5,0)));
        Assert.Equal(PassageClue.Wall,wall.Clue);
        Assert.InRange(wall.Point.X,48,56);
        pixels=Texture();
        for(int y=0;y<96;y++)Array.Fill(pixels,1,y*128+56,18);
        Assert.Contains(study.Scan(Spatial,"drop",new(0,0),pixels,new(64,48),new(0,4)),
            p=>p.Clue==PassageClue.Gap);
        Assert.DoesNotContain(study.Scan(Spatial,"rise",new(0,0),pixels,new(64,48),new(0,-4)),
            p=>p.Clue==PassageClue.Gap);
        Assert.Empty(study.Scan(Spatial,"blank",new(0,0),new int[pixels.Length],new(64,48),new(1,1)));
    }

    [Theory]
    [InlineData(ExplorationMode.Course)]
    [InlineData(ExplorationMode.Encounter)]
    [InlineData(ExplorationMode.State)]
    [InlineData(ExplorationMode.Fallback)]
    public void OtherModesNeverProbe(ExplorationMode mode)
    {
        var study=Create();
        Assert.Equal(0,study.Share(mode));
        Assert.Empty(study.Scan(mode,"point",new(0,0),Texture(),new(64,48),new(0,0)));
        Assert.Empty(study.Rank(mode,[Site],s=>throw new Exception()));
        Assert.Null(study.Test(mode,Probe(),100,(_,_)=>throw new Exception()));
    }

    [Fact]
    public void OnlyReproducibleTraversalTransfersPriorityAndNeverProof()
    {
        var study=Create();
        var p=Probe();
        Assert.Null(study.Test(Spatial,p,63,(_,_)=>throw new Exception()));
        int runs=0;
        var trial=study.Test(Spatial,p,64,(o,i)=>{runs++;return Run(o,i);});
        Assert.Equal(4,runs);
        Assert.Equal(PassageOutcome.Opened,trial!.Outcome);
        Assert.Equal(new PixelPoint(156,98),trial.Opening);
        Assert.Equal(64,study.Fields);
        Assert.True(study.Share(Spatial)>.05);
        var archive=JsonSerializer.Deserialize<PassageArchive>(JsonSerializer.Serialize(study.Save()))!;
        var restored=PassageDiscovery.Restore(Scope,"room",Controls,archive);
        Assert.Throws<InvalidDataException>(()=>PassageDiscovery.Restore(Scope,"other",Controls,archive));
        Assert.Null(restored.Test(Spatial,p,999,Run));
        Assert.Empty(restored.Rank(Spatial,[Site],s=>[p.Inputs]));
        var similar=Site with {Origin="later",Point=new(400,98),Camera=new(325,50)};
        var suggestion=restored.Rank(Spatial,[similar],s=>[[new(["fire"],16,0,0)],p.Inputs]).First();
        Assert.Equal("right",Assert.Single(suggestion.Inputs[0].Held));
        Assert.Empty(restored.Rank(Spatial,[similar],s=>[]));
        Assert.Single(restored.Trials);
        Assert.Empty(restored.Suggestions("later",4));
        var move=Assert.Single(restored.Suggestions("checkpoint",4));
        Assert.Empty(move.Inputs[^1].Held);
        Assert.Equal(4,move.Inputs[^1].Fields);
        trial.Probe.Inputs[0].Held[0]="fire";
        Assert.Equal("right",study.Trials.Single().Probe.Inputs[0].Held[0]);
    }

    [Fact]
    public void PassageRequiresBothPersistentSceneryChangeAndMovement()
    {
        var study=Create();
        foreach(string variant in new[]{"no change","no movement","short flash"})
        {
            var plan=Probe() with {Site=Site with {Origin=variant}};
            var result=study.Test(Spatial,plan,500,(o,i)=>
            {
                var trace=Run(o,i);
                var idle=Run(o,[new([],16,0,0)]);
                return trace with {Samples=trace.Samples.Select((s,k)=>variant switch
                {
                    "no movement"=>s with {Focus=new(56,48)},
                    "no change"=>s with {Pixels=idle.Samples[k].Pixels},
                    _=>k==2?s:idle.Samples[k]
                }).ToArray()};
            });
            Assert.Equal(PassageOutcome.NoOpening,result!.Outcome);
            Assert.Null(study.Test(Spatial,plan,500,Run));
        }
        Assert.True(study.Share(Spatial)<.05);
    }

    [Fact]
    public void AdaptiveBudgetReservesBothControlsAndBothActions()
    {
        var study=Create();
        var policy=new AdaptiveExploration(Scope,128,96);
        var before=Texture();
        var moved=before.Skip(5).Concat(before.Take(5)).ToArray();
        Assert.Null(study.Step(policy,5000,[Site],s=>throw new Exception(),Run));
        for(int i=0;i<3;i++)
        {
            string origin="origin"+i;
            policy.Observe(Scope,before,new(origin,4,before),new(origin,4,moved));
        }
        Assert.Equal(Spatial,policy.Mode);
        Assert.Null(study.Step(policy,1279,[Site],s=>[Probe().Inputs],Run));
        Assert.Equal(PassageOutcome.Opened,study.Step(policy,1280,[Site],s=>[Probe().Inputs],Run)!.Outcome);
    }

    [Fact]
    public void MappedFrontiersRequireAConfirmedVisitAndMatchingScope()
    {
        var study=Create();
        var world=new WorldCoverage(Scope,"room",128,96,16);
        var view=new View("room",new(0,0),[]);
        world.Observe(Scope,0,null,"first",view,null);
        var pixels=Texture();
        PassageSite[] Hints()=>study.MapClues(Spatial,"point",view.Offset,new(64,48),pixels,world).ToArray();
        Assert.Empty(Hints());
        world.Observe(Scope,1,0,"second",view,new(64,48));
        Assert.Equal(4,Hints().Length);
        Assert.All(Hints(),s=>Assert.Equal(PassageClue.Frontier,s.Clue));
        Assert.Throws<ArgumentException>(()=>study.MapClues(Spatial,"point",view.Offset,new(64,48),pixels,
            new WorldCoverage(Scope,"different",128,96,16)).ToArray());
    }

    [Fact]
    public void BadReplaysAndCancellationDoNotPoisonMemory()
    {
        var study=Create();
        int calls=0;
        Assert.Throws<InvalidDataException>(()=>study.Test(Spatial,Probe(),64,(o,i)=>
        {
            var trace=Run(o,i);
            if(++calls==4)trace.Samples[^1].Pixels[0]^=1;
            return trace;
        }));
        Assert.Throws<InvalidDataException>(()=>study.Test(Spatial,Probe(),64,(o,i)=>Run("wrong",i)));
        Assert.Throws<OperationCanceledException>(()=>study.Test(Spatial,Probe(),64,Run,new(true)));
        Assert.Empty(study.Trials);
        var risk=study.Test(Spatial,Probe(),64,(o,i)=>Run(o,i) with {Safe=false});
        Assert.Equal(PassageOutcome.Inconclusive,risk!.Outcome);
    }
}

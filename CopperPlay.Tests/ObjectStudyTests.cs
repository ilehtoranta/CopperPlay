using System.Text.Json;

namespace CopperPlay.Tests;

public class ObjectStudyTests
{
    const int W=96,H=64;
    static readonly string Scope=new('A',64),Other=new('B',64);
    static readonly string[] Controls=["move","take","use"];
    static readonly EpisodeLimits Limit=new(32,1000,9,1);
    static ObjectStudy Create()=>new(Scope,"room",W,H,Controls,3);
    static ObjectStudy Resume(ObjectStudy s)=>ObjectStudy.Restore(Scope,"room",Controls,
        JsonSerializer.Deserialize<ObjectArchive>(JsonSerializer.Serialize(s.Save()))!);

    // Textured but common background colours. The same small two-colour
    // object can occur in two places, and either copy can disappear.
    static int[] Scene(bool first=true,bool second=false,int dx=0)
    {
        var noise=new Random(124);
        var world=Enumerable.Range(0,128*H).Select(_=>noise.Next(16)).ToArray();
        void Paint(int left)
        {
            for(int y=16;y<21;y++)
            for(int x=left;x<left+6;x++) world[y*128+x]=(x+y)%2==0 ? 123 : 456;
        }
        if(first) Paint(26);
        if(second) Paint(68);
        return Enumerable.Range(0,W*H).Select(i=>world[i/W*128+i%W+dx]).ToArray();
    }

    static CheckpointNode Node(int id=0,string fact="empty")=>new(id,"pic"+id,new("room",[fact]),0,0);
    static ObjectPatch[] Observe(ObjectStudy study,int id=0,int dx=0,bool pair=false,string fact="empty")
    {
        var scene=Scene(true,pair,dx);
        return study.Observe(Scope,Node(id,fact),
            new("room",new(dx,0),[]),scene,scene.ToArray());
    }
    static ObjectProbe Probe(string button="take",int hold=5)=>new(new(button,[],
        [new(["move"],hold,0,0),new([button],3,0,0),new([],3,0,0)]),1);
    static ObjectTrace Result(int id,InputSegment[] input)
    {
        bool taken=input[1].Held.Contains("take");
        var scene=Scene(!taken);
        CheckpointView view=new("room",[taken ? "badge" : "empty"]);
        return new(new("pic"+id,["approach",taken ? "a" : "b",taken ? "c" : "d"],view,view),scene,scene);
    }

    [Fact]
    public void DiscoversStableSmallObjectsAndCombinesWorldSightings()
    {
        var a=Scene();
        Assert.Empty(ObjectDiscovery.Find(a,Scene(false),W));
        Assert.Empty(ObjectDiscovery.Find(new int[W*H],new int[W*H],W));
        var s=Create();
        var patches=Observe(s,pair:true);
        Assert.Equal(2,patches.Length);
        Assert.Equal(patches[0].Shape,patches[1].Shape);
        Observe(s,1,8,true);
        Assert.Equal(2,s.Sites.Count());
        Assert.All(s.Sites,p=>Assert.Equal(2,p.Sightings));
        Assert.Contains(s.Sites,p=>p.World.Position==new PixelPoint(28,18));
        Assert.NotEqual(ObjectDiscovery.Slot(a,W),ObjectDiscovery.Slot(a,W/2));
    }

    [Fact]
    public void ReplaysMatchedOmissionAndReusesTriggerAcrossBranches()
    {
        var s=Create();
        var item=Assert.Single(Observe(s));
        var inputs=new List<string>();
        Assert.True(s.Step(Scope,0,Scene(),Limit,_=>[Probe()],(id,plan)=>
        {
            inputs.Add(plan[1].Held.SingleOrDefault()??"idle");
            Assert.Equal(3,plan[1].Fields);
            return Result(id,plan);
        }));
        Assert.Equal(["take","idle","take","idle"],inputs);
        s=Resume(s);
        Assert.Equal(44,s.Fields);
        Assert.Equal(4,s.Simulations);
        var hit=Assert.Single(s.Trials);
        Assert.Equal(ObjectEffect.Linked,hit.Effect);
        Assert.Equal(item,hit.Affected);
        Assert.Equal(["badge"],hit.Added);
        Assert.Equal(["empty"],hit.Removed);
        Assert.Equal(1,Assert.Single(s.Sites).Links);
        Assert.Single(s.Suggestions(Scope,Node()));
        Assert.Throws<InvalidDataException>(()=>s.Suggestions(Scope,Node(0,"different")));
        Assert.Throws<InvalidDataException>(()=>s.Suggestions(Scope,Node() with {Picture="other"}));
        Assert.False(s.Step(Scope,0,Scene(),Limit,_=>[Probe()],(_,_)=>throw new Exception()));
        Observe(s,2);
        Assert.Empty(s.Suggestions(Scope,Node(2)));
        Assert.True(s.Step(Scope,2,Scene(),Limit,_=>[Probe("use"),Probe()],Result));
        Assert.Equal("take",s.Trials.Last().Probe.Move.Target);
        Observe(s,3,fact:"different");
        Assert.True(s.Step(Scope,3,Scene(),Limit,_=>[Probe("use"),Probe()],Result));
        Assert.Equal("use",s.Trials.Last().Probe.Move.Target);
    }

    [Theory]
    [InlineData("transient",ObjectEffect.Uncertain)]
    [InlineData("passive",ObjectEffect.Uncertain)]
    [InlineData("unsafe",ObjectEffect.Uncertain)]
    [InlineData("occluded",ObjectEffect.InventoryChange)]
    [InlineData("unrelated",ObjectEffect.InventoryChange)]
    [InlineData("local",ObjectEffect.LocalChange)]
    [InlineData("cut",ObjectEffect.InventoryChange)]
    [InlineData("no-effect",ObjectEffect.Unchanged)]
    public void RejectsUnreliablePickupClaims(string mode,ObjectEffect expected)
    {
        var study=Create();
        Observe(study);
        Assert.True(study.Step(Scope,0,Scene(),Limit,_=>[Probe()],(id,plan)=>
        {
            var r=Result(id,plan);
            CheckpointView unchanged=new("room",["empty"]);
            if(plan[1].Held.Length==0) return mode switch
            {
                "passive"=>Result(id,Probe().Move.Inputs),
                "occluded"=>r with {BeforeTail=Scene(false),AfterTail=Scene(false)},
                _=>r
            };
            return mode switch
            {
                "transient"=>r with {Trace=r.Trace with {BeforeTail=unchanged}},
                "unsafe"=>r with {Trace=r.Trace with {AfterTail=null}},
                "unrelated"=>r with {BeforeTail=Scene(),AfterTail=Scene()},
                "cut"=>r with {BeforeTail=new int[W*H],AfterTail=new int[W*H]},
                "local"=>r with {Trace=r.Trace with {BeforeTail=unchanged,AfterTail=unchanged}},
                "no-effect"=>Result(id,Probe("use").Move.Inputs),
                _=>r
            };
        }));
        Assert.Equal(expected,Assert.Single(study.Trials).Effect);
        Assert.Empty(study.Suggestions(Scope,Node()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CannotAssignOtherOrMultipleDisappearingObjects(bool both)
    {
        var study=Create();
        var first=Observe(study,pair:true).MinBy(p=>p.Position.X);
        Assert.True(study.Step(Scope,0,Scene(true,true),Limit,p=>p==first ? [Probe()] : [],(id,plan)=>
        {
            var r=Result(id,plan);
            var scene=plan[1].Held.Length==0 ? Scene(true,true) : Scene(!both,false);
            return r with {BeforeTail=scene,AfterTail=scene};
        }));
        Assert.Equal(ObjectEffect.InventoryChange,Assert.Single(study.Trials).Effect);
        Assert.Empty(study.Suggestions(Scope,Node()));
    }

    [Fact]
    public void CameraCompensatesEvenWhenInputAndOmissionEndAtDifferentOffsets()
    {
        var study=Create();
        Observe(study);
        Assert.True(study.Step(Scope,0,Scene(),Limit,_=>[Probe()],(id,plan)=>
        {
            var r=Result(id,plan);
            bool idle=plan[1].Held.Length==0;
            var end=Scene(idle,false,idle ? 8 : 16);
            return r with {BeforeTail=end,AfterTail=end};
        }));
        Assert.Equal(ObjectEffect.Linked,Assert.Single(study.Trials).Effect);
    }

    [Fact]
    public void ChecksBudgetsAndPrerequisitesBeforeTrialsAndInterleavesControls()
    {
        var s=Create();
        Observe(s);
        bool Step(EpisodeLimits limits)=>s.Step(Scope,0,Scene(),limits,
            _=>[Probe("use"),Probe("use",6),Probe("take")],Result);
        Assert.False(Step(Limit with {Transitions=3}));
        Assert.False(Step(Limit with {Fields=43}));
        Assert.False(Step(Limit with {Nodes=1}));
        Assert.False(Step(Limit with {Depth=0}));
        Assert.False(s.Step(Scope,0,Scene(),Limit,_=>[Probe("unknown"),
            new(Probe().Move with {Requires=["missing"]},1),Probe() with {Segment=2}],Result));
        Assert.True(Step(new(4,44,2,1)));
        Assert.True(Step(Limit));
        Assert.Equal(["use","take"],s.Trials.Select(t=>t.Probe.Move.Target));
    }

    [Fact]
    public void WrongOriginsReplaysAndMutatedInputsLeaveNoLesson()
    {
        var s=Create();
        Observe(s);
        bool Step(Func<int,InputSegment[],ObjectTrace> run)=>s.Step(Scope,0,Scene(),Limit,_=>[Probe()],run);
        Assert.Throws<InvalidDataException>(()=>s.Step(Other,0,Scene(),Limit,_=>[Probe()],Result));
        Assert.Throws<InvalidDataException>(()=>s.Step(Scope,0,Scene(false),Limit,_=>[Probe()],Result));
        Assert.Throws<InvalidDataException>(()=>Step((_,p)=>Result(1,p)));
        Assert.Throws<InvalidDataException>(()=>Step((id,p)=>{p[0].Held[0]="use";return Result(id,p);}));
        for(int divergence=2;divergence<=4;divergence++)
        {
            int calls=0;
            Assert.Throws<InvalidDataException>(()=>Step((id,p)=>
            {
                var r=Result(id,p);
                if(++calls==divergence) r.Trace.Pictures[0]="different";
                return r;
            }));
        }
        Assert.Throws<OperationCanceledException>(()=>s.Step(Scope,0,Scene(),Limit,_=>[Probe()],Result,new(true)));
        Assert.Empty(s.Trials);
        Assert.True(Step(Result));
        var archive=s.Save();
        Assert.Throws<InvalidDataException>(()=>ObjectStudy.Restore(Other,"room",Controls,archive));
        Assert.Throws<InvalidDataException>(()=>ObjectStudy.Restore(Scope,"other",Controls,archive));
        archive.Trials[0].Probe.Move.Inputs[0].Held[0]="invalid";
        Assert.Throws<InvalidDataException>(()=>ObjectStudy.Restore(Scope,"room",Controls,archive));
        Assert.Single(Resume(s).Suggestions(Scope,Node()));
    }
}

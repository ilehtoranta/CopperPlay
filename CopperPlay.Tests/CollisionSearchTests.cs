using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class CollisionSearchTests
{
    static readonly InputSegment A=new(["a"],18,0,0),B=new(["b"],18,0,0);
    static readonly ResponseDelta gap=new(.125,.125),zero=new(0,0);
    static readonly ResponseTiming timing=new(8,24,12,14,20,18,gap,gap,gap,zero,zero,gap);

    static MechanismStudy Run(bool pass,string variant="",Action<InputSegment[]>? shifted=null)
    {
        PhysicalResponseProbe Observe(InputSegment[] plan,int[] marks)
        {
            bool close=plan[0].Held.Contains("b");
            bool repeat=plan[0].Fields!=timing.Lead;
            bool swap=plan.Length==5;
            if(swap) shifted?.Invoke(plan);
            if(variant.StartsWith("boundary",StringComparison.Ordinal) && plan[0].Fields==4) close=true;
            if(swap && variant=="boundary-recover") close=false;
            const int w=160;
            int width=pass ? 24 : 12;
            var anchor=new ObjectTrack(1,0x990066,80,48,width,12,width*12,Samples:20);
            var probe=new PhysicalResponseProbe([anchor],w);
            foreach(int i in marks)
            {
                var image=new int[96*w];
                for(int y=42;y<54;y++) Array.Fill(image,anchor.Color,y*w+80-width/2,width);
                // Distractor changes local ID assignment, never the pose.
                if(!close)
                    for(int y=8;y<20;y++) Array.Fill(image,0x33eeaa,w*y+10,12);
                if(i>=2 && !(variant=="missing" && i==7 && !close) && !(swap && variant=="boundary-lost" && i==8))
                {
                    int size=pass ? (i>=7 ? 10 : 6) : 8;
                    int x=i==2 ? 49 : 52;
                    if(i>=4) x+=Math.Min(pass ? (close ? 28 : 15) : (close ? 19 : 0),4*(i-3));
                    int y=pass ? 35 : 48;
                    // Keep the shared arrival through field six intact.
                    if(pass && repeat && variant!="duplicate" && i==8)
                    {
                        // Adjacent durations need distinct poses. A repeated
                        // midpoint is deliberately excluded from refinement.
                        int length=swap && variant=="boundary-recover" ? plan[0].Fields+1 : plan[0].Fields;
                        y-=variant.StartsWith("boundary",StringComparison.Ordinal) ? (length-1)/2 : length/4;
                    }
                    if(variant=="unshared" && !close) y-=4;
                    for(int j=0;j<size;j++)
                        Array.Fill(image,0xeeaa00,w*(y+j-size/2)+x-size/2,size);
                }
                bool low=variant=="reverse" && repeat ? !close : close;
                if(swap && variant=="boundary-hidden") low=plan.Take(3).Sum(p=>p.Fields)>=9;
                int onset=swap && variant=="boundary-late" ? 11 : 10;
                short[] pcm=variant=="boundary-sound" && low && i==9 ? Enumerable.Repeat((short)8000,256).ToArray() : [];
                probe.Add(low && i>=onset ? .625 : .75,image,pcm);
            }
            return probe;
        }
        var result=ObjectAttribution.StudyResponse(timing,A,B,Observe);
        return Assert.IsType<MechanismStudy>(result!.Mechanism);
    }

    [Fact]
    public void BindsLateArrivalAcrossDifferentLocalIdentities()
    {
        var study=Run(false);
        Assert.True(study.Verified,study.ToString());
        Assert.Equal(0,study.Search!.Initial);
        Assert.Equal(1,study.Search.Direct);
        Assert.Equal(3,study.Search.BoundField);
        Assert.NotNull(study.ObjectId);
    }

    [Theory]
    [InlineData(true,"unshared")]
    [InlineData(true,"missing")]
    [InlineData(false,"unshared")]
    [InlineData(false,"missing")]
    public void DoesNotInventIdentityOrBypass(bool pass,string variant)
    {
        var study=Run(pass,variant);
        Assert.False(study.Verified);
        Assert.Null(study.Passage);
        Assert.Null(study.ObjectId);
    }

    [Fact]
    public void ChecksTheMidpointWithoutUpgradingProximityToCollision()
    {
        var study=Run(true,"boundary");
        var test=Assert.IsType<PassageBoundary>(study.Passage?.Boundary);
        Assert.Equal((4,7,5),(test.Short,test.Long,test.Pulse));
        Assert.False(test.EarlyLoss);
        Assert.True(test.LateLoss);
        Assert.False(study.Verified);
    }

    [Fact]
    public void ExchangesOneFieldAndUpgradesOnlyTheSameBoundary()
    {
        var fields=new List<int>();
        var study=Run(true,"boundary",plan=>
        {
            Assert.Equal(5,plan.Where(p=>p.Held.Contains("a")).Sum(p=>p.Fields));
            Assert.Equal(13,plan.Where(p=>p.Held.Contains("b")).Sum(p=>p.Fields));
            Assert.Equal(5,plan[^1].Fields);
            fields.Add(plan.Take(3).Sum(p=>p.Fields));
        });
        Assert.Equal(new[]{6,7,9},fields);
        var p=study.Passage!;
        var test=Assert.IsType<PassageTiming>(p.Timing);
        Assert.Equal((5,9),(test.Decision,test.Through));
        Assert.Null(test.CueContrast);
        Assert.True(test.Next.Loss);
        Assert.Equal("short",test.Next.Path);
        var place=new PlaceEffect("area","point",Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),
            .75,0,A,B,.125,.125,.125);
        PlaceEffect With(PassageEvidence e)=>place with {Timing=timing with
            {Response=new PhysicalResponse(10,23,1,1,0,-.125,.125){Mechanism=study with {Passage=e}}}};
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(With(p with {Timing=null})));
        Assert.False(memory.LearnPlace(With(p with {FarMin=p.FarMin+1})));
        Assert.True(memory.LearnPlace(With(p)));
        Assert.False(memory.LearnPlace(With(p with {Timing=null})));
        var saved=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal(study,Assert.Single(saved.Places).Timing!.Response!.Mechanism);
        Assert.False(EncounterMemory.Valid(With(p with {Timing=test with {Through=10}})));
        Assert.False(EncounterMemory.Valid(With(p with {Timing=test with {Middle=test.Next}})));
        Assert.False(EncounterMemory.Valid(With(p with {Timing=test with {Decision=4}})));
    }

    [Fact]
    public void StopsBeforeTheIndependentSoundAndDoesNotInventAHit()
    {
        var study=Run(true,"boundary-sound");
        var test=Assert.IsType<PassageTiming>(study.Passage?.Timing);
        Assert.True(test.CueContrast);
        Assert.True(test.Next.Cue);
        Assert.Equal(8,test.Through);
        Assert.False(study.Verified);
    }

    [Fact]
    public void NarrowsOppositeOutcomesWithIdenticalVisibleHistory()
    {
        var study=Run(true,"boundary-hidden");
        var test=Assert.IsType<PassageTiming>(study.Passage?.Timing);
        Assert.Equal(8,test.Refinement!.Field);
        Assert.Null(test.Further);
        Assert.Equal(new PassageContrast(8,9,0,null),test.Contrast);
        Assert.False(study.Verified);
    }

    [Fact]
    public void SeparatesReplayOutcomeFromPoseAndRejectsLateDrops()
    {
        var lost=Run(true,"boundary-lost").Passage!.Timing!.Next;
        Assert.Null(lost.Distance);
        Assert.Equal("unknown",lost.Path);
        Assert.True(lost.Loss);
        Assert.Null(Run(true,"boundary-late").Passage!.Timing!.Next.Loss);
        var recovery=Run(true,"boundary-recover").Passage!.Timing!.Next;
        Assert.Equal("long",recovery.Path);
        Assert.False(recovery.Loss);
    }

    [Theory]
    [InlineData("",3,0)]
    [InlineData("reverse",0,3)]
    [InlineData("duplicate",0,0)]
    public void TestsNearPassesWithoutClaimingContact(string variant,int support,int opposed)
    {
        var study=Run(true,variant);
        Assert.False(study.Verified);
        Assert.Null(study.ObjectId);
        var evidence=Assert.IsType<PassageEvidence>(study.Passage);
        Assert.Equal(support,evidence.Supported);
        Assert.Equal(opposed,evidence.Opposed);
        if(variant=="duplicate") Assert.Equal(6,evidence.RepeatedPaths);
        var place=new PlaceEffect("area","point",Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),
            .75,0,A,B,.125,.125,.125);
        PlaceEffect With(MechanismStudy s)=>place with {Timing=timing with
            {Response=new PhysicalResponse(10,23,1,1,0,-.125,.125){Mechanism=s}}};
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(With(study with {Search=null,Passage=null})));
        Assert.True(memory.LearnPlace(With(study)));
        var saved=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal(study,Assert.Single(saved.Places).Timing!.Response!.Mechanism);
        Assert.False(EncounterMemory.Valid(With(study with {Passage=evidence with {NearMax=evidence.FarMin}})));
    }
}

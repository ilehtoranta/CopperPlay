using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class RegionAvoidanceTests
{
    const int Width=128;
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.5,0,
        new(["a"],12,0,0),new(["b"],12,0,0),.2,.2,.16);

    static int[] Frame(int arm,int t,string fault)
    {
        int[] pixels=new int[Width*80];
        int shift=arm==2 && t>6 && fault=="camera" ? 4 : 0;
        int x=30+shift+Math.Min(t/3,6);
        int separation=12;
        if(t>4 && arm==0) separation=Math.Max(1,18-t);
        if(t>6 && arm==2 && fault is not ("copy" or "camera"))
            separation=fault=="late" && t<18 ? 12 : 12+Math.Min(6,(t-6)/2);
        if(fault=="prefix" && arm==2 && t==6) separation++;
        if(fault=="jitter" && arm==2 && t>6) separation=13;
        if(fault=="near" && arm==2 && t==20) separation=2;
        if(fault=="delayed" && arm==2 && t==24) separation=1;
        if(fault=="fleeting" && arm==0 && t>=20) separation=6;
        for(int y=30;y<40;y++)
        {
            if(!(fault=="missing" && arm==2 && t==12)) Array.Fill(pixels,1,y*Width+x,10);
            if(!(fault=="absent" && arm==2 && t==14))
                Array.Fill(pixels,2,y*Width+x+9+separation,12);
        }
        return pixels;
    }

    static (AttributionTrial Trial, DetectionReplay Capture) Example(string fault)
    {
        var view=VisualMemory.Empty;
        for(int i=0;i<4;i++) view=view.Observe(Frame(0,0,fault),Width);
        var times=ObjectAttribution.ObservationFields(12);
        var frames=new ObjectTrack[4][][];
        var paths=new EncounterSample[4][];
        for(int arm=0;arm<4;arm++)
        {
            var raw=new List<ObjectTrack[]>();
            foreach(int t in times) view.ObserveWithDetections(Frame(arm,t,fault),Width,raw.Add);
            frames[arm]=raw.ToArray();
            paths[arm]=times.Select(t=>new EncounterSample([],[.2],.5)).ToArray();
        }
        return (new(view.Objects,times,paths),new(view,2,frames));
    }

    [Theory]
    [InlineData("clear")]
    [InlineData("camera")]
    [InlineData("copy")]
    [InlineData("jitter")]
    [InlineData("late")]
    [InlineData("prefix")]
    [InlineData("missing")]
    [InlineData("absent")]
    [InlineData("near")]
    [InlineData("delayed")]
    [InlineData("fleeting")]
    public void RechecksMeasuredEdgesAcrossIndependentControls(string fault)
    {
        var (trial,capture)=Example(fault);
        var saved=JsonSerializer.Deserialize<DetectionReplay>(JsonSerializer.Serialize(capture))!;
        var replay=saved.Reobserve(trial);
        var result=ObjectAttribution.Assess(replay,Place);
        Assert.Null(result.Cause);
        Assert.Null(result.Avoidance);
        var subject=trial.Origin.Single(o=>o.Color==1);
        var verified=result.RegionAvoidances.Where(r=>r.SubjectId==subject.Id).ToArray();
        if(fault!="clear") Assert.Empty(verified);
        else
        {
            var proof=Assert.Single(verified);
            Assert.Equal(2,proof.Color);
            Assert.Equal(10,proof.SharedEdges);
            Assert.Equal(18,proof.ContactField);
            Assert.Equal(2,proof.ReorderedPath);
            Assert.Equal(trial.Times[^1],proof.ThroughField);
            Assert.Equal(12,proof.MinimumClearance);
            Assert.All(replay.Paths.SelectMany(p=>p).SelectMany(s=>s.Objects),o=>Assert.Null(o.Regions));
            var old=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(replay))!;
            Assert.Empty(ObjectAttribution.Assess(old,Place).RegionAvoidances);
        }
    }

    [Fact]
    public void EarlierLossCannotBeBlamedOnALaterTouch()
    {
        var (trial,capture)=Example("clear");
        var replay=capture.Reobserve(trial);
        for(int i=0;i<replay.Times.Length;i++)
            if(replay.Times[i]>=12) replay.Paths[0][i]=replay.Paths[0][i] with {Pace=.3};
        int arm=0;
        var studies=ObjectAttribution.StudyPenalties(replay,Place,(_,times)=>
        {
            bool hit=arm++==0;
            return new(times.Select(t=>(double?)(hit && t>=12 ? .3 : .5)).ToArray());
        });
        var result=Assert.Single(studies,s=>s.RegionColor==2);
        Assert.Equal(PenaltyVerdict.EarlierDifference,result.Verdict);
        Assert.Equal(12,result.First.FirstDifference);
        Assert.Equal(18,result.First.ContactField);
        Assert.True(result.First.Complete);
        Assert.Equal(0,result.First.NewLossField);
        Assert.Equal(0,result.Second.NewLossField);
    }

    [Fact]
    public void RejectsContradictoryOrDuplicateRegionEvidence()
    {
        var (trial,capture)=Example("clear");
        var raw=capture.Detections[0][0];
        raw[0]=raw[0] with {Regions=[new(7,4,3)]};
        Assert.Throws<InvalidDataException>(()=>capture.Reobserve(trial));
        raw[0]=raw[0] with {Regions=[new(7,1,3),new(7,4,0)]};
        Assert.Throws<InvalidDataException>(()=>capture.Reobserve(trial));
    }

    [Fact]
    public void MeasuresTheBoundaryOfTheConnectedSubjectOnly()
    {
        var pixels=new int[Width*80];
        for(int y=20;y<=40;y++)
        for(int x=20;x<=40;x++)
            if(x==20 || y==20 || x==40 || y==40) pixels[y*Width+x]=1;
        // A separate piece inside the hollow subject touches the patch.
        // Its edges cannot count for the enclosing component.
        for(int y=27;y<33;y++)
        {
            Array.Fill(pixels,1,y*Width+26,4);
            Array.Fill(pixels,2,y*Width+30,4);
        }
        VisualMemory.Empty.ObserveWithDetections(pixels,Width,raw=>
        {
            var shell=raw.Single(o=>o.Color==1 && o.Width==21);
            var distance=shell.Regions!.Single(r=>r.Color==2);
            Assert.Equal(0,distance.Edges);
            Assert.Equal(7,distance.Distance);
            Assert.Equal(6,raw.Single(o=>o.Color==1 && o.Width==4).Regions!.Single(r=>r.Color==2).Edges);
        });
    }

    [Fact]
    public void ClippedMeasurementsAgreeWithPixelDistances()
    {
        int[] pixels=new int[Width*80];
        List<int> subject=[];
        for(int y=0;y<18;y++)
        for(int x=0;x<=y;x++)
        {
            subject.Add(y*Width+x);
            pixels[y*Width+x]=1;
        }
        int[] targets=[17,31,32,49,49*Width+17,50*Width+17,30*Width+40,11*Width+12];
        for(int i=0;i<targets.Length;i++) pixels[targets[i]]=i+2;
        VisualMemory.Empty.ObserveWithDetections(pixels,Width,raw=>
        {
            var distances=raw.Single(o=>o.Color==1).Regions!;
            for(int i=0;i<targets.Length;i++)
            {
                int k=targets[i];
                int expected=subject.Min(p=>Math.Max(Math.Abs(p%Width-k%Width),Math.Abs(p/Width-k/Width)));
                if(expected>32) Assert.DoesNotContain(distances,r=>r.Color==i+2);
                else Assert.Equal(expected,distances.Single(r=>r.Color==i+2).Distance);
            }
        });
    }
}

namespace CopperPlay.Tests;

public sealed class ImpactStudyTests
{
    const int Width=120;
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.7,0,
        new(["p","q"],4,0,0),new(["p"],4,0,0),-.2,-.2,-.16);

    static AttributionTrial Trial()
    {
        int[] times=ObjectAttribution.ObservationFields(4);
        EncounterSample[] Path(bool lost)=>times.Select(t=>new EncounterSample([],[.2],
            lost && t>=20 ? .5 : .7)).ToArray();
        return new([new(1,1,71,39,12,12,144,0,0,10)],times,
            [Path(true),Path(false),Path(false),Path(false)]);
    }

    static void Simulate(InputSegment[] plan,int[] times,ImpactProbe probe,string mode)
    {
        var inputs=plan.SelectMany(p=>Enumerable.Repeat(p.Held,p.Fields)).ToArray();
        Assert.Equal(times.Length,inputs.Length);
        bool exposed=inputs.Take(6).Any(keys=>keys.Contains("q"));
        bool rescued=inputs.Skip(4).Take(5).Any(keys=>keys.Contains("p"));
        bool loss=exposed && !rescued;
        var pixels=new int[Width*80];
        var audio=new short[512];
        foreach(int t in times)
        {
            if(mode=="missing" && t==20) continue;
            Array.Clear(pixels);
            int travel=Math.Min(t*3,loss || mode=="alias" ? 40 : 33);
            for(int y=34;y<46;y++)
            {
                Array.Fill(pixels,1,y*Width+66,12);
                if(mode!="vanished" || t<18)
                    Array.Fill(pixels,2,y*Width+14+travel,12);
                if(mode=="competing")
                    Array.Fill(pixels,4,y*Width+108-Math.Min(t*3,30),12);
            }
            if(mode=="prefix" && plan.Length>2 && t==1) pixels[0]=1;
            if(loss && t>=20) pixels[1]=3;
            for(int i=0;i<audio.Length;i++)
                audio[i]=(short)(1000*Math.Sin(i/2*(loss && t>=15 ? .6 : .1)));
            probe.Add(loss && t>=20 ? .5 : .7,pixels,Width,mode=="silent" ? [] : audio);
        }
    }

    [Theory]
    [InlineData("touch")]
    [InlineData("alias")]
    [InlineData("vanished")]
    [InlineData("silent")]
    [InlineData("competing")]
    public void SeparatesVisibleTouchesFromIndistinguishableOutcomes(string mode)
    {
        int calls=0;
        var study=ObjectAttribution.StudyImpact(Trial(),Place,(p,t,o)=>
        {
            calls++;
            Simulate(p,t,o,mode);
        });
        Assert.NotNull(study);
        Assert.Equal(calls,study.Rollouts);
        Assert.Equal(3,study.Contrasts.Length);
        Assert.Equal(mode=="alias",study.VisualCounterexample);
        Assert.Equal(mode=="touch",study.RepeatedTouchAssociation);
        foreach(var c in study.Contrasts)
        {
            Assert.Equal(20,c.LossField);
            Assert.Equal(c.Control=="p" ? 10 : 6,c.LosingStart);
            Assert.Equal(c.Control=="p" ? 9 : 7,c.ClearStart);
            Assert.Equal(mode=="silent" ? null : 15,c.CueField);
            Assert.Equal(mode=="silent" ? null : 15,c.FirstAudioDifference);
            Assert.Equal(mode=="touch",c.SelectiveTouch);
            if(mode=="competing")
            {
                Assert.Null(c.Passage);
                Assert.Equal(2,c.Passages.Length);
                continue;
            }
            if(mode=="vanished") {Assert.Null(c.Passage);continue;}
            var pass=Assert.IsType<ImpactPass>(c.Passage);
            Assert.Equal(14,pass.LosingTouch);
            Assert.Equal(mode=="alias" ? 14 : 0,pass.ClearTouch);
            Assert.Equal(mode=="alias" ? 20 : 12,c.FirstImageDifference);
            Assert.Equal(mode=="alias" ? 0 : 12,pass.FirstPoseDifference);
        }
    }

    [Theory]
    [InlineData("prefix")]
    [InlineData("missing")]
    public void IncompleteOrContradictoryEvidenceIsRejected(string mode)
    {
        Assert.Throws<InvalidDataException>(()=>ObjectAttribution.StudyImpact(Trial(),Place,
            (p,t,o)=>Simulate(p,t,o,mode)));
    }

    [Fact]
    public void CancellationStopsBeforeAnotherFork()
    {
        using var cancel=new CancellationTokenSource();
        int calls=0;
        Assert.Throws<OperationCanceledException>(()=>ObjectAttribution.StudyImpact(Trial(),Place,(p,t,o)=>
        {
            calls++;
            cancel.Cancel();
        },cancel:cancel.Token));
        Assert.Equal(1,calls);
    }
}

namespace CopperPlay.Tests;

public sealed class MovingReturnTests
{
    static ObjectTrack Part(int x)=>new(0,7,x,40,8,6,40){Shape=0x77ff};

    static EncounterSample[] Trace(int missing,string fault="")
    {
        int start=3+missing;
        int[] times=Enumerable.Range(0,start+3).Select(i=>2*i+2+(i>=start ? 1 : 0)).ToArray();
        var path=times.Select((t,i)=>new EncounterSample(i<3 ?
            [Part(10+t) with {Id=11,Samples=i+2}] : [],[],.4)).ToArray();
        var raw=times.Select((t,i)=>i<start ? Array.Empty<ObjectTrack>() : new[]{Part(10+t)}).ToArray();
        var b=raw[start][0];
        switch(fault)
        {
            case "cross":
                for(int i=0;i<3;i++) path[i]=path[i] with {Objects=[..path[i].Objects,
                    Part(10+times[i]) with {Id=12,Samples=i+2,Y=52-i}]};
                break;
            case "owned":path[start]=path[start] with {Objects=[b with {Id=12}]};break;
            case "rival":raw[start]=[b,b with {Y=45}];break;
            case "fragment":raw[start]=[b with {Detached=true}];break;
            case "absent":raw[start+1]=[];break;
            case "reverse":raw[start]=[b with {X=b.X+2}];raw[^1]=[b with {X=b.X+2}];break;
            case "shape":raw[start+1]=[b with {Shape=1}];break;
        }
        TrackContinuity.Extend(path,raw,times);
        return path;
    }

    [Theory]
    [InlineData(7)]
    [InlineData(24)]
    public void ReacquiresOnlyVisibleMeasurementsWithNoVelocityAcrossGap(int missing)
    {
        var path=Trace(missing);
        Assert.All(path[..^3],s=>Assert.Empty(s.Additional));
        var back=Assert.Single(path[^3].Additional);
        Assert.Equal((11,5,0),(back.Id,back.Samples,back.Dx));
        Assert.Equal(2,Assert.Single(path[^2].Additional).Dx);
        Assert.Equal(7,Assert.Single(path[^1].Additional).Samples);
    }

    [Theory]
    [InlineData("cross")]
    [InlineData("owned")]
    [InlineData("fragment")]
    [InlineData("rival")]
    [InlineData("absent")]
    [InlineData("shape")]
    [InlineData("reverse")]
    [InlineData("expired")]
    public void RejectsUnsupportedReturns(string fault)=>
        Assert.All(Trace(fault=="expired" ? 25 : 8,fault),s=>Assert.Empty(s.Additional));
}

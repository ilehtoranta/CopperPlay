namespace CopperPlay.Tests;

public sealed class VariableMotionTests
{
    static EncounterSample[] Trace(double acceleration,double depth,string fault="")
    {
        int[] times=[2,4,6,8,10,12,14,16,18,20,22,24,27,28,30,32];
        ObjectTrack Part(int k)
        {
            double t=(times[k]-6)/4d;
            double scale=1/(1-depth*t);
            double distance=t*(1+depth)*scale+acceleration*t*(t+1);
            if((fault=="speed" || fault=="late-turn") && t>4) distance=4+(t-4)*.5;
            int width=(int)Math.Round(24*scale),height=(int)Math.Round(16*scale);
            int x=60+(int)Math.Round(8*distance);
            return new(0,7,x,48,width,height,width*height){Shape=65535};
        }
        var path=times.Select((_,k)=>new EncounterSample(k<3 ?
            [Part(k) with {Id=4,Samples=k+2}] : [],[],.4)).ToArray();
        var raw=times.Select((_,k)=>k<10 ? Array.Empty<ObjectTrack>() : new[]{Part(k)}).ToArray();
        var last=raw[^1][0];
        switch(fault)
        {
            case "late-turn":raw[^1]=[last with {Y=last.Y+5}];break;
            case "off-axis":raw[^1]=[last with {Y=last.Y+5}];break;
            case "speed-up":raw[^1]=[last with {X=last.X+6}];break;
            case "wrong-scale":raw[^1]=[last with {Width=24,Height=16,Area=384}];break;
            case "owner":path[10]=path[10] with {Objects=[Part(10) with {Id=5}]};break;
            case "competing":raw[10]=[Part(10),Part(10) with {X=92}];break;
        }
        TrackContinuity.Extend(path,raw,times);
        return path;
    }

    [Theory]
    [InlineData(.05,0,"")]
    [InlineData(-.05,0,"")]
    [InlineData(0,.05,"")]
    [InlineData(0,-.05,"")]
    [InlineData(0,0,"speed")]
    public void FollowsMeasuredChangesWithUnevenTimeSteps(double acceleration,double depth,string mode)
    {
        var path=Trace(acceleration,depth,mode);
        Assert.All(path[..10],s=>Assert.Empty(s.Additional));
        Assert.All(path[10..],s=>Assert.Equal(4,Assert.Single(s.Additional).Id));
        Assert.Equal(0,path[10].Additional[0].Dx);
    }

    [Fact]
    public void NewExitSpeedNeedsBothValidationSamples()=>
        Assert.All(Trace(0,0,"late-turn"),s=>Assert.Empty(s.Additional));

    [Theory]
    [InlineData("off-axis")]
    [InlineData("speed-up")]
    [InlineData("wrong-scale")]
    [InlineData("owner")]
    [InlineData("competing")]
    public void RejectsRivalsAndFailedPredictions(string fault)=>
        Assert.All(Trace(0,.05,fault),s=>Assert.Empty(s.Additional));
}

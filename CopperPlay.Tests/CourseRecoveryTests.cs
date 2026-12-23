namespace CopperPlay.Tests;

public sealed class CourseRecoveryTests
{
    static byte[] Frame(int value)=>Enumerable.Repeat((byte)value,DemonstrationPolicy.Size).ToArray();
    static PerformanceMemory Route()=>new("start","goal","proof",
        Enumerable.Range(0,20).Select(i=>new DemonstrationStep(new([i==0?"a":"b"],10,0,0),"image")).ToArray());

    static DemonstrationPolicy Policy()=>new("key",0,Enumerable.Range(0,20).Select(i=>Frame(10*i)).ToArray(),[]);

    [Fact]
    public void SeparatesDelayFromVisualNoiseAndConstantScenes()
    {
        var route=Route();
        var p=Policy();
        var onTime=CourseRecovery.Evaluate(route,p,8,p.Frames[8..17]);
        var late=CourseRecovery.Evaluate(route,p,8,p.Frames[6..15]);
        Assert.Equal(0,onTime.Delay);
        Assert.Equal(20,late.Delay);
        Assert.True(late.Cost>onTime.Cost);
        var single=p.Frames[8..17];
        single[^1]=p.Frames[14];
        Assert.Equal(0,CourseRecovery.Evaluate(route,p,8,single).Delay);
        var flat=p with {Frames=Enumerable.Repeat(Frame(10),20).ToArray()};
        Assert.Equal(0,CourseRecovery.Evaluate(route,flat,8,flat.Frames[6..15]).Delay);
    }

    [Fact]
    public void AllEditsKeepTheSameClockAndRespectPointerBoundaries()
    {
        var route=Route();
        var edits=CourseRecovery.Candidates(route,2,[0,1]).ToArray();
        Assert.Contains(edits,e=>e.Shift>0);
        Assert.Contains(edits,e=>e.Shift<0);
        foreach(var edit in edits)
        {
            var a=CourseRecovery.Input(route,2,edit);
            var b=CourseRecovery.Input(route,3,edit);
            Assert.Equal(20,a.Fields+b.Fields);
            Assert.InRange(a.Fields,1,120);
            Assert.InRange(b.Fields,1,120);
        }
        route.Steps[3]=new(new([],4,1,0),"image");
        Assert.Empty(CourseRecovery.Candidates(route,2,[0]));
    }

    [Fact]
    public void RepeatedLossMattersAndVisualGainCannotBuyDelay()
    {
        var route=Route();
        var p=Policy() with { Pace=new(new("horizontal",0,0,80,10,40),Enumerable.Repeat<long?>(40,20).ToArray()) };
        var once=CourseRecovery.Evaluate(route,p,0,p.Frames[..4],[40,40,40,20]);
        var repeated=CourseRecovery.Evaluate(route,p,0,p.Frames[..4],[40,40,20,20]);
        Assert.Equal(0,once.Cost);
        Assert.True(repeated.Cost>0);
        Assert.Null(CourseRecovery.Select(route,2,[0],true,
            edit=>edit==null ? new(.04,0,.04) : new(.01,10,.02)));
        Assert.NotNull(CourseRecovery.Select(route,2,[0],true,
            edit=>edit==null ? new(.04,0,.04) : new(.01,0,.02)));
    }

    [Fact]
    public void LearnsUniqueReversibleGaugeAndRejectsTimersAndAmbiguity()
    {
        var a=new Indicator("horizontal",0,0,80,10,20);
        int[] values=[32,33,35,38,41,38,35,32,39,41,38,35];
        var timer=values.Select((_,i)=>new[]{a with {Value=i}}).ToArray();
        var rows=values.Select(v=>new[]{a with {Value=v}}).ToArray();
        Assert.Null(PaceTrace.Learn(timer));
        Assert.Null(PaceTrace.Learn(rows.Select(r=>new[]{r[0],r[0] with {X=90}}).ToArray()));
        var trace=PaceTrace.Learn(rows)!;
        Assert.Equal(.25,trace.Deficit(0,24));
        Assert.Equal(0,trace.Deficit(0,null));
        Assert.Null(trace.Read([]));
    }

    [Fact]
    public void NeedsBothRepeatedPaceLossAndOrderedLagToAdjust()
    {
        var route=Route();
        var p=Policy() with { Pace=new(new("horizontal",0,0,80,10,40),Enumerable.Repeat<long?>(40,20).ToArray()) };
        var controller=new RecoveryPace();
        for(int i=6;i<14;i++) Assert.Equal(10,controller.Adjust(route,p,i,p.Frames[i-1],30));
        for(int i=14;i<20;i++) controller.Adjust(route,p,i,p.Frames[i-3],30);
        Assert.True(controller.Extra>0);
        controller=new();
        for(int i=6;i<20;i++) controller.Adjust(route,p,i,p.Frames[i-3],null);
        Assert.Equal(0,controller.Extra);
    }
}

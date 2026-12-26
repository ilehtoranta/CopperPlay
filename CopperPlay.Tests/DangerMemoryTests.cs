namespace CopperPlay.Tests;
public class DangerMemoryTests
{
    sealed record PracticePoint(string Anchor,int Field,int Height,int? Region):IDangerPoint;
    static string A(int id)=>id.ToString("X64");
    static PracticePoint[] Route(int id)=>Enumerable.Range(0,21)
        .Select(i=>new PracticePoint(A(i==0?1:id*100+i),i*10,Math.Min(6,i),null)).ToArray();

    [Fact]
    public void RepeatedPatternNeedsIndependentLossesAndUsesOnlyPastSamples()
    {
        var path=Route(1);
        var memory=new DangerMemory(A(0),path[0],10);
        memory.ObserveVerifiedLoss(A(0),path,20);
        memory.ObserveVerifiedLoss(A(0),path,20);
        Assert.Null(memory.EstimateLead(A(0),path[..12]));
        var first=memory.RewindBefore;
        memory.ObserveVerifiedLoss(A(0),Route(2),20);
        Assert.Equal(10,memory.EstimateLead(A(0),Route(3)[..12]));
        Assert.True(memory.RewindBefore<first);
        Assert.Null(memory.EstimateLead(A(0),path[..2]));
        Assert.Throws<ArgumentException>(()=>memory.EstimateLead(A(2),path));
        Assert.Throws<ArgumentException>(()=>memory.ObserveVerifiedLoss(A(0),path[1..],20));
    }

    [Fact]
    public void ExactRestartAndUnknownPatterns()
    {
        var path=Route(1);
        var memory=new DangerMemory(A(0),path[0],10);
        Assert.Null(memory.RestartIndex(A(0),path));
        memory.ObserveVerifiedLoss(A(0),path,20);
        memory.ObserveVerifiedLoss(A(0),Route(2),20);
        int i=memory.RestartIndex(A(0),path)!.Value;
        Assert.True(path[i].Field<=memory.RewindBefore && path[i+1].Field>memory.RewindBefore);
        var other=Route(3);
        other[^1]=other[^1] with {Height=200};
        Assert.Null(memory.EstimateLead(A(0),other));
        Assert.Throws<ArgumentException>(()=>memory.RestartIndex(A(0),other.Reverse().ToArray()));
        Assert.Throws<ArgumentException>(()=>memory.ObserveVerifiedLoss(A(0),other,0));
    }

    [Fact]
    public void ClockRequiresConsentNearbyProgressAndRepeatedLosses()
    {
        var path=Route(1);
        var memory=new DangerMemory(A(0),path[0],10);
        var live=Route(3)[..18];
        live[^1]=live[^1] with {Height=9};
        memory.ObserveVerifiedLoss(A(0),path,20);
        Assert.Null(memory.EstimateLead(A(0),live,true));
        memory.ObserveVerifiedLoss(A(0),Route(2),20);
        Assert.Null(memory.EstimateLead(A(0),live));
        Assert.Equal(10,memory.EstimateLead(A(0),live,true));
        live[^1]=live[^1] with {Field=200};
        Assert.Null(memory.EstimateLead(A(0),live,true));
        live[^1]=live[^1] with {Field=170,Height=200};
        Assert.Null(memory.EstimateLead(A(0),live,true));
    }
}

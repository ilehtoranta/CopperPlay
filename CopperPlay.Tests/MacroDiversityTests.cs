namespace CopperPlay.Tests;
public sealed class MacroDiversityTests
{
    private static readonly HashSet<string> Controls=["left","right","jump","fire"];
    private static readonly string[][] Legal=[[],["left"],["right"],["jump"],["fire"],["right","jump"]];
    private static InputSegment[] Hold(string[] h,int n=96)=>[new(h,n,0,0)];
    [Fact]
    public void SameTraceIsNotDiverseEvenIfSegmentedOrReordered()
    {
        Assert.Equal(0,MacroDiversity.Distance(Hold(["right","jump"]),[new(["jump","right"],48,0,0),new(["right","jump"],48,0,0)]));
        Assert.Equal(.5,MacroDiversity.Distance(Hold(["right"]),[new(["right"],48,0,0),new(["left"],48,0,0)]));
    }
    [Fact]
    public void MaximinMenuIncludesNeutralAndAvoidsRepeatedFailedSeed()
    {
        var failed=Hold(["right"]);
        var result=MacroDiversity.Create(Controls,Legal,[failed,Hold(["right","jump"])],[failed],96,5);
        Assert.Equal(5,result.Length);Assert.All(result,p=>Assert.Equal(96,p.Sum(s=>s.Fields)));
        Assert.Contains(result,p=>p.All(s=>s.Held.Length==0));
        Assert.DoesNotContain(result,p=>MacroDiversity.Distance(p,failed)==0);
        for(int i=0;i<result.Length;i++)for(int j=0;j<i;j++)Assert.True(MacroDiversity.Distance(result[i],result[j])>0);
    }
    [Fact]
    public void UnapprovedMaskCannotBeGeneratedOrAccepted()
    {
        Assert.Throws<InvalidDataException>(()=>MacroDiversity.Create(Controls,Legal,[Hold(["left","right"])],[],96,4));
    }
    [Fact]
    public void EarlyLossCannotBeHiddenByLaterProgressAndSetupCanPayOff()
    {
        string K(int n)=>GameMemoryScope.Fingerprint("test",BitConverter.GetBytes(n));
        var p=new PlanningBoundary(K(0),0,100,K(1));
        var loss=new HorizonEvidence(StrategicRisk.Loss,StrategicRisk.Safe,0,2,true,"Loss followed by progress").Assess(0,1,p,96,K(2));
        Assert.Equal(StrategicRisk.Loss,loss.Risk);Assert.False(loss.Milestone);
        var setup=new HorizonEvidence(StrategicRisk.Safe,StrategicRisk.Safe,-1,2,true,"Delayed advance").Assess(1,1,p,96,K(3));
        Assert.Equal(2,setup.Progress);Assert.True(setup.Milestone);
        var spike=new HorizonEvidence(StrategicRisk.Safe,StrategicRisk.Safe,2,-1,false,"Regressed").Assess(2,1,p,96,K(4));
        Assert.Equal(-1,spike.Progress);
    }
}

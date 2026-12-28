namespace CopperPlay.Tests;

public sealed class TimingSearchTests
{
    static readonly InputSegment A=new(["alpha"],12,0,0),B=new(["beta"],12,0,0);
    static readonly int[] Times=EncounterProbe.Deadlines(A.Fields);
    static readonly int[] Marks=ObjectAttribution.ObservationFields(A.Fields);
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,EncounterLandmarks.Window).Select(_=>new byte[EncounterLandmarks.Size]).ToArray(),
        .5,0,A,B,.125,.125,.125);
    static readonly TransitionPractice Practice=new(null,false,"exhausted",[]);
    static InputSegment[] Split(int k)=>[A with {Fields=k},B with {Fields=12-k}];
    static EncounterSample[] Samples(double value,bool dense=false)=>
        (dense ? Marks : Times).Select(_=>new EncounterSample([],[0d],value)).ToArray();

    [Theory]
    [InlineData("flat")]
    [InlineData("reversal")]
    [InlineData("missing")]
    [InlineData("different scene")]
    public void NeighbourMustBeatTheIncumbentThroughRecovery(string mode)
    {
        var practice=Practice with {PreferredPlan=Split(7)};
        var result=TimingSearch.Select(Place,Marks,Samples(.5),[],Split(6),practice,(_,_)=>throw new Exception(),
            (plan,times)=>
            {
                Assert.Equal(Times,times);
                if(plan[0].Fields==6) return Samples(.625);
                var path=Samples(mode=="flat" ? .625 : .75);
                if(mode=="reversal") path[^1]=path[^1] with {Pace=.25};
                if(mode=="missing") path[0]=path[0] with {Pace=null};
                if(mode=="different scene") path[^1]=path[^1] with {Scene=[1d]};
                return path;
            })!;
        Assert.Equal(2,result.Checks.Length);
        Assert.Equal(6,result.Winner!.Plan[0].Fields);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecheckAlternativeAndMatchedHoldsOnOneClock(bool holdWins)
    {
        InputSegment[] plan=[B with {Fields=3},A with {Fields=5},new([],4,0,0),B with {Fields=4},new([],Times[^1]-16,0,0)];
        var alt=Practice with {PreferredPlan=[B with {Fields=2},A with {Fields=6},..plan.Skip(2)]};
        int studies=0;
        var archive=new TimingRecording(plan,Samples(.9,true));
        var result=TimingSearch.Select(Place,Marks,Samples(.5),[archive,archive],null,Practice,
            (p,_)=>{studies++;Assert.Equal(5,p.Length);return alt;},
            (p,t)=>
            {
                Assert.Equal(Times,t);
                Assert.Equal(t[^1],p.Sum(part=>part.Fields));
                Assert.Empty(p[^1].Held);
                if(p.Length==2) return Samples(holdWins ? .875 : .625);
                Assert.Equal(4,p[2].Fields);
                return Samples(p[0].Fields==2 ? .75 : .65);
            })!;
        Assert.Equal(1,studies);
        Assert.Equal(4,result.Checks.Length);
        Assert.Equal(holdWins ? "duration" : "archive timing",result.Winner!.Source);
        Assert.Equal(16,result.Winner.Plan.Sum(p=>p.Fields));
        Assert.NotEmpty(result.Winner.Plan[^1].Held);
        var edit=result.Propose(7)!;
        Assert.Equal(7,edit.Step);
        Assert.Equal(Place.Source,edit.Source);
        Assert.Equal(16,edit.Plan.Sum(p=>p.Fields));
        Assert.NotSame(result.Winner.Plan,edit.Plan);
        Assert.Null((result with {Winner=null}).Propose(7));
    }

    [Fact]
    public void UnmatchedClockAndUnverifiedArchiveCannotSupplyAnAction()
    {
        var archive=new TimingRecording([..Split(4),new([],Times[^1]-12,0,0)],Samples(1,true));
        Assert.Null(TimingSearch.Select(Place,Times,Samples(.5),[archive],null,Practice,
            (_,_)=>throw new Exception(),(_,_)=>throw new Exception()));
        var result=TimingSearch.Select(Place,Marks,Samples(.5),[archive],null,Practice,
            (_,_)=>null,(_,_)=>Samples(.25));
        Assert.Null(result!.Winner);
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>TimingSearch.Select(Place,Marks,Samples(.5),
            [archive],null,Practice,(_,_)=>null,(_,_)=>{cancel.Cancel();return Samples(.9);},cancel.Token));
    }
}

namespace CopperPlay.Tests;

public sealed class PaceFeedbackTests
{
    static readonly InputSegment Proposal=new(["a","b"],30,0,0);
    static readonly InputSegment Pulse=new(["a"],12,0,0);
    static PaceTrace Gauge(long? value)=>new(new("horizontal",1,2,100,8,50),[value]);
    static PaceFeedback Begin()
    {
        var monitor=new PaceFeedback();
        Assert.Equal(Pulse,monitor.Select(Proposal,Pulse,Gauge(50)));
        return monitor;
    }

    [Fact]
    public void LeavesExistingRecoveryAloneAndReconsidersAtPlateau()
    {
        var monitor=new PaceFeedback();
        Assert.Null(monitor.Select(Proposal,Pulse,Gauge(51) with {Values=[49,50,51]}));
        Assert.Equal(Pulse,monitor.Select(Proposal,Pulse,Gauge(51) with {Values=[50,51,51]}));
    }

    [Fact]
    public void WaitsForRemainderAndRequiresNewEvidenceBeforeOneReducedFollowUp()
    {
        var m=Begin();
        m.Observe(Pulse,Gauge(54));
        Assert.Null(m.Select(Proposal,Pulse,Gauge(54)));
        m.Observe(Proposal with {Fields=18},Gauge(54));
        Assert.Null(m.Select(Proposal,null,Gauge(54)));
        Assert.Null(m.Select(Proposal,Pulse with {Held=["c"]},Gauge(54)));
        var next=m.Select(Proposal,Pulse with {Fields=10},Gauge(54));
        Assert.Equal(5,next!.Fields);
        m.Observe(next,Gauge(56));
        m.Observe(Proposal with {Fields=25},Gauge(56));
        Assert.Null(m.Select(Proposal,Pulse,Gauge(56)));
    }

    [Theory]
    [InlineData(52,55)]
    [InlineData(50,50)]
    [InlineData(100,100)]
    [InlineData(60,55)]
    public void LeavesRisingFlatWithoutGainSaturatedOrFallingGaugeAlone(int a,int b)
    {
        var m=Begin();
        m.Observe(Pulse,Gauge(a));
        m.Observe(Proposal with {Fields=18},Gauge(b));
        Assert.Null(m.Select(Proposal,Pulse,Gauge(b)));
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("missing")]
    [InlineData("unrelated")]
    [InlineData("changed")]
    public void UnreliableOutcomeBlocksRetriesUntilWindowExpires(string cause)
    {
        var m=Begin();
        var trace=Gauge(56);
        m.Observe(Pulse,trace);
        m.Observe(cause=="unrelated" ? Pulse with {Held=["c"]} : Pulse,cause switch
        {
            "missing"=>Gauge(null),
            "lost"=>Gauge(45),
            "changed"=>trace with {Gauge=trace.Gauge with {X=300}},
            _=>trace
        });
        m.Observe(Proposal,trace);
        m.Observe(Proposal,trace);
        Assert.Null(m.Select(Proposal,Pulse,trace));
        m.Observe(Proposal,trace);
        Assert.Equal(Pulse,m.Select(Proposal,Pulse,trace));
    }
}

using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class NearMissTests
{
    static InputSegment Hold(string key)=>new([key],30,0,0);
    static Indicator Bar(long value)=>new("horizontal",5,15,100,4,value);
    static PaceRun Run(string id,int duration)=>new(id,"scope",
        Enumerable.Range(0,12).Select(i=>new PaceAnchor(i*duration,[i*.1],
            Hold(i%2==0?"a":"b") with {Fields=duration})).ToArray());

    static NearMiss Learner()
    {
        var learner=new NearMiss([Run("a",30),Run("b",50)],"scope");
        foreach(int value in new[]{75,78,80,74,72,77,82,85,80,78,79,80}) learner.Observe([Bar(value)]);
        return learner;
    }

    [Fact]
    public void ComparesEqualTimeWindowsEvenWithoutSuccessfulEpisodes()
    {
        var learner=Learner();
        Assert.True(learner.Supported);
        var decision=learner.Search([Hold("a")],120,(plan,times)=>
        {
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            Assert.Equal(times[^1]==60 ? new[]{20,40,60} : new[]{60,90,120},times);
            int gain=plan[0].Held.Single()=="b"?9:0;
            return times.Select(t=>new PaceObservation([t*.001],[Bar(68+gain)])).ToArray();
        });
        Assert.True(decision!.Improved);
        Assert.Equal("b",decision.Plan[0].Held.Single());
        Assert.Equal(6,decision.Trials);
        Assert.InRange(learner.AvoidableFields!.Value,12,14);
        Assert.InRange(decision.Plan[0].Fields,1,30);
    }

    [Fact]
    public void SteadyPulseWinsWhenTheEarlyLeaderFades()
    {
        var learner=Learner();
        var decision=learner.Search([Hold("a")],120,(plan,times)=>
            times.Select(t=>new PaceObservation([0],[Bar(plan[0].Held[0]=="a" ? 60 :
                plan[0].Fields==10 ? (t<=60 ? 90 : 45) : 72)])).ToArray());
        Assert.True(decision!.Improved);
        Assert.Equal(20,decision.Plan[0].Fields);
        Assert.True(learner.AvoidableFields>0);
    }

    [Fact]
    public void ShortHoldCannotBorrowTimeFromTheNextAction()
    {
        var decision=Learner().Search([Hold("a") with {Fields=8}],120,(plan,times)=>
        {
            var alternative=plan[0].Held[0]=="b";
            if(alternative) Assert.InRange(plan[0].Fields,1,8);
            return times.Select(t=>new PaceObservation([0],[Bar(alternative ? 77 : 63)])).ToArray();
        });
        Assert.True(decision!.Improved);
    }

    [Fact]
    public void RejectsLateLossAfterThePulseEnds()
    {
        var decision=Learner().Search([Hold("a")],120,(plan,times)=>
            times.Select(t=>new PaceObservation([0],[Bar(plan[0].Held[0]=="b" ? t>60 ? 40 : 80 : 60)])).ToArray());
        Assert.False(decision!.Improved);
        Assert.Equal("a",decision.Plan[0].Held.Single());
    }

    [Fact]
    public void RejectsBriefGainsMissingReadingsAndDivergentScenes()
    {
        var learner=Learner();
        foreach(var mode in new[]{"brief","missing","diverged"})
        {
            var decision=learner.Search([Hold("a")],120,(plan,times)=>
            {
                bool edit=plan[0].Held[0]=="b";
                return times.Select(t=>new PaceObservation([edit && mode=="diverged"?.2:0],
                    edit && mode=="missing"?[]:[Bar(edit && (mode!="brief" || t<60)?85:65)])).ToArray();
            });
            Assert.False(decision!.Improved);
        }
    }

    [Fact]
    public void NoTrialsForIneligibleInputsOrAmbiguousEvidence()
    {
        var learner=Learner();
        PaceObservation[] Fail(InputSegment[] a,int[] times)=>throw new InvalidOperationException();
        Assert.Null(learner.Search([Hold("b") with {X=5}],40,Fail));
        Assert.Null(learner.Search([Hold("unseen")],40,Fail));
        Assert.Null(learner.Search([Hold("a")],10,Fail));
        Assert.False(new NearMiss([Run("a",30),Run("b",50)],"elsewhere").Supported);
        Assert.False(new NearMiss([Run("a",30),Run("b",30)],"scope").Supported);
        Assert.Throws<OperationCanceledException>(()=>learner.Search([Hold("a")],100,Fail,new(true)));
        learner.Observe([]);
        Assert.Null(learner.Search([Hold("a")],40,Fail));
    }

    [Fact]
    public void TransfersRelativeTimingAcrossDifferentHoldsOnlyWithIndependentAgreement()
    {
        var trace=Learner().Gauge!;
        var memory=new PaceMemory();
        var a=new PaceCorrection("scope","first",[.20,.01,-.01],trace.Gauge,77,
            Hold("a"),Hold("b") with {Fields=15},.1);
        var b=a with {Source="second",Reading=82,Context=[.22,.02,0],
            Proposed=Hold("a") with {Fields=40},Pulse=Hold("b") with {Fields=20}};
        InputSegment? Try(double[] state,int fields=24)=>memory.Recall("scope","new",state,trace,
            Hold("a") with {Fields=fields});
        double[] current=[.21,.015,-.005];
        Assert.True(memory.Learn(a));
        Assert.True(memory.Learn(a with {Proposed=Hold("a") with {Fields=28},Pulse=Hold("b") with {Fields=14}}));
        Assert.Null(Try(current));
        Assert.True(memory.Learn(b));
        Assert.Equal(12,Try(current)!.Fields);
        Assert.Equal("b",Try(current)!.Held.Single());
        Assert.Equal(20,Try(current,60)!.Fields);
        Assert.Null(Try(current,61));
        Assert.Null(Try([.21,-.08,.08]));
        Assert.Null(Try([.42,.015,-.005]));
        // Both within broad support, neither close enough to anchor a transfer.
        Assert.Null(Try([.248,.015,-.005]));
        Assert.Null(memory.Recall("scope","new",current,trace,Hold("a") with {X=1}));
        Assert.Null(memory.Recall("scope","new",current,trace,Hold("other")));
        Assert.Null(memory.Recall("other","new",current,trace,Hold("a")));
        Assert.Null(Try([double.NaN,0,0]));
        Assert.Null(memory.Recall("scope","new",current,trace with {Values=[30]},Hold("a")));
        Assert.True(memory.Learn(a with {Source="third",Pulse=Hold("c")}));
        Assert.Null(Try(current));
    }

    [Fact]
    public void ReusesStoredEvidenceOnlyWithMatchingGaugeContextAndControls()
    {
        var memory=new PaceMemory();
        var trace=Learner().Gauge!;
        var lesson=new PaceCorrection("scope","same",[.1,.2],trace.Gauge,80,Hold("a"),Hold("b"),.1);
        Assert.True(memory.Learn(lesson));
        Assert.False(memory.Learn(lesson));
        memory=JsonSerializer.Deserialize<PaceMemory>(JsonSerializer.Serialize(memory))!;
        InputSegment? Recall(string id,PaceTrace gauge)=>memory.Recall("scope",id,[.1,.2],gauge,Hold("a"));
        Assert.NotNull(Recall("same",trace));
        Assert.Null(Recall("new",trace));
        Assert.True(memory.Learn(lesson with {Source="second"}));
        Assert.NotNull(Recall("new",trace));
        Assert.Null(Recall("same",trace with {Values=[12]}));
        Assert.Null(memory.Recall("other","same",lesson.Context,trace,Hold("a")));
        Assert.Null(memory.Recall("scope","same",[.3,.5],trace,Hold("a")));
        Assert.Null(memory.Recall("scope","same",lesson.Context,trace,Hold("c")));
        Assert.True(memory.Learn(lesson with {Source="third",Pulse=Hold("c")}));
        Assert.Null(Recall("new",trace));
    }
}

namespace CopperPlay.Tests;

public sealed class ContactPenaltyTests
{
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.5,0,
        new(["a"],12,0,0),new(["b"],12,0,0),-.2,-.2,-.16);

    static int Touch(int arm)=>arm switch {0=>16,3=>20,_=>1000};

    static double Pace(int arm,int t)=>t>=Touch(arm)+2 ? .3 : .5;

    static AttributionTrial Trial()
    {
        ObjectTrack Track(int id,int x,int y=20)=>new(id,id,x,y,8,6,40,0,0,4);
        ObjectTrack[] origin=[Track(1,20),Track(2,38),Track(3,60),Track(4,80),Track(5,50,40)];
        var times=ObjectAttribution.ObservationFields(12);
        EncounterSample Sample(int arm,int t)
        {
            int camera=t*(arm is 0 or 2 ? 2 : 1);
            int shift=t>=Touch(arm) ? 12 : 0;
            var parts=origin.Select(o=>o with {X=o.X+camera+(o.Id==1 ? shift : 0)}).ToArray();
            return new(parts,[.1],Pace(arm,t));
        }
        return new(origin,times,Enumerable.Range(0,4).Select(arm=>times.Select(t=>Sample(arm,t)).ToArray()).ToArray());
    }

    [Theory]
    [InlineData("matched",PenaltyVerdict.SupportedPenalty)]
    [InlineData("pace only",PenaltyVerdict.ReplicatedPaceLoss)]
    [InlineData("earlier",PenaltyVerdict.Inconclusive)]
    [InlineData("at contact",PenaltyVerdict.Inconclusive)]
    [InlineData("same clock",PenaltyVerdict.Inconclusive)]
    [InlineData("one arm",PenaltyVerdict.Inconclusive)]
    [InlineData("brief",PenaltyVerdict.Inconclusive)]
    [InlineData("clear gain",PenaltyVerdict.Inconclusive)]
    [InlineData("common loss",PenaltyVerdict.Inconclusive)]
    [InlineData("opposite",PenaltyVerdict.Inconclusive)]
    public void RequiresIndependentLossMovingWithContact(string scenario,PenaltyVerdict verdict)
    {
        var trial=Trial();
        var original=ObjectAttribution.Assess(trial,Place);
        Assert.True(original.Cause!=null,original.Reason);
        Assert.NotEqual(PenaltyVerdict.SupportedPenalty,Assert.Single(original.Penalties).Verdict);
        int next=0;
        var result=ObjectAttribution.StudyPenalties(trial,Place,(plan,times)=>
        {
            int arm=next++;
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            Assert.Equal(Enumerable.Range(1,times[^1]),times);
            var pace=times.Select(t=>(double?)Pace(arm,t)).ToArray();
            if(scenario=="pace only") return new(pace);
            int touch=Touch(arm);
            double Outcome(int t)=>scenario switch
            {
                "earlier"=>t>=touch-1 ? .4 : .8,
                "at contact"=>t>=touch ? .4 : .8,
                "same clock"=>touch<1000 && t>=22 ? .4 : .8,
                "one arm"=>arm==0 && t>=touch+2 ? .4 : .8,
                "brief"=>t==touch+3 ? .4 : .8,
                "clear gain"=>touch==1000 && t>=19 ? .9 : .8,
                "common loss"=>t>=22 ? .4 : .8,
                "opposite"=>t>=touch+3 ? .9 : .8,
                _=>t>=touch+3 ? .4 : .8
            };
            return new(pace,"objective",times.Select(t=>(double?)Outcome(t)).ToArray());
        });
        Assert.Equal(4,next);
        var study=Assert.Single(result);
        Assert.Equal(verdict,study.Verdict);
        Assert.Equal(18,study.First.NewLossField);
        Assert.Equal(22,study.Second.NewLossField);
    }

    [Theory]
    [InlineData("mismatch")]
    [InlineData("prefix")]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("renamed")]
    [InlineData("copy")]
    [InlineData("rescale")]
    public void RejectsUnreliableReplay(string fault)
    {
        int arm=0;
        Assert.Throws<InvalidDataException>(()=>ObjectAttribution.StudyPenalties(Trial(),Place,(plan,times)=>
        {
            int i=arm++;
            var pace=times.Select(t=>(double?)Pace(i,t)).ToArray();
            var progress=times.Select(t=>(double?).8).ToArray();
            if(fault=="mismatch") pace[1]=.9;
            if(fault=="prefix" && i==2) progress[0]=.1;
            if(fault=="missing") progress[^1]=null;
            if(fault=="invalid") progress[^1]=double.NaN;
            if(fault=="rescale") progress=pace.Select(v=>.2+.5*v).ToArray();
            return new(pace,fault=="renamed" && i>0 ? "other" : "objective",fault=="copy" ? pace : progress);
        }));
    }

    [Fact]
    public void LaterContactOnTheControlPathPreventsConfirmation()
    {
        var trial=Trial();
        int k=Array.IndexOf(trial.Times,26);
        var objects=trial.Paths[1][k].Objects;
        objects[0]=objects[0] with {X=objects[1].X};
        int next=0;
        var studies=ObjectAttribution.StudyPenalties(trial,Place,(_,times)=>
        {
            int arm=next++;
            return new(times.Select(t=>(double?)Pace(arm,t)).ToArray(),"objective",
                times.Select(t=>(double?)(t>=Touch(arm)+3 ? .4 : .8)).ToArray());
        });
        Assert.Equal(PenaltyVerdict.UnreplicatedLoss,Assert.Single(studies).Verdict);
    }

    [Fact]
    public void NoEvidenceSchedulesNothingAndCancellationStopsAfterOneArm()
    {
        var trial=Trial();
        Assert.Empty(ObjectAttribution.StudyPenalties(trial with {Paths=[]},Place,(_,_)=>throw new Exception()));
        using var cancel=new CancellationTokenSource();
        int calls=0;
        Assert.Throws<OperationCanceledException>(()=>ObjectAttribution.StudyPenalties(trial,Place,(_,_)=>{
            calls++;
            cancel.Cancel();
            return new([]);
        },cancel.Token));
        Assert.Equal(1,calls);
    }
}

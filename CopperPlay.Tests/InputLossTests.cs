namespace CopperPlay.Tests;

public sealed class InputLossTests
{
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.7,0,
        new(["p","q","r"],4,0,0),new(["r","p"],4,0,0),-.2,-.2,-.16);

    static AttributionTrial Trial(bool reverse=false)
    {
        int[] times=ObjectAttribution.ObservationFields(4);
        EncounterSample[] Path(bool lost)=>times.Select(t=>new EncounterSample([],[.2],
            lost && t>=20 ? .5 : .7)).ToArray();
        return new([],times,[Path(!reverse),Path(reverse),Path(false),Path(false)]);
    }

    // Two independent measurements. Only the changing control followed
    // by a late or absent pulse reduces both. No screen coordinates.
    static InputLossProbe Sample(InputSegment[] plan,int[] times,string fault="")
    {
        Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
        Assert.Equal(Enumerable.Range(1,times[^1]),times);
        bool exposed=plan[0].Held.Contains("q");
        int start=plan.Skip(1).TakeWhile(s=>s.Held.Length==0).Sum(s=>s.Fields)+5;
        bool rescue=plan.Skip(1).Any(s=>s.Held.Contains("p")) && start<=9;
        if(fault=="both" && plan.Skip(1).Any(s=>s.Held.Contains("r"))) rescue=true;
        if(fault=="reversal" && start==13) rescue=true;
        bool loss=exposed && !rescue;
        if(fault=="shared" && start==12) loss=true;
        if(fault=="mismatch" && plan.Length==2) loss=false;
        var probe=new InputLossProbe(fault=="missing" ? null : "progress");
        var tone=new short[512];
        foreach(int t in times)
        {
            double pace=loss && t>=20 ? .5 : .7;
            if(fault=="prefix" && plan.Length>2 && t==1) pace=.6;
            bool cue=loss || fault=="false alarm";
            int change=fault=="late" ? 19 : 15;
            for(int i=0;i<tone.Length;i++)
                tone[i]=(short)(1000*Math.Sin(i/2*(cue && t>=change ? .6 : .1)));
            double? score=loss && t>=22 ? .2 : .8;
            if(fault=="opposes") score=1-score;
            if(fault=="copy") score=.1+.8*pace;
            if(fault=="missing") score=null;
            if(fault=="invalid") score=double.NaN;
            probe.Add(pace,fault=="silent" ? [] : tone,score);
        }
        return probe;
    }

    [Theory]
    [InlineData("",true,true)]
    [InlineData("reverse",true,true)]
    [InlineData("silent",false,true)]
    [InlineData("late",false,true)]
    [InlineData("false alarm",false,true)]
    [InlineData("opposes",true,false)]
    [InlineData("missing",true,false)]
    [InlineData("copy",true,false)]
    public void IsolatesOneControlAndTestsAllEqualDurationDelays(string fault,bool audio,bool objective)
    {
        bool reverse=fault=="reverse";
        var trial=Trial(reverse);
        var place=reverse ? Place with {First=Place.Second,Second=Place.First,
            MeanGain=-Place.MeanGain} : Place;
        var loss=Assert.IsType<InputLoss>(ObjectAttribution.Assess(trial,place).InputLoss);
        Assert.Equal(reverse ? 1 : 0,loss.LowerPath);
        Assert.Equal("q",loss.ChangedControl);
        Assert.True(loss.HeldOnLower);
        int calls=0;
        var study=Assert.IsType<InputLossStudy>(ObjectAttribution.StudyInputLoss(trial,place,(plan,times)=>
        {
            calls++;
            return Sample(plan,times,fault);
        }));
        Assert.Equal(calls,study.Rollouts);
        Assert.Equal(30,calls);
        Assert.Equal("p",study.RescueControl);
        Assert.Equal(9,study.LastSuccessfulStart);
        Assert.Equal(10,study.FirstFailedStart);
        Assert.Equal(16,study.LastTestedStart);
        Assert.Equal(audio ? 15 : null,study.AudioOnset);
        Assert.Equal(audio ? 16 : null,study.AudioRecognized);
        Assert.Equal(objective ? "progress" : null,study.SupportedObjective);
    }

    [Theory]
    [InlineData("both")]
    [InlineData("shared")]
    [InlineData("reversal")]
    public void ConfoundedOrNonmonotonicTimingCannotEstablishACutoff(string fault)
    {
        Assert.Null(ObjectAttribution.StudyInputLoss(Trial(),Place,(p,t)=>Sample(p,t,fault)));
    }

    [Theory]
    [InlineData("mismatch")]
    [InlineData("prefix")]
    [InlineData("invalid")]
    public void InconsistentMeasurementsAreRejected(string fault)
    {
        Assert.Throws<InvalidDataException>(()=>ObjectAttribution.StudyInputLoss(Trial(),Place,(p,t)=>Sample(p,t,fault)));
    }

    [Fact]
    public void NoStudyForAnAlternativeGainOrMultipleChangedControls()
    {
        var other=Place with {Second=Place.Second with {Held=["s"]}};
        Assert.Null(ObjectAttribution.StudyInputLoss(Trial(),other,(_,_)=>throw new Exception()));
        var trial=Trial();
        for(int i=0;i<trial.Times.Length;i++)
        {
            trial.Paths[0][i]=new([],[.2],.7);
            trial.Paths[1][i]=new([],[.2],trial.Times[i]>=20 ? .9 : .7);
        }
        Assert.Null(ObjectAttribution.StudyInputLoss(trial,Place,(_,_)=>throw new Exception()));
    }

    [Fact]
    public void SeparatesRecordedContinuationFromHypotheticalRelease()
    {
        var saved=new InputSegment(["p","r"],40,0,0);
        InputLossStudy Study(InputSegment[] tail)=>ObjectAttribution.StudyInputLoss(
            Trial(),Place,(p,t)=>Sample(p,t),tail)!;
        var held=Study([saved]);
        Assert.False(held.Continuation!.Reproduced);
        Assert.Equal(0,held.Continuation.LargestDeficit);
        Assert.Equal(32,held.Rollouts);
        var released=Study([new([],8,0,0),new([],32,0,0)]);
        Assert.True(released.Continuation!.Reproduced);
        Assert.Equal(30,released.Rollouts);
        Assert.Equal(40,saved.Fields);
        Assert.Throws<ArgumentException>(()=>Study([saved with {Fields=2}]));
        Assert.Throws<ArgumentException>(()=>Study([saved with {X=1}]));
    }

    [Fact]
    public void CancellationStopsAfterOneRollout()
    {
        using var cancel=new CancellationTokenSource();
        int calls=0;
        Assert.Throws<OperationCanceledException>(()=>ObjectAttribution.StudyInputLoss(Trial(),Place,(p,t)=>
        {
            calls++;
            cancel.Cancel();
            return Sample(p,t);
        },cancel:cancel.Token));
        Assert.Equal(1,calls);
    }
}

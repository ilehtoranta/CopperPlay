using System.Text.Json;

namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    // New geometry, different horizon and reversed response to the
    // two control sets. Cases with the same pixels differ by input order.
    static PlaceEffect Target()
    {
        var loss=new ResponseDelta(-.125,-.125);
        var zero=new ResponseDelta(0,0);
        return new("scene","new",Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),
            .75,0,A,B,-.125,-.125,-.125)
            {Timing=new(7,24,14,16,20,18,loss,loss,loss,zero,zero,loss)};
    }

    static PhysicalResponseProbe Another(int count,bool? lower,bool move=false,bool different=false)
    {
        var probe=new PhysicalResponseProbe([],64);
        int[] pixels=new int[64*48];
        for(int i=1;i<=count;i++)
        {
            Array.Fill(pixels,0x443399);
            if(move && i>1 && i<=12)
                for(int y=10;y<25;y++) Array.Fill(pixels,0x99ccaa,64*y+5+i*2,16);
            if(different && i==1) pixels[0]=0;
            probe.Add(lower==null ? null : i>=13 && lower==true ? .625 : .75,pixels,[]);
        }
        return probe;
    }

    static PhysicalResponseProbe Reference(InputSegment[] plan,int[] marks)=>
        Another(marks.Length,plan[0].Held.Contains("a"));

    static EncounterMemory Saved(bool movement=false)
    {
        var memory=new EncounterMemory();
        memory.LearnPlace(Train(movement:movement));
        return JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
    }

    [Fact]
    public void ReusesDynamicsAcrossDifferentPicturesDurationsAndOppositeControlEffects()
    {
        var memory=Saved();
        int calls=0;
        var target=Target();
        var session=Assert.IsType<StateTransfer>(memory.BeginStateTransfer(target,(plan,marks)=>
        {
            calls++;
            return Reference(plan,marks);
        }));
        Assert.Equal(4,calls);
        Assert.Equal(12,session.Through);
        var blind=Another(12,null);
        InputSegment[] early=[new(["x","b"],3,0,0),A];
        InputSegment[] late=[A with {Fields=9},B];
        Assert.Null(blind.PredictLower(memory.Places.Single(),early));
        Assert.False(session.PredictLower(blind,early));
        Assert.True(session.PredictLower(blind,late));
        Assert.False(session.PredictLower(Another(23,true),early));
        Assert.Null(session.PredictLower(Another(11,null),early));
        Assert.Null(session.PredictLower(Another(12,null,different:true),early));
        Assert.Null(session.PredictLower(blind,[B with {X=3}]));
        Assert.Null(session.PredictLower(blind,[new(["other"],12,0,0)]));
        Assert.Empty(session.Trials);
        var trial=session.Observe(Another(23,false),early);
        Assert.Equal(new StateTrial("measured",false,true,false),trial);
        Assert.Equal("repeated",session.Observe(Another(23,false),[B with {Fields=3},A]).Status);
        Assert.Equal(1,session.RemainingRules);
        Assert.Equal("unknown",session.Observe(Another(23,null),late).Status);
        Assert.Equal("conflict",session.Observe(Another(23,true),early).Status);
        Assert.Null(session.PredictLower(blind,late));
        Assert.Null(session.LocalAverage(blind,late));
    }

    [Fact]
    public void RetiresBadTransferLocallyAndKeepsTheOriginalLesson()
    {
        var memory=Saved();
        var before=JsonSerializer.Serialize(memory);
        var session=memory.BeginStateTransfer(Target(),Reference)!;
        InputSegment[] early=[B with {Fields=3},A];
        var trial=session.Observe(Another(23,true),early);
        Assert.Equal(new StateTrial("measured",false,true,true),trial);
        Assert.Equal(0,session.RemainingRules);
        Assert.True(session.PredictLower(Another(12,null),early));
        Assert.False(memory.BeginStateTransfer(Target(),Reference)!.PredictLower(Another(12,null),early));
        Assert.Equal(before,JsonSerializer.Serialize(memory));
    }

    [Fact]
    public void RefusesSameSourceOtherSectionsUnknownControlsAndIncompatibleMotion()
    {
        var memory=Saved();
        var place=Target();
        PhysicalResponseProbe Never(InputSegment[] _,int[] __)=>throw new InvalidOperationException();
        Assert.Null(memory.BeginStateTransfer(place with {Source="fork"},Never));
        Assert.Null(memory.BeginStateTransfer(place with {Section="other"},Never));
        Assert.Null(memory.BeginStateTransfer(place with {First=new(["other"],18,0,0)},Never));
        Assert.Null(memory.BeginStateTransfer(memory.Places.Single() with {Source="alias"},
            (plan,marks)=>Roll(marks.Length,plan[0].Held.Contains("b"))));
        Assert.Null(Saved(true).BeginStateTransfer(place,Reference));
    }

    [Fact]
    public void LearnsTargetMotionTemplatesWithoutBorrowingSourcePixels()
    {
        var session=Saved(true).BeginStateTransfer(Target(),(plan,marks)=>
        {
            bool lower=plan[0].Held.Contains("a");
            return Another(marks.Length,lower,lower);
        })!;
        Assert.True(session.PredictLower(Another(12,null,true),[B]));
        Assert.False(session.PredictLower(Another(12,null,false),[B]));
    }

    [Fact]
    public void PredictsUnseenSwitchesBeforeAnyFollowUpLabels()
    {
        var session=Saved().BeginStateTransfer(Target(),Reference)!;
        var probe=Another(12,null);
        int cases=0;
        foreach(bool startsHigh in new[]{true,false})
        for(int switchAfter=1;switchAfter<12;switchAfter++)
        {
            if(switchAfter==7) continue; // already used during calibration
            var (initial,next)=startsHigh ? (B,A) : (A,B);
            InputSegment[] plan=[initial with {Fields=switchAfter},next];
            // Same normalized physical boundary as the source simulator.
            // Integrate the new horizon with the other actuator driving.
            int position=0,velocity=0;
            for(int field=1;field<=12;field++)
            {
                if((field<=switchAfter)==startsHigh) velocity++;
                position+=velocity;
            }
            var estimate=Assert.Single(session.BorrowedEstimates(probe,plan));
            Assert.Equal(velocity/12d,estimate.Momentum,10);
            Assert.Equal(position/78d,estimate.Travel,10);
            Assert.Equal(position*3<78,estimate.Lower);
            Assert.Equal(estimate.Lower,session.PredictLower(probe,plan));
            cases++;
        }
        Assert.Equal(20,cases);
        Assert.Empty(session.Trials);
    }

    [Fact]
    public void DisagreeingDonorsFallBackToLocalEvidenceAndOnlyTheContradictedRuleRetires()
    {
        var memory=Saved();
        var p=memory.Places.Single();
        var response=p.Timing!.Response!;
        var alternative=response.State! with {FirstFrame=new string('B',64),Threshold=.65};
        memory.LearnPlace(p with {Source="another",Timing=p.Timing with
            {Response=response with {State=alternative}}});
        var session=memory.BeginStateTransfer(Target(),Reference)!;
        InputSegment[] plan=[B with {Fields=3},A];
        var probe=Another(12,null);
        Assert.Equal(2,session.BorrowedEstimates(probe,plan).Select(x=>x.Lower).Distinct().Count());
        Assert.True(session.PredictLower(probe,plan));
        var trial=session.Observe(Another(23,false),plan);
        Assert.Null(trial.BorrowedLower);
        Assert.True(trial.LocalLower);
        Assert.False(Assert.Single(session.BorrowedEstimates(probe,plan)).Lower);
    }

    // The target shares the source's ordering but the sampled image
    // change now lies between those seen on the reference paths.
    static PhysicalResponseProbe Ramp(int change,bool? lower,int fields=23)
    {
        var probe=new PhysicalResponseProbe([],64);
        int[] pixels=new int[64*48];
        for(int i=1;i<=fields;i++)
        {
            Array.Fill(pixels,i==1 ? 0 : change*0x010101);
            probe.Add(lower==null ? null : i>=13 && lower==true ? .625 : .75,pixels,[]);
        }
        return probe;
    }

    static PhysicalResponseProbe RampReference(InputSegment[] plan,int[] marks)
    {
        bool lower=plan[0].Held.Contains("a");
        return Ramp(lower ? 0 : 100,lower,marks.Length);
    }

    [Fact]
    public void TargetAverageCountsEachDistinctFilterOnceAndUsesOnlyThePrefix()
    {
        var session=Saved(true).BeginStateTransfer(Target(),RampReference)!;
        InputSegment[] plan=[B with {Fields=2},A];
        var blind=Ramp(50,null,session.Through);
        var average=session.LocalAverage(blind,plan)!.Value;
        // Three retention rates for each of four input-dependent
        // weights, plus one visual model independent of retention.
        Assert.Equal(13,average.Models);
        var projection=Assert.Single(session.Project(blind,plan));
        Assert.Equal(average.Models-1,projection.Alternatives);
        Assert.Equal(average.HigherFraction,projection.HigherFraction);
        Assert.Equal(average,session.LocalAverage(Ramp(50,false),plan));
        Assert.Equal(average,session.LocalAverage(Ramp(50,true),plan));
        Assert.Null(session.LocalAverage(Ramp(50,null,session.Through-1),plan));
        Assert.Empty(session.Trials);

        var still=Saved().BeginStateTransfer(Target(),Reference)!;
        Assert.Equal(3,still.LocalAverage(Another(12,null),plan)!.Value.Models);
        Assert.Null(still.LocalAverage(Another(12,null,different:true),plan));
        Assert.Null(new StateAverage(2,.5).Lower);
    }

    [Fact]
    public void AfterVisualContradictionUsesTheAverageBeforeScoringTheNextOutcome()
    {
        var session=Saved(true).BeginStateTransfer(Target(),RampReference)!;
        session.Observe(Ramp(55,true),[B with {Fields=1},A]);
        session.Observe(Ramp(55,false),[B with {Fields=11},A]);
        Assert.Equal(0,session.RemainingRules);

        InputSegment[] next=[B with {Fields=5},A];
        var blind=Ramp(30,null,session.Through);
        Assert.True(session.LocalAverage(blind,next)!.Value.Lower);
        var forecast=session.PredictLower(blind,next);
        Assert.True(forecast);
        var trial=session.Observe(Ramp(30,true),next);
        Assert.Null(trial.BorrowedLower);
        Assert.False(trial.LocalLower);
        Assert.Equal(forecast,trial.AveragedFallback);
        Assert.Equal(forecast,trial.PredictedLower);
        Assert.Equal(trial.ActualLower,trial.PredictedLower);
    }

    [Fact]
    public void AmbiguousVisualTransferUsesControlHistoryBeforeFeedback()
    {
        var session=Saved(true).BeginStateTransfer(Target(),RampReference)!;
        InputSegment[] shortHold=[B with {Fields=1},A];
        InputSegment[] longHold=[B with {Fields=11},A];
        var blind=Ramp(55,null,session.Through);
        var projection=Assert.Single(session.Project(blind,shortHold));
        Assert.False(projection.Direct.Lower);
        Assert.True(projection.Alternatives>0);
        Assert.True(projection.HigherFraction is >0 and <.5);
        Assert.True(session.PredictLower(blind,shortHold));
        Assert.False(session.PredictLower(blind,longHold));
        Assert.Equal(projection,Assert.Single(session.Project(Ramp(55,false),shortHold)));
        Assert.Empty(session.Trials);
        Assert.Equal(0,Assert.Single(session.Project(Ramp(100,null),shortHold)).Alternatives);
        Assert.Equal(new StateTrial("measured",true,false,true),session.Observe(Ramp(55,true),shortHold));
    }

    [Fact]
    public void SeparatesCutoffShiftFromContradictoryVisualOrdering()
    {
        var memory=Saved(true);
        var before=JsonSerializer.Serialize(memory);
        var session=memory.BeginStateTransfer(Target(),RampReference)!;
        InputSegment[] shortHold=[B with {Fields=1},A];
        InputSegment[] longHold=[B with {Fields=11},A];
        var first=Assert.Single(session.BorrowedEstimates(Ramp(55,null),shortHold));
        Assert.Equal("unknown",session.Observe(Ramp(55,null),shortHold).Status);
        Assert.Equal(first,Assert.Single(session.BorrowedEstimates(Ramp(55,null),shortHold)));
        session.Observe(Ramp(55,true),shortHold);
        Assert.Equal(1,session.RemainingRules);
        var next=Assert.Single(session.Project(Ramp(55,null),shortHold));
        Assert.True(next.Direct.Threshold>first.Threshold);
        Assert.True(next.Direct.Lower);
        Assert.Equal(0,next.Alternatives);
        Assert.Equal("repeated",session.Observe(Ramp(55,true),shortHold).Status);
        session.Observe(Ramp(55,false),longHold);
        Assert.Equal(0,session.RemainingRules);
        Assert.Empty(session.Project(Ramp(55,null),longHold));
        Assert.Equal(before,JsonSerializer.Serialize(memory));
    }

    [Fact]
    public void IntegratedStudyKeepsLocalFitAndDoesNotAddSimulations()
    {
        var source=Train();
        var memory=new EncounterMemory();
        var state=source.Timing!.Response!.State!;
        memory.LearnPlace(source with {Source="elsewhere",Timing=source.Timing with
            {Response=source.Timing.Response with {State=state with {FirstFrame=new string('A',64)}}}});
        int calls=0;
        var result=memory.StudyResponse(source with {Timing=source.Timing with {Response=null}},(plan,marks)=>
        {
            calls++;
            return Roll(marks.Length,plan[0].Held.Contains("b"));
        });
        Assert.Equal(10,calls);
        Assert.Equal(source.Timing.Response,result.Response);
        Assert.Equal(6,result.Transfer!.Trials.Count);
        Assert.Equal(2,result.Transfer.Trials.Count(t=>t.Status=="repeated"));
    }
}

namespace CopperPlay.Tests;

public sealed partial class ResponseStateTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RewrittenOrMissingSampleCannotTeachTheRequestedTransition(int fault)
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=6},A,Idle(3)];
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(target,Marks,blind,1,(plan,times)=>
        {
            if(fault==0) plan[0].Held[0]="different";
            if(fault==1) plan[0]=plan[0] with {Fields=1};
            if(fault==2) times[^1]++;
            return fault==3 ? null! : Trace(0,true);
        })!;
        var trial=Assert.Single(result.Trials);
        Assert.Equal("unknown",trial.Outcome.Status);
        Assert.Equal(result.Before,result.After);
        Assert.Equal("measured",study.Observe(trial.Plan,Marks,Trace(0,true)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReversedTimingTrendPreservesTheSecondHold(bool observed)
    {
        var study=Paired();
        InputSegment[] Switch(int k)=>[B with {Fields=k},A with {Fields=24-k},Idle(3)];
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(Switch(18),Marks,blind,2,
            (plan,times)=>Trace(0,plan[0].Fields==19),[Switch(12),Switch(19)],2,
            (plan,times)=>Trace(0,plan[0].Held.Length==0 && observed))!;
        Assert.True(result.AfterArchive);
        Assert.Equal(2,result.FreshCount);
        var probe=result.Trials[^1].Plan;
        Assert.Equal(new[]{1,17,6,3},probe.Select(p=>p.Fields));
        Assert.Empty(probe[0].Held);
        Assert.Equal(B.Held,probe[1].Held);
        Assert.Equal(A.Held,probe[2].Held);
        Assert.Equal(observed,result.After);
        Assert.Equal(result.After,study.PredictLower(Switch(18),Marks,blind));
    }

    [Theory]
    [InlineData(true,true)]
    [InlineData(false,true)]
    [InlineData(null,true)]
    [InlineData(true,false)]
    [InlineData(false,false)]
    public void AmbiguousReleaseScreensTheProbeBeforeMeasuringIt(bool? pulseResult,bool reverse)
    {
        var study=Paired();
        var first=reverse ? A : B;
        var second=reverse ? B : A;
        InputSegment[] Hold(int k)=>[first with {Fields=k},Idle(27-k)];
        var blind=Trace(0,null);
        var target=Hold(8);
        var result=study.PracticeTransitions(target,Marks,blind,0,
            (plan,times)=>throw new InvalidOperationException(),[],3,(plan,times)=>
            {
                if(plan[0].Fields!=8) return Trace(0,(plan[0].Fields<8)^reverse);
                Assert.Equal(4,plan.Length);
                Assert.Empty(plan[1].Held);
                Assert.Equal(1,plan[2].Fields);
                Assert.Equal(second.Held,plan[2].Held);
                Assert.Equal(27,plan.Sum(p=>p.Fields));
                // Hypothetical outcomes must never enter the real study.
                Assert.Equal(!reverse,study.PredictLower(target,Marks,blind));
                return Trace(0,pulseResult);
            })!;
        Assert.Equal(3,result.FreshCount);
        Assert.Equal(8,result.Trials[2].Plan[0].Fields);
        Assert.Equal(pulseResult==null ? "unknown" : "measured",result.Trials[2].Outcome.Status);
        Assert.Equal(pulseResult ?? !reverse,result.After);
        Assert.Equal(result.After,study.PredictLower(target,Marks,blind));
        Assert.Equal("measured",study.Observe(target,Marks,Trace(0,reverse)).Status);
    }

    [Fact]
    public void WhenTheLeadInConfirmsTheShorterHoldProbeBeyondTheLoneLongerOne()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=17},Idle(10)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),0,
            (plan,times)=>throw new InvalidOperationException(),[],3,
            (plan,times)=>Trace(0,plan[0].Fields<18))!;
        Assert.Equal(A.Held,result.Trials[1].Plan[0].Held);
        Assert.Equal(19,result.Trials[2].Plan[0].Fields);
        Assert.True(result.After);
    }

    [Fact]
    public void ALeadInNeedsRoomForTheFollowUpAndARealMeasurement()
    {
        InputSegment[] target=[B with {Fields=17},Idle(10)];
        foreach(int budget in new[]{2,3})
        {
            var study=Paired();
            var result=study.PracticeTransitions(target,Marks,Trace(0,null),0,
                (plan,times)=>throw new InvalidOperationException(),[],budget,
                (plan,times)=>Trace(0,plan[0].Fields==16))!;
            Assert.Equal(budget,result.FreshCount);
            if(budget==2)
            {
                Assert.All(result.Trials,t=>Assert.Equal(B.Held,t.Plan[0].Held));
                continue;
            }
            Assert.Equal(A.Held,result.Trials[1].Plan[0].Held);
            Assert.Equal(17,result.Trials[1].Plan[1].Fields);
            Assert.Equal(17,result.Trials[2].Plan[0].Fields);
            Assert.False(result.After);
        }
    }

    [Theory]
    [InlineData(false,5)]
    [InlineData(false,6)]
    [InlineData(true,5)]
    [InlineData(true,6)]
    public void SplitSwitchTestsTheSecondHoldWithoutObservingTheTarget(bool reverse,int cutoff)
    {
        var study=Paired();
        var first=reverse ? A : B;
        var second=reverse ? B : A;
        InputSegment[] target=[first with {Fields=6},second with {Fields=18},Idle(3)];
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(target,Marks,blind,1,
            (plan,times)=>throw new InvalidOperationException(),[],3,(plan,times)=>
            {
                Assert.Equal(first.Held,plan[0].Held);
                Assert.Equal(second.Held,plan[1].Held);
                Assert.Empty(plan[2].Held);
                Assert.Equal(27,plan.Sum(p=>p.Fields));
                Assert.Equal(plan[0].Fields==6 ? 4 : 3,plan[2].Fields);
                return Trace(0,(plan[0].Fields<=cutoff)^reverse);
            })!;
        Assert.Equal(3,result.FreshCount);
        Assert.Equal(new[]{5,7},result.Trials.Take(2).Select(t=>t.Plan[0].Fields).Order());
        Assert.Equal(new[]{6,17,4},result.Trials[2].Plan.Select(p=>p.Fields));
        bool expected=(6<=cutoff)^reverse;
        Assert.Equal(expected,result.After);
        Assert.Equal(expected,study.PredictLower(target,Marks,blind));
        var actual=study.Observe(target,Marks,Trace(0,expected));
        Assert.Equal("measured",actual.Status);
        Assert.Equal(expected,actual.PredictedLower);
    }

    [Theory]
    [InlineData(2,false,0)]
    [InlineData(4,false,1)]
    [InlineData(4,true,0)]
    public void SplitSwitchRespectsBudgetAndNeverRepeatsAnUnknownOrArchivedProbe(
        int budget,bool recorded,int expectedProbes)
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=6},A,Idle(3)];
        InputSegment[] probe=[B with {Fields=6},A with {Fields=17},Idle(4)];
        int probes=0;
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(target,Marks,blind,0,
            (plan,times)=>throw new InvalidOperationException(),recorded ? [probe] : [],budget,
            (plan,times)=>
            {
                int held=plan[0].Fields;
                if(held==5 || held==7) return Trace(0,held==5);
                if(held==6)
                {
                    Assert.Equal(17,plan[1].Fields);
                    probes++;
                }
                return blind;
            })!;
        Assert.Equal(expectedProbes,probes);
        Assert.Equal(budget,result.FreshCount);
        Assert.Equal(result.After,study.PredictLower(target,Marks,blind));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FreshPracticeShiftsTheWholeShortestPulseInEitherDirection(bool reverse)
    {
        var study=Paired();
        var first=reverse ? B : A;
        var pulse=reverse ? A : B;
        InputSegment[] target=[first with {Fields=2},pulse with {Fields=1},Idle(24)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,
            (plan,times)=>throw new InvalidOperationException(),[],2,(plan,times)=>Trace(0,reverse))!;
        Assert.Equal(2,result.FreshCount);
        Assert.Equal(new[]{1,3},result.Trials.Select(t=>t.Plan[0].Fields));
        foreach(var trial in result.Trials)
        {
            Assert.Equal(1,trial.Plan[1].Fields);
            Assert.Equal(pulse.Held,trial.Plan[1].Held);
            Assert.Empty(trial.Plan[2].Held);
            Assert.Equal(27,trial.Plan.Sum(p=>p.Fields));
        }
    }

    [Fact]
    public void SingleReferenceDurationCannotVerifyAnUnfamiliarRelease()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=16},Idle(11)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,
            (plan,times)=>throw new InvalidOperationException(),[],3,
            (plan,times)=>Trace(0,plan[0].Fields<18))!;
        Assert.False(result.AfterArchive);
        Assert.Equal("untested duration",result.FreshReason);
        Assert.Equal(3,result.FreshCount);
        Assert.True(result.After);
    }

    [Fact]
    public void EmptyLibraryCanRequestFreshTrialsWithoutLeakingTheTarget()
    {
        InputSegment[] target=[A with {Fields=12},B with {Fields=12},Idle(3)];
        var blind=Trace(0,null);
        var request=Paired().PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>throw new InvalidOperationException(),[])!;
        Assert.Equal("no measurement",request.FreshReason);
        Assert.Empty(request.Trials);
        Assert.Equal(request.Before,request.AfterArchive);
        var study=Paired();
        var result=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>throw new InvalidOperationException(),[],2,(plan,times)=>
        {
            Assert.NotEqual(12,plan[0].Fields);
            Assert.Equal(27,times[^1]);
            Assert.Equal(27,plan.Sum(p=>p.Fields));
            times[0]=-1;
            plan[0].Held[0]="changed";
            return Trace(0,false);
        })!;
        Assert.Equal(request.Stop,result.ArchiveStop);
        Assert.Equal(request.After,result.AfterArchive);
        Assert.Equal(request.FreshReason,result.FreshReason);
        Assert.Equal(2,result.FreshCount);
        Assert.Equal(new[]{11,13},result.Trials.Select(t=>t.Plan[0].Fields).Order());
        Assert.All(result.Trials,t=>Assert.Equal(A.Held,t.Plan[0].Held));
        Assert.Equal(result.After,study.PredictLower(target,Marks,blind));
    }

    [Fact]
    public void FreshBudgetIsSeparateAndExcludesUnknownAndUntriedRecordedPrefixes()
    {
        var study=Paired();
        InputSegment[] Pair(int n)=>[A with {Fields=n},B with {Fields=24-n},Idle(4)];
        var blind=Trace(0,null);
        int archive=0,fresh=0;
        var result=study.PracticeTransitions(Pair(12),Marks,blind,1,(plan,times)=>
        {
            archive++;
            return blind;
        },[Pair(11),Pair(13),Pair(12)],2,(plan,times)=>
        {
            Assert.Equal(1,archive);
            Assert.DoesNotContain(plan[0].Fields,new[]{11,12,13});
            fresh++;
            return blind;
        })!;
        Assert.Equal(2,fresh);
        Assert.Equal("budget",result.ArchiveStop);
        Assert.Equal("budget",result.Stop);
        Assert.Equal(new[]{false,true,true},result.Trials.Select(t=>t.Fresh));
        Assert.Equal(result.Before,result.After);
    }

    [Fact]
    public void FreshReleaseTrialsRetainArchiveEvidenceAndUndoAnUnsupportedForecast()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=16},Idle(11)];
        InputSegment[] switched=[B with {Fields=16},A with {Fields=8},Idle(3)];
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>Trace(0,true),[switched],3,
            (plan,times)=>Trace(0,plan[0].Fields<18))!;
        Assert.False(result.AfterArchive);
        Assert.Equal("indistinguishable motion",result.FreshReason);
        Assert.True(result.After);
        Assert.Equal(3,result.FreshCount);
        Assert.Equal("repeated",study.Observe(switched,Marks,Trace(0,true)).Status);
        Assert.Equal(result.After,study.PredictLower(target,Marks,blind));
    }

    [Fact]
    public void SupportedArchiveNeverRequestsTheCheckpoint()
    {
        InputSegment[] Pair(int n)=>[A with {Fields=n},B with {Fields=24-n},Idle(3)];
        var result=Paired().PracticeTransitions(Pair(12),Marks,Trace(0,null),3,
            (plan,times)=>Trace(0,false),[Pair(11),Pair(13)],3,
            (plan,times)=>throw new InvalidOperationException())!;
        Assert.Null(result.FreshReason);
        Assert.Equal(0,result.FreshCount);
        Assert.Equal(result.ArchiveStop,result.Stop);
        Assert.Equal(result.AfterArchive,result.After);
    }

    [Fact]
    public void CancellingFreshPracticePreservesTheCompletedArchiveTrial()
    {
        var study=Paired();
        using var cancel=new CancellationTokenSource();
        InputSegment[] switched=[B with {Fields=16},A with {Fields=8},Idle(3)];
        var blind=Trace(0,null);
        InputSegment[] pending=[];
        Assert.Throws<OperationCanceledException>(()=>study.PracticeTransitions(
            [B with {Fields=16},Idle(11)],Marks,blind,2,(plan,times)=>Trace(0,true),
            [switched],3,(plan,times)=>
            {
                pending=plan;
                cancel.Cancel();
                return Trace(0,false);
            },cancel.Token));
        Assert.Equal("repeated",study.Observe(switched,Marks,Trace(0,true)).Status);
        Assert.Equal("measured",study.Observe(pending,Marks,Trace(0,false)).Status);
    }
    [Fact]
    public void FreshPracticeRequiresABoundedCheckpointSampler()
    {
        InputSegment[] target=[A with {Fields=12},B with {Fields=12},Idle(3)];
        var study=Paired();
        var blind=Trace(0,null);
        EncounterSample[] Fail(InputSegment[] plan,int[] times)=>throw new InvalidOperationException();
        Assert.Throws<ArgumentOutOfRangeException>(()=>
            study.PracticeTransitions(target,Marks,blind,1,Fail,[],-1,Fail));
        Assert.Throws<ArgumentException>(()=>study.PracticeTransitions(target,Marks,blind,1,Fail,[],1,null));
        Assert.Throws<ArgumentException>(()=>study.PracticeTransitions(target,Marks,blind,1,Fail,null,1,Fail));
        var disabled=study.PracticeTransitions(target,Marks,blind,1,Fail,[],0,Fail)!;
        Assert.Empty(disabled.Trials);
        Assert.NotNull(disabled.FreshReason);
    }

    [Fact]
    public void FullRateStudyCanRequestFreshSamplesAndRetainsThem()
    {
        var study=Saved().BeginStateTransfer(Target(),Reference)!;
        var blind=Another(study.Through,null);
        var results=Enumerable.Range(1,study.Through-1).Select(n=>
            study.PracticeTransitions(blind,[B with {Fields=n},A],1,
                (plan,times)=>throw new InvalidOperationException(),[]))
            .First(r=>r?.FreshReason!=null)!;
        Assert.Empty(results.Trials);
        int calls=0;
        for(int n=1;n<study.Through;n++)
        {
            InputSegment[] target=[B with {Fields=n},A];
            var result=study.PracticeTransitions(blind,target,1,(plan,times)=>
                throw new InvalidOperationException(),[],1,(plan,times)=>
            {
                calls++;
                Assert.Equal(23,times.Length);
                Assert.NotEqual(n,plan[0].Fields);
                return Reference(plan,times);
            });
            if(calls==0) continue;
            Assert.True(Assert.Single(result!.Trials).Fresh);
            Assert.Equal(Assert.Single(study.Trials),result.Trials[0].Outcome);
            Assert.Equal(result.After,study.PredictLower(blind,target));
            break;
        }
        Assert.Equal(1,calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABracketedReleaseSeeksAnotherExampleOnTheScarceSide(bool earlier)
    {
        var study=Paired();
        var input=earlier ? A : B;
        int hold=input.Fields+(earlier ? -2 : 2);
        InputSegment[] target=[input with {Fields=hold},Idle(27-hold)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),3,(plan,times)=>
        {
            int length=plan[0].Fields;
            return Trace(0,length>=input.Fields);
        })!;
        Assert.Equal(3,result.Trials.Length);
        Assert.Equal(new[]{hold-1,hold+1},result.Trials.Take(2).Select(t=>t.Plan[0].Fields).Order());
        int third=result.Trials[2].Plan[0].Fields;
        Assert.Equal(input.Fields+(earlier ? 2 : -2),third);
        Assert.Equal(!earlier,result.After);
    }

    [Fact]
    public void EarlierLocalEvidenceDisablesTheDifferentEndingFallback()
    {
        var study=Paired();
        Assert.Equal("measured",study.Observe([B with {Fields=7},Idle(20)],Marks,Trace(0,false)).Status);
        InputSegment[] target=[A with {Fields=4},B with {Fields=12},Idle(11)];
        InputSegment[] resumed=[A with {Fields=4},B with {Fields=9},Idle(9),A with {Fields=5}];
        var practice=study.PracticeTransitions(target,Marks,Trace(0,null),3,
            (plan,times)=>throw new InvalidOperationException(),[resumed])!;
        Assert.Empty(practice.Trials);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AgreementOnTheSwitchAndItsReverseCanAvoidAReleaseSubstitution(bool agree)
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=12},B with {Fields=12},Idle(3)];
        InputSegment[] shifted=[A with {Fields=10},B with {Fields=14},Idle(3)];
        InputSegment[] reversed=[B with {Fields=12},A with {Fields=12},Idle(3)];
        InputSegment[] release=[A with {Fields=12},Idle(15)];
        int calls=0;
        var blind=Trace(0,null);
        var practice=study.PracticeTransitions(target,Marks,blind,3,(plan,times)=>
        {
            calls++;
            Assert.Equal(calls==3,plan[1].Held.Length==0);
            return Trace(0,calls==2 && !agree);
        },[release,shifted,reversed])!;
        Assert.Equal(agree ? 2 : 3,calls);
        if(agree) Assert.False(practice.After);
        Assert.Equal(practice.After,study.PredictLower(target,Marks,blind));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SparsePracticeCanCompareAnEarlierReleaseAndRestart(bool restart)
    {
        var study=Paired();
        InputSegment[] steady=[A with {Fields=4},B with {Fields=12},Idle(11)];
        InputSegment[] resumed=[A with {Fields=4},B with {Fields=9},Idle(9),A with {Fields=5}];
        var target=restart ? resumed : steady;
        var other=restart ? steady : resumed;
        var blind=Trace(0,null);
        var practice=study.PracticeTransitions(target,Marks,blind,2,(plan,times)=>
        {
            Assert.Equal(other.Select(p=>p.Fields),plan.Select(p=>p.Fields));
            return Trace(0,false);
        },[target,other,other])!;
        Assert.Equal("measured",Assert.Single(practice.Trials).Outcome.Status);
        Assert.Equal(practice.After,study.PredictLower(target,Marks,blind));
    }

    [Fact]
    public void SharedIdleTailCannotDisguiseDifferentInputs()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=3},B with {Fields=5},Idle(19)];
        InputSegment[] different=[A with {Fields=2},B with {Fields=2},A with {Fields=4},Idle(19)];
        var practice=study.PracticeTransitions(target,Marks,Trace(0,null),3,
            (plan,times)=>throw new InvalidOperationException(),[different])!;
        Assert.Empty(practice.Trials);
    }

    [Fact]
    public void MultipleDisplacedTransitionsCannotSupportAnExtraEnding()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=5},A with {Fields=8},Idle(14)];
        InputSegment[] changed=[B with {Fields=6},A with {Fields=8},Idle(8),B with {Fields=5}];
        var practice=study.PracticeTransitions(target,Marks,Trace(0,null),3,
            (plan,times)=>throw new InvalidOperationException(),[changed])!;
        Assert.Empty(practice.Trials);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedApproachIsOnlyUsedAfterOrdinaryProbesFail(bool measured)
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=5},B with {Fields=14},Idle(8)];
        InputSegment[] near=[A with {Fields=6},B with {Fields=13},Idle(8)];
        InputSegment[] continued=[A with {Fields=7},B with {Fields=20}];
        int calls=0;
        var practice=study.PracticeTransitions(target,Marks,Trace(0,null),3,(plan,times)=>
        {
            calls++;
            Assert.Equal(calls==1 ? 6 : 7,plan[0].Fields);
            return Trace(0,measured || calls>1 ? true : null);
        },[continued,near])!;
        Assert.Equal(measured ? 1 : 2,calls);
        Assert.Equal(calls,practice.Trials.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReversalNeedsSupportAtAnUnfamiliarRelease(bool flip)
    {
        var study=Paired();
        var first=flip ? A : B;
        var last=flip ? B : A;
        InputSegment[] Pair(InputSegment x,InputSegment y)=>
            [x with {Fields=4},y with {Fields=4},Idle(19)];
        var target=Pair(first,last);
        var reverse=Pair(last,first);
        var blind=Trace(0,null);
        var before=study.PredictLower(target,Marks,blind);
        Assert.NotNull(before);
        InputSegment[] control=[first with {Fields=8},Idle(19)];
        Assert.Equal("unknown",study.Observe(control,Marks,blind).Status);
        var deferred=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>throw new InvalidOperationException(),[reverse])!;
        Assert.Empty(deferred.Trials);
        Assert.Equal("no comparable timing",deferred.Stop);
        Assert.Equal(before,deferred.After);
        Assert.Equal("measured",study.Observe(control,Marks,Trace(0,before)).Status);
        var eligible=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>Trace(0,true),[reverse])!;
        Assert.Equal("measured",Assert.Single(eligible.Trials).Outcome.Status);
    }

    [Fact]
    public void ReferenceExposureSupportsAReversalAtTheSameRelease()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=7},B with {Fields=11},Idle(9)];
        InputSegment[] reverse=[B with {Fields=7},A with {Fields=11},Idle(9)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,
            (plan,times)=>Trace(0,true),[reverse])!;
        Assert.Equal("measured",Assert.Single(result.Trials).Outcome.Status);
    }

    [Theory]
    [InlineData(true,true)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(false,false)]
    public void ShortestPulseCanBeBracketedOnlyAfterAMeasuredExtension(bool left,bool measured)
    {
        var study=Paired();
        InputSegment[] Pulse(int start,int length)=>
            [A with {Fields=3},B with {Fields=start-3},A with {Fields=length},Idle(27-start-length)];
        var target=Pulse(8,1);
        var longer=Pulse(left ? 7 : 8,2);
        InputSegment[] shorter=[A with {Fields=3},B with {Fields=left ? 6 : 5},Idle(19)];
        int calls=0;
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),3,(plan,times)=>
        {
            calls++;
            Assert.Equal(calls==1 ? 4 : 3,plan.Length);
            Assert.Equal(27,plan.Sum(p=>p.Fields));
            return Trace(0,measured ? true : null);
        },[shorter,longer,shorter])!;
        Assert.Equal(measured ? 2 : 1,calls);
        Assert.Equal(calls,result.Trials.Length);
    }

    [Fact]
    public void MissingSwitchMeasurementLeavesRoomToTestTheRelease()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=4},B with {Fields=4},Idle(16)];
        int calls=0;
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),3,(plan,times)=>
            Trace(0,++calls==1 ? true : null))!;
        Assert.Equal(3,calls);
        Assert.Equal("measured",result.Trials[0].Outcome.Status);
        Assert.Equal("unknown",result.Trials[1].Outcome.Status);
        Assert.Equal(new[]{3,5,4},result.Trials.Select(t=>t.Plan[0].Fields));
        Assert.Equal(5,result.Trials[2].Plan[1].Fields);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EquallyCloseSwitchesChallengeThePredictionInEitherDirection(bool lower)
    {
        var study=Paired();
        var first=lower ? A : B;
        var second=lower ? B : A;
        InputSegment[] Pair(int n)=>[first with {Fields=n},second with {Fields=8-n},Idle(19)];
        var target=Pair(4);
        var blind=Trace(0,null);
        Assert.Equal(lower,study.PredictLower(target,Marks,blind));
        var result=study.PracticeTransitions(target,Marks,blind,2,(plan,times)=>Trace(0,!lower),
            [Pair(5),Pair(3)])!;
        Assert.Equal(new[]{3,5},result.Trials.Select(t=>t.Plan[0].Fields));
        Assert.Equal(result.After,study.PredictLower(target,Marks,blind));
    }

    [Fact]
    public void AnUnresolvedSwitchCanBeRemovedAtTheSameReleaseTime()
    {
        var study=Paired();
        study.Observe([B with {Fields=6},Idle(18)],Marks,Trace(0,true));
        InputSegment[] target=[A with {Fields=7},B with {Fields=5},Idle(12)];
        InputSegment[] steady=[A with {Fields=12},Idle(15)];
        var blind=Trace(0,null);
        var result=study.PracticeTransitions(target,Marks,blind,2,(plan,times)=>Trace(0,true),
            [[B with {Fields=12},Idle(15)],steady,[A with {Fields=10},Idle(17)]])!;
        Assert.Null(result.Before);
        var trial=Assert.Single(result.Trials);
        Assert.Equal(12,trial.Plan[0].Fields);
        Assert.Equal(A.Held,trial.Plan[0].Held);
        Assert.Empty(trial.Plan[1].Held);
        Assert.Equal("measured",trial.Outcome.Status);
        Assert.Equal("measured",study.Observe(target,Marks,Trace(0,false)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherReleaseNeedsItsOwnMeasuredSwitch(bool measurable)
    {
        var study=Paired();
        study.Observe([B with {Fields=6},Idle(18)],Marks,Trace(0,true));
        InputSegment[] target=[A with {Fields=7},B with {Fields=5},Idle(12)];
        InputSegment[] alternative=[A with {Fields=5},B with {Fields=5},Idle(17)];
        InputSegment[] steady=[A with {Fields=10},Idle(17)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),2,
            (plan,times)=>Trace(0,measurable ? true : null),[steady,alternative])!;
        Assert.Null(result.Before);
        Assert.Equal(measurable ? 2 : 1,result.Trials.Length);
        Assert.Equal(3,result.Trials[0].Plan.Length);
        if(measurable) Assert.Equal(2,result.Trials[1].Plan.Length);
    }

    [Fact]
    public void ADecidedSwitchDoesNotBorrowAReleaseOnlyTrial()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=7},B with {Fields=5},Idle(12)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,
            (plan,times)=>throw new InvalidOperationException(),[[A with {Fields=12},Idle(15)]])!;
        Assert.NotNull(result.Before);
        Assert.Empty(result.Trials);
    }

    [Theory]
    [InlineData(4,4,8,8)]
    [InlineData(8,8,4,12)]
    [InlineData(8,8,12,4)]
    public void SameControlOrderCannotJustifyOneSidedTimingExtrapolation(int first,int second,int a,int b)
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=first},B with {Fields=second},Idle(24)];
        InputSegment[] distant=[A with {Fields=a},B with {Fields=b},Idle(24)];
        var blind=Trace(0,null);
        var before=study.PredictLower(target,Marks,blind);
        var result=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>throw new InvalidOperationException(),[distant])!;
        Assert.Empty(result.Trials);
        Assert.Equal("no comparable timing",result.Stop);
        Assert.Equal(before,result.After);
        Assert.Equal(before,study.PredictLower(target,Marks,blind));
        Assert.Equal("measured",study.Observe(distant,Marks,Trace(0,false)).Status);
    }

    [Fact]
    public void AMeasuredBracketMustInterpolateEveryTransitionTogether()
    {
        var study=Paired();
        InputSegment[] Pair(int a,int b)=>[B with {Fields=a},A with {Fields=b},Idle(24)];
        var target=Pair(6,6);
        var early=Pair(3,3);
        var late=Pair(9,9);
        var mismatched=Pair(9,8);
        var blind=Trace(0,null);
        study.Observe(early,Marks,blind);
        var empty=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>throw new InvalidOperationException(),[early,late])!;
        Assert.Empty(empty.Trials);
        study.Observe(early,Marks,Trace(0,true));
        var result=study.PracticeTransitions(target,Marks,blind,2,(plan,times)=>
        {
            Assert.Equal(new[]{9,9,9},plan.Select(p=>p.Fields));
            return Trace(0,false);
        },[mismatched,late])!;
        Assert.Equal("measured",Assert.Single(result.Trials).Outcome.Status);
    }

    [Fact]
    public void ANewMeasurementCanUnlockADeferredTimingComparison()
    {
        var study=Paired();
        InputSegment[] Pair(int n)=>[A with {Fields=n},B with {Fields=18-n},Idle(9)];
        var target=Pair(8);
        var near=Pair(9);
        var distant=Pair(3);
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),2,(plan,times)=>
            Trace(0,true),[distant,near])!;
        Assert.Equal(new[]{9,3},result.Trials.Select(t=>t.Plan[0].Fields));
    }

    [Fact]
    public void MeasuredReversalCanSupportPartialOverlapButNotDisjointHolds()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=6},B with {Fields=6},Idle(15)];
        InputSegment[] partial=[A with {Fields=9},B with {Fields=9},Idle(9)];
        InputSegment[] disjoint=[A with {Fields=12},B with {Fields=8},Idle(7)];
        var blind=Trace(0,null);
        study.Observe([B with {Fields=9},A with {Fields=9},Idle(9)],Marks,Trace(0,false));
        study.Observe([B with {Fields=12},A with {Fields=8},Idle(7)],Marks,Trace(0,false));
        var result=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>Trace(0,false),[disjoint,partial])!;
        Assert.NotNull(result.Before);
        Assert.Equal(9,Assert.Single(result.Trials).Plan[0].Fields);
    }

    [Fact]
    public void UnresolvedTransitionsStillExploreWhenOnlyWiderRecordingsExist()
    {
        var study=Paired();
        study.Observe([B with {Fields=6},Idle(18)],Marks,Trace(0,true));
        InputSegment[] target=[B with {Fields=4},A with {Fields=4},Idle(16)];
        InputSegment[] distant=[B with {Fields=8},A with {Fields=8},Idle(11)];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,
            (plan,times)=>Trace(0,false),[distant])!;
        Assert.Null(result.Before);
        Assert.Equal("measured",Assert.Single(result.Trials).Outcome.Status);
    }

    [Fact]
    public void SingleSwitchDoesNotRequireOtherTransitionsToMatch()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=4},A,A];
        InputSegment[] distant=[B with {Fields=12},A];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,
            (plan,times)=>Trace(0,false),[distant])!;
        Assert.NotNull(result.Before);
        Assert.Equal("measured",Assert.Single(result.Trials).Outcome.Status);
    }

    [Fact]
    public void OneFieldChangeRemainsTestableForTheShortestHold()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=1},B,B];
        var result=study.PracticeTransitions(target,Marks,Trace(0,null),1,(plan,times)=>
        {
            Assert.Equal(2,plan[0].Fields);
            return Trace(0,false);
        })!;
        Assert.Single(result.Trials);
    }

    [Fact]
    public void BracketsAnUncertainReleaseWithoutSamplingTheQuery()
    {
        var study=Paired();
        InputSegment[] Hold(int n)=>[B with {Fields=n},Idle(24-n)];
        study.Observe(Hold(6),Marks,Trace(0,true));
        study.Observe(Hold(15),Marks,Trace(0,false));
        var target=Hold(12);
        var blind=Trace(0,null);
        Assert.Null(study.PredictLower(target,Marks,blind));
        List<int> holds=[];
        var result=study.PracticeTransitions(target,Marks,blind,2,(plan,times)=>
        {
            Assert.Equal(study.Confirmation,plan.Sum(p=>p.Fields));
            Assert.Equal(study.Confirmation,times[^1]);
            Assert.Equal(B.Held,plan[0].Held);
            Assert.Empty(plan[1].Held);
            holds.Add(plan[0].Fields);
            return Trace(0,plan[0].Fields<14);
        })!;
        Assert.Equal(new[]{11,13},holds.Order());
        Assert.Null(result.Before);
        Assert.True(result.After);
        Assert.All(result.Trials,t=>Assert.Equal("measured",t.Outcome.Status));
        var outcome=study.Observe(target,Marks,Trace(0,true));
        Assert.Equal("measured",outcome.Status);
        Assert.Equal(result.After,outcome.PredictedLower);
        Assert.Equal(outcome.ActualLower,outcome.PredictedLower);
    }

    [Fact]
    public void RecordedPracticeExcludesAliasesInvalidInputsAndMeasuredPlans()
    {
        var study=Paired();
        InputSegment[] target=[A with {Fields=9},B];
        InputSegment[] split=[A with {Fields=3},A with {Fields=6},B with {Fields=15},Idle(3)];
        InputSegment[] seen=[A with {Fields=8},B,Idle(4)];
        InputSegment[] choice=[A with {Fields=10},B with {Fields=14},Idle(4)];
        study.Observe(seen,Marks,Trace(0,true));
        int calls=0;
        var result=study.PracticeTransitions(target,Marks,Trace(0,false),5,(plan,times)=>
        {
            calls++;
            Assert.Equal(new[]{10,14,3},plan.Select(p=>p.Fields));
            plan[0].Held[0]="changed";
            times[0]=-1;
            return Trace(0,null);
        },[split,seen,choice,choice,[Idle(30)],[B with {X=1},A],
           [A with {Fields=3}],[new(["foreign"],30,0,0)]])!;
        Assert.Equal(1,calls);
        Assert.Equal("exhausted",result.Stop);
        Assert.Equal("unknown",Assert.Single(result.Trials).Outcome.Status);
        Assert.Equal(A.Held,result.Trials[0].Plan[0].Held);
        Assert.Equal(result.Before,result.After);
        Assert.Equal(result.After,study.PredictLower(target,Marks,Trace(0,null)));
    }

    [Fact]
    public void FocusAndContinuationStayBlindAndPracticeIsBounded()
    {
        InputSegment[] target=[B with {Fields=10},Idle(5),A];
        TransitionPractice Run(bool lower)
        {
            var study=Paired();
            var path=Trace(0,lower);
            var practice=study.PracticeTransitions(target,Marks,path,3,(plan,times)=>
            {
                Assert.Equal(4,plan.Length);
                return Trace(0,null);
            })!;
            Assert.Equal("budget",practice.Stop);
            Assert.Equal(3,practice.Trials.Length);
            return practice;
        }
        string[] Schedule(TransitionPractice p)=>p.Trials.Select(t=>string.Join(",",t.Plan.Select(s=>s.Fields))).ToArray();
        var a=Schedule(Run(true));
        Assert.Equal(a,Schedule(Run(false)));
        Assert.Equal(3,a.Distinct().Count());
        Assert.DoesNotContain("10,5,9,3",a);
    }

    [Fact]
    public void RechecksTheOtherSideOfASwitchAndStopsOnAgreement()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=20},A];
        var practice=study.PracticeTransitions(target,Marks,Trace(0,null),6,(plan,times)=>
            Trace(0,false))!;
        Assert.Equal("supported",practice.Stop);
        Assert.Equal(new[]{19,21},practice.Trials.Select(t=>t.Plan[0].Fields).Order());
        Assert.False(practice.After);
        Assert.Empty(study.PracticeTransitions(target,Marks,Trace(0,null),3,
            (plan,times)=>throw new InvalidOperationException())!.Trials);
    }

    [Fact]
    public void UnrelatedRecordingsAndInterruptedSamplesCannotSupplyEvidence()
    {
        var study=Paired();
        InputSegment[] target=[B with {Fields=12},Idle(12)];
        var blind=Trace(0,null);
        var empty=study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>throw new InvalidOperationException(),[[A with {Fields=5},B,Idle(4)]])!;
        Assert.Equal("exhausted",empty.Stop);
        using var cancel=new CancellationTokenSource();
        InputSegment[] sampled=[];
        Assert.Throws<OperationCanceledException>(()=>study.PracticeTransitions(target,Marks,blind,2,
            (plan,times)=>
            {
                sampled=plan;
                cancel.Cancel();
                return Trace(0,true);
            },cancel:cancel.Token));
        Assert.Equal("measured",study.Observe(sampled,Marks,Trace(0,true)).Status);
    }

    [Fact]
    public void FullRatePracticeMovesSwitchesAndRecordsOnlyPrivateEvidence()
    {
        var memory=Saved();
        var session=memory.BeginStateTransfer(Target(),Reference)!;
        InputSegment[] target=[B with {Fields=5},A];
        var blind=Another(session.Through,null);
        int calls=0;
        var result=session.PracticeTransitions(blind,target,2,(plan,times)=>
        {
            calls++;
            Assert.Equal(23,times.Length);
            Assert.Equal(18,plan[0].Fields+plan[1].Fields);
            Assert.Equal(5,plan[2].Fields);
            Assert.Empty(plan[2].Held);
            Assert.Contains(plan[0].Fields,new[]{4,6});
            return Reference(plan,times);
        })!;
        Assert.InRange(calls,1,2);
        Assert.Equal(session.Trials,result.Trials.Select(t=>t.Outcome));
        Assert.Equal(result.After,session.PredictLower(blind,target));
        Assert.Empty(memory.BeginStateTransfer(Target(),Reference)!.Trials);
    }

    [Fact]
    public void PracticeRequiresAFreshValidTransitionAndHonoursCancellation()
    {
        var study=Paired();
        var path=Trace(0,null);
        InputSegment[] target=[B with {Fields=6},A];
        EncounterSample[] Never(InputSegment[] plan,int[] marks)=>throw new InvalidOperationException();
        Assert.Null(study.PracticeTransitions(target,Marks,path[..1],2,Never));
        Assert.Equal("budget",study.PracticeTransitions(target,Marks,path,0,Never)!.Stop);
        Assert.Throws<ArgumentOutOfRangeException>(()=>study.PracticeTransitions(target,Marks,path,-1,Never));
        Assert.Throws<OperationCanceledException>(()=>study.PracticeTransitions(target,Marks,path,1,Never,
            cancel:new CancellationToken(true)));
        Assert.Equal("no transition",study.PracticeTransitions([B,B],Marks,path,3,Never)!.Stop);
        study.Observe(target,Marks,Trace(0,true));
        Assert.Equal("already measured",study.PracticeTransitions(target,Marks,path,3,Never)!.Stop);
        study.Observe(target,Marks,Trace(0,false));
        Assert.Null(study.PracticeTransitions(target,Marks,path,3,Never));
    }
}

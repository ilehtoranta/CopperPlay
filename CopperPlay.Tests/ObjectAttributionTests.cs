using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class ObjectAttributionTests
{
    static ObjectTrack Track(int id,int x,int y=20)=>new(id,id,x,y,8,6,40,0,0,4);
    static readonly PlaceEffect Place=new("section","source",
        Enumerable.Range(0,6).Select(_=>new byte[216]).ToArray(),.5,0,
        new(["a"],12,0,0),new(["b"],12,0,0),.2,.2,.16);

    // All four paths include camera translation and multiple bystanders.
    static AttributionTrial Trial(bool beneficial=true,bool competing=false)
    {
        ObjectTrack[] Objects(int offset,bool hit)=>[Track(1,offset+(hit?32:20)),Track(2,offset+38),
            Track(3,offset+(competing?39:60)),Track(4,offset+80),Track(5,offset+50,40)];
        return ObjectAttribution.Experiment(Place,Objects(0,false),(plan,times)=>
        {
            Assert.Equal(times[^1],plan.Sum(a=>a.Fields));
            Assert.Empty(plan[^1].Held);
            if(plan.Length==3) Assert.Equal(6,plan[0].Fields);
            bool approach=plan.Length==2 ? plan[0].Held[0]=="a" : plan[0].Held[0]=="b";
            return times.Select(t=>new EncounterSample(Objects(t*(approach?2:1),approach && t>=6),
                [.1],approach && t>=10 ? beneficial ? .7 : .3 : .5)).ToArray();
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void OnlyEquivalentContactsWithMeasuredSeparationAllowAnotherApproach(int fault)
    {
        var trial=Trial();
        foreach(var path in trial.Paths)
        {
            var o=path[0].Objects[0];
            path[0].Objects[0]=o with {X=o.X+12};
        }
        var bypass=trial.Paths[1];
        if(fault==1) bypass[0].Objects[0]=bypass[0].Objects[0] with {X=33};
        if(fault==2) bypass[1]=bypass[1] with {Objects=bypass[1].Objects[1..]};
        if(fault==3) bypass[1].Objects[0]=bypass[1].Objects[0] with {X=36};
        var result=ObjectAttribution.Assess(trial,Place);
        if(fault!=0) Assert.Null(result.Cause);
        else
        {
            Assert.Equal(6,result.Cause!.ContactField);
            Assert.Equal(1,result.PrimaryEvidence!.SeparatedAfterSharedContact);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void RequiresStableApproachWhenCameraLandmarksDisappearAtImpact(int fault)
    {
        var trial=Trial();
        foreach(var path in trial.Paths)
        {
            bool hit=path[2].Objects[0].X-path[2].Objects[1].X==-6;
            for(int i=0;i<3;i++)
            {
                var o=path[i].Objects[0];
                if(i<2 && hit || i==2 && !hit) path[i].Objects[0]=o with {X=o.X+6};
            }
            path[2]=path[2] with {Objects=path[2].Objects[..2]};
        }
        var approach=trial.Paths[0];
        if(fault==1) approach[0]=approach[0] with {Objects=approach[0].Objects[..2]};
        if(fault==2) approach[2].Objects[0]=approach[2].Objects[0] with {X=approach[2].Objects[0].X+1};
        var result=ObjectAttribution.Assess(trial,Place);
        if(fault!=0) Assert.Null(result.Cause);
        else
        {
            Assert.Equal(1,result.Cause!.Responder.Id);
            Assert.Equal(1,result.PrimaryEvidence!.ResponseFromApproach);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DifferentiatesMissingAndContaminatedBypasses(bool missing)
    {
        var trial=Trial();
        var bypass=trial.Paths[1];
        if(missing) bypass[3]=bypass[3] with {Objects=bypass[3].Objects[1..]};
        else bypass[3].Objects[0]=bypass[3].Objects[0] with {X=40};
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        var blocked=Assert.Single(result.PrimaryEvidence!.Unresolved);
        Assert.Equal(6,blocked.ContactField);
        Assert.Equal(8,blocked.BlockedField);
        Assert.True(blocked.LeftContact);
        Assert.Equal(1,result.PrimaryEvidence.UnclearBypass);
        Assert.Equal(missing?1:0,result.PrimaryEvidence.MissingBypassMeasurement);
        Assert.Equal(missing?0:1,result.PrimaryEvidence.BypassApproached);
    }

    static void AddRival(AttributionTrial trial,int arm,string fault="")
    {
        var path=trial.Paths[arm];
        var raw=path.Select(s=>s.Objects.Select(o=>o with {Id=0,Samples=1}).ToArray()).ToArray();
        // The camera advances four pixels. The foreground ID jumps from
        // 28 to 44, but the two raw shapes moved 28 -> 32 and 40 -> 44.
        if(fault!="no prior")
            raw[1]=[..raw[1],Track(1,fault=="apart" ? 37 : 40) with
                {Id=0,Samples=1,Detached=fault=="fragment",Color=fault=="colour" ? 7 : 1}];
        if(fault!="no survivor")
            raw[2]=[..raw[2],Track(1,32) with {Id=0,Samples=1}];
        if(fault=="tie") raw[2]=[..raw[2],Track(1,24) with {Id=0,Samples=1}];
        if(fault=="missing assignment") raw[2]=raw[2][1..];
        if(fault=="permuted") foreach(var parts in raw) Array.Reverse(parts);
        TrackContinuity.Extend(path,raw,trial.Times);
    }

    [Theory]
    [InlineData(0,"")]
    [InlineData(3,"permuted")]
    public void PreExistingOverlapCannotEstablishANewContact(int arm,string fault)
    {
        var trial=Trial();
        AddRival(trial,arm,fault);
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        var evidence=(arm==0 ? result.PrimaryEvidence : result.RepeatEvidence)!;
        Assert.Equal(1,evidence.ConflictingIdentities);
        Assert.Equal("conflicting contact identities",evidence.Outcome);
        var blocked=Assert.Single(evidence.Unresolved);
        Assert.True(blocked.IdentityConflict);
        Assert.Equal(6,blocked.ContactField);
        Assert.Single(arm==0 ? result.Reordered : result.Original);
        int calls=0;
        var replay=ObjectAttribution.Experiment(Place,trial.Origin,(_,_)=>trial.Paths[calls++]);
        Assert.Null(replay.FollowUp);
        Assert.Equal(4,calls);
    }

    [Theory]
    [InlineData("no prior")]
    [InlineData("no survivor")]
    [InlineData("fragment")]
    [InlineData("colour")]
    [InlineData("missing assignment")]
    [InlineData("apart")]
    [InlineData("tie")]
    public void AJumpOrOneDistractorAloneDoesNotInvalidateContact(string fault)
    {
        var trial=Trial();
        AddRival(trial,0,fault);
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(0,result.PrimaryEvidence!.ConflictingIdentities);
        Assert.NotNull(result.Cause);
    }

    [Fact]
    public void BothTracksCanJumpOntoAnAlreadyTouchingPair()
    {
        var trial=Trial();
        var path=trial.Paths[0];
        // Both components now appear one row higher. The previous row
        // still contains their separated continuations.
        for(int i=0;i<2;i++) path[2].Objects[i]=path[2].Objects[i] with {Y=8};
        var raw=path.Select(s=>s.Objects.Select(o=>o with {Id=0,Samples=1}).ToArray()).ToArray();
        raw[1]=[..raw[1],Track(1,40,8) with {Id=0},Track(2,46,8) with {Id=0}];
        raw[2]=[..raw[2],Track(1,32) with {Id=0},Track(2,50) with {Id=0}];
        TrackContinuity.Extend(path,raw,trial.Times);
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        Assert.True(Assert.Single(result.PrimaryEvidence!.Unresolved).IdentityConflict);
    }

    static AttributionTrial Targeted(int fault=0,CancellationTokenSource? cancel=null)
    {
        var data=Trial();
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,data.Origin,(plan,times)=>
        {
            int path=calls++;
            if(path<4)
            {
                var original=data.Paths[path%2].ToArray();
                if(path%2==1) original[3]=original[3] with {Objects=original[3].Objects[1..]};
                return original;
            }
            if(path==4) cancel?.Cancel();
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            Assert.Empty(plan[^1].Held);
            var pulses=plan.Where(s=>s.Held.Length!=0).TakeLast(2).ToArray();
            Assert.Equal(pulses[0].Fields,pulses[1].Fields);
            bool narrow=pulses[0].Fields==2;
            bool hit=pulses[0].Held[0]=="a";
            return times.Select(t=>
            {
                bool contact=hit && t>=(!narrow && fault!=1 ? 8 : 6);
                double pace=hit && t>=10 ? (!narrow && fault==2 ? .3 : .7) : .5;
                var objects=data.Origin.ToArray();
                if(contact) objects[0]=objects[0] with {X=32};
                if(fault==3 && !hit && t==8) objects=objects[1..];
                if(fault==4 && t==2 && hit) objects[0]=objects[0] with {X=21};
                if(fault==5 && contact) objects[2]=objects[2] with {X=39};
                return new EncounterSample(objects,[.1],pace);
            }).ToArray();
        },cancel?.Token??default);
        Assert.Equal(fault==3 ? 16 : 8,calls);
        return trial;
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    public void MissingAtImpactCanRequestButNeverConfirmAContact(bool lostRepeat,bool blindProbe)
    {
        var data=Trial();
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,data.Origin,(plan,times)=>
        {
            int path=calls++;
            if(path<4)
            {
                var samples=data.Paths[path%2].ToArray();
                if(path%2==1)
                    for(int i=2;i<samples.Length;i++)
                        samples[i]=samples[i] with {Objects=samples[i].Objects[1..]};
                if(path==2 && lostRepeat)
                    for(int i=2;i<samples.Length;i++)
                        samples[i]=samples[i] with {Objects=samples[i].Objects[1..]};
                return samples;
            }
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            if(path<8) Assert.Equal(plan.Where(s=>s.Held.Contains("a")).Sum(s=>s.Fields),
                plan.Where(s=>s.Held.Contains("b")).Sum(s=>s.Fields));
            bool approach=plan[0].Held.Contains("a");
            return times.Select(t=>
            {
                var objects=data.Origin.ToArray();
                if(approach && t>=(plan[0].Fields==12 ? 8 : 6)) objects[0]=objects[0] with {X=32};
                if(!approach && blindProbe && t>=6) objects=objects[1..];
                return new EncounterSample(objects,[.1],approach && t>=10 ? .7 : .5);
            }).ToArray();
        });
        var baseline=ObjectAttribution.Assess(trial with {FollowUp=null},Place);
        Assert.Null(baseline.Cause);
        if(lostRepeat)
        {
            Assert.Null(trial.FollowUp);
            Assert.Empty(baseline.PrimaryEvidence!.ExploratoryContacts);
            return;
        }
        Assert.Single(baseline.PrimaryEvidence!.ExploratoryContacts);
        var run=Assert.IsType<ContactExperiment>(trial.FollowUp);
        Assert.Empty(run.Plans[2][1].Held);
        var decision=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(blindProbe ? "lost bypass" : "touch and clearance",decision.ExperimentResult!.NarrowGeometry);
        if(blindProbe) Assert.Null(decision.Cause);
        else Assert.Equal(2,decision.Cause!.Target.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void MatchedBypassesRequireContinuousClearanceAndDoNotProveCause(int fault)
    {
        var t=Trial();
        var clear=t.Paths[1];
        var trial=t with {Paths=[t.Paths[0],clear,clear,clear]};
        int calls=0;
        var replay=ObjectAttribution.ExploreBypasses(trial,Place,(plan,times)=>
        {
            calls++;
            Assert.Equal(times[^1],plan.Sum(p=>p.Fields));
            Assert.Equal(Place.First.Fields,plan.Where(p=>p.Held.Contains("a")).Sum(p=>p.Fields));
            Assert.InRange(plan.Length,2,InputMacro.MaxSegments);
            Assert.All(plan,p=>Assert.InRange(p.Fields,1,InputMacro.MaxDuration));
            var path=clear.ToArray();
            if(calls==1 || fault==1) path[^1]=t.Paths[0][^1];
            if(fault==2) path[1]=path[1] with {Objects=path[1].Objects[1..]};
            if(fault==3) path[1]=t.Paths[0][3];
            if(fault==4) path[1]=path[1] with {Objects=path[1].Objects.Select(o=>o.Id==1 ? o with {X=o.X+80} : o).ToArray()};
            return path;
        });
        Assert.Equal(fault==0 ? 2 : 4,calls);
        var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(replay))!;
        var result=ObjectAttribution.Assess(saved,Place);
        Assert.Null(result.Cause);
        if(fault>=2) Assert.Null(result.Bypass);
        else
        {
            var bypass=Assert.IsType<BypassEvidence>(result.Bypass);
            Assert.Equal(fault==0,bypass.FullRecovery);
            Assert.Equal(fault==0 ? 1 : 0,bypass.Attempt);
            Assert.Equal(fault==0 ? trial.Times[^1] : result.Original.Single().OnsetField,bypass.ThroughField);
            var memory=new EncounterMemory();
            Assert.True(memory.LearnPlace(Place));
            Assert.True(memory.LearnPlace(Place with {Bypass=bypass.Timing}));
            Assert.Single(memory.Places);
            var restored=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
            var rerun=ObjectAttribution.ExploreBypasses(trial,Place,(plan,times)=>clear,memory:restored);
            Assert.Equal(bypass.Timing.Schedule,ObjectAttribution.Assess(rerun,Place).Bypass!.Timing.Schedule);
            Assert.Single(rerun.Bypasses);
            Assert.False(EncounterMemory.Valid(Place with {Bypass=bypass.Timing with {Schedule=999}}));
            saved.Bypasses[0].Plan[0]=Place.Second;
            Assert.Null(ObjectAttribution.Assess(saved,Place).Bypass);
        }
    }

    [Theory]
    [InlineData("clear")]
    [InlineData("copy")]
    [InlineData("camera")]
    [InlineData("prefix")]
    [InlineData("jitter")]
    [InlineData("impact")]
    [InlineData("late")]
    [InlineData("missing")]
    [InlineData("crossing")]
    public void IndependentAvoidanceRequiresChangedApproachAndContinuousSeparation(string variant)
    {
        var trial=Trial();
        for(int p=0;p<4;p++)
        for(int i=0;i<trial.Times.Length;i++)
        {
            int t=trial.Times[i];
            int camera=p is 0 or 2 ? t*2 : t;
            int shift=p==0 && t>=10 ? 12 : 0;
            if(p==2 && t>6 && (variant!="late" || t>10)) shift=4;
            if(p==2 && t>6 && variant=="jitter") shift=1;
            if(p==2 && t<10 && variant=="impact") shift=0;
            if(p==2 && variant=="prefix" && t==4) shift=2;
            if(p==2 && variant is "camera" or "copy") shift=0;
            if(p==2 && variant=="copy" && t>6) camera=t;
            if(p==2 && variant=="crossing" && t==12) shift=50;
            var objects=trial.Origin.Select(o=>o with {X=o.X+camera+(o.Id==1 ? shift : 0)}).ToArray();
            if(p==2 && variant=="missing" && t==12) objects=objects[1..];
            trial.Paths[p][i]=new(objects,[.1],p==0 && t>=12 ? .7 : .5);
        }
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        Assert.Single(result.Original);
        if(variant!="clear") Assert.Null(result.Avoidance);
        else
        {
            var verified=Assert.IsType<VerifiedAvoidance>(result.Avoidance);
            Assert.Equal(2,verified.ReorderedPath);
            Assert.Equal(10,verified.ContactField);
            Assert.Equal(12,verified.ThroughField);
            Assert.Null(verified.BypassAttempt);
        }
    }

    [Theory]
    [InlineData(3,"clear")]
    [InlineData(4,"clear")]
    [InlineData(3,"absent")]
    [InlineData(3,"rival")]
    [InlineData(3,"assigned")]
    [InlineData(3,"unconfirmed")]
    [InlineData(3,"touch")]
    [InlineData(3,"copy")]
    public void IndependentlyRecheckMatchedBypassAgainstRawMeasurements(int missing,string variant)
    {
        var t=Trial();
        var clear=t.Paths[1];
        var trial=t with {Paths=[t.Paths[0],clear,clear,clear]};
        var path=clear.Select((s,i)=>s with {Objects=s.Objects.Select(o=>o.Id!=1 ? o :
            o with {X=o.X+(variant=="copy" ? 0 : 3),Shape=65535,Samples=i+1}).ToArray()}).ToArray();
        var raw=path.Select(s=>new[]{s.Objects[0] with {Id=0,Samples=1}}).ToArray();
        if(variant=="rival") raw[missing]=[raw[missing][0],raw[missing][0] with {Y=21}];
        if(variant=="absent") raw[missing]=[];
        if(variant=="unconfirmed") path[missing+2].Objects[0]=path[missing+2].Objects[0] with {Samples=1};
        if(variant=="touch") raw[missing][0]=raw[missing][0] with {X=path[missing].Objects[1].X};
        TrackContinuity.Extend(path,raw,trial.Times);
        // Withhold only the ID. The dense capture must support the gap.
        path[missing]=path[missing] with {Objects=path[missing].Objects[1..]};
        if(variant=="assigned") path[missing]=path[missing] with {Additional=[raw[missing][0] with {Id=99}]};
        var replay=ObjectAttribution.ExploreBypasses(trial,Place,(_,_)=>path);
        var result=ObjectAttribution.Assess(replay,Place);
        Assert.Null(result.Cause);
        Assert.Equal(variant is "clear" or "copy",result.Bypass?.FullRecovery==true);
        if(variant=="clear")
        {
            Assert.Equal(0,result.Avoidance!.BypassAttempt);
            Assert.Null(result.Avoidance.ReorderedPath);
            var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(replay))!;
            Assert.Null(ObjectAttribution.Assess(saved,Place).Avoidance);
        }
        else Assert.Null(result.Avoidance);
    }

    [Theory]
    [InlineData("clear")]
    [InlineData("reverse")]
    [InlineData("drift")]
    [InlineData("no history")]
    [InlineData("unconfirmed")]
    [InlineData("assigned")]
    [InlineData("crossing")]
    [InlineData("missing")]
    public void ShrinkingBandConfirmsOnlyTheMeasuredInterval(string variant)
    {
        var t=Trial();
        var clear=t.Paths[1];
        var trial=t with {Paths=[t.Paths[0],clear,clear,clear]};
        var path=clear.Select(s=>s with {Objects=s.Objects.ToArray()}).ToArray();
        var raw=path.Select(_=>Array.Empty<ObjectTrack>()).ToArray();
        for(int i=0;i<=6;i++)
        {
            int height=37-4*i;
            var part=new ObjectTrack(0,1,25,20+2*i,4,height,4*height){Shape=65535};
            raw[i]=[part];
            path[i].Objects[0]=part with {Id=1,Samples=i+1};
        }
        TrackContinuity.Extend(path,raw,t.Times);
        for(int i=4;i<path.Length;i++) path[i]=path[i] with {Objects=path[i].Objects[1..]};
        if(variant=="reverse") raw[6][0]=raw[5][0];
        if(variant=="drift") raw[5][0]=raw[5][0] with {Y=32};
        if(variant=="no history") path[1].Objects[0]=path[1].Objects[0] with {Y=30};
        if(variant=="unconfirmed") raw[6][0]=raw[6][0] with {Detached=true};
        if(variant=="assigned") path[4]=path[4] with {Additional=[raw[4][0] with {Id=99}]};
        if(variant=="crossing") path[4].Objects[0]=path[4].Objects[0] with {X=10};
        if(variant=="missing") raw[4][0]=raw[4][0] with {Color=2};
        var replay=ObjectAttribution.ExploreBypasses(trial,Place,(_,_)=>path);
        var result=ObjectAttribution.Assess(replay,Place);
        Assert.Null(result.Cause);
        if(variant!="clear")
        {
            Assert.Null(result.Bypass);
            Assert.Null(result.Avoidance);
            return;
        }
        Assert.False(result.Bypass!.FullRecovery);
        Assert.Equal(10,result.Bypass.ThroughField);
        Assert.Equal(10,result.Avoidance!.ThroughField);
        Assert.True(result.Bypass.Clearance.MinimumGap>=1.25);
    }

    [Theory]
    [InlineData(0,ContactRelation.SharedObject)]
    [InlineData(1,ContactRelation.Unresolved)]
    [InlineData(2,ContactRelation.Unresolved)]
    [InlineData(3,ContactRelation.Unresolved)]
    [InlineData(4,ContactRelation.Unresolved)]
    [InlineData(5,ContactRelation.SeparateMotion)]
    public void DistinguishesCoupledAnimationFromRelativeTravel(int variant,ContactRelation expected)
    {
        var trial=Trial();
        // Both components go through reversible poses as the camera moves.
        // The short order is reversed. Arms 1 and 2 stay in the original pose.
        foreach(int arm in new[]{0,3})
        for(int i=0;i<trial.Times.Length;i++)
        {
            int time=trial.Times[i];
            if(time<6) continue;
            var frame=trial.Paths[arm][i];
            var parts=frame.Objects;
            int offset=2*time;
            bool extended=time<(arm==0 || variant==1 ? 14 : 18);
            if(variant==5) continue;
            parts[0]=Track(1,offset+(extended ? 24 : 20)) with {Width=extended ? 20 : 8};
            if(variant!=2) parts[1]=Track(2,offset+38) with {Width=extended ? 12 : 8};
            if(variant==3 && arm==3 && time==20)
                trial.Paths[arm][i]=frame with {Objects=parts[1..]};
            if(variant==4 && time==20) parts[1]=Track(2,offset+40);
        }
        var decision=ObjectAttribution.Assess(trial,Place);
        var motion=Assert.Single(decision.Motions);
        Assert.Equal(expected,motion.Relation);
        if(expected==ContactRelation.SharedObject)
        {
            Assert.Null(decision.Cause);
            Assert.Empty(decision.Original);
            Assert.Equal(2,motion.DistinctCycles);
            Assert.Equal("component animation",decision.Reason);
        }
        if(expected==ContactRelation.SeparateMotion) Assert.NotNull(decision.Cause);
    }

    [Theory]
    [InlineData(true,false,ContactRelation.SeparateMotion)]
    [InlineData(false,false,ContactRelation.Unresolved)]
    [InlineData(true,true,ContactRelation.Unresolved)]
    public void OnlyDistinctContinuousApproachesSurviveLaterOcclusion(bool distinct,bool gap,ContactRelation expected)
    {
        var trial=Trial();
        foreach(int arm in new[]{0,3})
        for(int i=0;i<trial.Times.Length;i++)
        {
            int time=trial.Times[i];
            var frame=trial.Paths[arm][i];
            int x=20+2*time+Math.Min(time,10);
            frame.Objects[0]=Track(1,x,distinct && arm==3 ? 23 : 20) with {Width=time>=10 ? 10 : 8};
            if(time==20 || gap && time==6 && arm==3)
                trial.Paths[arm][i]=frame with {Objects=frame.Objects[1..]};
        }
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(expected,Assert.Single(result.Motions).Relation);
    }

    [Theory]
    [InlineData(0,true)]
    [InlineData(1,false)]
    [InlineData(2,false)]
    [InlineData(3,false)]
    [InlineData(4,false)]
    [InlineData(5,true)]
    [InlineData(6,false)]
    [InlineData(7,false)]
    [InlineData(8,true)]
    public void SeparatedTravelIsIndependentOfLaterVisibility(int variant,bool independent)
    {
        var trial=Trial();
        for(int arm=0;arm<4;arm++)
        for(int i=0;i<trial.Times.Length;i++)
        {
            int time=trial.Times[i];
            bool hit=arm is 0 or 3;
            int camera=(hit ? 2 : 1)*time;
            var frame=trial.Paths[arm][i];
            int shift=hit ? time : -time/2;
            if(variant==1 || variant==3 && arm>=2) shift=time/2; // identical travel despite camera motion
            if(variant==4) shift=time==8 && hit ? 8 : 0; // one jump
            if(variant==6) shift=hit ? 2 : -1; // duplicate poses
            if(variant is 7 or 8) frame.Objects[1]=frame.Objects[1] with {Shape=(ushort)time};
            if(time>=10) shift=hit ? 12 : 0;
            int growth=variant==2 && !hit && time<10 ? 3*time : 0;
            frame.Objects[0]=Track(1,camera+20+shift) with {Width=8+growth,Shape=(ushort)(variant==7 ? time : 0)};
            if(variant==5)
                for(int n=0;n<frame.Objects.Length;n++)
                {
                    var o=frame.Objects[n];
                    frame.Objects[n]=o with {X=o.Y,Y=o.X,Width=o.Height,Height=o.Width};
                }
            if(time==20 || variant==3 && arm==1 && time==4)
                trial.Paths[arm][i]=frame with {Objects=frame.Objects[1..]};
        }
        if(variant==5)
            for(int n=0;n<trial.Origin.Length;n++)
            {
                var o=trial.Origin[n];
                trial.Origin[n]=o with {X=o.Y,Y=o.X,Width=o.Height,Height=o.Width};
            }
        var result=ObjectAttribution.Assess(trial,Place);
        var motion=Assert.Single(result.Motions);
        Assert.Equal(independent ? ContactRelation.SeparateMotion : ContactRelation.Unresolved,motion.Relation);
        if(independent)
        {
            var evidence=Assert.IsType<MotionDivergence>(motion.Divergence);
            Assert.Equal(variant==5,evidence.Vertical);
            if(variant==8) Assert.Equal(1,evidence.ReferenceId);
            Assert.True(evidence.EndField<10);
            Assert.True(motion.ClearPrefixSamples>=4);
            Assert.True(motion.PeakDivergenceAdvances>=3);
            Assert.True(evidence.EdgeSeparation>=6);
            Assert.All(motion.FirstMissingFields,t=>Assert.Equal(20,t));
        }
    }

    [Fact]
    public void AvoidancePlansRespectMacroLimitsAndMatchEveryHold()
    {
        for(int n=3;n<=60;n++)
        {
            var effect=Place with {First=Place.First with {Fields=n},Second=Place.Second with {Fields=n}};
            var times=ObjectAttribution.ObservationFields(n);
            EncounterSample[] Route(bool hit)=>times.Select(t=>new EncounterSample(
                [Track(1,t+(hit && t>=6 ? 32 : 20)),Track(2,t+38),Track(3,t+60),Track(4,t+80),Track(5,t+50,40)],
                [.1],hit && t>=10 ? .7 : .5)).ToArray();
            var clear=Route(false);
            var contact=Route(true);
            var trial=new AttributionTrial(Trial().Origin,times,[contact,clear,clear,clear]);
            var replay=ObjectAttribution.ExploreBypasses(trial,effect,(plan,marks)=>contact);
            Assert.InRange(replay.Bypasses.Length,1,4);
            foreach(var attempt in replay.Bypasses)
            {
                var plan=attempt.Plan;
                Assert.True(InputMacro.Valid(plan,new HashSet<string>{"a"},InputMacro.MaxSegments,times[^1]));
                Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
                Assert.Equal(n,plan.Where(s=>s.Held.Length>0).Sum(s=>s.Fields));
                Assert.Empty(plan[^1].Held);
                Assert.True(plan[^1].Fields>=n);
            }
        }
    }

    [Theory]
    [InlineData(false,true)]
    [InlineData(true,true)]
    [InlineData(false,false)]
    [InlineData(true,false)]
    public void AmbiguousMotionRequestsAnEarlierIndependentTrial(bool reversal,bool independent)
    {
        var origin=Trial().Origin;
        if(reversal) origin=origin[..2]; // no camera witnesses
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,origin,(plan,times)=>
        {
            int path=calls++;
            bool left=path%2==0;
            return times.Select(t=>
            {
                var objects=origin.ToArray();
                int shift=independent ? (left ? t : -t/2) : 0;
                if(t>=10) shift=left || reversal && path>=4 ? 12 : 0;
                objects[0]=objects[0] with {X=20+shift};
                if(!reversal && !left && t>=10) objects=objects[1..];
                double pace=left && t>=14 ? .7 : .5;
                if(reversal && path==2 && t==times[^1]) pace=.4;
                return new EncounterSample(objects,[.1],pace);
            }).ToArray();
        });
        var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(trial))!;
        var result=ObjectAttribution.Assess(saved,Place);
        Assert.Null(result.Cause);
        var pilot=Assert.IsType<ContactExperimentResult>(result.ExperimentResult);
        if(!independent)
        {
            Assert.Null(pilot.Retry);
            Assert.Equal(0,ObjectAttribution.EarlierDuration(result,5,12));
            return;
        }
        var retry=Assert.IsType<MotionRetry>(pilot.Retry);
        Assert.Equal(8,retry.DivergedThrough);
        Assert.Equal(10,retry.ContactField);
        Assert.Equal(14,retry.OnsetField);
        Assert.Equal(reversal ? 2 : 0,retry.SharedTouches);
        Assert.Equal(reversal ? 0 : 2,retry.LostAlternatives);
        Assert.Equal(reversal ? ExposureOutcome.Reversed : ExposureOutcome.ShortSupported,retry.Timing);
        Assert.Equal(13,ObjectAttribution.EarlierDuration(result,5,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result with {Cause=ObjectAttribution.Identify(Trial(),Place)},5,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result with {Exposure=null},5,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result with
        {
            ExperimentResult=pilot with {Retry=retry with {OnsetField=100}}
        },5,12));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void MovingCameraLayersRequireThreeUnanimousResponseBounds(int fault)
    {
        var t=Trial();
        var origin=new[]{Track(1,20),Track(2,70)}.Concat(Enumerable.Range(0,5)
            .Select(i=>Track(i+3,100+20*i,44))).ToArray();
        for(int p=0;p<4;p++)
        for(int i=0;i<t.Times.Length;i++)
        {
            bool hit=p is 0 or 3;
            var objects=origin.ToArray();
            if(hit)
            {
                objects[0]=Track(1,i==0 ? 40 : i==1 ? 50 : 64);
                for(int n=2;n<objects.Length;n++)
                {
                    int shift=(n-4)*(i==1 ? -2 : 2);
                    if(fault==1 && i==0 && n==6) shift=25;
                    if(fault==2 && i==2 && n==6) shift=40;
                    objects[n]=objects[n] with {X=objects[n].X+shift};
                }
            }
            if(fault==3 && i==0) objects=objects[..6];
            t.Paths[p][i]=t.Paths[p][i] with {Objects=objects};
        }
        var result=ObjectAttribution.Assess(t with {Origin=origin},Place);
        Assert.Equal(fault==0 ? 1 : 0,result.PrimaryEvidence!.BoundedCameraResponses);
        if(fault==0) Assert.Equal(1,result.Cause!.Responder.Id);
        else Assert.Null(result.Cause);
    }

    [Fact]
    public void DenseApproachCoversEveryDeadlineAndKeepsTheRecoveryHorizon()
    {
        for(int duration=3;duration<=60;duration++)
        {
            var fields=ObjectAttribution.ObservationFields(duration);
            var deadlines=EncounterProbe.Deadlines(duration);
            Assert.All(deadlines,f=>Assert.Contains(f,fields));
            Assert.Equal(deadlines[^1],fields[^1]);
            Assert.All(fields.Prepend(0).Zip(fields),(pair)=>Assert.InRange(pair.Second-pair.First,1,2));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedApproachStopsAtMissingMeasurements(bool missing)
    {
        var origin=Trial().Origin;
        var trial=ObjectAttribution.Experiment(Place,origin,(plan,times)=>
        {
            bool stay=plan[0].Held.Contains("a");
            return times.Select(t=>
            {
                var objects=origin.ToArray();
                if(t>=6 && (stay || t<10)) objects[0]=objects[0] with {X=32};
                if(missing && t==4) objects=objects[1..];
                return new EncounterSample(objects,[.1],stay && t>=12 ? .7 : .5);
            }).ToArray();
        });
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        var pilot=Assert.IsType<ContactExperimentResult>(result.ExperimentResult);
        var start=Assert.IsType<ApproachStart>(pilot.Approach);
        Assert.Equal(8,start.PreviousField);
        Assert.Equal(!missing,start.Moved);
        if(!missing)
        {
            Assert.Equal(4,start.StartField);
            Assert.True(pilot.StartingGap>=1.25);
            Assert.All(pilot.Observations,o=>Assert.Equal(6,o.FirstTouchField));
            Assert.Equal("both touched",pilot.WideGeometry);
        }
        int samples=0;
        var extra=ObjectAttribution.ExploreBypasses(trial,Place,(plan,times)=>
        {
            samples++;
            return times.Select(t=>new EncounterSample(origin,[.1],.5)).ToArray();
        });
        Assert.Equal(missing ? 0 : 1,samples);
        var measured=ObjectAttribution.Assess(extra,Place);
        Assert.Equal(!missing,measured.Bypass?.FullRecovery==true);
        Assert.Null(measured.Cause);
        Assert.Equal(17,ObjectAttribution.EarlierDuration(result,5,12));
        Assert.Equal(60,ObjectAttribution.EarlierDuration(result,52,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result,0,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result with {ExperimentResult=null},5,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result,61,12));
        Assert.Equal(0,ObjectAttribution.EarlierDuration(result with {Exposure=null},5,12));
    }

    [Fact]
    public void DifferentReleaseTimesCanGuidePracticeButDoNotProveFreshImpact()
    {
        var origin=Trial().Origin;
        origin[0]=origin[0] with {X=32};
        var trial=ObjectAttribution.Experiment(Place,origin,(plan,times)=>
        {
            bool stay=plan[0].Held.Contains("a");
            return times.Select(t=>
            {
                var objects=origin.ToArray();
                if(!stay && t>=6) objects[0]=objects[0] with {X=20};
                return new EncounterSample(objects,[.1],stay && t>=10 ? .7 : .5);
            }).ToArray();
        });
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        Assert.Equal("different release",Assert.Single(result.PrimaryEvidence!.ExploratoryContacts).Reason);
        Assert.Equal("already close at anchor",result.ExperimentResult!.WideGeometry);
        Assert.False(result.ExperimentResult.Approach!.Moved);
    }

    [Fact]
    public void IsolatesOriginallyUnmeasuredBypassUsingTwoMatchedWindows()
    {
        var trial=Targeted();
        Assert.Null(ObjectAttribution.Identify(trial with {FollowUp=null},Place));
        var follow=Assert.IsType<ContactExperiment>(trial.FollowUp);
        Assert.Equal(6,follow.Field);
        for(int p=0;p<4;p+=2)
        {
            int Exposure(int index,string control)=>follow.Plans[index]
                .Where(s=>s.Held.Contains(control)).Sum(s=>s.Fields);
            foreach(string control in new[]{"a","b"}) Assert.Equal(Exposure(p,control),Exposure(p+1,control));
        }
        var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(trial))!;
        var result=ObjectAttribution.Assess(saved,Place);
        Assert.True(result.Cause!=null,result.ExperimentResult?.Reason);
        Assert.Equal(new[]{6,0,8,0},result.ExperimentResult!.Observations.Select(o=>o.FirstTouchField));
        Assert.All(result.ExperimentResult.Observations,o=>Assert.Equal(0,o.FirstMissingField));
        Assert.Equal(2,result.Cause.Target.Id);
        Assert.Equal(1,result.Cause.Responder.Id);
        Assert.Equal(6,result.Cause.ContactField);
        Assert.Equal(8,result.Cause.ReorderedContactField);
        Assert.True(EncounterMemory.Valid(Place with {Cause=result.Cause,Exposure=result.Exposure}));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void RejectsCopiedReversedBlindDivergentOrConfoundedExperiments(int fault)
    {
        var result=ObjectAttribution.Assess(Targeted(fault),Place);
        Assert.NotNull(result.ExperimentResult);
        Assert.Null(result.Cause);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MatchesLateArrivalsOnlyDuringAnIdenticalApproach(bool same)
    {
        var trial=Targeted();
        var arrival=trial.Origin[1];
        trial=trial with {Origin=trial.Origin.Where(o=>o!=arrival).ToArray()};
        foreach(var path in trial.Paths.Concat(trial.FollowUp!.Paths))
        for(int i=0;i<2;i++)
        {
            var objects=trial.Origin.ToList();
            int x=!same && trial.FollowUp.Paths.Contains(path) ? 39 : 38;
            objects.Insert(1,arrival with {Samples=i+1,X=x});
            path[i]=path[i] with {Objects=objects.ToArray()};
        }
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(same,result.Cause!=null);
        if(!same) Assert.Equal("unverified identity across experiments",result.ExperimentResult!.Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void FollowUpMeasuresUniqueArrivalsWithoutPromotingLocalIds(int fault)
    {
        var trial=Targeted();
        var arrival=trial.Origin[1];
        trial=trial with {Origin=trial.Origin.Where(o=>o!=arrival).ToArray()};
        var paths=trial.Paths.Concat(trial.FollowUp!.Paths).ToArray();
        for(int p=0;p<paths.Length;p++)
        {
            var path=paths[p];
            int local=p<4 ? arrival.Id : 100+p;
            for(int i=0;i<path.Length;i++)
            {
                var parts=path[i].Objects.Select(o=>o.Id==arrival.Id ? o with {Id=local} : o).ToArray();
                if(i<2)
                {
                    // A bystander diverges before the target arrives. Each
                    // intervention also gives the target its own local ID.
                    parts=trial.Origin.Append(arrival with {Id=local,Samples=i+1}).ToArray();
                    parts[2]=parts[2] with {X=parts[2].X+p};
                    if(p==7 && i==0)
                    {
                        if(fault==1) parts[^1]=parts[^1] with {Shape=1};
                        if(fault==2) parts=[..parts,parts[^1] with {Id=200}];
                        if(fault==3) parts[^1]=parts[^1] with {Id=201};
                        if(fault==4) path[i]=path[i] with {Pace=.3};
                    }
                }
                if(fault==5 && p==7 && i==3)
                    parts=parts.Where(o=>o.Id!=local).Append(arrival).ToArray();
                path[i]=path[i] with {Objects=parts};
            }
        }
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        var observations=Assert.IsType<ContactExperimentResult>(result.ExperimentResult).Observations;
        if(fault is >=1 and <=4) Assert.Empty(observations);
        else
        {
            Assert.Equal(new[]{6,0,8,0},observations.Select(o=>o.FirstTouchField));
            Assert.Equal(fault==5 ? 8 : 0,observations[3].FirstMissingField);
        }
    }

    [Theory]
    [InlineData(.3,true)]
    [InlineData(.7,false)]
    [InlineData(.5,false)]
    public void SeparatesContactMeasurementsFromHarmfulOrFlatOutcomes(double pace,bool supported)
    {
        var trial=Targeted();
        var effect=Place with {MeanGain=-Place.MeanGain,Immediate=-Place.Immediate,Recovery=-Place.Recovery};
        foreach(var path in trial.Paths.Concat(trial.FollowUp!.Paths))
        for(int i=0;i<path.Length;i++)
            if(path[i].Pace>.5) path[i]=path[i] with {Pace=trial.Paths.Contains(path) ? .3 : pace};
        var result=ObjectAttribution.Assess(trial,effect);
        Assert.Equal(supported,result.Cause!=null);
        var evidence=result.ExperimentResult!;
        Assert.Equal(6,evidence.Observations[0].FirstTouchField);
        Assert.Equal(0,evidence.Observations[1].FirstTouchField);
        Assert.Equal(0,evidence.Observations[1].FirstMissingField);
        Assert.Equal(Math.Sign(pace-.5),Math.Sign(evidence.NarrowGain!.Value));
        if(supported) Assert.True(result.Cause!.ContactGain<0);
    }

    [Fact]
    public void EarlyContactDuringLongHoldSplitsReleaseWithoutChangingDeadlines()
    {
        var place=Place with {First=Place.First with {Fields=60},Second=Place.Second with {Fields=60}};
        var data=Trial();
        int calls=0;
        var trial=ObjectAttribution.Experiment(place,data.Origin,(plan,times)=>
        {
            int path=calls++%2;
            Assert.Equal(180,times[^1]);
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            Assert.True(InputMacro.Valid(plan,new HashSet<string>{"a","b"},InputMacro.MaxSegments,times[^1]));
            return times.Select(t=>
            {
                var sample=data.Paths[path][Math.Min(t/2-1,data.Paths[path].Length-1)];
                return path==1 && t==8 ? sample with {Objects=sample.Objects[1..]} : sample;
            }).ToArray();
        });
        Assert.Equal(8,calls);
        Assert.All(trial.FollowUp!.Plans,plan=>
        {
            Assert.Equal(6,plan.TakeWhile(s=>s.Held.Length!=0).Sum(s=>s.Fields));
            Assert.Equal(new[]{120,54},plan.Where(s=>s.Held.Length==0).Select(s=>s.Fields));
        });
        Assert.Null(ObjectAttribution.Identify(trial,place));
    }

    // The initial paired pulses both touch and have no differential
    // response. A longer pulse can miss, optionally only after a coast.
    static AttributionTrial Adaptive(bool needsCoast,bool never=false,CancellationTokenSource? cancel=null)
    {
        var data=Trial();
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,data.Origin,(plan,times)=>
        {
            int path=calls++;
            if(path<4)
            {
                var original=data.Paths[path%2].ToArray();
                if(path%2==1) original[3]=original[3] with {Objects=original[3].Objects[1..]};
                return original;
            }
            if(path==8) cancel?.Cancel();
            Assert.True(InputMacro.Valid(plan,new HashSet<string>{"a","b"},InputMacro.MaxSegments,times[^1]));
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            var pulse=plan.Where(s=>s.Held.Length>0).TakeLast(2).First();
            bool coast=plan.SkipLast(1).Any(s=>s.Held.Length==0);
            bool separates=!never && pulse.Fields>3 && (!needsCoast || coast);
            bool hit=!separates || pulse.Held[0]=="a";
            return times.Select(t=>
            {
                var objects=data.Origin.ToArray();
                if(hit && t>=(pulse.Fields>=7 ? 8 : 6)) objects[0]=objects[0] with {X=32};
                return new EncounterSample(objects,[.1],hit && t>=10 ? .7 : .5);
            }).ToArray();
        },cancel?.Token??default);
        Assert.Equal(needsCoast || never ? 16 : 12,calls);
        return trial;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AdaptsAfterWeakSharedContactsAndConfirmsOnTwoWindows(bool coast)
    {
        var trial=Adaptive(coast);
        var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(trial))!;
        var decision=ObjectAttribution.Assess(saved,Place);
        Assert.Equal(2,decision.Cause!.Target.Id);
        var initial=decision.ExperimentResult!;
        Assert.Equal(0,initial.NarrowGain);
        Assert.Equal(coast ? 2 : 1,initial.Refinements.Length);
        var last=initial.Refinements[^1];
        Assert.Equal("supported",last.Reason);
        Assert.True(last.NarrowGain>=.015 && last.WideGain>=.015);
        foreach(int i in new[]{1,3})
        {
            var bypass=last.Observations[i];
            Assert.Equal(0,bypass.FirstMissingField);
            Assert.True(bypass.MinimumGap>=1.25);
        }
        foreach(var round in saved.FollowUp!.Refinements)
        for(int p=0;p<4;p+=2)
        foreach(string key in new[]{"a","b",""})
        {
            int Duration(int index)=>round.Plans[index].Where(s=>(s.Held.FirstOrDefault()??"")==key).Sum(s=>s.Fields);
            Assert.Equal(Duration(p),Duration(p+1));
        }
    }

    [Fact]
    public void BoundedAdaptiveSearchRejectsTamperedSchedulesAndHonoursCancellation()
    {
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>Adaptive(false,cancel:cancel));
        Assert.Null(ObjectAttribution.Identify(Adaptive(false,true),Place));
        var trial=Adaptive(true);
        var plan=trial.FollowUp!.Refinements[1].Plans[0];
        plan[0]=plan[0] with {Fields=plan[0].Fields+1};
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        Assert.Equal("invalid intervention",result.ExperimentResult!.Refinements[^1].Reason);
    }

    static AttributionTrial Paired(bool single=false,CancellationTokenSource? cancel=null)
    {
        var data=Trial();
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,data.Origin,(plan,times)=>
        {
            int path=calls++;
            if(path<4)
            {
                var original=data.Paths[path%2].ToArray();
                if(path%2==1) original[3]=original[3] with {Objects=original[3].Objects[1..]};
                return original;
            }
            if(path==16) cancel?.Cancel();
            Assert.True(InputMacro.Valid(plan,new HashSet<string>{"a","b"},InputMacro.MaxSegments,times[^1]));
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            // Shared contacts until a coast separates the paths. The old
            // comparison then loses the approaching component. Moving the
            // whole contact pulse to the front restores the measurement.
            bool probe=path>=16;
            int duration=plan.Where(s=>s.Held.Contains("a")).Sum(s=>s.Fields);
            bool hit=path<12 || probe && plan[0].Held.Contains("a") && plan[0].Fields==duration;
            bool lost=!probe && path>=12 && (path%2==0 || single && path==15);
            return times.Select(t=>
            {
                var objects=data.Origin.ToArray();
                if(hit && t>=(duration>=7 ? 8 : 6)) objects[0]=objects[0] with {X=32};
                if(lost && t>=6) objects=objects[1..];
                return new EncounterSample(objects,[.1],hit && t>=10 ? .7 : .5);
            }).ToArray();
        },cancel?.Token??default);
        Assert.Equal(16+trial.FollowUp!.Probes.Length,calls);
        return trial;
    }

    // Two objects normally meet the responder at once. A brief initial
    // release shifts the endpoint just enough to touch only the first.
    static AttributionTrial Crowded(bool loseAlternative=false,bool oneExposure=false,
        CancellationTokenSource? cancel=null)
    {
        var data=Trial(competing:true);
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,data.Origin,(plan,times)=>
        {
            int path=calls++;
            if(path<4)
            {
                var original=data.Paths[path%2].ToArray();
                if(path%2==1) original[3]=original[3] with {Objects=original[3].Objects[1..]};
                return original;
            }
            Assert.True(InputMacro.Valid(plan,new HashSet<string>{"a","b"},InputMacro.MaxSegments,times[^1]));
            Assert.Equal(times[^1],plan.Sum(s=>s.Fields));
            int duration=plan.Where(s=>s.Held.Contains("a")).Sum(s=>s.Fields);
            bool both=path<12 || path>=16 && plan[0].Held.Contains("a") && plan[0].Fields==duration;
            bool single=path>=16 && plan[0].Held.Length==0 && plan[0].Fields<=2 && (!oneExposure || duration<7);
            if(single) cancel?.Cancel();
            return times.Select(t=>
            {
                var objects=data.Origin.ToArray();
                bool near=t>=(duration>=7 ? 8 : 6);
                objects[2]=objects[2] with {X=t==2 ? 56 : near ? (both ? 39 : 42) : (both ? 49 : 55)};
                if(near && (both || single)) objects[0]=objects[0] with {X=both ? 32 : 31};
                if(path is 12 or 14 && t>=6) objects=objects[1..];
                if(loseAlternative && single && near) objects=objects.Where(o=>o.Id!=3).ToArray();
                return new EncounterSample(objects,[.1],(both || single) && t>=10 ? .7 : .5);
            }).ToArray();
        },cancel?.Token??default);
        var run=trial.FollowUp!;
        Assert.InRange(run.Isolation.Length,1,8);
        Assert.Equal(16+run.Probes.Length+run.Isolation.Length,calls);
        return trial;
    }

    [Fact]
    public void IsolatesOneContactWhileControllingForTheOther()
    {
        var trial=Crowded();
        var run=trial.FollowUp!;
        var plans=run.Plans.Concat(run.Refinements.SelectMany(r=>r.Plans)).ToArray();
        foreach(var probe in run.Isolation)
        foreach(string key in new[]{"a","b",""})
        {
            int Duration(InputSegment[] plan)=>plan.Where(s=>(s.Held.FirstOrDefault()??"")==key).Sum(s=>s.Fields);
            Assert.Equal(Duration(plans[probe.Bypass]),Duration(probe.Plan));
        }
        var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(trial))!;
        var result=ObjectAttribution.Assess(saved,Place);
        Assert.True(result.Cause!=null,result.Reason);
        Assert.Equal(2,result.Cause.Target.Id);
        var matches=result.ExperimentResult!.Comparisons.Where(c=>c.Match!=null).ToArray();
        Assert.Equal(2,matches.DistinctBy(c=>c.Bypass).Count());
        Assert.All(matches,c=>
        {
            Assert.True(c.Changed==1 && c.HeldConstant==1 && c.Unknown==0);
            Assert.Contains(c.Interactions,e=>e.SecondId==2 && e.Outcome=="changed");
            Assert.Contains(c.Interactions,e=>e.SecondId==3 && e.Outcome=="constant");
        });
    }

    [Fact]
    public void MissingCompetitorsAndRepeatedVariantsCannotSupportIsolation()
    {
        var blind=ObjectAttribution.Assess(Crowded(loseAlternative:true),Place);
        Assert.Null(blind.Cause);
        Assert.Contains(blind.ExperimentResult!.Comparisons,c=>c.Unknown!=0 &&
            c.Interactions.Any(e=>e.SecondId==3 && e.Outcome=="lost measurement"));
        Assert.Null(ObjectAttribution.Identify(Crowded(oneExposure:true),Place));
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>Crowded(cancel:cancel));
        var trial=Crowded();
        var plan=trial.FollowUp!.Isolation[0].Plan;
        plan[0]=plan[0] with {Fields=plan[0].Fields+1};
        Assert.Equal("invalid isolation intervention",ObjectAttribution.Assess(trial,Place).Reason);
    }

    [Fact]
    public void FreezesMeasuredBypassesAndSearchesOnlyEqualExposureContactArms()
    {
        var trial=Paired();
        var run=trial.FollowUp!;
        Assert.InRange(run.Probes.Length,2,8);
        var plans=run.Plans.Concat(run.Refinements.SelectMany(r=>r.Plans)).ToArray();
        string Key(InputSegment[] plan)=>string.Concat(plan.SelectMany(s=>
            Enumerable.Repeat(s.Held.FirstOrDefault()??"-",s.Fields)));
        var seen=plans.Select(Key).ToHashSet();
        foreach(var probe in run.Probes)
        {
            Assert.Contains(probe.Bypass,new[]{9,11});
            Assert.True(seen.Add(Key(probe.Plan)));
            Assert.Equal(Key(plans[probe.Bypass]).Order(),Key(probe.Plan).Order());
        }
        var saved=JsonSerializer.Deserialize<AttributionTrial>(JsonSerializer.Serialize(trial))!;
        var decision=ObjectAttribution.Assess(saved,Place);
        Assert.True(decision.Cause!=null,decision.Reason);
        Assert.Equal(2,decision.Cause.Target.Id);
        Assert.Equal("supported",decision.ExperimentResult!.Confirmation!.Reason);
        Assert.Equal(2,decision.ExperimentResult.Pairs.Where(p=>p.Match!=null).DistinctBy(p=>p.Bypass).Count());
    }

    [Fact]
    public void OneBypassCannotReplicateItselfAndSavedReferencesMustBeVerified()
    {
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>Paired(cancel:cancel));
        var one=ObjectAttribution.Assess(Paired(true),Place);
        Assert.Null(one.Cause);
        Assert.Equal("unreplicated paired intervention",one.Reason);
        var trial=Paired();
        var probes=trial.FollowUp!.Probes;
        probes[0]=probes[0] with {Bypass=0};
        Assert.Equal("invalid paired intervention",ObjectAttribution.Assess(trial,Place).Reason);
        Assert.Null(ObjectAttribution.Identify(trial,Place));
    }

    [Fact]
    public void PairedConfirmationKeepsTheWholeObjectAndItsRawHits()
    {
        var t=Paired();
        var run=t.FollowUp!;
        ObjectTrack[] Parts(ObjectTrack[] source,bool active)
        {
            var body=source.Single(o=>o.Id==2) with {Area=active ? 19 : 20};
            var part=body with {Id=8,Color=8,Width=6,Height=4,Area=active ? 16 : 15};
            return [..source.Select(o=>o.Id==2 ? body : o),part];
        }
        foreach(var path in t.Paths.Concat(run.Paths).Concat(run.Refinements.SelectMany(r=>r.Paths))
                    .Concat(run.Probes.Select(p=>p.Path)))
        {
            var probe=run.Probes.FirstOrDefault(p=>p.Path==path);
            int end=probe==null ? 4 : probe.Bypass==9 ? 8 : 10;
            for(int i=0;i<path.Length;i++)
                path[i]=path[i] with {Objects=Parts(path[i].Objects,t.Times[i]<end)};
        }
        var decision=ObjectAttribution.Assess(t with {Origin=Parts(t.Origin,false)},Place);
        Assert.True(decision.Cause!=null,decision.Reason);
        Assert.Equal(8,Assert.Single(decision.Cause.Components!.Additional).Id);
        Assert.Equal(2,decision.ExperimentResult!.Confirmation!.NarrowContacts.Length);
        Assert.Equal(2,decision.ExperimentResult.Confirmation.WideContacts.Length);
    }

    [Fact]
    public void ConflictingContactResponsesAndLostSavedBypassesVetoPromotion()
    {
        var trial=Paired();
        var run=trial.FollowUp!;
        var decision=ObjectAttribution.Assess(trial,Place);
        int matched=Array.FindIndex(decision.ExperimentResult!.Pairs,p=>p.Match!=null);
        var path=run.Probes[matched].Path;
        for(int i=0;i<path.Length;i++)
            if(path[i].Pace>.5) path[i]=path[i] with {Pace=.3};
        var conflict=ObjectAttribution.Assess(trial,Place);
        Assert.Null(conflict.Cause);
        Assert.Equal("conflicting paired interventions",conflict.Reason);

        var changed=Paired();
        var bypass=changed.FollowUp!.Refinements[1].Paths[1];
        bypass[3]=bypass[3] with {Objects=bypass[3].Objects[1..]};
        Assert.Null(ObjectAttribution.Identify(changed,Place));
    }

    [Fact]
    public void RechecksExperimentDesignAndCancellation()
    {
        using var cancel=new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(()=>Targeted(cancel:cancel));
        var trial=Targeted();
        var plan=trial.FollowUp!.Plans[0];
        plan[0]=plan[0] with {Fields=9};
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        Assert.Equal("invalid intervention",result.ExperimentResult!.Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CameraLayersMustAgreeOnWhichObjectResponded(int fault)
    {
        var trial=Trial();
        for(int p=0;p<4;p++)
        for(int i=0;i<trial.Times.Length;i++)
        {
            bool hit=p==0 || p==3;
            var frame=trial.Paths[p][i];
            int t=trial.Times[i];
            int[] shifts=[0,0,-3,0,fault==1 ? 11 : 3];
            if(fault==2 && t==4) shifts[4]=8;
            trial.Paths[p][i]=frame with {Objects=frame.Objects.Select((o,j)=>
                o with {X=o.X+(hit ? shifts[j]-t : 0)}).ToArray()};
        }
        var decision=ObjectAttribution.Assess(trial,Place);
        if(fault==0)
        {
            Assert.Equal(1,decision.Cause!.Responder.Id);
            Assert.Equal(1,decision.PrimaryEvidence!.ResponseAcrossLayers);
        }
        else Assert.Null(decision.Cause);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void DelayedClearanceRequiresRawSeparationAndAReturningTrack(int fault)
    {
        var trial=Trial();
        var path=trial.Paths[1];
        int k=Array.IndexOf(trial.Times,10);
        path[k]=path[k] with {Objects=path[k].Objects[1..]};
        if(fault!=1) path[k+1].Objects[0]=path[k+1].Objects[0] with {Samples=5};
        var raw=path.Select(_=>Array.Empty<ObjectTrack>()).ToArray();
        var part=Track(1,25) with {Id=0,Samples=1};
        if(fault!=2) raw[k]=[part];
        if(fault==4) path[k+1].Objects[1]=path[k+1].Objects[1] with {X=34};
        if(fault==5) path[k]=path[k] with {Objects=[..path[k].Objects,part with {Id=92}]};
        if(fault==3) raw[k]=[part,part with {X=36,Width=14}];
        TrackContinuity.Extend(path,raw,trial.Times);
        Assert.Empty(path[k].Additional);
        var decision=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(fault==0,decision.Cause!=null);
        Assert.Equal(fault==0 ? 1 : 0,decision.PrimaryEvidence!.ExtendedClearance);
    }

    [Fact]
    public void FollowsComponentsFromPixelsWithAnIdenticallyColouredDistractor()
    {
        static int[] Frame(int x)
        {
            var pixels=new int[96*64];
            foreach(var (left,colour) in new[]{(x,1),(40,2),(62,2),(80,3)})
                for(int y=20;y<26;y++) Array.Fill(pixels,colour,y*96+left,8);
            return pixels;
        }
        var start=VisualMemory.Empty.Observe(Frame(20),96).Observe(Frame(20),96);
        var trial=ObjectAttribution.Experiment(Place,start.Objects,(plan,times)=>
        {
            var view=start;
            bool approach=plan[0].Held[0]=="a";
            return times.Select(t=>
            {
                view=view.Observe(Frame(20+(approach ? Math.Min(t*2,12) : 0)),96);
                return new EncounterSample(view.Objects,[.1],approach && t>=10 ? .7 : .5);
            }).ToArray();
        });
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.True(result.Cause!=null,result.Reason);
        Assert.Equal(43,result.Cause.Target.X);
        Assert.Equal(2,result.Cause.Target.Color);
        Assert.Equal(1,result.Cause.Responder.Color);
        Assert.Equal(6,result.Cause.ReorderedContactField);
        Assert.Equal(10,result.Cause.ReorderedOnsetField);
    }

    static AttributionTrial GroupTrial(int spacing=0)
    {
        var trial=Trial();
        ObjectTrack Part(ObjectTrack root)=>Track(8,root.X+spacing,27);
        var root=trial.Origin[1];
        trial=trial with {Origin=[..trial.Origin,Part(root)],
            OriginGroups=[new(root.Id,[root,Part(root)],2)]};
        for(int p=0;p<4;p++)
        for(int i=0;i<trial.Times.Length;i++)
        {
            var frame=trial.Paths[p][i];
            var target=frame.Objects[1];
            if(p==3 || spacing!=0) frame.Objects[0]=frame.Objects[0] with {Y=27};
            trial.Paths[p][i]=frame with {Objects=[..frame.Objects,Part(target)],
                Groups=[new(target.Id,[target,Part(target)],i+3)]};
        }
        return trial;
    }

    [Fact]
    public void RepeatedContactsMayTouchDifferentMembersOfTheSameObject()
    {
        var trial=GroupTrial();
        var result=ObjectAttribution.Assess(trial,Place);
        var cause=Assert.IsType<ObjectCause>(result.Cause);
        Assert.Equal(2,cause.Target.Id);
        Assert.Equal(2,cause.Group!.TargetHit);
        Assert.Equal(8,cause.Group.ReorderedTargetHit);
        Assert.Equal(1,cause.Group.ResponderHit);
        Assert.Equal(4,result.PrimaryEvidence!.GroupedPairs);
        Assert.Single(result.Original);
        var saved=JsonSerializer.Deserialize<ObjectCause>(JsonSerializer.Serialize(cause))!;
        Assert.True(ObjectAttribution.Valid(saved,trial.Times[^1]));
        Assert.False(ObjectAttribution.Valid(saved with {Group=saved.Group! with {TargetHit=99}},trial.Times[^1]));

        // Without shared evidence these are two unrelated contacts.
        Assert.Null(ObjectAttribution.Identify(trial with {OriginGroups=[]},Place));
    }

    static AttributionTrial Dissolved()
    {
        var trial=GroupTrial();
        foreach(var path in trial.Paths)
        for(int i=0;i<path.Length;i++)
            path[i]=path[i] with {Groups=[],Objects=path[i].Objects.Reverse().ToArray()};
        return trial;
    }

    [Fact]
    public void MeasuredMembersCanExcludeContactAfterDissolutionButCannotProveIt()
    {
        var trial=Dissolved();
        var result=ObjectAttribution.Assess(trial,Place);
        var stats=result.PrimaryEvidence!;
        Assert.Equal(4,stats.GroupedPairs);
        Assert.Equal(3,stats.ClearedByMembers);
        Assert.Equal(1,stats.GroupedLostTrack);
        Assert.Null(result.Cause);
        Assert.Empty(result.Original);
    }

    [Fact]
    public void ClearanceRequiresEveryOriginalIdentityOnBothPaths()
    {
        var trial=Dissolved();
        var frame=trial.Paths[1][2];
        var member=frame.Objects.Single(o=>o.Id==8);
        trial.Paths[1][2]=frame with {Objects=frame.Objects.Where(o=>o.Id!=8).ToArray(),
            Additional=[member with {Id=92}]};
        Assert.Equal(0,ObjectAttribution.Assess(trial,Place).PrimaryEvidence!.ClearedByMembers);
        trial.Paths[1][2]=trial.Paths[1][2] with {Additional=[member]};
        Assert.Equal(3,ObjectAttribution.Assess(trial,Place).PrimaryEvidence!.ClearedByMembers);
    }

    [Fact]
    public void ClearanceSweepsBetweenSamplesAndCoversUnassignedSplitPieces()
    {
        var trial=Dissolved();
        var frame=trial.Paths[1][2];
        var target=frame.Objects.Single(o=>o.Id==2);
        var other=frame.Objects.Single(o=>o.Id==3);
        var fragment=target with {Id=0,X=other.X-5};
        trial.Paths[1][2]=frame with {Groups=[new ObjectGroup(2,[target,fragment],1){SplitFrom=target}]};
        Assert.Equal(2,ObjectAttribution.Assess(trial,Place).PrimaryEvidence!.ClearedByMembers);
        trial.Paths[1][2]=frame with {Objects=frame.Objects.Select(o=>o.Id==3 ?
            o with {X=target.X-16} : o).ToArray()};
        Assert.Equal(2,ObjectAttribution.Assess(trial,Place).PrimaryEvidence!.ClearedByMembers);
    }

    [Fact]
    public void AVisiblePartCanVetoRecoveryWhileAnotherIsMissing()
    {
        var trial=GroupTrial();
        var frame=trial.Paths[0][0];
        frame.Objects[0]=frame.Objects[0] with {X=frame.Objects[1].X-6};
        trial.Paths[0][0]=frame with {Objects=frame.Objects[..^1]};
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.True(result.PrimaryEvidence!.PossibleContactDuringGap>0);
        Assert.True(result.PrimaryEvidence.GroupedLostTrack>0);
        Assert.Null(result.Cause);
    }

    [Fact]
    public void AnEmptyCornerOfAGroupCannotMakeContact()
    {
        var trial=GroupTrial(8);
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.True(result.PrimaryEvidence!.GroupedPairs>0);
        Assert.Empty(result.Original);
        Assert.Empty(result.Reordered);
        Assert.Null(result.Cause);
    }

    [Fact]
    public void EveryMemberMustClearTheBypassAndRemainMeasured()
    {
        var trial=GroupTrial();
        int i=Array.IndexOf(trial.Times,8);
        var bypass=trial.Paths[1][i];
        bypass.Objects[0]=bypass.Objects[0] with {X=bypass.Objects[1].X-6,Y=27};
        Assert.Null(ObjectAttribution.Identify(trial,Place));

        trial=GroupTrial();
        bypass=trial.Paths[1][i];
        trial.Paths[1][i]=bypass with {Objects=bypass.Objects[..^1]};
        Assert.Null(ObjectAttribution.Identify(trial,Place));

        trial=GroupTrial();
        var step=trial.Paths[3][Array.IndexOf(trial.Times,6)];
        step.Groups[0]=step.Groups[0] with {Missing=1};
        Assert.Null(ObjectAttribution.Identify(trial,Place));
    }

    [Fact]
    public void RejectsDisagreementBetweenExperiments()
    {
        var t=Trial();
        t.Paths[3]=Trial(false).Paths[3];
        Assert.Equal("inconsistent attribution",ObjectAttribution.Assess(t,Place).Reason);
        t=Trial();
        t.Paths[0][0]=t.Paths[0][0] with {Objects=[..t.Origin,t.Origin[0]]};
        Assert.Equal("duplicate identity",ObjectAttribution.Assess(t,Place).Reason);
    }

    [Fact]
    public void ChecksFastPassesOnBothRoutesBetweenObservations()
    {
        var t=Trial();
        void Cross(int path,int index)
        {
            var step=t.Paths[path][index];
            var objects=step.Objects;
            objects[0]=objects[0] with {X=objects[1].X+12};
        }
        foreach(int path in new[]{0,3})
            for(int i=0;i<t.Times.Length;i++)
                if(t.Times[i]>=6) Cross(path,i);
        Assert.Equal(2,ObjectAttribution.Identify(t,Place)!.Target.Id);
        Cross(1,Array.IndexOf(t.Times,8));
        Assert.Null(ObjectAttribution.Identify(t,Place));
    }

    [Fact]
    public void UsesSharedVisualLatencyButNeverMatchesNewIdsAfterDivergence()
    {
        var trial=Trial();
        trial=trial with {Origin=trial.Origin.Where(o=>o.Id!=2).ToArray()};
        for(int p=0;p<4;p++)
        for(int i=0;i<2;i++)
            trial.Paths[p][i]=trial.Paths[p][i] with {Objects=Trial().Origin};
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(4,result.AnchorField);
        Assert.Equal(2,result.Cause!.Target.Id);
        var first=trial.Paths[3][0];
        trial.Paths[3][0]=first with {Objects=[..first.Objects,Track(8,90)]};
        Assert.Null(ObjectAttribution.Identify(trial,Place));
    }

    [Fact]
    public void RescalesTheMotionPredictionWithoutMutatingTheLiveTracker()
    {
        var view=new VisualMemory([],[Track(1,20) with {Dx=30,Dy=-10}],2);
        var dense=view.AtInterval(20,2);
        Assert.Equal(3,dense.Objects[0].Dx);
        Assert.Equal(-1,dense.Objects[0].Dy);
        Assert.Equal(30,view.Objects[0].Dx);
    }

    [Fact]
    public void BufferedSwitchMustChangeTheEncounterToCountAsReplication()
    {
        var data=Trial();
        var delayed=data.Times.Select((t,i)=>t<=12 ? data.Paths[1][i] : data.Paths[0][i]).ToArray();
        var trial=data with
        {
            Paths=[delayed,data.Paths[1],delayed.Select(s=>s with
            {
                Objects=s.Objects.Select(o=>o with {X=o.X+3}).ToArray()
            }).ToArray(),data.Paths[1]],
            ShortComparison=[data.Paths[1],data.Paths[1]]
        };
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Null(result.Cause);
        Assert.Equal("unchanged encounter after switch",result.Reason);
        var hit=trial.Paths[2][Array.IndexOf(trial.Times,14)].Objects;
        hit[0]=hit[0] with {X=hit[0].X+1};
        Assert.NotNull(ObjectAttribution.Identify(trial,Place));
    }

    [Fact]
    public void RetestsOnlyAFlatComparisonAndChecksTheFullExposure()
    {
        var data=Trial();
        int calls=0;
        var trial=ObjectAttribution.Experiment(Place,data.Origin,(plan,times)=>
        {
            int path=calls++;
            Assert.Equal(times[^1],plan.Sum(a=>a.Fields));
            if(path<2) return data.Paths[path];
            if(path<4) return data.Paths[2];
            Assert.Equal(12,plan[0].Fields);
            Assert.Equal(12,plan[1].Fields);
            Assert.NotEqual(plan[0].Held,plan[1].Held);
            return data.Paths[path-4].Select((s,i)=>times[i]<=12 ? data.Paths[1][i] : s).ToArray();
        });
        Assert.Equal(6,calls);
        Assert.NotNull(trial.ShortComparison);
        Assert.Equal(14,ObjectAttribution.Identify(trial,Place)!.ReorderedOnsetField);
        Assert.Equal(ExposureOutcome.LongerSupported,ObjectAttribution.Assess(trial,Place).Exposure!.Outcome);
        trial.Paths[2]=data.Paths[0];
        Assert.Null(ObjectAttribution.Identify(trial,Place));
        trial.ShortComparison![0]=data.Paths[0];
        Assert.Equal("invalid short comparison",ObjectAttribution.Assess(trial,Place).Reason);
    }

    [Fact]
    public void BindsLateArrivalsByTwoUniqueObservationsAcrossDifferentLocalIds()
    {
        var t=Trial();
        t=t with {Origin=t.Origin.Where(o=>o.Id!=2).ToArray()};
        for(int p=0;p<4;p++)
        for(int k=0;k<t.Times.Length;k++)
        {
            var objects=t.Paths[p][k].Objects;
            objects[1]=objects[1] with {Id=10+p,Samples=k+1,X=k<2 ? 38 : objects[1].X};
        }
        var result=ObjectAttribution.Assess(t,Place);
        Assert.Equal(1,result.LateTracks);
        Assert.Equal(10,result.Cause!.Target.Id);
        Assert.Equal(13,t.Paths[3][1].Objects[1].Id);
        var frame=t.Paths[3][0];
        t.Paths[3][0]=frame with {Objects=[..frame.Objects,frame.Objects[1] with {Id=88}]};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        t.Paths[3][0]=frame;
        frame.Objects[1]=frame.Objects[1] with {X=39};
        Assert.Null(ObjectAttribution.Identify(t,Place));
    }

    [Fact]
    public void ReserveCanContinueAnEstablishedIdentityWithoutNominatingNewOnes()
    {
        var t=Trial();
        var original=ObjectAttribution.Assess(t,Place);
        var path=t.Paths[0];
        var target=path[1].Objects[1];
        path[1]=path[1] with {Objects=path[1].Objects.Where(o=>o.Id!=target.Id).ToArray()};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        path[1]=path[1] with {Additional=[target,Track(100,39)]};
        var restored=ObjectAttribution.Assess(t,Place);
        Assert.Equal(original.Cause,restored.Cause);
        Assert.Equal(original.PrimaryEvidence!.EligiblePairs,restored.PrimaryEvidence!.EligiblePairs);
        path[1]=path[1] with {Additional=[target with {Missing=1}]};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        path[1]=path[1] with {Additional=[target,target]};
        Assert.Null(ObjectAttribution.Identify(t,Place));
    }

    [Fact]
    public void ReacquisitionNeedsFreshSeparationBeforeContact()
    {
        var t=Trial();
        foreach(var path in t.Paths)
        {
            path[0]=path[0] with {Objects=path[0].Objects.Where(o=>o.Id!=2).ToArray()};
            for(int k=1;k<path.Length;k++)
                path[k]=path[k] with {Objects=path[k].Objects.Select(o=>o with {Samples=4+k}).ToArray()};
        }
        var result=ObjectAttribution.Assess(t,Place);
        Assert.Equal(2,result.Cause!.Target.Id);
        Assert.True(result.PrimaryEvidence!.ReacquiredPairs>0);
        t.Paths[0][1]=t.Paths[0][1] with {Objects=[]};
        Assert.Null(ObjectAttribution.Identify(t,Place));
    }

    [Fact]
    public void RetriesAShortWeakPulseButPreservesConflictingEvidence()
    {
        var data=Trial();
        AttributionTrial Run(double end)
        {
            int calls=0;
            return ObjectAttribution.Experiment(Place,data.Origin,(_,times)=>
            {
                int p=calls++;
                if(p<2) return data.Paths[p];
                if(p==2) return data.Paths[2].Select((s,i)=>s with
                    {Pace=i==2 ? .46 : i==times.Length-1 ? end : .5}).ToArray();
                if(p==3) return data.Paths[2];
                return data.Paths[p-4].Select((s,i)=>times[i]<=12 ? data.Paths[1][i] : s).ToArray();
            });
        }
        var weak=Run(.5);
        Assert.NotNull(weak.ShortComparison);
        Assert.Equal("conflicting short exposure",ObjectAttribution.Assess(weak,Place).Reason);
        Assert.Null(Run(.54).ShortComparison);
    }

    [Fact]
    public void ARepeatableTimingEffectDoesNotNeedOrImplyAnObject()
    {
        var t=Trial();
        t.Paths[2]=t.Paths[0];
        t.Paths[3]=t.Paths[1];
        foreach(var path in t.Paths)
            for(int i=0;i<path.Length;i++) path[i]=path[i] with {Objects=[]};
        var result=ObjectAttribution.Assess(t,Place);
        Assert.Null(result.Cause);
        var timing=result.Exposure!;
        Assert.Equal(ExposureOutcome.ShortSupported,timing.Outcome);
        Assert.Equal(10,timing.OnsetField);
        Assert.Equal(6,timing.SwitchField);
        Assert.True(timing.AfterSwitchGain>timing.OrderGain);
        t.Paths[2]=[..t.Paths[2]];
        t.Paths[2][^1]=t.Paths[2][^1] with {Pace=.5};
        Assert.Equal(ExposureOutcome.Faded,ObjectAttribution.Assess(t,Place).Exposure!.Outcome);
        t.Paths[2][^1]=t.Paths[2][^1] with {Pace=.3};
        Assert.Equal(ExposureOutcome.Reversed,ObjectAttribution.Assess(t,Place).Exposure!.Outcome);
        t.Paths[2]=t.Paths[1];
        t.Paths[3]=t.Paths[0];
        Assert.Equal(ExposureOutcome.Conflicting,ObjectAttribution.Assess(t,Place).Exposure!.Outcome);
    }

    [Fact]
    public void OddOrderRequiresBothSequencesToSwitchBeforeTheOnset()
    {
        var odd=Place with {First=Place.First with {Fields=9},Second=Place.Second with {Fields=9}};
        ExposureEvidence Check(int onset)
        {
            var trial=ObjectAttribution.Experiment(odd,[],(plan,times)=>
                times.Select(t=>new EncounterSample([],[.2],plan[0].Held[0]=="a" && t>=onset ? .8 : .5)).ToArray());
            return ObjectAttribution.Assess(trial,odd).Exposure!;
        }
        Assert.Equal(5,Check(6).SwitchField);
        Assert.Equal(ExposureOutcome.Inconclusive,Check(4).Outcome);
        Assert.Equal(ExposureOutcome.ShortSupported,Check(6).Outcome);
    }

    static AttributionTrial NestedTrial(int secondChange=4)
    {
        var t=Trial();
        ObjectTrack[] Parts(ObjectTrack[] tracks,bool active)
        {
            var body=tracks[1] with {Area=active ? 19 : 20};
            var inset=body with {Id=8,Color=8,Width=6,Height=4,Area=active ? 16 : 15};
            return [tracks[0],body,..tracks.Skip(2),inset];
        }
        for(int p=0;p<4;p++)
        for(int i=0;i<t.Times.Length;i++)
        {
            var s=t.Paths[p][i];
            bool active=p==0 && t.Times[i]>=2 || p==3 && t.Times[i]>=secondChange;
            t.Paths[p][i]=s with {Objects=Parts(s.Objects,active)};
        }
        return t with {Origin=Parts(t.Origin,false)};
    }

    static AttributionTrial CoupledTrial(bool copied=false)
    {
        var t=NestedTrial();
        for(int p=0;p<4;p++)
        for(int i=0;i<t.Times.Length;i++)
        {
            var parts=t.Paths[p][i].Objects;
            bool approach=p==0 || p==3;
            int release=approach ? p==0 || copied ? 8 : 10 : 4;
            bool active=t.Times[i]<release;
            parts[1]=parts[1] with {Area=active ? 19 : 20};
            parts[^1]=parts[^1] with {Area=active ? 16 : 15};
        }
        return t;
    }

    [Fact]
    public void SimultaneousPartsNeedIndependentConfirmationEvenWhenEachPairLooksLinked()
    {
        var decision=ObjectAttribution.Assess(CoupledTrial(),Place);
        var relation=decision.PrimaryEvidence!.Structure!;
        Assert.Equal(ContactRelation.SharedObject,relation.Relation);
        Assert.Equal(new[]{2,4,8},relation.ChangeFields);
        Assert.Equal(2,decision.Cause!.Target.Id);
        Assert.Equal(8,Assert.Single(decision.Cause.Components!.Additional).Id);
        Assert.Equal(2,decision.Original.Length);
        Assert.Null(ObjectAttribution.Identify(CoupledTrial(true),Place));

        // Individually consistent animations can contradict one another.
        var conflicting=CoupledTrial();
        foreach(var path in conflicting.Paths.Skip(2))
        foreach(var sample in path)
            if(sample.Objects[^1].Area==16) sample.Objects[^1]=sample.Objects[^1] with {Area=14};
        var rejected=ObjectAttribution.Assess(conflicting,Place);
        Assert.Equal(ContactRelation.SharedObject,rejected.RepeatEvidence!.Structure!.Relation);
        Assert.Null(rejected.Cause);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BrokenCouplingOrOcclusionPreventsMerging(bool missing)
    {
        var t=CoupledTrial();
        var frame=t.Paths[0][3];
        if(missing) t.Paths[0][3]=frame with {Objects=frame.Objects[..^1]};
        else frame.Objects[^1]=frame.Objects[^1] with {Area=16};
        var decision=ObjectAttribution.Assess(t,Place);
        Assert.Null(decision.Cause);
        Assert.Equal(ContactRelation.Unresolved,decision.PrimaryEvidence!.Structure!.Relation);
    }

    [Fact]
    public void SeparationAndRelativeMotionDistinguishIndependentTargetsFromScrolling()
    {
        var t=Trial(competing:true);
        Assert.Equal(ContactRelation.Unresolved,ObjectAttribution.Assess(t,Place).PrimaryEvidence!.Structure!.Relation);
        for(int p=0;p<4;p++)
        for(int i=0;i<t.Times.Length;i++)
        {
            var objects=t.Paths[p][i].Objects;
            int offset=objects[1].X-38;
            bool approach=p==0 || p==3;
            int x=i==0 ? 56 : i==1 ? (approach ? 49 : 55) : (approach ? 39 : 42);
            objects[2]=objects[2] with {X=offset+x};
        }
        var decision=ObjectAttribution.Assess(t,Place);
        Assert.Null(decision.Cause);
        Assert.Equal(ContactRelation.SeparateMotion,decision.PrimaryEvidence!.Structure!.Relation);
        Assert.Equal(ContactRelation.SeparateMotion,decision.RepeatEvidence!.Structure!.Relation);
        Assert.Equal(2,decision.Original.Length);
    }

    [Fact]
    public void UnclearResponderDoesNotEraseASimultaneousAlternative()
    {
        var t=Trial(competing:true);
        foreach(int p in new[]{1,2})
        for(int i=0;i<t.Times.Length;i++)
        {
            var o=t.Paths[p][i].Objects;
            o[2]=o[2] with {X=o[1].X+17};
        }
        var result=ObjectAttribution.Assess(t,Place);
        Assert.Null(result.Cause);
        Assert.Single(result.Original);
        Assert.Equal("unresolved simultaneous contact",result.Reason);
    }

    [Fact]
    public void RetainsAllPartsOfAReplicatedContactAsOneMemory()
    {
        var result=ObjectAttribution.Assess(NestedTrial(),Place);
        var cause=Assert.IsType<ObjectCause>(result.Cause);
        Assert.Equal(2,result.Original.Length);
        Assert.Equal(2,result.Reordered.Length);
        Assert.Equal(2,cause.Target.Id);
        Assert.True(cause.Components!.OnTarget);
        Assert.Equal(8,Assert.Single(cause.Components.Additional).Id);
        var saved=JsonSerializer.Deserialize<PlaceEffect>(JsonSerializer.Serialize(Place with {Cause=cause}))!;
        Assert.True(EncounterMemory.Valid(saved));
        Assert.Equal(cause.Components.Additional,saved.Cause!.Components!.Additional);
        Assert.False(ObjectAttribution.Valid(cause with {Components=new(true,[cause.Target])},48));
    }

    [Fact]
    public void NestingAloneAndDuplicateTimingAreInsufficient()
    {
        Assert.Null(ObjectAttribution.Identify(NestedTrial(2),Place));
        Assert.Null(ObjectAttribution.Identify(NestedTrial(6),Place));
        var t=NestedTrial();
        var parts=t.Paths[3][1].Objects;
        parts[^1]=parts[^1] with {Area=15};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        t=NestedTrial();
        parts=t.Paths[3][1].Objects;
        parts[^1]=parts[^1] with {X=parts[^1].X+4};
        Assert.Null(ObjectAttribution.Identify(t,Place));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SeparatesTheTargetFromBystandersUnderCameraMotion(bool helps)
    {
        var place=helps ? Place : Place with {MeanGain=-.16,Immediate=-.2,Recovery=-.2};
        var cause=ObjectAttribution.Identify(Trial(helps),place)!;
        Assert.Equal(2,cause.Target.Id);
        Assert.Equal(1,cause.Responder.Id);
        Assert.Equal(6,cause.ContactField);
        Assert.Equal(10,cause.OnsetField);
        Assert.Equal(helps,cause.ContactGain>0);
        Assert.Equal(helps,cause.ReorderedGain>0);
        var memory=new EncounterMemory();
        Assert.True(memory.LearnPlace(place));
        Assert.False(memory.LearnPlace(place with {Cause=cause,Entry=.8}));
        Assert.True(memory.LearnPlace(place with {Cause=cause}));
        Assert.False(memory.LearnPlace(place));
        var saved=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal(cause,Assert.Single(saved.Places).Cause);
    }

    [Fact]
    public void RefusesAmbiguityMissingEvidenceAndReversedCausality()
    {
        Assert.Null(ObjectAttribution.Identify(Trial(competing:true),Place));
        var t=Trial();
        t.Paths[2]=t.Paths[3];
        var failed=ObjectAttribution.Assess(t,Place);
        Assert.Equal(2,Assert.Single(failed.Original).TargetId);
        Assert.Empty(failed.Reordered);
        Assert.Null(ObjectAttribution.Identify(t,Place));
        t=Trial();
        t.Paths[0][0]=t.Paths[0][0] with {Pace=.7};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        t=Trial();
        t.Paths[0][0]=t.Paths[0][0] with {Objects=[]};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        t=Trial();
        t.Paths[3][^1]=t.Paths[3][^1] with {Pace=null};
        Assert.Null(ObjectAttribution.Identify(t,Place));
        t=Trial();
        t.Paths[2][^1]=t.Paths[2][^1] with {Scene=[.8]};
        Assert.Null(ObjectAttribution.Identify(t,Place));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void LongClearanceRequiresContinuousPixelsAndConfirmedReturn(int fault)
    {
        var trial=Trial();
        foreach(var route in trial.Paths)
            for(int i=0;i<10;i++) route[i]=route[i] with {Pace=.5};
        var path=trial.Paths[1];
        int id=fault==7 ? 3 : 1;
        var raw=path.Select(_=>Array.Empty<ObjectTrack>()).ToArray();
        for(int i=0;i<path.Length;i++)
        {
            var sample=path[i];
            var part=sample.Objects[id-1] with {Shape=65535,Samples=i<3 ? i+1 : i-7};
            raw[i]=[part with {Id=0,Samples=1}];
            sample.Objects[id-1]=part;
            if(i>=3 && i<=10)
                path[i]=sample with {Objects=sample.Objects.Where(o=>o.Id!=id).ToArray()};
        }
        if(fault==1) raw[6]=[];
        if(fault==2) raw[6]=[raw[6][0],raw[6][0] with {Y=21}];
        if(fault==3) path[6]=path[6] with {Objects=[..path[6].Objects,raw[6][0] with {Id=100}]};
        if(fault==4)
            for(int i=11;i<path.Length;i++) path[i]=path[i] with {Objects=path[i].Objects[1..]};
        if(fault==5) path[12].Objects[0]=path[12].Objects[0] with {Samples=4};
        if(fault==6)
            for(int i=3;i<=10;i++) raw[i][0]=raw[i][0] with {X=raw[i][0].X+Math.Min(2*(i-2),3*(11-i))};
        TrackContinuity.Extend(path,raw,trial.Times);
        Assert.All(path[3..11],s=>Assert.Empty(s.Additional));
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(fault is 0 or 7,result.Cause!=null);
        Assert.Equal(fault==0 ? 1 : 0,result.PrimaryEvidence!.ExtendedClearance);
        if(fault==7) Assert.True(result.PrimaryEvidence.ClearedAcrossGap>0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void SplitAvoidanceNeedsEveryPieceAndAConsistentSide(int fault)
    {
        var trial=Trial();
        foreach(var route in trial.Paths)
            for(int i=0;i<10;i++) route[i]=route[i] with {Pace=.5};
        var path=trial.Paths[1];
        var raw=path.Select(_=>Array.Empty<ObjectTrack>()).ToArray();
        ObjectTrack Part(int y,int length)=>new(0,1,26,y,4,length,4*length){Shape=65535};
        var anchor=Part(20,24) with {Id=1,Samples=3};
        path[1].Objects[0]=anchor with {Samples=2};
        path[2].Objects[0]=anchor;
        for(int i=3;i<path.Length;i++)
        {
            path[i]=path[i] with {Objects=path[i].Objects[1..]};
            if(i<=10)
            {
                raw[i]=[Part(12+i,11),Part(24+i,11)];
                path[i]=path[i] with {Groups=[new(1,raw[i],i-2){SplitFrom=anchor}]};
            }
        }
        raw[11]=[Part(29,24)];
        raw[12]=[Part(30,24)];
        if(fault==1) raw[6]=raw[6][..1];
        if(fault==2) raw[6][0]=raw[6][0] with {X=25};
        if(fault==3) path[6].Objects[0]=path[6].Objects[0] with {X=10};
        if(fault==4) raw[12]=raw[11];
        if(fault==5) path[6]=path[6] with {Objects=[..path[6].Objects,raw[6][0] with {Id=77}]};
        if(fault==6) raw[8]=[];
        if(fault==7) raw[6]=[..raw[6],raw[6][0]];
        if(fault==8)
        {
            // A reappearance far along the strip cannot explain a
            // side change that happened during the last blind interval.
            path[9].Objects[0]=path[9].Objects[0] with {Y=80};
            for(int i=10;i<=11;i++)
                path[i]=path[i] with {Groups=[],Objects=[anchor with {Samples=i-6,Y=28},..path[i].Objects]};
            path[10].Objects[1]=path[10].Objects[1] with {X=10,Y=80};
        }
        TrackContinuity.Extend(path,raw,trial.Times);
        Assert.All(path[3..],s=>Assert.Empty(s.Additional));
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(fault==0,result.Cause!=null);
        Assert.Equal(fault==0 ? 1 : 0,result.PrimaryEvidence!.ExtendedClearance);
    }

    [Theory]
    [InlineData(7,true)]
    [InlineData(8,false)]
    public void LongBlindPeriodRequiresTwoFreshSeparatedSamples(int missing,bool expected)
    {
        var trial=Trial();
        foreach(var path in trial.Paths)
        for(int k=0;k<path.Length;k++)
        {
            bool approach=path[^1].Pace>.5;
            path[k]=path[k] with
            {
                Objects=trial.Origin.Where(o=>k>=missing || o.Id!=2)
                    .Select(o=>o with {Samples=5+k,X=(o.Id==1 && approach && k>=9 ? 32 : o.X)+(approach ? 1 : 0)}).ToArray(),
                Pace=approach && k>=11 ? .7 : .5
            };
        }
        var result=ObjectAttribution.Assess(trial,Place);
        Assert.Equal(expected,result.Cause!=null);
        if(expected) Assert.True(result.PrimaryEvidence!.ReacquiredPairs>0);
    }
}

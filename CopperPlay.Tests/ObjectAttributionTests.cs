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
}

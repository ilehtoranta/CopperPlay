namespace CopperPlay.Tests;
public sealed class SequenceAutomationTests
{
    private static readonly HashSet<string> Controls=["jump","right"];
    private static readonly SequenceGoal Goal=new("Reach an observable local objective","No damage, reset, or uncontrolled fall");
    private static readonly SequenceSpec Spec=new([new(["jump"],12,0,0),new(["right"],12,0,0)],12);
    private static readonly string Scope=new('A',64);
    private static SequenceFrame Frame(int time,byte tag)=>new(time,[137,80,78,71,13,10,26,10,tag],new double[SensoryInput.FeatureCount],new string(tag==1?'A':'B',64));
    private static SequenceFrame[] Capture(SequenceArm arm)
    {
        int time=0;return arm.Plan.Select(x=>Frame(time+=x.Fields,arm.Name=="candidate"?(byte)1:(byte)2)).ToArray();
    }
    private static Task<SequenceVisualGrade[]> Review(SequenceReviewRequest r,CancellationToken _) =>
        Task.FromResult(r.Views.Select(v=>new SequenceVisualGrade(v.Id,v.Settled[^1]==1?2:0,SequenceSafety.Safe,"Visible stable objective")).ToArray());

    [Fact] public async Task BlindReviewLearnsOnlyAfterFourAnchors()
    {
        var mem=new SequenceMemory{Scope=Scope};int calls=0,captures=0;
        foreach(char c in "1234")
        {
            string anchor=new(c,64);int[]? first=null;
            async Task<SequenceVisualGrade[]> Observer(SequenceReviewRequest r,CancellationToken t)
            {
                calls++;Assert.Equal(Goal,r.Goal);Assert.Equal(Enumerable.Range(0,r.Views.Length),r.Views.Select(v=>v.Id));
                var visualOrder=r.Views.Select(v=>(int)v.Settled[^1]).ToArray();
                if(first==null)first=visualOrder;else Assert.Equal(first.Reverse(),visualOrder);
                return await Review(r,t);
            }
            var result=await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,a=>{captures++;return Capture(a);},Observer);
            Assert.True(result.Conclusive);Assert.Equal(c=='4',result.Assessment!.Promoted);
        }
        Assert.Equal(8,calls);Assert.Equal(4*Spec.Arms(Controls).Length*2,captures);
        Assert.NotNull(mem.Recall(Scope,Goal.Metric(),new double[SensoryInput.FeatureCount],Controls,1));
        Assert.Null(mem.Recall(Scope,(Goal with{Safety="Different criterion"}).Metric(),new double[SensoryInput.FeatureCount],Controls,1));
    }

    [Fact] public async Task DisagreementOrUnknownDoesNotAccumulateEvidence()
    {
        var mem=new SequenceMemory{Scope=Scope};string anchor=new('1',64);int calls=0;
        async Task<SequenceVisualGrade[]> Observer(SequenceReviewRequest r,CancellationToken t)
        {
            var a=await Review(r,t);if(++calls==2)a[0]=a[0] with{Safety=SequenceSafety.Unknown};return a;
        }
        var result=await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,Capture,Observer);
        Assert.False(result.Conclusive);Assert.Empty(mem.Trials);Assert.Equal(2,calls);
        Assert.Single(mem.UncertainStarts);Assert.False((await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,_=>throw new Exception(),(_,__)=>throw new Exception())).Conclusive);
        Assert.Null(SequenceAutomation.NextCandidate(mem,Goal,anchor,Spec.Segments,Controls,12));
        Assert.NotNull(SequenceAutomation.NextCandidate(mem,Goal,new string('2',64),Spec.Segments,Controls,12));
    }

    [Fact] public async Task MalformedDuplicateIdsNeverLearn()
    {
        var mem=new SequenceMemory{Scope=Scope};string anchor=new('1',64);
        async Task<SequenceVisualGrade[]> Observer(SequenceReviewRequest r,CancellationToken t)
        { var a=await Review(r,t);a[1]=a[1] with{Id=a[0].Id};return a; }
        Assert.False((await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,Capture,Observer)).Conclusive);
        Assert.Empty(mem.Trials);
    }

    [Fact] public async Task NondeterminismOrLateReviewCannotLearn()
    {
        var mem=new SequenceMemory{Scope=Scope};string anchor=new('1',64),live=anchor;int calls=0;
        SequenceFrame[] Diverge(SequenceArm a){var frames=Capture(a);if(++calls==2)frames[^1]=Frame(frames[^1].Fields,3);return frames;}
        await Assert.ThrowsAsync<InvalidDataException>(()=>SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>live,Diverge,Review));
        async Task<SequenceVisualGrade[]> Late(SequenceReviewRequest r,CancellationToken t){live=new('2',64);return await Review(r,t);}
        await Assert.ThrowsAsync<InvalidDataException>(()=>SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>live,Capture,Late));
        Assert.Empty(mem.Trials);
    }

    [Fact] public async Task DuplicateAnchorDoesNotCallObserverAgain()
    {
        var mem=new SequenceMemory{Scope=Scope};string anchor=new('1',64);
        await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,Capture,Review);
        var x=await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,_=>throw new Exception(),(_,__)=>throw new Exception());
        Assert.False(x.Conclusive);Assert.Single(mem.Trials);
    }

    [Fact] public async Task IdenticalVisualPairsCannotManufactureProgress()
    {
        var mem=new SequenceMemory{Scope=Scope};string anchor=new('1',64);int calls=0;
        Task<SequenceVisualGrade[]> Contradict(SequenceReviewRequest r,CancellationToken t)
        {
            // Different grades for two byte-identical control outcomes;
            // both calls deliberately agree after the ordering is reversed.
            int id=++calls==1?Array.FindIndex(r.Views,v=>v.Settled[^1]==2):
                Array.FindLastIndex(r.Views,v=>v.Settled[^1]==2);
            return Task.FromResult(r.Views.Select(v=>new SequenceVisualGrade(v.Id,v.Id==id?2:0,SequenceSafety.Safe,"Visible stable objective")).ToArray());
        }
        var result=await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,Capture,Contradict);
        Assert.False(result.Conclusive);Assert.Contains("Identical visual pairs",result.Reason);Assert.Empty(mem.Trials);
    }

    [Fact] public async Task ExactVisualTieSkipsPaidReviewAndVetoesPreviouslyPromotedSkill()
    {
        var mem=new SequenceMemory{Scope=Scope};
        foreach(char c in "1234"){string a=new(c,64);await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),a,Controls,()=>a,Capture,Review);}
        Assert.NotNull(mem.Recall(Scope,Goal.Metric(),new double[SensoryInput.FeatureCount],Controls,1));
        string anchor=new('5',64);
        SequenceFrame[] SamePictures(SequenceArm arm)=>Capture(arm).Select(f=>f with{Png=Frame(0,0).Png}).ToArray();
        var result=await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,SamePictures,(_,__)=>throw new Exception("No paid call expected"));
        Assert.False(result.Conclusive);Assert.False(result.Assessment!.Promoted);
        var saved=System.Text.Json.JsonSerializer.Deserialize<SequenceMemory>(System.Text.Json.JsonSerializer.Serialize(mem))!;
        Assert.True(saved.Valid(Controls));Assert.Null(saved.Recall(Scope,Goal.Metric(),new double[SensoryInput.FeatureCount],Controls,1));
        Assert.Single(mem.VisualTies);Assert.Null(mem.Recall(Scope,Goal.Metric(),new double[SensoryInput.FeatureCount],Controls,1));
        Assert.False((await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,_=>throw new Exception(),(_,__)=>throw new Exception())).Conclusive);
    }
    [Fact] public async Task CandidateSchedulerSkipsMeasuredAndVetoedWindows()
    {
        var mem=new SequenceMemory{Scope=Scope};string anchor=new('1',64);
        var recent=Spec.Segments;var first=SequenceAutomation.NextCandidate(mem,Goal,anchor,recent,Controls,12);
        Assert.NotNull(first);Assert.Equal(Spec.Id(),first!.Id());
        await SequenceAutomation.LearnAsync(mem,Goal,first,Frame(0,0),anchor,Controls,()=>anchor,Capture,Review);
        Assert.Null(SequenceAutomation.NextCandidate(mem,Goal,anchor,recent,Controls,12));
        string other=new('2',64);
        Assert.NotNull(SequenceAutomation.NextCandidate(mem,Goal,other,recent,Controls,12));
        SequenceFrame[] SamePictures(SequenceArm arm)=>Capture(arm).Select(f=>f with{Png=Frame(0,0).Png}).ToArray();
        await SequenceAutomation.LearnAsync(mem,Goal,first,Frame(0,0),other,Controls,()=>other,SamePictures,(_,__)=>throw new Exception());
        Assert.Null(SequenceAutomation.NextCandidate(mem,Goal,new('3',64),recent,Controls,12));
    }
    [Fact] public async Task AgreedUnsafeEvidenceDemotes()
    {
        var mem=new SequenceMemory{Scope=Scope};foreach(char c in "1234"){string a=new(c,64);await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),a,Controls,()=>a,Capture,Review);}
        string anchor=new('5',64);
        async Task<SequenceVisualGrade[]> Unsafe(SequenceReviewRequest r,CancellationToken t)
        {var v=await Review(r,t);return v.Select(g=>r.Views[g.Id].Settled[^1]==1?g with{Safety=SequenceSafety.Unsafe,Progress=-2}:g).ToArray();}
        var bad=await SequenceAutomation.LearnAsync(mem,Goal,Spec,Frame(0,0),anchor,Controls,()=>anchor,Capture,Unsafe);
        Assert.True(bad.Conclusive);Assert.False(bad.Assessment!.Promoted);
        Assert.Null(mem.Recall(Scope,Goal.Metric(),new double[SensoryInput.FeatureCount],Controls,1));
    }

    [Fact] public async Task ReusingHostBuffersCannotRelabelCapturedEvidence()
    {
        var mem=new SequenceMemory{Scope=Scope};
        var spec=Spec.Copy();
        var opening=Frame(0,0);
        string anchor=new('1',64);
        Task<SequenceVisualGrade[]> Observer(SequenceReviewRequest request,CancellationToken cancel)
        {
            spec.Segments[0]=new(["right"],12,0,0);
            opening.Features[0]=1;
            return Review(request,cancel);
        }
        var result=await SequenceAutomation.LearnAsync(mem,Goal,spec,opening,anchor,Controls,()=>anchor,Capture,Observer);
        Assert.True(result.Conclusive);
        Assert.Equal(Spec.Id(),result.Evidence!.Spec.Id());
        Assert.Equal(0,result.Evidence.Context[0]);
    }
}

namespace CopperPlay.Tests;
public sealed class SequenceLearningTests
{
    private static readonly HashSet<string> Controls=["jump","right","fire"];
    private static readonly string Scope=new('A',64),Other=new('B',64);
    private static readonly double[] Current=new double[SensoryInput.FeatureCount];
    private static readonly SequenceSpec Spec=new([new(["jump"],12,0,0),new([],4,0,0),new(["jump","right"],12,0,0)],24);
    private static SequenceEvidence Case(char id,bool failure=false,double progress=10){
        return SequenceExperiment.Run(Scope,"safe ledge",new string(id,64),Current,Spec,Controls,arm=>{
            bool correct=arm.Name=="candidate";var phases=arm.Plan.Select((p,i)=>Enumerable.Repeat(.01*(i+1),SensoryInput.FeatureCount).ToArray()).ToArray();
            return new(arm.Plan.Sum(x=>x.Fields),correct?progress:2,!correct||!failure,phases,new string(correct?'E':'F',64));});
    }
    [Fact] public void MatchedArmsCompareReverseNeutralAndSingleControlsOnOneClock(){
        var arms=Spec.Arms(Controls);Assert.Contains(arms,a=>a.Name=="neutral");Assert.Contains(arms,a=>a.Name=="reverse");Assert.Contains(arms,a=>a.Name.StartsWith("single"));
        Assert.All(arms,a=>{Assert.Equal(52,a.Plan.Sum(x=>x.Fields));Assert.Empty(a.Plan[^1].Held);Assert.Equal(24,a.Plan[^1].Fields);});
        Assert.Equal(8,Case('1').Margin);
    }
    [Fact] public void RequiresIndependentHoldoutAndRejectsOtherScope(){
        var m=new SequenceMemory{Scope=Scope};Assert.False(m.Learn(Case('1'),Controls,1).Promoted);Assert.False(m.Learn(Case('1'),Controls,1).Promoted);Assert.False(m.Learn(Case('2'),Controls,1).Promoted);Assert.False(m.Learn(Case('3'),Controls,1).Promoted);Assert.True(m.Learn(Case('4'),Controls,1).Promoted);Assert.NotNull(m.Recall(Scope,"safe ledge",Current,Controls,1));Assert.Null(m.Recall(Other,"safe ledge",Current,Controls,1));Assert.Null(m.Recall(Scope,"other",Current,Controls,1));Assert.Null(m.Recall(Scope,"safe ledge",Current.Select(_=>.5).ToArray(),Controls,1));Assert.Throws<InvalidDataException>(()=>m.Learn(Case('5') with{Scope=Other},Controls,1));
    }
    [Fact] public void SafetyOrContradictoryTrialDemotes(){var m=new SequenceMemory{Scope=Scope};foreach(char i in "1234")m.Learn(Case(i),Controls,1);Assert.NotNull(m.Recall(Scope,"safe ledge",Current,Controls,1));Assert.False(m.Learn(Case('5',true),Controls,1).Promoted);Assert.Null(m.Recall(Scope,"safe ledge",Current,Controls,1));}
    [Fact] public void CandidateMustBeatBestControlOnHeldOutStarts(){var m=new SequenceMemory{Scope=Scope};foreach(char i in "123")m.Learn(Case(i),Controls,1);Assert.False(m.Learn(Case('4',false,2),Controls,1).Promoted);Assert.Null(m.Recall(Scope,"safe ledge",Current,Controls,1));}
    [Fact] public void RuntimeStepsAbortOnDriftOrNewAttempt(){var m=new SequenceMemory{Scope=Scope};foreach(char i in "1234")m.Learn(Case(i),Controls,1);var skill=m.Recall(Scope,"safe ledge",Current,Controls,1)!;var e=new SequenceExecution(skill,Scope,"safe ledge","attempt1",Current,Controls);Assert.NotNull(e.Next("attempt1",Current,true));Assert.Null(e.Next("attempt2",Current,true));Assert.True(e.Aborted);var t=new SequenceExecution(skill,Scope,"safe ledge","attempt1",Current,Controls);Assert.NotNull(t.Next("attempt1",Current,true));Assert.Null(t.Next("attempt1",Current.Select(_=>.9).ToArray(),true));Assert.True(t.Aborted);var done=new SequenceExecution(skill,Scope,"safe ledge","attempt1",Current,Controls);Assert.NotNull(done.Next("attempt1",Current,true));for(int i=0;i<3;i++)Assert.NotNull(done.Next("attempt1",skill.Evidence[0].Candidate.PhaseContext[i],true));Assert.Null(done.Next("attempt1",skill.Evidence[0].Candidate.PhaseContext[3],true));Assert.True(done.Complete);}
    [Fact] public void MinesShortOrderedWindowsNoFullRoute(){var c=SequenceExperiment.Candidates(Enumerable.Repeat(Spec.Segments,20).SelectMany(x=>x),Controls);Assert.NotEmpty(c);Assert.All(c,s=>Assert.InRange(s.Segments.Length,2,4));Assert.Equal(c.Length,c.Select(s=>s.Id()).Distinct().Count());Assert.NotEqual(Spec.Id(),(Spec with{Segments=Spec.Segments.Reverse().ToArray()}).Id());}
    [Fact] public void ContradictoryIdenticalDigestAndInvalidMarginAreRejected(){var e=Case('1');var corrupt=e.Copy();corrupt.Results[1]=corrupt.Results[1] with{Outcome=corrupt.Results[1].Outcome with{Digest=corrupt.Candidate.Digest}};Assert.False(corrupt.Valid(Controls));var m=new SequenceMemory{Scope=Scope};Assert.Throws<ArgumentOutOfRangeException>(()=>m.Learn(e,Controls,double.NaN));Assert.Empty(m.Trials);}
}

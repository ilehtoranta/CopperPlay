namespace CopperPlay.Tests;

public class ColdOutcomeTests
{
    private static OutcomeFrame Frame(long n=0,params string[] lines) => new(lines,new() { ["x"]=n });
    private static OutcomeWindow Gain(long from,long to) => new(Frame(from),Frame(to),Frame(to),[Frame(from),Frame(from)]);

    [Theory]
    [InlineData("VICTORY",OutcomeKind.Victory)]
    [InlineData("You win!",OutcomeKind.Victory)]
    [InlineData("YOU DIED",OutcomeKind.Death)]
    [InlineData("YOU LOSE",OutcomeKind.Defeat)]
    [InlineData("LEVEL COMPLETE",OutcomeKind.Progress)]
    [InlineData("VICTORY SETTINGS",OutcomeKind.Unknown)]
    [InlineData("GAME OVER",OutcomeKind.Unknown)]
    public void ReadsPersistentWholeMessages(string text,OutcomeKind expected)
    {
        var end=Frame(0,text);
        Assert.Equal(expected,new ColdOutcomes().Observe(1,0,new(Frame(),end,end,[Frame()])).Kind);
        Assert.Equal(OutcomeKind.Unknown,ColdOutcomes.Stable(end,Frame()));
        Assert.Equal(OutcomeKind.Unknown,new ColdOutcomes().Observe(1,0,new(end,end,end,[end])).Kind);
    }

    [Fact]
    public void RejectsConflictsAndInvestigatesResets()
    {
        Assert.Equal(OutcomeKind.Conflict,ColdOutcomes.Stable(Frame(0,"VICTORY"),Frame(0,"YOU DIED")));
        var observer=new ColdOutcomes();
        Assert.Equal(OutcomeKind.Unknown,observer.Observe(1,0,Gain(1,0)).Kind);
        Assert.Equal(OutcomeKind.PossibleDeath,observer.Observe(2,0,Gain(1,0) with { ReturnedToEarlierView=true }).Kind);
        Assert.Equal(OutcomeKind.Unknown,observer.Observe(3,0,Gain(1,0) with {
            ReturnedToEarlierView=true,Omitted=[Frame(0)] }).Kind);
    }

    [Fact]
    public void FiltersClocksOscillationAndSiblingHistory()
    {
        var observer=new ColdOutcomes();
        Assert.Equal(0,observer.Observe(1,0,Gain(0,1)).Progress);
        Assert.Equal(0,observer.Observe(2,0,Gain(0,1)).Progress);
        Assert.Equal(0,observer.Observe(3,1,Gain(1,2) with { Omitted=[Frame(1),Frame(2)] }).Progress);
        Assert.Equal(0,observer.Observe(4,1,Gain(1,2) with { Later=Frame(1) }).Progress);
        Assert.Equal(0,observer.Observe(5,4,Gain(1,2)).Progress);
        Assert.Equal(OutcomeKind.Progress,observer.Observe(6,1,Gain(1,2)).Kind);
    }

    [Fact]
    public void ObservedDeathRewindsAndVictoryRequiresFreshConfirmation()
    {
        var episode=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(episode,new("start"));
        var outcomes=new ColdOutcomes();
        var limits=new EpisodeLimits(4,4,4,2);
        Experiment<int>[] Menu(int i)=>[new("a","","",[1]),new("b","","",[2])];
        foreach(var message in new[]{"YOU DIED","GAME COMPLETE"})
        {
            var next=plan.Next(limits,Menu)!;
            Assert.Equal(0,next.Parent);
            int id=episode.Observe(next,new(new([],[],""),[],[],[message],1,1,1));
            var end=Frame(0,message);
            var outcome=outcomes.Observe(id,0,new(Frame(),end,end,[Frame()]));
            plan.Record(id,plan.Interpret(id,outcome));
        }
        Assert.Equal("death",Assert.Single(plan.Archive()).Kind);
        Assert.Null(plan.Next(limits,Menu));
        Assert.False(plan.Verify(plan.Best,_=>["GAME COMPLETE"],()=>false).Completed);
        Assert.True(plan.Verify(plan.Best,_=>["GAME COMPLETE"],()=>true).Completed);
    }
}

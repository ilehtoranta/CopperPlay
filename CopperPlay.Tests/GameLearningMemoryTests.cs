using CopperPlay;
using System.Text;
using System.Text.Json;

public sealed class GameLearningMemoryTests
{
    private static string Key(string value)=>GameMemoryScope.Fingerprint("test",Encoding.UTF8.GetBytes(value));
    private static readonly Motor A=new("device-a",5),B=new("device-b",5),LongA=new("device-a",17);

    [Fact]
    public void SameIdentityReopensItsOwnMechanicsDifferentGamesCannot()
    {
        var a=Key("game-A");
        Assert.Equal(a,Key("game-A"));
        Assert.NotEqual(a,Key("game-B"));
        Assert.NotEqual(a,GameMemoryScope.Fingerprint("another configuration","game-A"u8));
        var memory=new SkillMemory();
        memory.Learn(new("a/1",[0],[0],A,[1]));
        var saved=new GameSkillMemory(a,memory);
        var decoded=JsonSerializer.Deserialize<GameSkillMemory>(JsonSerializer.Serialize(saved))!;
        Assert.Single(decoded.Open(a).Recent);
        Assert.Throws<InvalidDataException>(()=>decoded.Open(Key("game-B")));
        Assert.Throws<InvalidDataException>(()=>decoded.Open("../other"));
    }

    [Fact]
    public void GeneralEvidenceContainsNoPhysicalControlsAndNeedsOtherGames()
    {
        var general=new GeneralLearningMemory();
        string a=Key("A"),b=Key("B"),c=Key("C");
        for(int i=0;i<20;i++) Assert.True(general.Record(new(a,Key("a"+i),LearningProcedure.VaryDuration,true)));
        Assert.Equal(0,general.Preference(c,LearningProcedure.VaryDuration)); // only one game
        for(int i=0;i<2;i++) Assert.True(general.Record(new(b,Key("b"+i),LearningProcedure.VaryDuration,false)));
        // A's many repetitions cannot outweigh B solely through their number.
        Assert.InRange(general.Preference(c,LearningProcedure.VaryDuration),0,.15);
        Assert.Equal(0,general.Preference(b,LearningProcedure.VaryDuration)); // excludes B itself
        Assert.False(general.Record(new(b,Key("b1"),LearningProcedure.DiscoverControl,true)));
        string json=JsonSerializer.Serialize(general);
        Assert.DoesNotContain("device-a",json);
        Assert.DoesNotContain("Fields",json);
        var restored=JsonSerializer.Deserialize<GeneralLearningMemory>(json)!;
        Assert.True(restored.Valid());
        Assert.Equal(general.Preference(c,LearningProcedure.VaryDuration),restored.Preference(c,LearningProcedure.VaryDuration));
        Assert.Throws<InvalidDataException>(()=>general.Record(new("invalid",Key("e"),LearningProcedure.DiscoverControl,true)));
    }

    [Fact]
    public void NewGameUsesProcedureExperienceWithoutImportingMotorObservations()
    {
        var general=new GeneralLearningMemory();
        foreach(var game in new[]{Key("old1"),Key("old2")})
            for(int i=0;i<2;i++) general.Record(new(game,Key(game+i),LearningProcedure.VaryDuration,true));
        var nav=new Navigation {GameScope=Key("new"),GeneralMemory=general};
        Assert.Empty(nav.Memory.Recent);
        Assert.Empty(nav.LocalMemory.Recent);
        Assert.Equal(LearningProcedure.DiscoverControl,nav.ProcedureFor(A));
        nav.Observe("here",[0],new(A,[0],1),[1]);
        Assert.Equal(LearningProcedure.RecheckControl,nav.ProcedureFor(A));
        Assert.Equal(LearningProcedure.VaryDuration,nav.ProcedureFor(LongA));
        Assert.Equal(LearningProcedure.DiscoverControl,nav.ProcedureFor(B));
        // Unknown short actions outrank old experience; general preference is only
        // a tie-break after current-session exploration evidence.
        Assert.Equal(B,nav.Choose([1],[A,B]).Input);
        var restored=JsonSerializer.Deserialize<Navigation>(JsonSerializer.Serialize(nav))!;
        Assert.Equal(nav.GameScope,restored.GameScope);
        Assert.Single(restored.LocalMemory.Recent);
        Assert.True(restored.GeneralMemory.Valid());
    }

    [Fact]
    public void ProcedureOutcomesExcludeIncompleteAndReplayedBatches()
    {
        var batch=Enumerable.Range(0,SkillPromotion.Batch)
            .Select(i=>new ResponseProbe(i.ToString(),A,1)).ToArray();
        Assert.Null(SkillPromotion.Evaluate(batch[..^1],null,out _).ProcedureOutcome);
        Assert.True(SkillPromotion.Evaluate(batch,null,out var prior).ProcedureOutcome);
        Assert.Null(SkillPromotion.Evaluate(batch,prior,out _).ProcedureOutcome);
        Assert.False(SkillPromotion.Evaluate(batch.Select(p=>p with {Change=0}).ToArray(),null,out _).ProcedureOutcome);
    }
}

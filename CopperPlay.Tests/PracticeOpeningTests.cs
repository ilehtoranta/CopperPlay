namespace CopperPlay.Tests;

public sealed class PracticeOpeningTests
{
    private static DemonstrationStep Step(string image,string key="wait",int fields=30)=>
        new(new([key],fields,0,0),image);
    private static DemonstrationStep[] Active(string id)=>Enumerable.Range(0,12)
        .Select(i=>Step(id+i,"button"+(i%3))).ToArray();
    private static PerformanceMemory Route(params DemonstrationStep[] steps)=>new("start","goal","proof",steps);

    [Fact]
    public void LastStableScreenThenMotionSelectsTheLaterAttempt()
    {
        var route=Route([..Active("earlier"),..Enumerable.Repeat(Step("menu"),7),
            Step("fade"),Step("fade"),..Active("later")]);
        int count=PracticeOpening.Detect(route);
        Assert.Equal("later0",route.Steps[count-1].Outcome);
        Assert.Equal(11,route.Steps.Length-count);
    }

    [Fact]
    public void AmbiguousOrStaticSuffixDoesNotStartReplay()
    {
        var menu=Enumerable.Repeat(Step("menu"),8).ToArray();
        Assert.Equal(0,PracticeOpening.Detect(Route(Active("only"))));
        Assert.Equal(0,PracticeOpening.Detect(Route(menu)));
        Assert.Equal(0,PracticeOpening.Detect(Route([..menu,..Active("short")[..6]])));
        Assert.Equal(0,PracticeOpening.Detect(Route([..menu,..Active("idle").Select(s=>Step(s.Outcome))])));
        Assert.Equal(0,PracticeOpening.Detect(Route([..menu,..Active("a"),..menu])));
        Assert.Equal(0,PracticeOpening.Detect(Route([..menu,..Active("a")]) with
            {Earlier=[new("prior","proof",1,"menu")]}));
    }
}

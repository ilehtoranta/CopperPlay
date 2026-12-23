namespace CopperPlay.Tests;

public sealed class PartialProgressTests
{
    static ControlTransition[] Path(string control,int fields,params double[] points)=>
        points.Zip(points.Skip(1),(x,y)=>new ControlTransition([x,0],new([control],fields,0,0),[y])).ToArray();

    [Fact]
    public void EarlierStretchSurvivesFailureAndSerialization()
    {
        var model=new PartialProgress();
        var fast=Path("a",30,0,.1,.2,.3,.4,.5,.6);
        Assert.True(model.Learn("1","section",fast));
        Assert.False(model.Learn("1","section",fast));
        Assert.Null(model.Suggest("section",[0]));
        model.Learn("2","section",Path("b",60,0,.1,.2,.3,.4,.5,.6));
        var restored=System.Text.Json.JsonSerializer.Deserialize<PartialProgress>(
            System.Text.Json.JsonSerializer.Serialize(model))!;
        var lesson=restored.Suggest("section",[0])!;
        Assert.Equal("a",lesson.Input.Held.Single());
        Assert.Equal(60,lesson.Fields);
        Assert.Equal(120,lesson.OtherFields);
        Assert.Null(restored.Suggest("elsewhere",[0]));
        Assert.Null(restored.Suggest("section",[.5]));
    }

    [Fact]
    public void LoopsAndSingleLandmarksAreInsufficient()
    {
        var model=new PartialProgress();
        model.Learn("1","s",Path("x",50,0,.1,.2,0,.3,.4,.5));
        model.Learn("2","s",Path("y",100,0,.1,.2,0,.3,.4,.5));
        Assert.Null(model.Suggest("s",[0]));
        model.Learn("3","t",Path("x",30,0,.1,.2,.3,.4,.5));
        model.Learn("4","t",Path("y",60,0,.1,.6,.7,.8,.9));
        Assert.Null(model.Suggest("t",[0]));
    }

    [Fact]
    public void ElapsedTimeBeatsInputCount()
    {
        PerformanceMemory Route(params int[] fields)=>new("o","goal","proof",
            fields.Select(n=>new DemonstrationStep(new([],n,0,0),"image")).ToArray());
        Assert.True(Route(10,10,10).FasterThan(Route(40)));
        Assert.False(Route(40).FasterThan(Route(10,10,10)));
        Assert.True(Route(30).FasterThan(Route(10,20)));
    }
}

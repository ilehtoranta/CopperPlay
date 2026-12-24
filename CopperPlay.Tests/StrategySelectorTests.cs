using CopperPlay;

namespace CopperPlay.Tests;

public class StrategySelectorTests
{
    static readonly Dictionary<string,PixelPoint> Empty = new();
    static readonly int[] Dark = new int[6144];
    static int[] Scene(int x) => Enumerable.Repeat(0x10101*x,6144).ToArray();
    static StrategySelector Create(string brief,string controls="")
    {
        var a=new OpeningAnalysis();
        a.Observe(0,Dark);
        a.Observe(5,Dark);
        return new(a.Describe(brief,controls),Dark,controls);
    }

    [Fact]
    public void StartsThenSteersAndRecognizesMenuAgain()
    {
        var s=Create("Steer safely","Press Space to start");
        string[] menu=["Space","ArrowLeft","ArrowRight","ArrowUp"];
        Assert.Equal("Space",Assert.Single(s.Select(Dark,menu,Empty,null)));
        Assert.DoesNotContain("Space",s.Select(Scene(80),menu,Empty,"Space"));
        Assert.Equal("ArrowUp",Assert.Single(s.Select(Scene(140),menu,Empty,"ArrowUp")));
        Assert.Equal("Space",Assert.Single(s.Select(Dark,menu,Empty,"ArrowUp")));
        Assert.Equal(3,s.Switches);
    }

    [Fact]
    public void ConfirmedStallAllowsRecoveryThenReturnsToPlanning()
    {
        var s=Create("Grid puzzle");
        string[] menu=["ArrowLeft","ArrowRight","r"];
        for(int i=0;i<8;i++) s.Select(Dark,menu,Empty,null);
        Assert.Equal(PlayPolicy.Plan,s.Policy);
        for(int i=0;i<5;i++) s.Select(Dark,menu,Empty,"ArrowLeft");
        Assert.Equal(PlayPolicy.Recover,s.Policy);
        Assert.DoesNotContain("ArrowLeft",s.Select(Dark,menu,Empty,null));
        for(int i=0;i<4;i++) s.Select(Scene(50+i*40),menu,Empty,"ArrowRight");
        Assert.Equal(PlayPolicy.Plan,s.Policy);
    }

    [Fact]
    public void MovingTargetAndBuildingUseDifferentLegalControls()
    {
        var targets=new Dictionary<string,PixelPoint>{{"first",new(10,10)},{"second",new(50,30)}};
        var a=Create("Aim and shoot");
        var b=Create("Build towers");
        string[] menu=["first","second","q","ArrowUp"];
        int[] pixels=new int[6144];
        for(int y=27;y<34;y++) Array.Fill(pixels,0xffffff,y*96+47,7);
        Assert.Equal("second",Assert.Single(a.Select(pixels,menu,targets,null)));
        Assert.Equal("q",Assert.Single(b.Select(pixels,menu,targets,"first")));
        Assert.Equal("ArrowUp",Assert.Single(b.Select(pixels,["ArrowUp"],targets,null)));
        Assert.Empty(a.Select(pixels,[],targets,null));
    }
}

namespace CopperPlay.Tests;

public class ScreenSessionTests
{
    [Fact]
    public void SyntheticInputOnlyLearnsConfirmedTransitions()
    {
        var session = new ScreenSession(4,12000);
        string[] menu = ["ArrowLeft", "ArrowRight", "Space", "Space"];
        int[] pixels = new int[96 * 64];
        for (int i = 0; i < 16; i++)
        {
            pixels[1000 + i] = 0xffffff;
            Assert.Contains(session.Step(i * 4, pixels, 96, 64, menu, i != 3), menu);
        }
        Assert.Equal(14, session.Observations);
        Assert.Equal("Enter", session.Step(72, pixels, 96, 64, ["Enter"], true));
        Assert.Equal(14, session.Observations);
        Assert.Null(session.Step(76, pixels, 96, 64, [], false));
        Assert.Null(session.Step(12000, pixels, 96, 64, menu, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => session.Step(2, pixels, 96, 64, menu, false));
        Assert.Equal(0, new ScreenSession(4,12000).Observations);
    }
    [Fact]
    public void CustomCadenceAndDeadlineClearPendingControl()
    {
        var s=new ScreenSession(3,9);
        var frame=new int[6144];
        Assert.Equal("hold",s.Step(0,frame,96,64,["hold"],false));
        s.Applied(3,frame,96,64);
        s.Step(6,frame,96,64,["hold"],true);
        Assert.Equal(1,s.Observations);
        Assert.Null(s.Step(9,frame,96,64,["hold"],true));
        Assert.Null(s.Target);
        Assert.Throws<InvalidOperationException>(()=>s.Applied(12,frame,96,64));
    }

    [Fact]
    public void NewInputCannotBeCreditedForItsApplicationFrame()
    {
        var s = new ScreenSession(4,12000);
        var rgb = new int[96*64];
        Assert.Throws<InvalidOperationException>(() => s.Applied(4, rgb, 96, 64));
        s.Step(4, rgb, 96, 64, ["Space"], false);
        s.Applied(12, rgb, 96, 64);
        Assert.Equal(0, s.Observations);
        s.Step(16, rgb, 96, 64, ["Space"], true);
        Assert.Equal(1, s.Observations);
        s.Applied(20, rgb, 96, 64);
        s.Step(28, rgb, 96, 64, ["Space"], true);
        Assert.Equal(1, s.Observations);
    }
}

namespace CopperPlay.Tests;

public class RoutePortfolioTests
{
    static string Key(int id)=>id.ToString("X64");
    static readonly PracticePoint[] Path=Enumerable.Range(1,20).Select(i=>new PracticePoint(Key(i),i,i,null)).ToArray();
    static readonly PracticeBudget Budget=new(20,3);

    [Fact]
    public void FiveIndependentRoutesGetTwoTurns()
    {
        var pool=new RoutePortfolio(Key(0),Path,5,Budget);
        var first=Enumerable.Range(1,5).Select(i=>pool.Begin(Key(0),i,Budget)).ToArray();
        Assert.Equal(5,first.Select(x=>x.Restart.Point.Anchor).Distinct().Count());
        Assert.Equal(5,first.Select(x=>x.Memory).Distinct().Count());
        Assert.Throws<InvalidOperationException>(()=>pool.Begin(Key(0),6,Budget));
        for(int i=5;i>=1;i--) pool.Verified(Key(0),i,Path,2);
        var second=Enumerable.Range(6,5).Select(i=>pool.Begin(Key(0),i,Budget)).ToArray();
        Assert.Equal(5,second.Select(x=>x.Lane).Distinct().Count());
        foreach(var x in second)
        {
            Assert.Same(first.Single(y=>y.Lane==x.Lane).Memory,x.Memory);
            Assert.True(x.Restart.Point.Field<=17);
            if(x.Restart.Episode>0) Assert.Equal(x.Lane,first[x.Restart.Episode-1].Lane);
        }
    }

    [Fact]
    public void CannotSubstituteEqualProgressOrAnotherGame()
    {
        var pool=new RoutePortfolio(Key(0),Path,2,Budget);
        Assert.Throws<ArgumentException>(()=>pool.Begin(Key(1),1,Budget));
        var x=pool.Begin(Key(0),1,Budget);
        var altered=Path.Select(p=>p==x.Restart.Point?p with {Anchor=Key(99)}:p).ToArray();
        Assert.Throws<ArgumentException>(()=>pool.Verified(Key(0),1,altered,1));
        Assert.Throws<ArgumentException>(()=>pool.Verified(Key(1),1,Path,1));
        pool.Verified(Key(0),1,Path,1);
        Assert.Throws<ArgumentException>(()=>pool.Begin(Key(0),1,Budget));
    }
}

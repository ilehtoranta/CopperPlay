namespace CopperPlay.Tests;
public class MilestoneSearchTests
{
    static string A(int n)=>n.ToString("X64");
    static PracticePoint P(int n,int t,int h)=>new(A(n),t,h,null);
    readonly PracticePoint start=P(1,0,0);
    [Fact]
    public void RepairsSlowSplitThenMovesToFrontier()
    {
        var search=new MilestoneSearch(A(0),start,10,20,30);
        search.Observe(A(0),0,[start,P(2,5,10),P(3,25,20),P(4,30,30)],2);
        search.Observe(A(0),1,[start,P(5,10,10),P(6,15,20),P(7,18,30)],2);
        Assert.Equal(new PracticeRestart(0,P(2,5,10)),search.Next(A(0),new(40,5)));
        Assert.Contains((1,10),search.Suggestions(A(0),P(99,5,10),5,0));
        search.Observe(A(0),2,[start,P(2,5,10),P(8,10,20),P(9,12,30)],2);
        Assert.Equal(new PracticeRestart(2,P(8,10,20)),search.Next(A(0),new(40,5)));
        Assert.Empty(search.Suggestions(A(0),P(99,10,20),2,0));
    }
    [Fact]
    public void RejectsWrongOriginScopeAndTime()
    {
        var s=new MilestoneSearch(A(0),start,2,4);
        Assert.Throws<ArgumentException>(()=>s.Observe(A(0),0,[P(2,0,0),P(3,5,2)],1));
        Assert.Throws<ArgumentException>(()=>s.Observe(A(0),0,[start,P(3,0,2)],1));
        Assert.Throws<ArgumentException>(()=>s.Suggestions(A(1),start,1,1));
        Assert.Throws<ArgumentException>(()=>s.Next(A(1),new(10,1)));
        Assert.Throws<ArgumentException>(()=>new MilestoneSearch(A(0),start,4,2));
    }
}

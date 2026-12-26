namespace CopperPlay.Tests;
public class RecoverySearchTests
{
    static string A(int id)=>id.ToString("X64");
    readonly PracticePoint[] path=Enumerable.Range(1,10).Select(i=>new PracticePoint(A(i),i,i,null)).ToArray();
    [Fact]
    public void EarlierVerifiedChoicesKeepTheirOwnState()
    {
        var s=new RecoverySearch(A(0),path[0],2);
        s.ObserveVerified(A(0),0,path,2);
        Assert.Equal(path[7],s.Next(A(0),new(10,1)).Point);
        Assert.Equal(path[5],s.Next(A(0),new(10,1)).Point);
        Assert.Throws<ArgumentException>(()=>s.Next(A(9),new(10,1)));
        Assert.Throws<ArgumentException>(()=>s.ObserveVerified(A(0),1,path[1..],2));
        Assert.Throws<ArgumentException>(()=>s.ObserveVerified(A(0),0,path,2));
        var other=path.Select(p=>p==path[7]?p with {Anchor=A(77)}:p).ToArray();
        s.ObserveVerified(A(0),1,other,2);
        Assert.Equal(new PracticeRestart(1,other[7]),s.Next(A(0),new(10,1)));
    }
    [Fact]
    public void RetreatCanBeatShortLivedGainButNeverOverrideLoss()
    {
        TrialEvidence[] t=[new(A(0),0,false,8,null,0,0),new(A(0),1,false,9,null,0,0),
            new(A(0),2,true,99,null,0,0)];
        int[][] gains=[[-6,8,8],[6,1,9],[1,20,99]];
        Assert.Equal(new[]{0,1},RecoverySearch.Rank(A(0),t,gains));
        Assert.Empty(RecoverySearch.Rank(A(0),t.Select(x=>x with {Loss=true}).ToArray(),gains));
        Assert.Throws<ArgumentException>(()=>RecoverySearch.Rank(A(1),t,gains));
        Assert.Throws<ArgumentException>(()=>RecoverySearch.Rank(A(0),t,[[8],[9],[99]]));
    }
    [Fact]
    public void OnlyConfirmedLossSchedulesEarlierPractice()
    {
        var search=new RecoverySearch(A(0),path[0],1);
        search.ObserveVerified(A(0),0,path,2);
        Assert.Null(search.Danger.RewindBefore);
        search.ObserveVerified(A(0),1,path,2,true);
        var restart=search.Next(A(0),new(10,2));
        Assert.True(restart.Point.Field<=search.Danger.RewindBefore);
        Assert.Equal(1,restart.Episode);
        Assert.True(search.Next(A(0),new(10,2)).Point.Field>restart.Point.Field);
    }
}

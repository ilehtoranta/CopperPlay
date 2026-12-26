namespace CopperPlay.Tests;

public class PracticeFrontierTests
{
    static readonly string Scope=new('A',64),Other=new('B',64);
    static readonly PracticePoint Root=new(new string('C',64),1708,0,null);
    static readonly PracticePoint Early=new(new string('D',64),1900,10,1);
    static readonly PracticePoint Late=new(new string('E',64),2020,20,1);

    [Fact]
    public void ExcludesDeathTailAndRetainsPriorProgress()
    {
        var f=new PracticeFrontier(Scope,Root);
        Assert.Equal(0,f.Next(Scope).Episode);
        f.Observe(Scope,1,[Root,Early,Late],2100,112);
        Assert.Equal(new PracticeRestart(1,Early),f.Next(Scope));
        f.Observe(Scope,2,[Root],1708,112);
        // Root and Early have each been tried once; prefer the higher point.
        Assert.Equal(Early,f.Next(Scope).Point);
        Assert.Equal(Root,f.Next(Scope).Point);
    }

    [Fact]
    public void SameRegionCannotAuthorizeContinuationFromAnotherAnchor()
    {
        var expected=new PracticeRestart(1,Early);
        PracticeFrontier.Check(expected,Early.Field,Early.Anchor);
        Assert.Throws<InvalidDataException>(()=>PracticeFrontier.Check(expected,Early.Field,Late.Anchor));
        Assert.Throws<InvalidDataException>(()=>PracticeFrontier.Check(expected,Early.Field+8,Early.Anchor));
        var f=new PracticeFrontier(Scope,Root);
        Assert.Throws<ArgumentException>(()=>f.Next(Other));
        Assert.Throws<ArgumentException>(()=>f.Observe(Other,1,[Root],2000,112));
        Assert.Throws<ArgumentException>(()=>f.Observe(Scope,1,[Root,Late,Early],2100,112));
        Assert.Throws<ArgumentException>(()=>f.Observe(Scope,2,[Root,Early],2100,112));
        Assert.Throws<ArgumentException>(()=>f.Observe(Scope,1,[Early,Late],2100,112));
        Assert.Equal(Root,f.Next(Scope).Point);
    }

    [Fact]
    public void RepeatedFailuresShiftToAnotherVerifiedAnchor()
    {
        var f=new PracticeFrontier(Scope,Root);
        f.Observe(Scope,1,[Root,Early,Late],2250,112);
        Assert.Equal(Late,f.Next(Scope).Point);
        Assert.Equal(Early,f.Next(Scope).Point);
        Assert.Equal(Root,f.Next(Scope).Point);
    }
}

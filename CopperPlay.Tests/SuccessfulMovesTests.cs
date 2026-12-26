namespace CopperPlay.Tests;

public class SuccessfulMovesTests
{
    static readonly string Key=new('A',64);
    static readonly HashSet<string> Controls=["jump","right"];
    static CourseFrame Frame(int n)=>new(Enumerable.Repeat(n*0x010101,6144).ToArray());
    static MotorExample[] Demo()=>Enumerable.Range(0,40).Select(i=>
        new MotorExample(Frame(i*5),new InputSegment([i%2==0?"jump":"right"],8,0,0))).ToArray();

    [Fact]
    public void LearnsFromViewsAndCopiesOnlyBoundedProposals()
    {
        var data=Demo();
        var policy=new SuccessfulMoves(Key,data,Controls);
        var options=policy.Propose(Key,Frame(70),0);
        Assert.Equal(14,options[0].Source);
        Assert.Equal(2,options.Length);
        Assert.All(options,o=>Assert.Equal(48,o.Plan.Sum(a=>a.Fields)));
        Assert.NotEqual(options[0].Plan[0].Held[0],options[1].Plan[0].Held[0]);
        data[14].Input.Held[0]="wrong";
        options[0].Plan[0].Held[0]="wrong";
        Assert.Equal("jump",policy.Propose(Key,Frame(70),0)[0].Plan[0].Held[0]);
        Assert.Throws<ArgumentException>(()=>policy.Propose(new string('F',64),Frame(70),0));
        Assert.Throws<ArgumentException>(()=>new SuccessfulMoves(Key,data,Controls));
    }

    [Fact]
    public void AdvisorCannotOverrideLossOrMixedAnchors()
    {
        var a=new RolloutResult(0,Key,false,0,2);
        var b=new RolloutResult(1,Key,false,1,3);
        Assert.Equal(1,SuccessfulMoves.Select(Key,[a,b]));
        Assert.Equal(0,SuccessfulMoves.Select(Key,[a,b],0));
        Assert.Equal(0,SuccessfulMoves.Select(Key,[a,b with {Unsafe=true}],1));
        Assert.Equal(-1,SuccessfulMoves.Select(Key,[a with {Unsafe=true},b with {Unsafe=true}],1));
        Assert.Throws<ArgumentException>(()=>SuccessfulMoves.Select(Key,[a,b with {Anchor=new string('B',64)}]));
    }
}

namespace CopperPlay.Tests;

public sealed class PerformanceMemoryTests
{
    [Fact]
    public void IncrementalChainRetainsProofAndRejectsChangedBoundaries()
    {
        DemonstrationStep Step(string id)=>new(new([id],4,0,0),id);
        var a=new PerformanceMemory("origin","first","one",[Step("a")]);
        var b=new CheckpointSkill("first",1,[]).Extend(a,"origin","second",[Step("a"),Step("b")],"two");
        var section=new CheckpointSkill("second",2,[]);
        DemonstrationStep[] path=[Step("a"),Step("b"),Step("c")];
        var c=section.Extend(b,"origin","third",path,"three");
        Assert.True(c.ValidChain());
        Assert.Equal(new[]{a.Final(),b.Final()},c.Earlier);
        Assert.False((c with {Earlier=[b.Final(),a.Final()]}).ValidChain());
        Assert.False((c with {Earlier=[a.Final() with {Outcome="wrong"}]}).ValidChain());
        Assert.Throws<InvalidOperationException>(()=>section.Extend(b,"origin","first",path,"cycle"));
        Assert.Throws<InvalidOperationException>(()=>section.Extend(b,"other","third",path,"wrong"));
        Assert.Throws<InvalidOperationException>(()=>section.Extend(b,"origin","third",path[..2],"empty"));
        Assert.Throws<InvalidOperationException>(()=>section.Extend(b,"origin","third",[Step("x"),..path[1..]],"wrong"));
    }

    [Fact]
    public void RecallRequiresSameOriginGoalAndObservedHistory()
    {
        var step=new DemonstrationStep(new(["a"],8,1,0),"image");
        var memory=new PerformanceMemory("start","objective","proof",[step]);
        Assert.True(memory.Matches("start","objective",[]));
        Assert.True(memory.Matches("start","objective",[step]));
        Assert.False(memory.Matches("other","objective",[]));
        Assert.False(memory.Matches("start","other",[]));
        Assert.False(memory.Matches("start","objective",[step with {Outcome="different"}]));
        Assert.False(memory.Matches("start","objective",[step with {Input=step.Input with {Fields=7}}]));
        Assert.False(memory.Matches("start","objective",[step,step]));
    }
}
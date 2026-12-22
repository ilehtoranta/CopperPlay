namespace CopperPlay.Tests;

public sealed class PerformanceMemoryTests
{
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
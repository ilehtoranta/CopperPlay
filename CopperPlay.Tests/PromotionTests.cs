namespace CopperPlay.Tests;

public sealed class PromotionTests
{
    private static ResponseProbe[] Samples(string prefix,params double[] changes)=>
        changes.Select((v,i)=>new ResponseProbe(prefix+i,new("a",5),v)).ToArray();

    [Fact]
    public void PromotionRequiresRepeatableIndependentImprovement()
    {
        var good=Samples("a",1,1,1,1,1);
        Assert.True(SkillPromotion.Evaluate(good,null,out var prior).Accepted);
        Assert.False(SkillPromotion.Evaluate(good,prior,out _).Accepted);
        Assert.False(SkillPromotion.Evaluate(Samples("b",2,2,2,2,2),prior,out _).Accepted);
        Assert.False(SkillPromotion.Evaluate(Samples("b",0,0,0,0,0),null,out _).Accepted);
        Assert.False(SkillPromotion.Evaluate(Samples("b",1,1,0,0,10),null,out _).Accepted);
        good[4]=good[0];
        Assert.False(SkillPromotion.Evaluate(good,null,out _).Accepted);
        good[4]=new("last",new("a",6),1);
        Assert.False(SkillPromotion.Evaluate(good,null,out _).Accepted);
    }

    [Fact]
    public void UnavailableBindingCannotRedirectLearning()
    {
        var agent=new Navigation();
        var physical=new Motor("a",4);
        agent.Bindings[physical.ToString()]=new("b",4);
        var chosen=agent.Choose([0],[physical]);
        agent.Observe("start",[0],chosen,[1]);
        Assert.Equal(physical,Assert.Single(agent.Memory.Recent).Input);
    }
}
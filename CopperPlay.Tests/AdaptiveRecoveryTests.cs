namespace CopperPlay.Tests;

public sealed class AdaptiveRecoveryTests
{
    [Theory]
    [InlineData(7)]
    [InlineData(21)]
    public void MatchesExposureThenSettlesTimingWithoutRewinds(int actual)
    {
        var clock=new RecoveryClock();
        Assert.True(clock.Observe(14,actual));
        int pulse=clock.Align(14,14,actual,true);
        Assert.Equal(actual,pulse);
        int total=actual+pulse;
        for(int i=0;i<4;i++) total+=clock.Align(14,14,14,false);
        Assert.Equal(84,total);
        Assert.Equal(0,clock.Offset);
        Assert.False(clock.Observe(14,2));
        Assert.False(clock.Observe(14,40));
        Assert.Equal(0,clock.Offset);
    }

    [Fact]
    public void RepaidFieldsDoNotExtendTheNextDistinctAction()
    {
        var clock=new RecoveryClock();
        Assert.True(clock.Observe(10,5));
        var pulse=new InputSegment(["b"],clock.Align(10,10,5,true),0,0);
        var baseline=new InputSegment(["a"],10,0,0);
        Assert.Null(clock.Complete(baseline,pulse,baseline));
        Assert.Equal(baseline,clock.Complete(baseline,pulse,pulse));
        Assert.Equal(0,clock.Offset);
    }

    [Theory]
    [InlineData(1,2,-5,4)]
    [InlineData(2,1,6,-3)]
    public void LearnsPointerScaleAndReacquiresFromPixels(int gx,int gy,int x,int y)
    {
        int[] Scene(int u,int v)
        {
            var pixels=new int[96*96];
            for(int j=0;j<6;j++)
            for(int i=0;i<7;i++) pixels[(v+j)*96+u+i]=1+i+j*7;
            return pixels;
        }
        var move=new InputSegment([],4,15,12);
        var click=new InputSegment(["select"],3,0,0);
        var target=PointerTarget.Learn(8,move,96,Scene(40-15*gx,40-12*gy),Scene(40,40));
        Assert.NotNull(target);
        var actual=move with {X=move.X+x,Y=move.Y+y};
        var aim=target.Reacquire(move,actual,click,Scene(40+x*gx,40+y*gy));
        Assert.Equal(click with {X=-x,Y=-y},aim);
        var plan=target.Plan(move,actual,click,Scene(40+x*gx,40+y*gy));
        Assert.NotNull(plan);
        Assert.Empty(plan[0].Held);
        Assert.Equal(-x,plan[0].X);
        Assert.Equal(click.Fields,plan.Sum(s=>s.Fields));
        Assert.Equal(click with {Fields=1},plan[1]);
        var clipped=target.Plan(move,actual,click,Scene(40+Math.Sign(x)*2*gx,40));
        Assert.Equal(-Math.Sign(x)*2,clipped![0].X);
        Assert.Equal(0,clipped[0].Y);
        Assert.Null(target.Plan(move,actual,click with {Fields=1},Scene(40+x*gx,40+y*gy)));
        Assert.Null(target.Reacquire(move,actual,click,new int[96*96]));
        Assert.Same(click,target.Reacquire(move,actual,click,Scene(40,40)));
        Assert.Null(PointerTarget.Learn(0,move,96,Scene(40,40),Scene(40,40)));
    }

    [Fact]
    public void WhenObservationsRepeatPreferAnEffectTowardTheVerifiedGoal()
    {
        byte[] Frame(int value)=>Enumerable.Repeat((byte)value,DemonstrationPolicy.Size).ToArray();
        var frames=new[]{60,90,170,60,90,10,120,190,195,200}.Select(Frame).ToArray();
        var route=new PerformanceMemory("start","objective","proof",
            frames.Select((_,i)=>new DemonstrationStep(new([$"c{i}"],10,0,0),$"f{i}")).ToArray());
        var policy=new DemonstrationPolicy("route",0,frames,[]);
        Assert.Equal(2,ObjectiveRecovery.TowardGoal(route,policy,8,Frame(60),Frame(90)));
        frames[^1]=Frame(0);
        Assert.Equal(5,ObjectiveRecovery.TowardGoal(route,policy,8,Frame(60),Frame(90)));
        frames[5]=frames[2];
        Assert.Null(ObjectiveRecovery.TowardGoal(route,policy,8,Frame(60),Frame(90)));
    }

    [Fact]
    public void GoalFallbackUsesOrderedEvidenceWithinVerifiedSection()
    {
        byte[] Frame(int value)=>Enumerable.Repeat((byte)value,DemonstrationPolicy.Size).ToArray();
        var route=new PerformanceMemory("start","goal","proof",
            Enumerable.Range(0,12).Select(i=>new DemonstrationStep(new([$"c{i}"],10,0,0),$"f{i}")).ToArray(),
            [new("prior","proof",5,"f4")]);
        var frames=new[]{50,80,110,60,10,120,180,210,50,80,110,140}.Select(Frame).ToArray();
        var p=new DemonstrationPolicy("route",0,frames,[]);
        Assert.Equal(10,ObjectiveRecovery.TowardGoal(route,p,8,Frame(50),Frame(80)));
        Assert.Null(ObjectiveRecovery.TowardGoal(route,p,8,Frame(80),Frame(80)));
        Assert.Null(ObjectiveRecovery.TowardGoal(route,p,8,Frame(240),Frame(10)));
        Assert.Null(ObjectiveRecovery.TowardGoal(route with {Evidence=""},p,8,Frame(50),Frame(80)));
        route.Steps[10]=new(new([],4,5,0),"f10");
        Assert.Null(ObjectiveRecovery.TowardGoal(route,p,8,Frame(50),Frame(80)));
    }
}

namespace CopperPlay.Tests;

public class ColdValidationTests
{
    private static OutcomeFrame Frame(long n) => new([],new(){["a"]=n});
    private static OutcomeWindow Gain(long start,long end) =>
        new(Frame(start),Frame(end),Frame(end),[Frame(start)]);

    private static ColdOutcomes Established(long unit)
    {
        var o=new ColdOutcomes();
        for(int i=1;i<=3;i++) o.Observe(i,i-1,Gain((i-1)*unit,i*unit));
        return o;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000000000)]
    public void IsolatesPersistentJumpsAndResumesWithoutRewardingTheCorrection(long unit)
    {
        var o=Established(unit);
        var spike=o.Observe(4,3,Gain(3*unit,100*unit));
        Assert.Equal("a",Assert.Single(spike.UnverifiedCounters));
        Assert.Empty(spike.Credits);
        Assert.Empty(spike.Advances);
        Assert.False(spike.Promising);
        Assert.Equal(3m*unit,spike.Rewards["a"]);
        Assert.Equal(4m*unit,o.Observe(5,4,Gain(100*unit,101*unit)).Rewards["a"]);
        var corrected=o.Observe(6,5,Gain(101*unit,5*unit));
        Assert.Empty(corrected.Credits);
        Assert.Equal(4m*unit,corrected.Rewards["a"]);
        Assert.Equal(5m*unit,o.Observe(7,6,Gain(5*unit,6*unit)).Rewards["a"]);
        Assert.Equal(4m*unit,o.Observe(8,3,Gain(3*unit,4*unit)).Rewards["a"]);
    }

    [Fact]
    public void ReacquiredCounterBreaksTiesWithoutPayingForMissingReadings()
    {
        var o=Established(10);
        var spike=o.Observe(4,3,Gain(30,5000));
        Assert.Equal(0,spike.StableCounters);
        var hidden=o.Observe(5,4,Gain(5000,5000) with {End=new([],new())});
        Assert.Equal(0,hidden.StableCounters);
        var visible=o.Observe(6,5,Gain(45,45));
        Assert.Equal(1,visible.StableCounters);
        Assert.Equal(30m,visible.Rewards["a"]);
        Assert.Empty(visible.Credits);

        var tree=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(tree,new("root"));
        foreach(var reading in new[]{hidden,visible})
        {
            int i=tree.Positions.Count;
            tree.Observe(new(i-1,new("a","","",[i]),"try"),new(new(["change"],[],""),[],[],["picture"],1,1,1));
            plan.Record(i,plan.Interpret(i,reading));
        }
        Assert.Equal(2,plan.Best);
    }

    [Fact]
    public void IncreasingTheCounterScaleCanPromoteAnEarlierExplorationRoute()
    {
        var tree=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(tree,new("root"));
        void Add(int amount,int distance)
        {
            int i=tree.Positions.Count;
            tree.Observe(new(0,new(i.ToString(),"","",[i]),"try"),new(new([],[],""),[],[],["picture"],1,1,1));
            plan.Record(i,new("state"){Rewards=new Dictionary<string,decimal>{{"a",amount}},
                Frontier=distance,Retained=distance});
        }
        Add(100,50);
        Add(45,500);
        Assert.Equal(1,plan.Best);
        Add(125,0);
        Assert.Equal(2,plan.Best);
    }

    [Fact]
    public void BadForecastDoesNotPoisonTheNextReadingOrAnotherCounter()
    {
        var o=Established(10);
        var forecast=Gain(30,30) with {Later=Frame(long.MaxValue)};
        foreach(var frame in new[]{forecast.Before,forecast.Omitted[0]}) frame.Counters.Add("b",0);
        foreach(var frame in new[]{forecast.End,forecast.Later}) frame.Counters.Add("b",500);
        var reading=o.Observe(4,3,forecast);
        Assert.Equal("a",Assert.Single(reading.UnverifiedCounters));
        Assert.Equal("b",Assert.Single(reading.Credits).Counter);
        Assert.Equal(40m,o.Observe(5,4,Gain(30,40)).Rewards["a"]);
        Assert.Equal(30m,o.Observe(6,3,Gain(30,900) with {Later=Frame(30)}).Rewards["a"]);
        Assert.Equal(40m,o.Observe(7,6,Gain(30,40)).Rewards["a"]);
    }

    [Theory]
    [InlineData(100,0)]
    [InlineData(-100,0)]
    [InlineData(0,100)]
    [InlineData(0,-100)]
    public void RetainsGroundAcrossPausesAndTracksSetbacksWithoutFarmingLoops(int x,int y)
    {
        var o=new ColdOutcomes();
        OutcomeReading Visit(int id,int parent,int step,bool passive=false) =>
            o.Observe(id,parent,Gain(0,0) with {Place=passive ?
                new(0,0,new byte[216]){Passive=new(step*x,step*y)} :
                new(step*x,step*y,new byte[216])});
        Assert.Equal(100,Visit(1,0,1).Retained);
        Assert.Equal(100,Visit(2,1,0).Retained);
        Assert.Equal(100,Visit(3,2,1,true).Retained);
        Assert.Equal(100,Visit(4,3,-1,true).Retained);
        var returned=Visit(5,4,-1,true);
        Assert.Equal(0,returned.Retained);
        Assert.Equal(100,returned.Frontier);
        Assert.False(Visit(6,5,1).Promising);
        Assert.Equal(200,Visit(7,1,1).Frontier);
        Assert.Equal(0,Visit(8,0,1,true).Frontier);
    }

    [Fact]
    public void RepeatedTexturesRequireBroadMotionAndASeparateControl()
    {
        const int width=192,height=128;
        var rng=new Random(412);
        var tile=Enumerable.Range(0,64*height).Select(_=>rng.Next(1<<24)).ToArray();
        int[] Scroll(int dy) => Enumerable.Range(0,width*height).Select(i=>
            tile[(i/width+height-dy)%height*64+i%64]).ToArray();
        var before=Scroll(0);
        var moved=Scroll(16);
        Assert.Equal(default,CameraMotion.Detect(before,moved,width,height));
        var active=PlaceSample.Measure(width,height,before,moved,moved,[before]);
        Assert.Equal(125,active.Y);
        Assert.Equal(0,active.X);
        var passive=PlaceSample.Measure(width,height,before,moved,moved,[moved]);
        Assert.Equal(0,passive.Y);
        Assert.Equal(125,passive.Passive.Y);
        Assert.Equal(0,PlaceSample.Measure(width,height,before,moved,before,[before]).Y);
        var local=before.ToArray();
        for(int y=16;y<40;y++) Array.Copy(moved,y*width,local,y*width,24);
        Assert.Equal(0,PlaceSample.Measure(width,height,before,local,local,[before]).Y);
    }

    [Fact]
    public void ReacquiringTheOriginCorrectsMissingMotion()
    {
        var o=new ColdOutcomes();
        var origin=Enumerable.Repeat((byte)1,64).ToArray();
        var away=Enumerable.Repeat((byte)2,64).ToArray();
        var moved=new PlaceSample(120,0,new byte[216]){BeforeLandmarks=origin,Landmarks=away};
        Assert.Equal(120,o.Observe(1,0,Gain(0,0) with {Place=moved}).Retained);
        var home=moved with { X=0,Landmarks=origin,BeforeLandmarks=away };
        var back=o.Observe(2,1,Gain(0,0) with {Place=home});
        Assert.Equal(0,back.Retained);
        Assert.Equal(120,back.Frontier);
    }

    [Fact]
    public void RetainedDistanceInfluencesSelectionWithoutOverridingMilestones()
    {
        var tree=EpisodeSearch<int>.Start(new([],[],""));
        var plan=new ColdSearch<int>(tree,new("root"));
        int Add(int parent,int retained,int score,int milestones=0)
        {
            int id=tree.Positions.Count;
            var a=new Experiment<int>(id.ToString(),"","",[id]);
            tree.Observe(new(parent,a,"try"),new(new(["change"],[],""),[],[],[id.ToString()],1,1,1));
            plan.Record(id,new(id.ToString(),1){Retained=retained,Frontier=250,Milestones=milestones,
                Rewards=new Dictionary<string,decimal>{{"a",score}}});
            return id;
        }
        int ahead=Add(0,250,10);
        Add(ahead,0,11);
        Assert.Equal(ahead,plan.Best);
        Assert.Equal(ahead,plan.Next(new(20,20,20,20),_=>[new("next","","",[9])])!.Parent);
        Assert.Equal(Add(0,0,1,1),plan.Best);
    }
}

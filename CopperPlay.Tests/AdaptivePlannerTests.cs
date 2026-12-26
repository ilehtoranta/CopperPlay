namespace CopperPlay.Tests;

public class AdaptivePlannerTests
{
    static readonly string Key=new('A',64),Other=new('B',64);
    static InputSegment[] Plan(string button)=>Enumerable.Range(0,6)
        .Select(_=>new InputSegment([button],8,0,0)).ToArray();

    [Fact]
    public void ExpandsAndResetsWithinBounds()
    {
        Assert.Equal(new SearchEffort(2,1),AdaptivePlanner.Effort(0,0));
        Assert.Equal(new SearchEffort(4,2),AdaptivePlanner.Effort(2,0));
        Assert.Equal(new SearchEffort(6,3),AdaptivePlanner.Effort(0,1));
        Assert.Equal(new SearchEffort(8,4),AdaptivePlanner.Effort(0,2));
        var view=new CourseFrame(new int[6144]);
        var demo=Enumerable.Range(0,40).Select(i=>new MotorExample(view,Plan(i%2==0?"a":"b")[0])).ToArray();
        var policy=new SuccessfulMoves(Key,demo,new HashSet<string>{"a","b"});
        var variants=AdaptivePlanner.Expand(policy,Key,view,3,AdaptivePlanner.Effort(100,0));
        Assert.Equal(8,variants.Length);
        Assert.Equal(8,variants.Select(v=>string.Concat(v.Plan.Select(p=>p.Held.Single()))).Distinct().Count());
        Assert.All(variants,v=>Assert.Equal(192,v.Plan.Sum(p=>p.Fields)));
    }

    [Fact]
    public void UnsafeBranchesNeverReachAdvisorAndPenaltiesBreakTies()
    {
        TrialEvidence[] trials=[new(Key,0,true,99,5,0,0),new(Key,1,false,3,1,1,3),new(Key,2,false,3,1,1,0)];
        Assert.Equal(new[]{2,1},AdaptivePlanner.Rank(Key,trials));
        Assert.Empty(AdaptivePlanner.Rank(Key,trials.Select(t=>t with {Loss=true}).ToArray()));
        trials[1]=trials[1] with {Anchor=Other};
        Assert.Throws<ArgumentException>(()=>AdaptivePlanner.Rank(Key,trials));
    }

    [Fact]
    public void FailureMemorySeparatesUnknownLocationsAndGameScopes()
    {
        var book=new FailureMemory(Key);
        book.Record(Key,Key,null,Plan("left"),true);
        book.Record(Key,Key,2,Plan("right"),false);
        var bytes=book.Encode();
        var copy=FailureMemory.Open(Key,bytes);
        Assert.Equal(3,copy.Risk(Key,Key,null,Plan("left")));
        Assert.Equal(0,copy.Risk(Key,Other,null,Plan("left")));
        Assert.Equal(1,copy.Risk(Key,Other,2,Plan("right")));
        Assert.Equal(0,copy.Risk(Key,Other,3,Plan("right")));
        Assert.Equal(0,copy.Risk(Key,Other,2,Plan("left")));
        Assert.Throws<InvalidDataException>(()=>FailureMemory.Open(Other,bytes));
        Assert.Throws<ArgumentException>(()=>copy.Record(Other,Key,2,Plan("right"),false));
        for(int i=0;i<300;i++) copy.Record(Key,Key,2,Plan("right"),true);
        bytes=copy.Encode();
        var again=FailureMemory.Open(Key,bytes);
        Assert.Equal(0,again.Risk(Key,Key,null,Plan("left")));
        Assert.Equal(12,again.Risk(Key,Key,2,Plan("right")));
        bytes="{}"u8.ToArray();
        Assert.Throws<InvalidDataException>(()=>FailureMemory.Open(Key,bytes));
    }

    [Fact]
    public void DelayedRespawnMarksOnlyRecentPrefixesOnce()
    {
        var memory=new FailureMemory(Key);
        memory.Observe(Key,Key,1,Plan("left"),10);
        memory.Observe(Key,Key,2,Plan("right"),200);
        memory.Observe(Key,Key,2,Plan("right"),248);
        Assert.Throws<ArgumentException>(()=>memory.Observe(Key,Key,3,Plan("left"),100));
        Assert.Throws<ArgumentException>(()=>memory.EndLife(100,320));
        memory.EndLife(400,320);
        memory.EndLife(400,320);
        Assert.Equal(0,memory.Risk(Key,Other,1,Plan("left")));
        Assert.Equal(1,memory.Risk(Key,Other,2,Plan("right")));
    }

    [Fact]
    public void ScrollHasDirectionAndIgnoresFlatScreens()
    {
        static CourseFrame View(int dy)=>new(Enumerable.Range(0,6144)
            .Select(i=>i/96-dy is 12 or 29 or 48?0xffffff:0).ToArray());
        Assert.Equal(6,AdaptivePlanner.VerticalShift(View(0),View(6)));
        Assert.Equal(-6,AdaptivePlanner.VerticalShift(View(6),View(0)));
        Assert.Null(AdaptivePlanner.VerticalShift(View(99),View(99)));
    }
}

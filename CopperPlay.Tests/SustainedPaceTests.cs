namespace CopperPlay.Tests;

public sealed class SustainedPaceTests
{
    [Fact]
    public void ReadsThroughTextureOnlyAfterLearningAndWithAnIntactFrame()
    {
        int[] Frame(int fill,bool texture)
        {
            int[] p=new int[40*14];
            for(int y=3;y<=10;y++)
            for(int x=3;x<=33;x++)
                p[y*40+x]=y is 3 or 10 || x is 3 or 33 ? 1 :
                    x<=3+fill ? 2 : texture ? 5+y : 0;
            return p;
        }
        var reader=new PaceReader();
        reader.Read(Frame(14,false),40,false);
        reader.Read(Frame(13,false),40);
        Assert.Empty(reader.Read(Frame(9,true),40));
        reader.Read(Frame(12,false),40);
        Assert.Equal(9,Assert.Single(reader.Read(Frame(9,true),40,false)).Value);
        var broken=Frame(8,true);
        broken[3*40+10]=0;
        Assert.Empty(reader.Read(broken,40));
    }

    [Fact]
    public void VerticalExtentAndAmbiguousReadings()
    {
        var gauge=new Indicator("vertical",2,3,6,100,81);
        var trace=PaceTrace.Learn(new[]{71,74,78,79,80,74,73,71,77,82,80,80}
            .Select(v=>new[]{gauge with {Value=v}}).ToArray());
        Assert.Equal(100,trace!.Extent);
        Assert.Null(trace.Read([gauge,gauge]));
        Assert.Null(trace.Read([gauge with {Missing=1}]));
    }

    [Fact]
    public void IntegratesByElapsedTimeAndIsInvariantToSegmentation()
    {
        var pace=SustainedPace.Measure(1,[2,10],[.5,.5]);
        Assert.Equal(.55,pace.Mean,10);
        Assert.Equal(4.5,pace.LostFieldsAt(1)!.Value,10);
        Assert.Equal(0,pace.LostFieldsAt(.3));
        Assert.Null(pace.LostFieldsAt(0));
        Assert.Equal(pace,SustainedPace.Measure(1,[1,2,6,10],[.75,.5,.5,.5]));
        Assert.Throws<ArgumentException>(()=>SustainedPace.Measure(1,[1,1],[1,1]));
        Assert.Throws<ArgumentException>(()=>SustainedPace.Measure(1,[1],[double.NaN]));
    }

    [Fact]
    public void SegmentsAdjacentControlsAndNeverBridgesMissingReadings()
    {
        var w=new PaceWindow();
        void Add(string key,int duration,int value)=>w.Observe(new([key],duration,0,0),
            value<0 ? [] : [new("horizontal",4,4,100,6,value)]);
        foreach(int value in new[]{71,74,78,79,80,74,73,71,77,82,80,80}) Add("a",4,value);
        Add("b",2,60);
        Add("b",8,60);
        Assert.Equal(10,w.Latest!.Fields);
        Assert.Equal(.62,w.Latest.Mean,8);
        Assert.Equal(2.25,w.Latest.LostFieldsAtEntry!.Value,8);
        Add("a",6,-1);
        Add("b",8,61);
        Assert.Null(w.Latest);
        Add("a",6,72);
        Assert.Equal(6,w.Latest!.RollingFields);
    }
}

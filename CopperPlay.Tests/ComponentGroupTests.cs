using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class ComponentGroupTests
{
    static int[] Picture(params (int x,int width,int color)[] parts)
    {
        int[] pixels=new int[192*96];
        foreach(var (x,width,color) in parts)
            for(int y=40;y<48;y++) Array.Fill(pixels,color,y*192+x,width);
        return pixels;
    }

    static int[] Body(int x)=>Picture((x,8,7),(x+8,6,9),(x+14,4,11));
    static int[] Pair(int x)=>Picture((x,8,7),(x+8,6,9));
    static VisualMemory PairView()=>VisualMemory.Empty.Observe(Pair(20),192)
        .Observe(Pair(23),192).Observe(Pair(26),192);
    static VisualMemory Reload(VisualMemory view)=>
        JsonSerializer.Deserialize<VisualMemory>(JsonSerializer.Serialize(view))!;
    static ControlPreview Preview=>new("","",1,new(0,0,0,0,0),0,0);

    [Fact]
    public void RepeatedLocalMotionSurvivesPersistenceAndCountsOnce()
    {
        var start=VisualMemory.Empty.Observe(Pair(20),192).Observe(Pair(23),192);
        Assert.Empty(start.Groups);
        var view=Reload(start).Observe(Pair(26),192);
        var group=Assert.Single(view.Groups);
        Assert.Equal(2,group.Parts.Length);
        var actual=view.Observe(Pair(29),192);
        var idle=view.Observe(Pair(26),192);
        Assert.Equal(new TrackDelta(group.Id,3,0),Assert.Single(view.Compare(Preview,actual,idle).Objects));
        Assert.Equal(2,actual.Objects.Length);
        Assert.Empty(view.Observe(Picture((29,8,7),(34,6,9)),192).Groups);
    }

    [Fact]
    public void MultipleInsertsFormOneObjectWithoutAbsorbingDistantMotion()
    {
        var view=VisualMemory.Empty;
        foreach(int x in new[]{20,23,26,29})
        {
            var frame=Picture((x,20,7),(130,8,5));
            // A tall enclosure avoids the independent horizontal bar detector.
            for(int y=36;y<52;y++) Array.Fill(frame,7,y*192+x,20);
            for(int y=42;y<46;y++)
            {
                Array.Fill(frame,9,y*192+x+4,4);
                Array.Fill(frame,11,y*192+x+8,4);
            }
            view=view.Observe(frame,192);
        }
        Assert.Equal(3,Assert.Single(view.Groups).Parts.Length);
    }

    [Fact]
    public void OcclusionRetainsIdentityTemporarilyWithoutClaimingVisibility()
    {
        var view=PairView();
        var hidden=view.Observe(Picture((29,8,7)),192);
        Assert.Equal(1,Assert.Single(hidden.Groups).Missing);
        Assert.Equal(Assert.Single(view.Groups).Id,Assert.Single(Reload(hidden).Observe(Pair(32),192).Groups).Id);
        Assert.Empty(hidden.Observe(Picture((32,8,7)),192).Observe(Picture((35,8,7)),192).Groups);
    }

    [Fact]
    public void RejectsGlobalFlowStaticAdjacencyAndBridges()
    {
        var scroll=VisualMemory.Empty;
        var still=VisualMemory.Empty;
        var chain=VisualMemory.Empty;
        foreach(int x in new[]{20,23,26,29})
        {
            scroll=scroll.Observe(Picture((x,8,7),(x+8,6,9),(x+70,7,5)),192);
            still=still.Observe(Pair(20),192);
            chain=chain.Observe(Body(x),192);
        }
        Assert.Empty(scroll.Groups);
        Assert.Empty(still.Groups);
        Assert.Empty(chain.Groups);
    }

    [Fact]
    public void JointAnimationCanBindStationaryComponents()
    {
        var view=VisualMemory.Empty;
        foreach(int width in new[]{6,8,6})
            view=view.Observe(Picture((30-width,width,7),(30,width,9)),192);
        Assert.Equal(2,Assert.Single(view.Groups).Parts.Length);
    }

    [Fact]
    public void SymmetricSplitKeepsParentWhenNeitherPieceWinsAssignment()
    {
        var view=VisualMemory.Empty;
        foreach(int x in new[]{20,23,26,29}) view=view.Observe(Picture((x,18,7)),192);
        var id=Assert.Single(view.Objects).Id;
        int[] Pieces(int x)=>Picture((x,8,7),(x+10,8,7));
        var split=view.Observe(Pieces(32),192);
        Assert.Equal(id,Assert.Single(split.Groups).Id);
        var next=Reload(split).Observe(Pieces(35),192);
        var g=Assert.Single(next.Groups);
        Assert.Equal(2,g.Samples);
        Assert.Equal(2,g.Parts.Length);
        Assert.Equal(id,g.Id);
        var actual=next.Observe(Pieces(38),192);
        var idle=next.Observe(Pieces(35),192);
        Assert.Equal(new TrackDelta(id,3,0),Assert.Single(next.Compare(Preview,actual,idle).Objects));
        var restored=next.Observe(Picture((38,18,7)),192);
        Assert.Empty(restored.Groups);
        Assert.Contains(restored.Objects,t=>t.Id==id && t.Missing==0);
    }
}

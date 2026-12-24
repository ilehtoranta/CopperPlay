using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class IdentityTests
{
    static int[] Frame(int x=-1,int color=7,int size=8,bool crowd=false)
    {
        var pixels=new int[192*128];
        if(crowd)
            for(int i=0;i<32;i++)
                for(int y=0;y<5;y++) Array.Fill(pixels,20+i,(5+i/8*12+y)*192+8+i%8*20,5);
        if(x>=0)
            for(int y=90-size/2;y<90+size/2;y++) Array.Fill(pixels,color,y*192+x-size/2,size);
        return pixels;
    }

    static VisualMemory Moving()
    {
        var v=VisualMemory.Empty;
        foreach(int x in new[]{30,33,36,39}) v=v.Observe(Frame(x),192);
        return v;
    }

    [Fact]
    public void RecoversAfterCrowdedOcclusionCameraMotionAndRestore()
    {
        var view=Moving();
        int id=Assert.Single(view.Objects).Id;
        for(int i=0;i<5;i++)
            view=view.Observe(Frame(crowd:true),192,camera:new(1,0));
        Assert.Equal(32,view.Objects.Length);
        Assert.Equal(id,Assert.Single(view.Reserve).Id);
        Assert.DoesNotContain(view.Objects,o=>o.Id==id);
        view=JsonSerializer.Deserialize<VisualMemory>(JsonSerializer.Serialize(view))!;
        view=view.Observe(Frame(62,7,16,true),192);
        var recovered=Assert.Single(view.Reserve,o=>o.Id==id);
        Assert.Equal(0,recovered.Missing);
        Assert.Equal(3,recovered.Dx);
        Assert.Equal(5,recovered.Samples);
        view=view.Observe(Frame(65,7,16),192);
        Assert.Equal(id,Assert.Single(view.Objects,o=>o.Missing==0).Id);
    }

    [Fact]
    public void ReplaysEveryDetectionFromAnIndependentFork()
    {
        var start=Moving();
        List<ObjectTrack[]> frames=[];
        var first=start.ObserveWithDetections(Frame(42),192,frames.Add);
        var second=first.ObserveWithDetections(Frame(45),192,frames.Add);
        EncounterSample[] samples=[new([],[.2],.6),new([],[.3],.5)];
        var trial=new AttributionTrial(start.Objects,[2,4],[samples,samples,samples,samples]);
        var capture=new DetectionReplay(start,2,Enumerable.Range(0,4).Select(_=>frames.ToArray()).ToArray());
        var result=capture.Reobserve(trial);
        foreach(var path in result.Paths)
        {
            Assert.Equal(first.Objects,path[0].Objects);
            Assert.Equal(second.Objects,path[1].Objects);
            Assert.Equal(.5,path[1].Pace);
        }
        Assert.Empty(samples[0].Objects);
        Assert.Throws<InvalidDataException>(()=>capture.Reobserve(trial with {Times=[4,2]}));
        Assert.Throws<InvalidDataException>(()=>capture.Reobserve(trial with {Origin=[]}));
    }

    [Fact]
    public void FollowsAnimatedColourAndScaleInBothDirections()
    {
        var view=Moving();
        int id=Assert.Single(view.Objects).Id;
        int x=39;
        foreach(var (size,color) in new[]{(16,11),(8,7),(16,7),(8,11),(8,7)})
        {
            view=view.Observe(Frame(x+=3,color,size),192);
            var track=Assert.Single(view.Objects);
            Assert.Equal(id,track.Id);
            Assert.Equal(7,track.FirstColor);
            Assert.Equal(color,track.Color);
            Assert.Equal(size,track.Width);
        }
    }

    [Fact]
    public void PausedMotionCannotTransferAnIdToAnAdjacentAnimation()
    {
        static int[] Rows(int offset,bool both=true)
        {
            var pixels=new int[192*128];
            for(int y=30;y<35;y++)
            {
                if(both) Array.Fill(pixels,7,(offset+y)*192+20,36);
                Array.Fill(pixels,8,(offset+y+5)*192+20,36);
            }
            return pixels;
        }
        var view=VisualMemory.Empty;
        foreach(int dy in new[]{0,4,8,12}) view=view.Observe(Rows(dy),192);
        var lower=view.Objects.Single(o=>o.Color==8);
        var paused=view.Observe(Rows(12),192);
        Assert.Equal(2,paused.Objects.Count(o=>o.Missing==0));
        var lost=view.Observe(Rows(12,false),192).Observe(Rows(15,false),192);
        Assert.Equal(lower.Id,Assert.Single(lost.Objects,o=>o.Missing==0).Id);
    }

    [Fact]
    public void DoesNotAssignAnAmbiguousOrImplausibleReturn()
    {
        var view=Moving().Observe(Frame(),192);
        int id=Assert.Single(view.Objects).Id;
        var split=Frame(40);
        for(int y=86;y<94;y++) Array.Fill(split,7,y*192+46,8);
        var uncertain=view.Observe(split,192);
        Assert.DoesNotContain(uncertain.Objects,o=>o.Id==id && o.Missing==0);
        var wrong=view.Observe(Frame(100,11),192);
        Assert.DoesNotContain(wrong.Objects,o=>o.Id==id && o.Missing==0);
        var incompatible=Frame();
        for(int y=88;y<92;y++) Array.Fill(incompatible,11,y*192+37,16);
        Assert.DoesNotContain(view.Observe(incompatible,192).Objects,o=>o.Id==id && o.Missing==0);
        for(int i=0;i<6;i++) view=view.Observe(Frame(),192);
        Assert.Empty(view.Objects);
        Assert.NotEqual(id,Assert.Single(view.Observe(Frame(63),192).Objects).Id);
    }
}
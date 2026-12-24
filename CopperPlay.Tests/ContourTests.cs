using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class ContourTests
{
    const int Width=160;
    static int[] Frame(int cx,int w=12,int h=10,int bridge=0,bool vertical=false)
    {
        var image=new int[Width*Width];
        void Paint(int x,int y,int width,int height)
        {
            for(int j=y;j<y+height;j++)
            for(int i=x;i<x+width;i++) image[vertical ? i*Width+j : j*Width+i]=7;
        }
        Paint(cx-w/2,50-h/2,w,h);
        if(bridge>0)
        {
            Paint(90,0,70,Width);
            Paint(cx+w/2,50-bridge/2,90-cx-w/2,bridge);
        }
        return image;
    }

    static VisualMemory Moving(bool vertical=false)
    {
        var view=VisualMemory.Empty;
        foreach(int x in new[]{40,43,46,49}) view=view.Observe(Frame(x,vertical:vertical),Width);
        return view;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FollowsMeasuredLobeThroughSceneryAndRelease(bool vertical)
    {
        var origin=Moving(vertical);
        var id=Assert.Single(origin.Objects).Id;
        var current=origin;
        List<ObjectTrack[]> detections=[];
        foreach(int x in new[]{52,55,58,61})
        {
            var image=Frame(x,bridge:x==61 ? 0 : 1,vertical:vertical);
            var live=current.Observe(image,Width);
            current=current.ObserveWithDetections(image,Width,detections.Add);
            var part=Assert.Single(current.Objects,o=>o.Missing==0 && o.Id==id);
            Assert.Equal(x-1,vertical ? part.Y : part.X);
            Assert.Equal(120,part.Area);
            Assert.Equal(part,Assert.Single(live.Objects));
        }
        EncounterSample[] samples=detections.Select(_=>new EncounterSample([],[],.5)).ToArray();
        var trial=new AttributionTrial(origin.Objects,[2,4,6,8],[samples,samples,samples,samples]);
        var capture=new DetectionReplay(origin,2,Enumerable.Range(0,4).Select(_=>detections.ToArray()).ToArray());
        var replay=JsonSerializer.Deserialize<DetectionReplay>(JsonSerializer.Serialize(capture))!;
        foreach(var path in replay.Reobserve(trial).Paths)
        foreach(var sample in path)
            Assert.Equal(id,Assert.Single(sample.Objects,o=>o.Missing==0 && o.Area==120).Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MaintainsIdentityAcrossAnisotropicExpansionAndContraction(bool vertical)
    {
        var view=Moving(vertical);
        var id=Assert.Single(view.Objects).Id;
        foreach(int x in new[]{52,55,58})
        {
            int size=x==58 ? 12 : 40;
            view=view.Observe(Frame(x,size,vertical:vertical),Width);
            var part=Assert.Single(view.Objects,t=>t.Missing==0 && t.Id==id);
            Assert.Equal(size*10,part.Area);
            Assert.Equal(3,vertical ? part.Dy : part.Dx);
        }
    }

    [Fact]
    public void RejectsDisplacedExpansionAndAbsorptionOfAnotherTrack()
    {
        var view=Moving();
        var original=Assert.Single(view.Objects);
        Assert.DoesNotContain(view.Observe(Frame(61,40),Width).Objects,
            o=>o.Missing==0 && o.Id==original.Id);
        var neighbour=original with {Id=view.NextId,X=original.X+16};
        view=view with {Objects=[original,neighbour],NextId=view.NextId+1};
        Assert.DoesNotContain(view.Observe(Frame(52,40),Width).Objects,
            o=>o.Missing==0 && o.Id==original.Id);
    }

    [Fact]
    public void ASeparatedEndOfAnObjectIsNotAnExtremeContraction()
    {
        var whole=Frame(60,40);
        var view=VisualMemory.Empty;
        for(int i=0;i<4;i++) view=view.Observe(whole,Width);
        var original=Assert.Single(view.Objects);
        var cut=(int[])whole.Clone();
        for(int y=45;y<55;y++) Array.Fill(cut,0,y*Width+50,6);
        var split=view.Observe(cut,Width);
        var group=Assert.Single(split.Groups);
        Assert.Equal(original.Id,group.Id);
        Assert.Equal(2,group.Parts.Length);
        Assert.DoesNotContain(split.Objects,t=>t.Id==original.Id && t.Width==10);
    }

    [Fact]
    public void RefusesBroadAttachmentsSolidFieldsAndCompetingOwners()
    {
        var origin=Moving();
        var prior=Assert.Single(origin.Objects);
        foreach(var frame in new[]{Frame(52,bridge:7),Enumerable.Repeat(7,Width*Width).ToArray()})
            Assert.DoesNotContain(origin.Observe(frame,Width).Objects,o=>o.Missing==0);
        var ambiguous=origin with {Objects=[prior,prior with {Id=prior.Id+1,X=prior.X+1}]};
        Assert.DoesNotContain(ambiguous.Observe(Frame(52,bridge:1),Width).Objects,o=>o.Missing==0);
    }
}

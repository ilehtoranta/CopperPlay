using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class SegmentationTests
{
    static int[] Frame(int width,int height)
    {
        var pixels=new int[192*128];
        for(int y=40;y<40+height;y++) Array.Fill(pixels,7,y*192+50,width);
        return pixels;
    }

    [Theory]
    [InlineData(36,3,36,2)]
    [InlineData(3,36,2,36)]
    [InlineData(3,4,3,3)]
    [InlineData(64,8,68,8)]
    public void RepeatedSizeTransitionsRemainMeasuredWithoutNewIdentities(int w,int h,int nextW,int nextH)
    {
        var origin=VisualMemory.Empty.Observe(Frame(w,h),192).Observe(Frame(w,h),192);
        var id=Assert.Single(origin.Objects).Id;
        List<ObjectTrack[]> raw=[];
        var view=origin;
        foreach(var pixels in new[]{Frame(w,h),Frame(nextW,nextH),Frame(nextW,nextH)})
        {
            var ordinary=view.Observe(pixels,192);
            view=view.ObserveWithDetections(pixels,192,raw.Add);
            Assert.Equal(ordinary.Objects,view.Objects);
            Assert.Equal(ordinary.NextId,view.NextId);
        }

        Assert.True(Assert.Single(raw[1]).RecoveryOnly);
        EncounterSample[] samples=Enumerable.Range(0,3).Select(_=>new EncounterSample([],[],.5)).ToArray();
        var trial=new AttributionTrial(origin.Objects,[2,4,6],[samples,samples,samples,samples]);
        var capture=new DetectionReplay(origin,2,Enumerable.Range(0,4).Select(_=>raw.ToArray()).ToArray());
        var saved=JsonSerializer.Deserialize<DetectionReplay>(JsonSerializer.Serialize(capture))!;
        foreach(var path in saved.Reobserve(trial).Paths)
        foreach(var sample in path.Skip(1))
        {
            var segment=Assert.Single(sample.Additional);
            Assert.Equal(id,segment.Id);
            Assert.Equal(nextW*nextH,segment.Area);
            Assert.Equal(nextW,segment.Width);
            Assert.Equal(nextH,segment.Height);
            Assert.False(segment.RecoveryOnly);
        }
    }

    [Fact]
    public void NeitherAmbiguousStripsNorOneUnconfirmedSampleCanReplaceATrack()
    {
        var view=VisualMemory.Empty.Observe(Frame(36,3),192).Observe(Frame(36,3),192);
        var ambiguous=new int[192*128];
        foreach(int y in new[]{39,40,43,44}) Array.Fill(ambiguous,7,y*192+50,36);
        foreach(var images in new[]{new[]{ambiguous,ambiguous},new[]{Frame(36,2),new int[192*128]}})
        {
            var current=view;
            List<ObjectTrack[]> detections=[[]];
            List<EncounterSample> samples=[new(view.Objects,[],.5)];
            foreach(var frame in images)
            {
                current=current.ObserveWithDetections(frame,192,detections.Add);
                samples.Add(new(current.Objects,[],.5));
            }
            var trace=samples.ToArray();
            TrackContinuity.Extend(trace,detections,[2,4,6]);
            Assert.All(trace,s=>Assert.Empty(s.Additional));
        }
    }

    [Fact]
    public void RejectsNoiseAndBoundsRecoveryCandidates()
    {
        var image=new int[192*128];
        for(int y=0;y<40;y++)
        for(int j=0;j<2;j++) Array.Fill(image,7,(3*y+j)*192+8,12);
        Array.Fill(image,9,121*192,50);
        var view=VisualMemory.Empty.ObserveWithDetections(image,192,parts=>
        {
            Assert.Equal(32,parts.Length);
            Assert.All(parts,p=>Assert.True(p.RecoveryOnly && p.Color==7));
        });
        Assert.Empty(view.Objects);
        Assert.Empty(view.Groups);
        Assert.Equal(1,view.NextId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThinRunsContinueMeasuredStripsWithoutSeedingTracks(bool vertical)
    {
        int[] Image(int thickness)=>vertical ? Frame(thickness,36) : Frame(36,thickness);
        var view=VisualMemory.Empty.Observe(Image(3),192).Observe(Image(3),192);
        var id=Assert.Single(view.Objects).Id;
        List<ObjectTrack[]> raw=[];
        List<EncounterSample> samples=[];
        foreach(int thickness in new[]{3,2,1,1})
        {
            view=view.ObserveWithDetections(Image(thickness),192,raw.Add);
            samples.Add(new(view.Objects,[],.5));
        }
        var path=samples.ToArray();
        TrackContinuity.Extend(path,raw,[2,4,6,8]);
        Assert.True(Assert.Single(raw[^1]).RecoveryOnly);
        Assert.Empty(VisualMemory.Empty.ObserveWithDetections(Image(1),192,_=>{}).Objects);
        foreach(var sample in path.Skip(2))
        {
            var part=Assert.Single(sample.Additional);
            Assert.Equal((id,36),(part.Id,part.Area));
        }
    }

    [Fact]
    public void ClutterCannotCrowdOutNearbyRecoveryMeasurements()
    {
        var view=VisualMemory.Empty;
        for(int i=0;i<3;i++) view=view.Observe(Frame(12,3),192);
        var image=Frame(12,2);
        for(int i=0;i<36;i++)
        for(int j=0;j<2;j++) Array.Fill(image,9,(3*i+j)*192+110,32);
        view.ObserveWithDetections(image,192,parts=>
        {
            Assert.Equal(32,parts.Count(o=>o.Color==9));
            Assert.True(Assert.Single(parts,o=>o.Color==7).RecoveryOnly);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GrowingStripDoesNotJumpToADisjointFragment(bool vertical)
    {
        int[] Image(int span,bool rival)
        {
            int[] pixels=new int[192*192];
            void Draw(int left,int length)
            {
                for(int u=left;u<left+length;u++)
                for(int v=70;v<74;v++) pixels[vertical ? u*192+v : v*192+u]=7;
            }
            Draw(155-span,span);
            if(rival) Draw(48,30);
            return pixels;
        }

        var view=VisualMemory.Empty;
        foreach(int span in new[]{57,59,61}) view=view.Observe(Image(span,false),192);
        var id=Assert.Single(view.Objects).Id;
        List<ObjectTrack[]> detections=[];
        List<EncounterSample> samples=[];
        foreach(int span in new[]{63,65,67,69,71})
        {
            var image=Image(span,span>65);
            var live=view.Observe(image,192);
            view=view.ObserveWithDetections(image,192,detections.Add);
            Assert.Equal(live.Objects,view.Objects);
            samples.Add(new(view.Objects,[],.5));
        }
        var path=samples.ToArray();
        TrackContinuity.Extend(path,detections,[2,4,6,8,10]);
        for(int i=2;i<path.Length;i++)
        {
            Assert.DoesNotContain(path[i].Objects,t=>t.Id==id && t.Missing==0);
            var recovered=Assert.Single(path[i].Additional,t=>t.Id==id);
            Assert.Equal(63+2*i,vertical ? recovered.Height : recovered.Width);
        }
    }

    [Fact]
    public void CrowdingCannotRedirectAnEstablishedTrackToADifferentSilhouette()
    {
        int[] Scene(bool crowded)
        {
            var image=new int[256*192];
            for(int y=16;y<24;y++) Array.Fill(image,7,y*256+16,12);
            if(!crowded) return image;
            // Put a larger L-shaped component and 63 unrelated regions
            // ahead of the original in the area-ranked foreground list.
            for(int y=25;y<35;y++)
            for(int x=20;x<36;x++)
                if(x<30 || y<28) image[y*256+x]=7;
            for(int n=0;n<63;n++)
            for(int row=0;row<10;row++)
                Array.Fill(image,5,(50+n/12*16+row)*256+8+n%12*16,12);
            return image;
        }
        var view=VisualMemory.Empty;
        for(int i=0;i<4;i++) view=view.Observe(Scene(false),256);
        int id=Assert.Single(view.Objects).Id;
        List<ObjectTrack[]> raw=[];
        List<EncounterSample> samples=[];
        foreach(bool crowded in new[]{false,true,true})
        {
            view=view.ObserveWithDetections(Scene(crowded),256,raw.Add);
            samples.Add(new(view.Objects,[],.5));
        }
        var path=samples.ToArray();
        TrackContinuity.Extend(path,raw,[2,4,6]);
        Assert.Equal(65,raw[1].Length);
        Assert.Equal(96,raw[1][64].Area);
        Assert.DoesNotContain(path[1].Objects,t=>t.Id==id && t.Missing==0);
        Assert.Equal(96,Assert.Single(path[1].Additional,t=>t.Id==id).Area);
    }
}

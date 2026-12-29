using System.Text.Json;

namespace CopperPlay.Tests;

public class AutoMapperTests
{
    static readonly string Scope=new('A',64);
    static AutoMapper Create()=>new(Scope,96,64,16);
    static int[] Frame(int x=0,int y=0,int seed=1)
    {
        var rng=new Random(seed);
        var world=Enumerable.Range(0,320*160).Select(_=>rng.Next(0x1000000)).ToArray();
        return Enumerable.Range(0,96*64).Select(i=>world[(y+56+i/96)*320+64+x+i%96]).ToArray();
    }

    [Fact]
    public void StitchesNegativeOffsetsAndRetainsTransparentUnseenCorners()
    {
        var map=Create();
        map.Capture(Frame());
        var frame=map.Capture(Frame(-12,10));
        Assert.Equal(new PixelPoint(-12,10),frame!.Camera);
        var sheet=Assert.Single(map.Areas);
        var pic=sheet.Render();
        Assert.Equal((-12,0,108,74),(pic.Left,pic.Top,pic.Width,pic.Height));
        Assert.Equal(0,pic.Argb[0]);
        Assert.Equal(0,pic.Argb[^1]);
        Assert.Equal(Frame(-12,10)[0],pic.Argb[10*108]&0xffffff);
        Assert.Equal(2*96*64-84*54,sheet.SeenPixels);
        Assert.Equal(sheet.SeenPixels,pic.Argb.LongCount(c=>c!=0));
        Assert.Throws<InvalidOperationException>(()=>sheet.Render(16));
        Assert.Throws<ArgumentException>(()=>sheet.Mark(new(-2,0),"unknown"));
    }

    [Fact]
    public void RejectsBlankAndIsolatedCutsThenRevisitsTheFirstArea()
    {
        var map=Create();
        Assert.Null(map.Capture(new int[96*64]));
        Assert.Empty(map.Areas);
        map.Capture(Frame());
        Assert.Null(map.Capture(Frame(seed:2)));
        Assert.Single(map.Areas);
        Assert.Equal(0,map.Capture(Frame(8))!.Area);
        Assert.Null(map.Capture(Frame(seed:2)));
        Assert.Equal(1,map.Capture(Frame(12,seed:2))!.Area);
        var returned=map.Capture(Frame(4));
        Assert.True(returned!.Reacquired);
        Assert.Equal(0,returned.Area);
        Assert.Equal(new PixelPoint(4,0),returned.Camera);
        Assert.Equal(2,map.Areas.Count);
    }

    [Fact]
    public void ReacquiresOldSceneryAcrossARewindAndArchiveRoundTrip()
    {
        var map=Create();
        for(int i=0;i<8;i++) map.Capture(Frame(18*i));
        map.Current!.Mark(new(32,18),"Stairs & gate");
        var archive=JsonSerializer.Deserialize<AutoMapArchive>(JsonSerializer.Serialize(map.Save()))!;
        var resumed=AutoMapper.Restore(Scope,archive);
        Assert.Equal(map.Current.Render().Argb,resumed.Current!.Render().Argb);
        long area=resumed.Current.SeenPixels;
        var frame=resumed.Capture(Frame(6));
        Assert.True(frame!.Reacquired);
        Assert.Equal(new PixelPoint(6,0),frame.Camera);
        Assert.Equal(area,resumed.Current.SeenPixels);
        Assert.Equal("Stairs & gate",Assert.Single(resumed.Current.Pins).Label);
        resumed.Current.RemovePin(0);
        Assert.Empty(resumed.Current.Pins);
        Assert.Single(map.Current.Pins);
        Assert.Throws<InvalidDataException>(()=>AutoMapper.Restore(new('B',64),archive));
        archive.Areas[0].Tiles[0].Support[0]=255;
        Assert.Throws<InvalidDataException>(()=>AutoMapper.Restore(Scope,archive));
    }

    [Fact]
    public void MovingObjectsAreEstimatesAndPersistentSceneryReplacesThem()
    {
        var map=Create();
        var first=Frame();
        map.Capture(first);
        var changed=Frame();
        for(int y=26;y<38;y++)
        for(int x=42;x<54;x++) changed[y*96+x]^=0x8fffff;
        var hint=map.Capture(changed);
        Assert.NotNull(hint!.Player);
        Assert.All(map.Current!.Cells,c=>Assert.Equal(0,c.Visits));
        for(int i=0;i<4;i++) map.Capture(first);
        var image=map.Current.Render();
        Assert.Equal(first,image.Argb.Select(p=>p&0xffffff));
        var verified=map.Capture(Frame(12),new(32,10));
        Assert.Equal(new PixelPoint(44,10),verified!.Player);
        Assert.Equal(1,map.Current.Cells.Sum(c=>c.Visits));
    }

    [Fact]
    public void RepeatedLandmarksRequireDetailAndExcludeExistingPins()
    {
        var pixels=Frame();
        for(int y=15;y<=25;y++)
        {
            Array.Copy(pixels,y*96+15,pixels,y*96+55,11);
            Array.Fill(pixels,123,y*96+34,11);
        }
        var map=Create();
        map.Capture(pixels);
        var area=map.Current!;
        area.Mark(new(20,20),"Sign");
        Assert.Equal(new PixelPoint(60,20),Assert.Single(area.FindSimilar(new(20,20))));
        Assert.Empty(area.FindSimilar(new(39,20)));
        area.Mark(new(60,20),"Sign");
        Assert.Empty(area.FindSimilar(new(20,20)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void IntegerScaleDoesNotDependOnSamplePhase(int phase)
    {
        int[] Double(int x)
        {
            var source=Frame(x);
            return Enumerable.Range(0,190*126)
                .Select(i=>source[(i/190+phase)/2*96+(i%190+phase)/2]).ToArray();
        }
        var map=new AutoMapper(Scope,190,126);
        map.Capture(Double(0));
        Assert.Equal(new PixelPoint(20,0),map.Capture(Double(10))!.Camera);
    }

    [Fact]
    public void RepeatingWallAndFixedSpriteDoNotHideAFullTileOfScrolling()
    {
        const int width=160,height=96;
        var rng=new Random(7);
        var tiles=Enumerable.Range(0,16*16).Select(_=>rng.Next(0x1000000)).ToArray();
        int[] Scene(int origin)
        {
            int[] frame=new int[width*height];
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
            {
                int wx=x+origin;
                int pixel=tiles[(y%16)*16+wx%16];
                // A few distinctive stones move with the scenery.
                if(wx is >=82 and <90 && y is >=12 and <48) pixel^=0x337799;
                if(x is >=72 and <84 && y is >=58 and <70) pixel=x*256+y;
                if(x>=130 && y>=70) pixel=AutoMapper.Masked;
                frame[y*width+x]=pixel;
            }
            return frame;
        }
        var map=new AutoMapper(Scope,width,height);
        map.Capture(Scene(32));
        Assert.Equal(new PixelPoint(-16,0),map.Capture(Scene(16))!.Camera);
        Assert.Equal(new PixelPoint(-32,0),map.Capture(Scene(0))!.Camera);
        Assert.Equal(new PixelPoint(-16,0),map.Capture(Scene(16))!.Camera);
    }

    [Fact]
    public void MasksOverlaysAndCopiesTheCaptureBuffer()
    {
        var map=Create();
        var blank=new int[96*64];
        blank[0]=AutoMapper.Masked;
        Assert.Null(map.Capture(blank));
        Assert.Empty(map.Areas);
        var pixels=Frame();
        pixels[25]=AutoMapper.Masked;
        map.Capture(pixels);
        Assert.False(map.Current!.Contains(new(25,0)));
        Assert.Equal(0,map.Current.Render().Argb[25]);
        Frame(12).CopyTo(pixels,0);
        Assert.Equal(new PixelPoint(12,0),map.Capture(pixels)!.Camera);
        Assert.True(map.Current.Contains(new(25,0)));
        Assert.Throws<ArgumentException>(()=>map.Capture([]));
        Assert.Throws<ArgumentException>(()=>map.Capture(pixels,new(96,0)));
        Assert.Equal(1,map.Capture(pixels,newArea:true)!.Area);
    }
}

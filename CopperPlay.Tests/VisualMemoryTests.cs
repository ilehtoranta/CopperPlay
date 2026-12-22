using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class VisualMemoryTests
{
    private static int[] Frame(int fill,int x,bool vertical=false)
    {
        int[] pixels=new int[128*128];
        for(int i=10;i<60;i++)
        for(int j=8;j<16;j++)
            pixels[vertical?128*i+j:128*j+i]=i==10||i==59||j==8||j==15 ? 4 : i<=10+fill?3:0;
        if(x>=0) for(int y=70;y<78;y++) Array.Fill(pixels,6,128*y+x,10);
        return pixels;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LearnsFixedGaugeAndComparesPrivateFutures(bool vertical)
    {
        var a=VisualMemory.Empty.Observe(Frame(0,20,vertical),128);
        var b=a.Observe(Frame(7,22,vertical),128);
        var idle=b.Observe(Frame(7,24,vertical),128);
        var actual=b.Observe(Frame(16,28,vertical),128);
        var p=b.Compare(new("c","t",8,new(0,0,0,0,0),0,4),actual,idle);
        var delta=Assert.Single(p.Indicators);
        Assert.Equal(16,delta.Actual);
        Assert.Equal(7,delta.Idle);
        Assert.Equal(4,Assert.Single(p.Objects).Dx);
        Assert.Equal(7,Assert.Single(b.Indicators).Value);
        Assert.Equal(0,p.Advantage);
        Assert.Empty(b.Compare(p,idle,idle).Indicators);
    }

    [Fact]
    public void PreservesIdentityThroughCameraShiftAndBriefOcclusion()
    {
        var s=VisualMemory.Empty.Observe(Frame(4,20),128);
        var id=Assert.Single(s.Objects).Id;
        s=s.Observe(Frame(4,40),128,camera:new(20,0));
        Assert.Equal(0,Assert.Single(s.Objects).Dx);
        s=s.Observe(Frame(4,-1),128);
        Assert.Equal(1,Assert.Single(s.Objects).Missing);
        s=JsonSerializer.Deserialize<VisualMemory>(JsonSerializer.Serialize(s))!;
        s=s.Observe(Frame(4,42),128);
        Assert.Equal(id,Assert.Single(s.Objects).Id);
        Assert.Equal(1,Assert.Single(s.Objects).Dx);
        for(int i=0;i<3;i++) s=s.Observe(Frame(4,-1),128);
        Assert.Empty(s.Objects);
        Assert.NotEqual(id,Assert.Single(s.Observe(Frame(4,42),128).Objects).Id);
    }

    [Fact]
    public void NumericFieldsStaySeparateAndAmbiguousObjectsAreNotAssigned()
    {
        Indicator number=new("number",70,12,16,8,7);
        var a=VisualMemory.Empty.Observe(Frame(4,20),128,[number]);
        var split=Frame(4,13);
        for(int y=70;y<78;y++) Array.Fill(split,6,128*y+27,10);
        var b=a.Observe(split,128,[number with {Value=8}]);
        Assert.Equal(1,Assert.Single(b.Objects).Missing);
        Assert.Equal(1,b.Indicators.Single(f=>f.Kind=="number").Changes);
    }
}

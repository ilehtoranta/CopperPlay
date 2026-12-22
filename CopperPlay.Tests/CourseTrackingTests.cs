using CopperPlay;
using System.Text.Json;

public sealed class CourseTrackingTests
{
    private static readonly Motor A=new("device-19",5),B=new("device-12",5),Idle=new("device-42",5);
    private static readonly Motor[] Menu=[Idle,A,B];

    // Only the evaluator sees which way each device moves the scene.
    private static CourseFrame Scene(int offset,int time,bool rotated=false,bool alternate=false,bool still=false)
    {
        int[] pixels=new int[96*64];
        for(int y=0;y<64;y++)
        for(int x=0;x<96;x++)
        {
            int u=rotated ? y : x,v=rotated ? x : y;
            int center=(rotated ? 32 : 48)+offset;
            int foreground=alternate ? 0x3333ad : 0xe9aa31;
            bool strip=Math.Abs(u-center)<(rotated ? 13 : 20);
            bool mark=(v+(still ? 0 : time))%7==0 && Math.Abs(u-center)<=4;
            int color=strip ? mark ? 0xeeeeee : foreground+(time%2)*0x030303 : 0x118834;
            pixels[y*96+x]=color;
        }
        return CourseFrame.Sample(pixels,96,64);
    }

    [Theory]
    [InlineData(1,false,false)]
    [InlineData(-1,false,true)]
    [InlineData(1,true,true)]
    [InlineData(-1,true,false)]
    public void LearnsFromPicturesAndCorrectsBothDirections(int side,bool rotated,bool swap)
    {
        var nav=new Navigation();
        int t=0,x=0;
        void Observe(Motor m)
        {
            x+=(m==Idle ? 0 : m==A ? 2 : -2)*(swap ? -1 : 1);
            nav.Course.See(Scene(x,++t,rotated,swap),m,nav.Memory,"sample-"+t);
        }
        nav.Course.See(Scene(0,t,rotated,swap),null);
        for(int i=0;i<5;i++) { Observe(A); Observe(B); }
        x=side*(rotated ? 12 : 20);
        for(int i=0;i<4;i++) Observe(Idle);
        Assert.True(nav.Course.Displaced);
        for(int i=0;i<32 && nav.Course.Displaced;i++)
        {
            var chosen=nav.Course.Select(Menu,nav.Memory)??Idle;
            Observe(chosen);
            if(i==2) nav=JsonSerializer.Deserialize<Navigation>(JsonSerializer.Serialize(nav))!;
        }
        Assert.InRange(Math.Abs(x),0,6);
        Assert.Equal(1,nav.Course.Returns);
        var lesson=Assert.Single(nav.Memory.CourseLessons);
        Assert.True(side*lesson.Shift<0);
        var fresh=new CourseTracking();
        fresh.See(Scene(0,0,rotated,!swap),null);
        for(int i=0;i<4;i++) fresh.See(Scene(side*(rotated ? 12 : 20),i,rotated,!swap),Idle);
        Assert.Equal(lesson.Motor,fresh.Select(Menu,nav.Memory));
        Assert.Null(fresh.Select([Idle],nav.Memory));
    }

    [Fact]
    public void MovementOutsideAndPaletteCyclingInsideDoNotProveNavigation()
    {
        var tracker=new CourseTracking();
        tracker.See(Scene(0,0),null);
        for(int i=0;i<16;i++) tracker.See(Scene(20,i),Idle);
        Assert.True(tracker.Displaced);
        Assert.Equal(0,tracker.Returns);
        for(int i=0;i<16;i++) tracker.See(Scene(0,i,still:true),Idle);
        Assert.Equal(0,tracker.Returns);
        for(int i=0;i<12;i++) tracker.See(new(new int[96*64]),Idle);
        Assert.Null(tracker.Current);
        Assert.Null(tracker.Select(Menu));
        Assert.Equal(0,tracker.Returns);
    }
}
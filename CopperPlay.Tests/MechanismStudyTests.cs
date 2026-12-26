namespace CopperPlay.Tests;

public sealed class MechanismStudyTests
{
    static readonly InputSegment A=new(["a"],18,0,0),B=new(["b"],18,0,0);

    static MechanismStudy? Run(bool terrain,string variant="",bool reverse=false)
    {
        double sign=reverse ? -1 : 1;
        var gap=new ResponseDelta(sign*(terrain ? .0625 : .125),sign*(terrain ? .09375 : .125));
        var zero=new ResponseDelta(0,0);
        var timing=new ResponseTiming(8,24,12,14,20,18,gap,gap,gap,zero,zero,gap);
        var pulses=new List<(int A,int B)>();
        PhysicalResponseProbe Observe(InputSegment[] plan,int[] marks)
        {
            Assert.Equal(23,plan.Sum(p=>p.Fields));
            Assert.Empty(plan[^1].Held);
            bool experiment=plan[0].Fields!=8;
            bool exposed=plan[0].Held.Contains("b");
            if(experiment) pulses.Add((plan.Single(p=>p.Held.Contains("a")).Fields,
                plan.Single(p=>p.Held.Contains("b")).Fields));
            int entry=exposed ? 9 : experiment && terrain ? 15 : 0;
            if(variant=="identical" && experiment) entry=9;
            int loss=entry==0 ? 0 : entry+1;
            if(variant=="fixed" && experiment) loss=10;
            if(variant=="contradiction" && experiment && plan.Any(p=>p.Fields==6)) loss=exposed ? 0 : 10;
            var anchor=new ObjectTrack(1,0x990066,80,48,12,12,144,Samples:20);
            var other=new ObjectTrack(2,0xeeaa00,49,47,8,8,64,Samples:10);
            var probe=new PhysicalResponseProbe(terrain ? [anchor] : [anchor,other],160);
            foreach(int i in marks)
            {
                var image=new int[160*96];
                for(int y=42;y<54;y++) Array.Fill(image,anchor.Color,160*y+74,12);
                if(terrain && entry>0 && i>=entry)
                {
                    for(int y=0;y<96;y++) Array.Fill(image,0x3399ff,160*y+86,variant=="thin"?3:74);
                }
                if(!terrain && !(variant=="missing" && !exposed && i==6))
                {
                    int x=50+(exposed ? Math.Min(21,3*i) : 0);
                    for(int y=44;y<52;y++) Array.Fill(image,other.Color,160*y+x-4,8);
                }
                if(variant=="simultaneous terrain" && exposed && i>=6)
                    for(int y=0;y<96;y++) Array.Fill(image,0x33ff99,160*y+86,74);
                if(variant=="missing anchor" && experiment && i==11) Array.Clear(image);
                double drop=loss==0 || i<loss ? 0 : terrain ? ((i-loss)/2+1)*.03125 : .125;
                probe.Add(.75-drop,image,[]);
            }
            return probe;
        }
        var result=ObjectAttribution.StudyResponse(timing,reverse ? B : A,reverse ? A : B,Observe);
        Assert.NotNull(result);
        if(variant=="")
        {
            Assert.Equal(6,pulses.Count);
            for(int i=0;i<6;i+=2) Assert.Equal(pulses[i],pulses[i+1]);
        }
        return result.Mechanism;
    }

    [Theory]
    [InlineData(true,false)]
    [InlineData(true,true)]
    [InlineData(false,false)]
    [InlineData(false,true)]
    public void SeparatesContactFromTimeOnASurface(bool terrain,bool reverse)
    {
        var study=Assert.IsType<MechanismStudy>(Run(terrain,reverse:reverse));
        Assert.Equal(terrain ? "terrain" : "object collision",study.Hypothesis);
        Assert.True(study.Verified,study.ToString());
        Assert.Equal(terrain ? (int?)null : 2,study.ObjectId);
    }

    [Theory]
    [InlineData(true,"identical")]
    [InlineData(true,"thin")]
    [InlineData(true,"fixed")]
    [InlineData(true,"missing anchor")]
    [InlineData(true,"contradiction")]
    [InlineData(false,"simultaneous terrain")]
    [InlineData(false,"missing")]
    [InlineData(false,"missing anchor")]
    [InlineData(false,"contradiction")]
    public void RejectsUncontrolledOrContradictoryExperiments(bool terrain,string variant)=>
        Assert.False(Run(terrain,variant)?.Verified==true);
}

using System.Text.Json;

namespace CopperPlay.Tests;

public sealed class EncounterTests
{
    static readonly InputSegment A=new(["a"],12,0,0),B=new(["b"],12,0,0);
    static ObjectTrack Track(int id,int x,int dx=0)=>new(id,id,x,20,8,6,40,dx,0,3);
    static Encounter Scene(int colour=0)
    {
        var view=new VisualMemory([],[Track(1,20,3),Track(2,36,-1)],3);
        return EncounterProbe.Find(view,Enumerable.Repeat(colour,64*48).ToArray(),64,6,.6,.02)!;
    }

    static EncounterSample[] Route(bool touch,bool gain,int[] times)=>times.Select(t=>
        new EncounterSample([Track(1,20),Track(2,touch && t==8 ? 26 : 36)],[.2],
            !touch ? .6 : t<=12 ? gain ? .4 : .8 : gain ? .92 : .24)).ToArray();

    static RouteEffect Trial(bool helps,int colour=0,string id="first")=>
        EncounterProbe.Compare("scope",id,Scene(colour),A,B,100,(plan,times)=>
        {
            Assert.Equal(times[^1],plan.Sum(a=>a.Fields));
            Assert.Empty(plan[1].Held);
            return Route(plan[0]==A,helps,times);
        })!;

    [Fact]
    public void SameObjectsOppositeConsequencesDependingOnSurroundings()
    {
        var positive=Trial(true);
        var negative=Trial(false,0xffffff);
        Assert.True(positive.Immediate<0 && positive.MeanGain>0 && positive.Recovery>0);
        Assert.True(negative.Immediate>0 && negative.MeanGain<0 && negative.Recovery<0);
        var memory=new EncounterMemory();
        Assert.True(memory.Learn(positive));
        Assert.False(memory.Learn(positive));
        Assert.True(memory.Learn(negative));
        memory=JsonSerializer.Deserialize<EncounterMemory>(JsonSerializer.Serialize(memory))!;
        Assert.Equal("a",memory.Predict("scope","first",Scene(),B)!.Input.Held.Single());
        Assert.Equal("b",memory.Predict("scope","first",Scene(0xffffff),A)!.Input.Held.Single());
        Assert.Null(memory.Predict("scope","new",Scene(),B));
        memory.Learn(Trial(true,id:"another"));
        Assert.Equal(2,memory.Predict("scope","new",Scene(),B)!.Support);
        Assert.Null(memory.Predict("elsewhere","new",Scene(),B));
        var faster=Scene();
        faster.Context[0]=.95;
        Assert.Null(memory.Predict("scope","new",faster,B));
        var altered=Scene();
        altered.Context[4]=-.3;
        Assert.Null(memory.Predict("scope","new",altered,B));
        memory.Learn(Trial(false,id:"conflict"));
        Assert.Null(memory.Predict("scope","new",Scene(),B));
    }

    [Fact]
    public void MissingTracksAndGaugeAndDivergentScenesAbstain()
    {
        foreach(string mode in new[]{"track","pace","scene","both","neither"})
        {
            var result=EncounterProbe.Compare("scope","source",Scene(),A,B,100,(p,t)=>
            {
                var samples=Route(mode=="both" || mode!="neither" && p[0]==A,true,t);
                if(p[0]==B) return samples;
                if(mode=="track") samples[0]=samples[0] with {Objects=[]};
                if(mode=="pace") samples[1]=samples[1] with {Pace=null};
                if(mode=="scene") samples[^1]=samples[^1] with {Scene=[.8]};
                return samples;
            });
            Assert.Null(result);
        }
        Assert.Null(EncounterProbe.Compare("scope","source",Scene(),A,B,20,(_,_)=>throw new Exception()));
        Assert.Throws<OperationCanceledException>(()=>EncounterProbe.Compare("scope","source",Scene(),A,B,
            100,(_,_)=>throw new Exception(),new(true)));
    }

    [Fact]
    public void LosingSightAfterMatchedSeparationDiffersFromSeeingAnotherOverlap()
    {
        RouteEffect? Compare(bool lateContact)=>EncounterProbe.Compare("scope","source",Scene(),B,A,100,(plan,t)=>
        {
            var samples=Route(plan[0]==A,true,t);
            if(plan[0]==B) samples[3]=samples[3] with {Objects=lateContact ? [Track(1,20),Track(2,26)] : []};
            return samples;
        });
        Assert.Equal(A,Compare(false)!.Approach);
        Assert.Null(Compare(true));
        var memory=new EncounterMemory();
        memory.Learn(Trial(true) with {Recovery=-.12});
        Assert.Null(memory.Predict("scope","first",Scene(),A));
    }

    [Fact]
    public void FindsAnApproachFromPixelsAndIgnoresMissingGauge()
    {
        var tracker=new EncounterTracker();
        void Frame(int x,int value)
        {
            int[] pixels=new int[96*64];
            for(int y=24;y<30;y++)
            for(int i=0;i<8;i++)
            {
                pixels[y*96+x+i]=0x123456;
                pixels[y*96+60+i]=0x765432;
            }
            tracker.Observe(pixels,96,4,value<0 ? [] : [new("horizontal",0,0,100,6,value)]);
        }
        foreach(int pace in new[]{71,74,78,79,80,74,73,71,77,82,80,80}) Frame(32,pace);
        Frame(36,81);
        var candidate=Assert.Single(tracker.Candidates);
        Assert.Equal(0x123456,candidate.ColourA);
        Assert.Equal(0x765432,candidate.ColourB);
        Frame(40,-1);
        Assert.Empty(tracker.Candidates);
    }

    [Fact]
    public void TiedOrRecedingTracksDoNotPredictAnApproach()
    {
        Assert.Null(EncounterProbe.Find(new([], [Track(1,20,-2),Track(2,40,2)],3),new int[64*48],64,10,.4,0));
        Assert.Null(EncounterProbe.Find(new([], [Track(1,20,2),Track(2,40,2)],3),new int[64*48],64,10,.4,0));
    }
}

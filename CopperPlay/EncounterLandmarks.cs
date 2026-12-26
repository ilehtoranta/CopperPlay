namespace CopperPlay;

// Adapted from the PlaceProbe sequence lookup. A familiar approach can
// suggest a comparison, never authorize a control or identify a collision.
public static class EncounterLandmarks
{
    public const int Window=6, Size=12*6*3;

    public static byte[] Describe(int[] pixels,int width)
    {
        if(width<12 || pixels.Length%width!=0 || pixels.Length/width<8) throw new ArgumentException();
        int height=pixels.Length/width;
        byte[] result=new byte[Size];
        int i=0;
        for(int y=1;y<7;y++)
        for(int x=0;x<12;x++)
        {
            int r=0,g=0,b=0;
            for(int v=0;v<8;v++)
            for(int u=0;u<8;u++)
            {
                int colour=pixels[((y*8+v)*height/64)*width+(x*8+u)*width/96];
                r+=colour>>16&255;g+=colour>>8&255;b+=colour&255;
            }
            result[i++]=(byte)(b/64);result[i++]=(byte)(g/64);result[i++]=(byte)(r/64);
        }
        return result;
    }

    static double Distance(byte[] a,byte[] b)
    {
        int sum=0;
        for(int i=0;i<Size;i++) sum+=Math.Min(64,Math.Abs(a[i]-b[i]));
        return (double)sum/Size;
    }

    public static bool Valid(byte[][]? views)=>views is {Length:Window} && views.All(v=>v is {Length:Size});
    static bool Moving(byte[][] views)=>views[^1].Max()-views[^1].Min()>=12 &&
        views.Any(v=>Distance(v,views[^1])>=2);

    // Monotone alignment allows pauses and skipped observations. Require
    // both paths to arrive at the same endpoint, even at different rates.
    public static double Error(byte[][] a,byte[][] b)
    {
        if(!Valid(a) || !Valid(b) || !Moving(a) || !Moving(b) || Distance(a[^1],b[^1])>16)
            return double.PositiveInfinity;
        double forward=Align(a,b,false);
        // Similar colours can recur in either direction. Require a clear
        // advantage over traversing the same reference history backwards.
        return forward+1<Align(a,b,true) ? forward : double.PositiveInfinity;
    }

    static double Align(byte[][] a,byte[][] b,bool reverse)
    {
        double[,] cost=new double[Window+1,Window+1];
        for(int i=1;i<=Window;i++) cost[i,0]=cost[0,i]=double.PositiveInfinity;
        for(int i=1;i<=Window;i++)
        for(int j=1;j<=Window;j++)
            cost[i,j]=Math.Abs(i-j)>2 ? double.PositiveInfinity : Distance(a[i-1],b[reverse ? Window-j : j-1])+
                Math.Min(cost[i-1,j-1],1+Math.Min(cost[i-1,j],cost[i,j-1]));
        return cost[Window,Window]/Window;
    }
}

public sealed record PlaceEffect(string Section,string Source,byte[][] History,double Entry,double Trend,
    InputSegment First,InputSegment Second,double Immediate,double Recovery,double MeanGain)
{
    public ObjectCause? Cause {get;init;}
    public ExposureEvidence? Exposure {get;init;}
    public BypassTiming? Bypass {get;init;}
    public ResponseTiming? Timing {get;init;}
}

public sealed partial class EncounterMemory
{
    public List<PlaceEffect> Places {get;init;}=[];

    public static bool Valid(PlaceEffect e)=>e is {Section.Length:>0,Source.Length:>0,First.Held.Length:>0,Second.Held.Length:>0}
        && EncounterLandmarks.Valid(e.History) && e.Entry is >=0 and <=1 && e.Trend is >=-1 and <=1 &&
        e.First.Fields==e.Second.Fields && e.First.Fields is >=3 and <=60 &&
        DemonstrationPolicy.Movable(e.First) && DemonstrationPolicy.Movable(e.Second) &&
        !DemonstrationPolicy.Same(e.First,e.Second) &&
        Math.Abs(e.MeanGain) is >=.025 and <=1 &&
        (e.Exposure==null || e.Exposure.Valid(e.First.Fields) &&
            (!e.Exposure.Supported || Math.Sign(e.Exposure.HoldGain)==Math.Sign(e.MeanGain))) &&
        (e.Timing==null || e.Timing.Valid(e.First.Fields)) &&
        (e.Bypass==null || e.Bypass.ContactPath is 0 or 1 && e.Bypass.OnsetField>0 &&
            e.Bypass.OnsetField<EncounterProbe.Deadlines(e.First.Fields)[^1] &&
            e.Bypass.Schedule>=0 && e.Bypass.Schedule<ObjectAttribution.AvoidancePlans(e.First,
                e.Bypass.OnsetField,EncounterProbe.Deadlines(e.First.Fields)[^1]).Count()) &&
        (e.Cause==null || ObjectAttribution.Valid(e.Cause,EncounterProbe.Deadlines(e.First.Fields)[^1])) &&
        e.Immediate is >=-1 and <=1 && e.Recovery is >=-1 and <=1;

    static bool SameTrial(PlaceEffect old,PlaceEffect e)=>old.First.Fields==e.First.Fields &&
        DemonstrationPolicy.Same(old.First,e.First) && DemonstrationPolicy.Same(old.Second,e.Second) &&
        Math.Sign(old.MeanGain)==Math.Sign(e.MeanGain) && old.Entry==e.Entry && old.Trend==e.Trend &&
        old.History.Zip(e.History,(a,b)=>a.SequenceEqual(b)).All(same=>same);

    internal BypassTiming? PreferredBypass(PlaceEffect e)=>Places.FirstOrDefault(p=>
        p.Section==e.Section && p.Source==e.Source && SameTrial(p,e))?.Bypass;

    public bool LearnPlace(PlaceEffect e)
    {
        if(!Valid(e)) throw new ArgumentException("Invalid place evidence.");
        int prior=Places.FindIndex(p=>p.Section==e.Section && p.Source==e.Source);
        if(prior>=0)
        {
            // Replaying an older lesson can supply its missing attribution.
            // Do not count the same source twice or attach it to another test.
            var old=Places[prior];
            bool addCause=old.Cause==null && e.Cause!=null;
            bool addTiming=old.Exposure==null && e.Exposure!=null;
            bool addBypass=e.Bypass!=null && (old.Bypass==null || !old.Bypass.FullRecovery && e.Bypass.FullRecovery);
            // A more detailed retest must match the complete prior response.
            bool fuller=e.Timing?.Response is {Mechanism.Search:not null} measured &&
                old.Timing?.Response?.Mechanism is {Verified:false,ObjectId:null,Hypothesis:"object collision"} priorStudy &&
                (priorStudy.Search==null || measured.Mechanism.Passage is {Timing:not null} passage &&
                    priorStudy==(measured.Mechanism with {Passage=passage with {Timing=null}})) &&
                old.Timing==(e.Timing with {Response=measured with {Mechanism=priorStudy}});
            var previousAudio=old.Timing?.Response?.Audio;
            var previousSource=old.Timing?.Response?.AudioSource;
            var previousState=old.Timing?.Response?.State;
            bool addAudio=e.Timing?.Response is {Audio:{} audio} withSound &&
                (previousAudio==null || audio.Texture!=null && previousAudio==(audio with {Texture=null}) ||
                    previousAudio==audio && previousSource==null && withSound.AudioSource!=null) &&
                (previousSource==null || previousSource==withSound.AudioSource) &&
                (previousState==null || previousState==withSound.State) &&
                old.Timing==(e.Timing with {Response=withSound with
                    {Audio=previousAudio,AudioSource=previousSource,State=previousState}});
            bool addState=e.Timing?.Response is {State:not null} withState &&
                old.Timing==(e.Timing with {Response=withState with {State=null}});
            bool addStudy=addState || addAudio || fuller || e.Timing!=null && (old.Timing==null ||
                e.Timing.Response!=null && (old.Timing==(e.Timing with {Response=null}) ||
                    e.Timing.Response.Mechanism!=null && old.Timing==(e.Timing with
                    {Response=e.Timing.Response with {Mechanism=null}})));
            if(!(addCause || addTiming || addBypass || addStudy) || !SameTrial(old,e)) return false;
            Places[prior]=old with {Cause=old.Cause??e.Cause,Exposure=old.Exposure??e.Exposure,
                Bypass=addBypass ? e.Bypass : old.Bypass,Timing=addStudy ? e.Timing : old.Timing};
            return true;
        }
        Places.Add(e);
        if(Places.Count>Limit) Places.RemoveAt(0);
        return true;
    }

    public InputSegment? SuggestTrial(string section,byte[][] history,double entry,double trend,InputSegment proposed)
    {
        var matches=Places.Where(p=>p.Section==section && p.First.Fields==proposed.Fields &&
            Math.Abs(entry-p.Entry)<=.09 && Math.Abs(trend-p.Trend)<=.09 &&
            (DemonstrationPolicy.Same(p.First,proposed)||DemonstrationPolicy.Same(p.Second,proposed)))
            .Select(p=>(Error:EncounterLandmarks.Error(history,p.History),
                Supported:p.Exposure?.Supported==true,
                Other:DemonstrationPolicy.Same(p.First,proposed)?p.Second:p.First))
            .Where(m=>m.Error<=10).OrderBy(m=>m.Error).ToArray();
        if(matches.Length==0) return null;
        // Only break ties between equally close practice experiments.
        // Never use timing evidence alone to inject an input in performance.
        var nearby=matches.TakeWhile(m=>m.Error<matches[0].Error+3).ToArray();
        if(nearby.Any(m=>m.Supported)) nearby=nearby.Where(m=>m.Supported).ToArray();
        if(nearby.Any(m=>!DemonstrationPolicy.Same(m.Other,nearby[0].Other))) return null;
        return nearby[0].Other;
    }

    // Distinguish a local route consequence from evidence about a named
    // pair. Measure both from the same branches, including recovery.
    public static PlaceEffect? Evaluate(string section,string source,byte[][] history,double entry,double trend,
        InputSegment first,InputSegment second,int[] times,EncounterSample[] a,EncounterSample[] b)
    {
        if(first.Fields is <3 or >60 || !times.SequenceEqual(EncounterProbe.Deadlines(first.Fields)) ||
            a.Length!=6 || b.Length!=6 || entry is not (>=0 and <=1) ||
            !double.IsFinite(EncounterLandmarks.Error(history,history)) ||
            a.Concat(b).Any(s=>s.Pace is not (>=0 and <=1)) ||
            !(Journey.Error(a[^1].Scene,b[^1].Scene)<=.065)) return null;
        var x=a.Select(s=>s.Pace!.Value).ToArray();
        var y=b.Select(s=>s.Pace!.Value).ToArray();
        double gain=SustainedPace.Measure(entry,times,x).Mean-SustainedPace.Measure(entry,times,y).Mean;
        if(Math.Abs(gain)<.025) return null;
        int direction=Math.Sign(gain);
        // Two consecutive differences including recovery, with no late reversal.
        if((x[^1]-y[^1])*direction<-.015 ||
            !Enumerable.Range(2,3).Any(i=>direction*(x[i]-y[i])>=.025 && direction*(x[i+1]-y[i+1])>=.025)) return null;
        var effect=new PlaceEffect(section,source,history,entry,trend,first,second,x[2]-y[2],x[^1]-y[^1],gain);
        return Valid(effect) ? effect : null;
    }
}

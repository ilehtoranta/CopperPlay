namespace CopperPlay;

// The two tracks are interchangeable. Proximity is an observed route
// distinction, not proof of a collision or of which object is controlled.
public sealed record Encounter(int First,int Second,int ColourA,int ColourB,double[] Context);
public sealed record EncounterSample(ObjectTrack[] Objects,double[] Scene,double? Pace)
{
    // Extra measurements may continue an existing identity. They cannot
    // nominate new candidates or extend the shared prefix.
    public ObjectGroup[] Groups {get;init;}=[];
    public ObjectTrack[] Additional {get;init;}=[];
    // Optional raw evidence owned by the dense capture. DetectionReplay
    // restores it separately. It never participates in identity assignment.
    internal ObjectTrack[]? ClearanceDetections {get;init;}
}
public sealed record RouteEffect(string Section,string Source,int ColourA,int ColourB,double[] Context,
    InputSegment Approach,InputSegment Bypass,double Immediate,double Recovery,double MeanGain);
public sealed record RouteChoice(InputSegment Input,double Gain,int Support);

public sealed partial class EncounterMemory
{
    public const int Limit=64;
    public List<RouteEffect> Effects {get;init;}=[];

    public static bool Valid(RouteEffect e)=>e is {Section.Length:>0,Source.Length:>0,Context.Length:EncounterProbe.Features,
        Approach.Held.Length:>0,Bypass.Held.Length:>0} &&
        e.Context.All(x=>double.IsFinite(x) && Math.Abs(x)<=4) &&
        e.Approach.Fields==e.Bypass.Fields && e.Approach.Fields is >=3 and <=60 &&
        DemonstrationPolicy.Movable(e.Approach) && DemonstrationPolicy.Movable(e.Bypass) &&
        !DemonstrationPolicy.Same(e.Approach,e.Bypass) &&
        new[]{e.Immediate,e.Recovery,e.MeanGain}.All(x=>double.IsFinite(x) && Math.Abs(x)<=1);

    public bool Learn(RouteEffect e)
    {
        if(!Valid(e)) throw new ArgumentException("Invalid route effect.");
        if(Effects.Any(x=>x.Section==e.Section && x.Source==e.Source && x.ColourA==e.ColourA &&
            x.ColourB==e.ColourB && x.Context.SequenceEqual(e.Context) &&
            DemonstrationPolicy.Same(x.Approach,e.Approach) && DemonstrationPolicy.Same(x.Bypass,e.Bypass))) return false;
        Effects.Add(e);
        if(Effects.Count>Limit) Effects.RemoveAt(0);
        return true;
    }

    // Only substitute one of the tested inputs. Opposing examples nearby
    // are a reason to run another experiment, never a global object label.
    public RouteChoice? Predict(string section,string source,Encounter pair,InputSegment proposed)
    {
        if(!DemonstrationPolicy.Movable(proposed)) return null;
        var matches=Effects.Where(e=>e.Section==section && pair.ColourA==e.ColourA && pair.ColourB==e.ColourB &&
            proposed.Fields==e.Approach.Fields &&
            (DemonstrationPolicy.Same(proposed,e.Approach) || DemonstrationPolicy.Same(proposed,e.Bypass)) &&
            pair.Context.Length==EncounterProbe.Features && e.Context.Take(10).Zip(pair.Context,(x,y)=>Math.Abs(x-y)).Max()<=.09 &&
            Journey.Error(e.Context[10..],pair.Context[10..])<=.055).ToArray();
        if(matches.Length==0 || matches.Any(e=>Math.Abs(e.MeanGain)<.025 ||
            Math.Sign(e.MeanGain)*e.Recovery<-.015)) return null;
        InputSegment Winner(RouteEffect e)=>e.MeanGain>0 ? e.Approach : e.Bypass;
        var winner=Winner(matches[0]);
        if(matches.Any(e=>!DemonstrationPolicy.Same(winner,Winner(e)))) return null;
        int support=matches.Select(e=>e.Source).Distinct().Count();
        if(support<2 && !matches.Any(e=>e.Source==source && e.Context.SequenceEqual(pair.Context))) return null;
        return new(winner,matches.Average(e=>Math.Abs(e.MeanGain)),support);
    }

}

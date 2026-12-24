namespace CopperPlay;

public sealed class EncounterTracker
{
    readonly Queue<byte[]> history=new();
    public byte[][] History=>history.ToArray();
    readonly List<Indicator[]> readings=[];
    public VisualMemory View {get;private set;}=VisualMemory.Empty;
    public int Interval {get;private set;}
    public PaceTrace? Gauge {get;private set;}
    public Encounter[] Candidates {get;private set;}=[];

    public void Observe(int[] pixels,int width,int duration,Indicator[] bars)
    {
        Interval=duration;
        history.Enqueue(EncounterLandmarks.Describe(pixels,width));
        if(history.Count>EncounterLandmarks.Window) history.Dequeue();
        readings.Add(bars);
        if(readings.Count>64) readings.RemoveAt(0);
        Gauge=PaceTrace.Learn(readings);
        Candidates=[];
        if(Gauge==null) { View=VisualMemory.Empty; return; }
        View=View.Observe(pixels,width);
        if(Gauge.Values[^1] is not long now || Gauge.Values[^2] is not long prior) return;
        Candidates=EncounterProbe.Candidates(View,pixels,width,duration,now/(double)Gauge.Extent,
            (now-prior)/(double)Gauge.Extent);
    }
}

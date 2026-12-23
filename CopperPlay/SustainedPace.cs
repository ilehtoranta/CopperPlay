namespace CopperPlay;

// A relative speed gauge need not expose physical units. Integrate its
// piecewise-linear trace using emulated fields, never decision counts.
public readonly record struct SustainedPace(int Fields,double Mean)
{
    public double? LostFieldsAt(double reference)=>reference>0 && double.IsFinite(reference)
        ? Fields*Math.Max(0,1-Mean/reference) : null;

    public static SustainedPace Measure(double entry,int[] times,double[] values)
    {
        if(times.Length==0 || times.Length!=values.Length || !double.IsFinite(entry) || entry<0)
            throw new ArgumentException("Invalid pace window.");
        int last=0;
        double area=0;
        for(int i=0;i<times.Length;i++)
        {
            if(times[i]<=last || !double.IsFinite(values[i]) || values[i]<0)
                throw new ArgumentException("Invalid pace sample.");
            area+=(times[i]-last)*(.5*entry+.5*values[i]);
            last=times[i];
            entry=values[i];
        }
        return new(last,area/last);
    }
}

public sealed record ManoeuvrePace(InputSegment Control,int Fields,double Entry,double Mean,double Exit,
    double? LostFieldsAtEntry,double RollingMean,int RollingFields);

// One manoeuvre is a contiguous hold of the same input. A missing reading
// breaks the window. Loss relative to entry is descriptive, not causal.
public sealed class PaceWindow
{
    readonly List<Indicator[]> samples=[];
    readonly List<InputSegment> actions=[];
    public ManoeuvrePace? Latest {get;private set;}

    public void Observe(InputSegment input,Indicator[] bars)
    {
        if(input.Fields<=0) throw new ArgumentOutOfRangeException(nameof(input));
        samples.Add(bars);
        actions.Add(input);
        if(samples.Count>64) { samples.RemoveAt(0); actions.RemoveAt(0); }
        Latest=null;
        if(PaceTrace.Learn(samples) is not {} gauge) return;
        int end=actions.Count-1,start=end;
        while(start>0 && gauge.Values[start-1]!=null) start--;
        if(start==end || gauge.Values[end]==null) return;
        int first=end;
        while(first>start+1 && DemonstrationPolicy.Same(actions[first-1],input) &&
            actions[first-1].X==input.X && actions[first-1].Y==input.Y) first--;
        // Don't report a truncated hold as a complete manoeuvre.
        if(first==start+1 && DemonstrationPolicy.Same(actions[start],input) &&
            actions[start].X==input.X && actions[start].Y==input.Y) return;
        double Value(int i)=>gauge.Values[i]!.Value/(double)gauge.Extent;
        SustainedPace Span(int from)
        {
            int elapsed=0;
            var times=new int[end-from];
            var values=new double[times.Length];
            for(int i=from+1;i<=end;i++)
            {
                times[i-from-1]=elapsed=checked(elapsed+actions[i].Fields);
                values[i-from-1]=Value(i);
            }
            return SustainedPace.Measure(Value(from),times,values);
        }
        var rolling=Span(start);
        var hold=Span(first-1);
        double entry=Value(first-1);
        Latest=new(input with {Fields=hold.Fields},hold.Fields,entry,hold.Mean,Value(end),
            hold.LostFieldsAt(entry),rolling.Mean,rolling.Fields);
    }
}

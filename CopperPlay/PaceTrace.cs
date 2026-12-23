namespace CopperPlay;

// A changing gauge is a weak proxy for pace, not a goal. Require a persistent,
// reversible reading. Ambiguous displays fall back to visual tracking.
public sealed record PaceTrace(Indicator Gauge,long?[] Values)
{
    public int Extent=>Gauge.Kind=="vertical" ? Gauge.Height : Gauge.Width;
    public long? Read(Indicator[] readings)
    {
        long? value=null;
        foreach(var b in readings)
            if(VisualMemory.SameField(Gauge,b))
            {
                if(value!=null || b.Missing!=0 || b.Value<0 || b.Value>Extent) return null;
                value=b.Value;
            }
        return value;
    }

    public static PaceTrace? Learn(IReadOnlyList<Indicator[]> samples)
    {
        if(samples.Count<12) return null;
        PaceTrace? best=null;
        foreach(var gauge in samples.SelectMany(s=>s).DistinctBy(b=>(b.Kind,b.X,b.Y,b.Width,b.Height)))
        {
            if((gauge.Kind=="vertical" ? gauge.Height : gauge.Width)<16 || gauge.Kind is not ("horizontal" or "vertical")) continue;
            var trace=new PaceTrace(gauge,new long?[samples.Count]);
            for(int i=0;i<samples.Count;i++) trace.Values[i]=trace.Read(samples[i]);
            var values=trace.Values.OfType<long>().ToArray();
            if(values.Length<.75*samples.Count || values.Distinct().Count()<5 || values.Min()<0 ||
               values.Max()>trace.Extent || values.Max()-values.Min()<trace.Extent*.08) continue;
            var changes=values.Zip(values.Skip(1),(x,y)=>y-x).ToArray();
            if(changes.Count(d=>d<0)<2 || changes.Count(d=>d>0)<2 ||
               changes.Count(d=>Math.Abs(d)>trace.Extent*.4)>changes.Length*.1) continue;
            if(best!=null && !VisualMemory.SameField(best.Gauge,gauge)) return null;
            best=trace;
        }
        return best;
    }

    public double Deficit(int index,long? reading)
    {
        if(reading is not >=0 || Values[index] is not >0) return 0;
        return Math.Clamp(1-reading.Value/(double)Values[index]!.Value,0,.5);
    }
}

public sealed class RecoveryPace
{
    private readonly Queue<byte[]> recent=new();
    private double deficit;
    public int Extra {get;private set;}

    public sealed record State(int Extra,double Deficit,byte[][] Recent);
    public State Capture()=>new(Extra,deficit,recent.Select(v=>v.ToArray()).ToArray());
    public RecoveryPace() { }
    public RecoveryPace(State saved)
    {
        if(saved is not {Extra:>=0 and <=2*InputMacro.MaxDuration,Deficit:>=0 and <=.5,Recent.Length:<=5} ||
            saved.Recent.Any(v=>v?.Length!=DemonstrationPolicy.Size))
            throw new InvalidDataException("Invalid recovery pace.");
        Extra=saved.Extra;
        deficit=saved.Deficit;
        foreach(var view in saved.Recent) recent.Enqueue(view.ToArray());
    }
    // Realignment invalidates the consecutive-view window, but it does
    // not replenish this attempt's allowance for slower movement.
    public void Realign()
    {
        recent.Clear();
        deficit=0;
    }

    public int Adjust(PerformanceMemory route,DemonstrationPolicy policy,int next,byte[] view,long? reading)
    {
        var input=route.Steps[next].Input;
        recent.Enqueue(view);
        if(recent.Count>5) recent.Dequeue();
        if(policy.Pace==null || next<=policy.Start || !DemonstrationPolicy.Movable(input)) return input.Fields;
        double loss=policy.Pace.Deficit(next-1-policy.Start,reading);
        deficit=.6*deficit+.4*loss;
        if(loss<.04 || deficit<.05 || recent.Count<5 || Extra>=2*InputMacro.MaxDuration) return input.Fields;
        var evidence=CourseRecovery.Evaluate(route,policy,next-recent.Count,recent.ToArray());
        if(evidence.Delay==0 || evidence.Error>.105) return input.Fields;
        int extra=Math.Min(InputMacro.MaxDuration-input.Fields,Math.Min(2*InputMacro.MaxDuration-Extra,
            (int)Math.Round(input.Fields*Math.Min(.4,deficit/(1-deficit)))));
        Extra+=extra;
        return input.Fields+extra;
    }
}

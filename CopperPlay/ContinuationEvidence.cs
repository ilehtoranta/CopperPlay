namespace CopperPlay;

public enum ContinuationState { Unknown, LikelyFailure, Playing, Advancing }

// Evidence for practice, never a completion certificate. Alternate views
// branch at the sixth frame from the end, before any changed input.
public sealed record ContinuationEvidence(ContinuationState State,int Responses,int Motion,
    int LiveIndicators,long? CounterGain=null)
{
    public bool Converged {get;init;}
    public Indicator? Counter {get;init;}
    public bool Active=>State is ContinuationState.Playing or ContinuationState.Advancing;

    public static ContinuationEvidence Assess(PaceObservation[] samples,int boundary)
    {
        ContinuationEvidence unknown=new(ContinuationState.Unknown,0,0,0);
        if(boundary<8 || samples.Length-boundary<6) return unknown;
        var tail=samples[^5..];
        if(samples[^6].View==null || tail.Any(s=>s.View==null || s.AlternateView==null)) return unknown;
        int responses=0,motion=0;
        for(int i=samples.Length-5;i<samples.Length;i++)
        {
            var view=samples[i].View!;
            if(view.Length!=24*16*3 || samples[i-1].View!.Length!=view.Length ||
               samples[i].AlternateView!.Length!=view.Length) return unknown;
            if(Changed(view,samples[i].AlternateView!)) responses++;
            if(Changed(view,samples[i-1].View!)) motion++;
        }

        // Infer persistent fields from the candidate's own pre-boundary
        // samples. A changing gauge identifies the mode, never the objective.
        var prefix=samples[..boundary];
        int live=0;
        bool learned=false;
        long? gain=null;
        Indicator? counter=null;
        foreach(var field in prefix.SelectMany(s=>s.Bars).Where(b=>b.Kind is "horizontal" or "vertical" or "number")
            .DistinctBy(b=>(b.Kind,b.X,b.Y,b.Width,b.Height)).Take(128))
        {
            long? Read(PaceObservation s)
            {
                long? value=null;
                foreach(var b in s.Bars)
                    if(VisualMemory.SameField(field,b))
                    {
                        if(value!=null || b.Value<0 || b.Missing!=0) return null;
                        value=b.Value;
                    }
                return value;
            }
            var early=prefix.Select(Read).OfType<long>().ToArray();
            if(early.Length*4<boundary*3 || early.Distinct().Count()<4) continue;
            var late=tail.Select(Read).OfType<long>().ToArray();
            if(field.Kind!="number")
            {
                learned=true;
                live=Math.Max(live,late.Count(v=>v>0 && v>=early.Min()*.25));
                continue;
            }
            // Require irregular accumulated increments, continued growth and
            // no reset. Timers, oscillating readings and isolated OCR spikes
            // cannot by themselves identify a useful route.
            var steps=early.Zip(early.Skip(1),(x,y)=>y-x).ToArray();
            if(steps.Any(d=>d<0) || steps.Where(d=>d>0).Distinct().Count()<3 ||
               late.Length<4 || Read(samples[^1])==null) continue;
            var extension=samples[boundary..].Select(Read).OfType<long>().ToArray();
            if(extension.Length*4<(samples.Length-boundary)*3 ||
               extension.Prepend(early[^1]).Zip(extension).Any(p=>p.First>p.Second) ||
               late.Distinct().Count()<3 || late[^1]<=early[^1]) continue;
            if(early[^1]<early[0] || late[^1]-late[^2]>4.0*steps.Max()) continue;
            gain=late[^1]-early[^1];
            counter=field with {Value=late[^1]};
            break;
        }
        var state=responses>=3 && motion>=3 && (live>=4 || gain!=null)
            ? gain!=null ? ContinuationState.Advancing : ContinuationState.Playing
            : learned && responses==0 && live==0 && motion<=2
                ? ContinuationState.LikelyFailure : ContinuationState.Unknown;
        return new(state,responses,motion,live,gain) {Counter=counter};
    }

    internal bool AheadOf(ContinuationEvidence reference)
    {
        return State==ContinuationState.Advancing && reference.State==ContinuationState.Advancing &&
            Counter is {} a && reference.Counter is {} b && VisualMemory.SameField(a,b) &&
            CounterGain>reference.CounterGain && a.Value>b.Value;
    }

    static bool Changed(byte[] a,byte[] b)
    {
        // Require distributed changes, not a blinking cursor or one glyph.
        int cells=0;
        for(int i=0;i<a.Length;i+=3)
            if(Math.Abs(a[i]-b[i])+Math.Abs(a[i+1]-b[i+1])+Math.Abs(a[i+2]-b[i+2])>=18 &&
               ++cells>=8) return true;
        return false;
    }
}

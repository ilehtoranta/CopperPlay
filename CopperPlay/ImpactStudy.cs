using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperPlay;

// Field numbers are one-based. Zero means no measured difference over
// the comparison. Null audio means there was no continuous recording.
public sealed record ImpactContrast(string Control,int Duration,int LosingStart,int ClearStart,
    int LossField,int? CueField,int FirstImageDifference,int? FirstAudioDifference)
{
    public bool SameImagesThroughCue=>CueField is >0 &&
        (FirstImageDifference==0 || FirstImageDifference>CueField);
    // Keep competing components visible for inspection. Never pick a
    // winner by which one happens to support the observed outcome.
    public ImpactPass[] Passages {get;init;}=[];
    public ImpactPass? Passage=>Passages.Length==1 ? Passages[0] : null;
    // Both paths must show the same approach before the poses split.
    // A close box, a shared touch, or a late touch cannot explain the cue.
    public bool SelectiveTouch=>Passage is {} p && CueField is {} cue &&
        FirstAudioDifference is >0 && FirstAudioDifference<=cue &&
        FirstImageDifference>0 && FirstImageDifference<=p.FirstPoseDifference &&
        p.FirstPoseDifference>=p.FromField+2 && p.FirstPoseDifference<=p.LosingTouch &&
        p.LosingTouch<cue && p.ClearTouch==0 && p.ClearGap>=3;
}

public sealed record ImpactStudy(InputLoss Loss,InputLossStudy Timing,ImpactContrast[] Contrasts,int Rollouts)
{
    public BoundaryStudy? Boundary {get;init;}

    // Two different outcomes despite the same entire visual history.
    // Hidden state, display lag and invisible contact remain possible.
    public bool VisualCounterexample=>Contrasts.Any(c=>c.SameImagesThroughCue);

    // Replication across two control interventions is still an association.
    // We cannot observe an engine's collision test from a framebuffer.
    public bool RepeatedTouchAssociation=>!VisualCounterexample && Contrasts.Length>=2 &&
        Contrasts.All(c=>c.SelectiveTouch) &&
        Contrasts.Select(c=>c.Control).Distinct().Count()>=2 &&
        Contrasts.Select(c=>(c.Passage!.Anchor,c.Passage.Color)).Distinct().Count()==1;
}

// The host can immediately reuse its video and audio buffers.
public sealed partial class ImpactProbe
{
    internal readonly InputLossProbe Readings;
    internal readonly List<byte[]> Images=[];
    internal readonly List<byte[]?> Sounds=[];
    internal int Width,Height;
    readonly ObjectTrack[] origin;
    readonly int count;

    internal ImpactProbe(ObjectTrack[] origin,int count,string? objective)
    {
        this.origin=origin;
        this.count=count;
        Readings=new(objective);
    }

    public void Add(double? pace,int[] pixels,int width,ReadOnlySpan<short> stereo=default,double? progress=null)
    {
        if(width<=0 || pixels.Length==0 || pixels.Length%width!=0 || Images.Count>=count ||
           Width!=0 && (Width!=width || Height!=pixels.Length/width))
            throw new InvalidDataException("Incompatible impact frame.");
        Width=width;
        Height=pixels.Length/width;
        Readings.Add(pace,stereo,progress);
        Images.Add(SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan())));
        Sounds.Add(stereo.IsEmpty ? null : SHA256.HashData(MemoryMarshal.AsBytes(stereo)));
        Observe(pixels);
    }
}

public static partial class ObjectAttribution
{
    // Time the protective input and the original distinguishing control
    // independently. Within a sweep, move a pulse without changing the dose
    // or the other controls. Compare adjacent starts only.
    public static ImpactStudy? StudyImpact(AttributionTrial trial,PlaceEffect effect,
        Action<InputSegment[],int[],ImpactProbe> sample,InputSegment[]? continuation=null,
        string? objective=null,CancellationToken cancel=default)=>
        StudyImpactCore(trial,effect,sample,continuation,objective,cancel,false);

    // Reserve two unseen durations before collecting any evidence. The
    // ordinary impact study keeps its original rollout budget.
    public static ImpactStudy? StudyBoundary(AttributionTrial trial,PlaceEffect effect,
        Action<InputSegment[],int[],ImpactProbe> sample,InputSegment[]? continuation=null,
        string? objective=null,CancellationToken cancel=default)=>
        StudyImpactCore(trial,effect,sample,continuation,objective,cancel,true);

    static ImpactStudy? StudyImpactCore(AttributionTrial trial,PlaceEffect effect,
        Action<InputSegment[],int[],ImpactProbe> sample,InputSegment[]? continuation,
        string? objective,CancellationToken cancel,bool learn)
    {
        cancel.ThrowIfCancellationRequested();
        if(FindInputLoss(trial,effect) is not {} loss) return null;
        int n=effect.First.Fields,end=loss.Through;
        int last=Math.Min(12,loss.Onset-2*n);
        if(last<4) return null;
        int[] fields=Enumerable.Range(1,end).ToArray();
        List<(InputSegment[] Plan,ImpactProbe Probe)> rows=[];
        ImpactProbe Run(InputSegment[] plan)
        {
            cancel.ThrowIfCancellationRequested();
            foreach(var r in rows) if(CommonFields(r.Plan,plan)==end) return r.Probe;
            var probe=new ImpactProbe(trial.Origin,end,objective);
            sample(plan.Select(s=>s with {Held=[..s.Held]}).ToArray(),[..fields],probe);
            cancel.ThrowIfCancellationRequested();
            if(probe.Images.Count!=end || probe.Readings.Pace.Any(x=>x is not (>=0 and <=1)) ||
               (objective==null ? probe.Readings.Outcome.Any(x=>x!=null) :
                 probe.Readings.Outcome.Any(x=>x is not (>=0 and <=1))))
                throw new InvalidDataException("Missing impact measurements.");
            foreach(var r in rows)
            {
                var other=r.Probe;
                if(probe.Width!=other.Width || probe.Height!=other.Height)
                    throw new InvalidDataException("Impact frame size changed.");
                int common=CommonFields(r.Plan,plan);
                for(int k=0;k<common;k++)
                    if(!probe.Images[k].SequenceEqual(other.Images[k]) ||
                       !probe.Sounds[k].AsSpan().SequenceEqual(other.Sounds[k]) ||
                       probe.Readings.Pace[k]!=other.Readings.Pace[k] ||
                       probe.Readings.Outcome[k]!=other.Readings.Outcome[k])
                        throw new InvalidDataException("Identical impact prefixes disagreed.");
            }
            rows.Add((plan,probe));
            return probe;
        }

        var timing=StudyInputLoss(trial,effect,(p,_)=>Run(p).Readings,continuation,cancel);
        // Only use a reproducible reference and its independently tested
        // rescue. A different loss or an untested alternative cannot vote.
        if(timing==null) return null;
        var safe=rows[1].Probe.Readings.Pace.ToArray();
        List<ImpactContrast> comparisons=[];
        List<BoundarySweep> sweeps=[];
        void Sweep(string key,int duration,bool rescue,bool heldOut=false)
        {
            List<(ImpactProbe Probe,int Loss,int? Cue)> arms=[];
            int limit=rescue ? timing.LastTestedStart : last;
            int first=rescue ? n+1 : 1;
            for(int start=first;start<=limit;start++)
            {
                var prefix=loss.LowerPath==0 ? effect.First : effect.Second;
                List<InputSegment> plan=[];
                for(int t=1;t<=end;t++)
                {
                    var held=t<=n ? prefix.Held : Array.Empty<string>();
                    if(!rescue) held=held.Where(h=>h!=key).ToArray();
                    if(t>=start && t<start+duration) held=[..held,key];
                    if(plan.Count!=0 && plan[^1].Held.SequenceEqual(held))
                        plan[^1]=plan[^1] with {Fields=plan[^1].Fields+1};
                    else plan.Add(new(held,1,0,0));
                }
                var probe=Run(plan.ToArray());
                var x=probe.Readings.Pace.ToArray();
                int gap=0;
                while(gap<end && Math.Abs(x[gap]!.Value-safe[gap]!.Value)<MaterialLoss) gap++;
                bool? failed=Decline(x,safe,gap+1);
                if(failed==null || failed.Value && (gap+1<=start || end-gap<5)) return;
                if(rescue && (failed.Value!=(start>=timing.FirstFailedStart) ||
                   failed.Value && gap+1!=loss.Onset)) return;
                int when=failed.Value ? gap+1 : 0;
                int? cue=probe.Readings.CueBefore(when==0 ? loss.Onset : when);
                arms.Add((probe,when,cue));
            }
            int change=0;
            for(int i=1;i<arms.Count;i++)
                if((arms[i-1].Loss==0)!=(arms[i].Loss==0))
                {
                    if(change!=0) return;
                    change=i;
                }
            if(change<2 || arms.Count-change<2) return;
            int hit=arms[change].Loss>0 ? change : change-1;
            int clear=2*change-1-hit;
            var a=arms[hit];var b=arms[clear];
            // A cue must be exclusive to failed paths throughout the sweep.
            int? cueField=arms.All(r=>r.Loss==0 ? r.Cue==0 : r.Cue is >0) &&
                a.Cue>=first+Math.Min(hit,clear) && b.Probe.Readings.CueBefore(a.Loss)==0 ? a.Cue : null;
            if(learn && !rescue && hit<clear && cueField!=null)
                sweeps.Add(new(duration,change,arms.ToArray()));
            if(heldOut) return;
            int image=0,sound=0;
            bool recorded=true;
            for(int i=0;i<end;i++)
            {
                if(image==0 && !a.Probe.Images[i].SequenceEqual(b.Probe.Images[i])) image=i+1;
                if(a.Probe.Sounds[i]==null || b.Probe.Sounds[i]==null) recorded=false;
                else if(sound==0 && !a.Probe.Sounds[i]!.SequenceEqual(b.Probe.Sounds[i]!)) sound=i+1;
            }
            comparisons.Add(new(key,duration,first+hit,first+clear,a.Loss,cueField,image,recorded ? sound : null)
                {Passages=a.Probe.Passages(b.Probe,a.Loss,cueField)});
        }
        Sweep(timing.RescueControl,n,true);
        if(loss.HeldOnLower)
        {
            Sweep(loss.ChangedControl,n,false);
            Sweep(loss.ChangedControl,2*n,false);
        }
        BoundaryStudy? boundary=null;
        if(n>=3 && sweeps.Count==2 && timing.AudioOnset is {} onset &&
           sweeps[0].LastLoss<=sweeps[1].LastLoss)
        {
            var model=FitBoundary(loss.ChangedControl,sweeps,onset,loss.Onset);
            Sweep(loss.ChangedControl,n+1,false,true);
            Sweep(loss.ChangedControl,2*n-1,false,true);
            cancel.ThrowIfCancellationRequested();
            if(sweeps.Count==4) boundary=VerifyBoundary(model,sweeps);
        }
        return new(loss,timing,comparisons.ToArray(),rows.Count){Boundary=boundary};
    }
}

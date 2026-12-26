using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperPlay;

// All times are one-based fields from the same private fork. A loss is
// a fall in the measured indicator, not necessarily a failure or a hit.
public sealed record PhysicalResponse(int FirstGap,int Through,int LossSteps,double LargestLossShare,
    double HigherChange,double LowerChange,double PeakGap)
{
    public MechanismStudy? Mechanism {get;init;}
    public SurroundChange? Surround {get;init;}
    public SoundCue? LowerCue {get;init;}
    public InteractionAudio? Audio {get;init;}
    public AudioSourceEvidence? AudioSource {get;init;}
    public ResponseState? State {get;init;}

    public string Pattern=>LowerChange>-.025 ? HigherChange>=.025 ? "gain" : "mixed" :
        HigherChange>=.025 ? "mixed" :
        LargestLossShare>=.75 ? "abrupt loss" :
        LossSteps>=3 && LargestLossShare<=.6 ? "progressive loss" : "mixed";

    internal bool Valid(ResponseTiming timing)=>timing.Explanation=="early input" &&
        (Audio==null || Audio.Valid(FirstGap)) &&
        (State==null || State.Valid(this,timing)) &&
        (AudioSource==null || Audio!=null && AudioSource.Valid(Audio,Mechanism) &&
            (Mechanism==null || AudioSource.Anchor==Mechanism.Anchor)) &&
        (Mechanism==null || Mechanism.Valid(this,timing)) &&
        (Surround==null || Surround.Valid(FirstGap,Through)) &&
        (LowerCue==null || !LowerCue.Shared && LowerCue.FollowUp==null && SoundCue.Valid([LowerCue],timing.Onset)) &&
        FirstGap>=2 && FirstGap<=timing.Onset && Through>=timing.Confirmation &&
        Through<timing.ProjectedContact && LossSteps>=0 && LossSteps<=Through-FirstGap+1 &&
        LargestLossShare is >=0 and <=1 && (LossSteps==0)==(LargestLossShare==0) &&
        HigherChange is >=-1 and <=1 && LowerChange is >=-1 and <=1 && PeakGap is >=.025 and <=1;
}

public static partial class ObjectAttribution
{
    // Probe the two prefixes under BOTH continuations. Stop before the
    // projected contact to avoid folding its possible consequences into
    // an earlier effect. The reference contact is not a measured collision.
    public static PhysicalResponse? StudyResponse(ResponseTiming timing,InputSegment first,InputSegment second,
        Func<InputSegment[],int[],PhysicalResponseProbe> sample,CancellationToken cancel=default)=>
        StudyResponseCore(timing,first,second,sample,cancel,null,false);

    internal static PhysicalResponse? StudyResponseCore(ResponseTiming timing,InputSegment first,InputSegment second,
        Func<InputSegment[],int[],PhysicalResponseProbe> sample,CancellationToken cancel,
        Func<PhysicalResponseProbe.StateCheck,StateTransfer?>? transfer,bool referencesOnly)
    {
        if(first.Fields is <3 or >60 || first.Fields!=second.Fields ||
           !timing.Valid(first.Fields) || timing.Explanation!="early input" ||
           !DemonstrationPolicy.Movable(first) || !DemonstrationPolicy.Movable(second) ||
           DemonstrationPolicy.Same(first,second)) return null;
        int n=timing.ProjectedContact-1;
        var arms=new[]{first,second};
        var traces=new PhysicalResponseProbe[4];
        var plans=new InputSegment[4][];
        for(int i=0;i<4;i++)
        {
            cancel.ThrowIfCancellationRequested();
            List<InputSegment> plan=[arms[i/2] with {Fields=Math.Min(timing.Lead,n)}];
            int held=Math.Min(n,first.Fields);
            if(held>timing.Lead) plan.Add(arms[i%2] with {Fields=held-timing.Lead});
            for(int left=n-held;left>0;left-=InputMacro.MaxDuration)
                plan.Add(new([],Math.Min(left,InputMacro.MaxDuration),0,0));
            plans[i]=plan.ToArray();
            traces[i]=sample(plans[i],Enumerable.Range(1,n).ToArray());
            cancel.ThrowIfCancellationRequested();
            if(traces[i].Count!=n) throw new InvalidDataException("Mismatched response samples.");
        }
        var result=PhysicalResponseProbe.Compare(timing,traces);
        if(result==null) return null;
        var check=result.Audio is {} audio ? new PhysicalResponseProbe.AudioCheck(audio,result.FirstGap,timing,traces) : null;
        var state=PhysicalResponseProbe.StateCheck.Start(result,timing,traces,arms,plans);
        var session=state==null ? null : transfer?.Invoke(state);
        if(referencesOnly) return result;
        PhysicalResponseProbe Trial(InputSegment[] plan,int[] marks)
        {
            var probe=sample(plan,marks);
            if(probe.Count==marks.Length)
            {
                int recognized=check?.Recognition(probe)??0;
                if(session!=null) session.Record(probe,plan,recognized);
                else state?.Add(probe,plan,recognized:recognized);
                check?.Observe(probe,recognized);
            }
            return probe;
        }
        var study=PhysicalResponseProbe.Verify(result,timing,traces,arms,Trial,cancel);
        var learned=result.Audio==null ? null : result.Audio with {Trials=check?.Result()};
        return result with {Mechanism=study,Audio=learned,State=state?.Result(),
            AudioSource=learned==null ? null : check?.Source(study,learned)};
    }
}

public sealed partial class PhysicalResponseProbe
{
    // Retain compact field fingerprints only in the private response
    // study. The host can reuse the same screen and audio buffers.
    readonly List<(byte[] Frame,byte[]? Sound)> fingerprints=[];
    readonly List<double> pace=[];
    readonly SoundProbe sound=new();
    readonly SurroundProbe surround;
    readonly int width;
    readonly ObjectTrack[] origin;
    VisualMemory? view;
    readonly List<ObjectTrack[]> observations=[];

    void Observe(int[] pixels)
    {
        if(surround.Anchor==null) return;
        view??=new([],origin,origin.Max(o=>o.Id)+1);
        view=view.ObserveWithDetections(pixels,width,detections.Add);
        observations.Add(view.Objects);
    }

    public PhysicalResponseProbe(ObjectTrack[] objects,int width)
    {
        this.width=width;
        origin=objects;
        surround=new(objects,width);
    }
    internal int Count=>pace.Count;

    public void Add(double? measurement,int[] pixels,ReadOnlySpan<short> stereo)
    {
        movement.Add(width>=12 && pixels.Length/width>=8 && pixels.Length%width==0
            ? EncounterLandmarks.Describe(pixels,width) : []);
        fingerprints.Add((SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan())),
            stereo.IsEmpty ? null : SHA256.HashData(MemoryMarshal.AsBytes(stereo))));
        pace.Add(measurement??double.NaN);
        sound.AddInteraction(stereo);
        surround.Add(pixels);
        Observe(pixels);
    }

    internal static PhysicalResponse? Compare(ResponseTiming timing,PhysicalResponseProbe[] arms)
    {
        if(arms.Any(p=>p.pace.Any(v=>v is not (>=0 and <=1)))) return null;
        int u=timing.Onset-1,v=timing.Confirmation-1;
        ResponseDelta Diff(int a,int b)=>new(arms[a].pace[u]-arms[b].pace[u],arms[a].pace[v]-arms[b].pace[v]);
        if(Diff(0,3)!=timing.Observed || Diff(0,2)!=timing.PrefixA || Diff(1,3)!=timing.PrefixB ||
           Diff(0,1)!=timing.SuffixA || Diff(2,3)!=timing.SuffixB) return null;
        // Put both higher arms first, independent of input ordering.
        if(timing.Observed.First<0) Array.Reverse(arms);
        double High(int i)=>Math.Min(arms[0].pace[i],arms[1].pace[i]);
        double Low(int i)=>Math.Max(arms[2].pace[i],arms[3].pace[i]);
        double Gap(int i)=>High(i)-Low(i);
        int start=u;
        while(start>0 && Gap(start-1)>0) start--;
        if(start==0 || arms.Any(a=>a.pace[start-1]!=arms[0].pace[start-1])) return null;
        double entry=High(start-1),peak=0,total=0,largest=0;
        int drops=0,end=start-1;
        for(int i=start;i<arms[0].Count && Gap(i)>0;i++)
        {
            end=i;
            peak=Math.Max(peak,Gap(i));
            double loss=Math.Min(arms[2].pace[i-1]-arms[2].pace[i],arms[3].pace[i-1]-arms[3].pace[i]);
            if(loss<=0) continue;
            total+=loss;
            largest=Math.Max(largest,loss);
            drops++;
        }
        if(end<v || peak<.025) return null;
        // Reject shared sounds and one-off cues confined to just one suffix.
        SoundCue[] Cues(int arm)=>arms[arm].sound.Compare(arms[0].sound,arms[1].sound)
            .Where(c=>!c.Shared && c.Field<=u+1).ToArray();
        var other=Cues(3);
        var cue=Cues(2).LastOrDefault(c=>other.Any(d=>d.Field==c.Field && d.Signature==c.Signature));
        return new(start+1,end+1,drops,total>0 ? largest/total : 0,High(end)-entry,Low(end)-entry,peak)
        {
            LowerCue=cue,
            Audio=InteractionAudio.Discover(arms.Select(a=>a.sound).ToArray(),start+1),
            Surround=SurroundProbe.Compare(arms.Select(a=>a.surround).ToArray(),start+1,end+1)
        };
    }
}

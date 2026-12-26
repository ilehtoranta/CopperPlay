namespace CopperPlay;

// Relative to a full hold of the higher-branch input. Neither the
// normalized filter state nor its distance to the boundary is a probability.
public readonly record struct ResponseEstimate(double Momentum,double Travel,double MotionSimilarity,
    double Score,double Threshold)
{
    public bool Lower=>Score<Threshold;
}

// A local estimate of the higher/lower indicator branch. These are
// competing hypotheses about carry-over, not recovered engine variables.
public sealed record ResponseState(int Through,string FirstFrame,string HigherMotion,string LowerMotion,
    double Retention,double MotionWeight,double Threshold,int Higher,int Lower,
    int Correct,int Wrong,int Abstained,int Repeated,int Unknown,int Aliases,int Recovered)
{
    internal static int Deadline(PhysicalResponse r,ResponseTiming t)=>Math.Min(t.RetryRelease,
        Math.Min(r.FirstGap,Math.Min(r.Audio?.Onset??int.MaxValue,r.LowerCue?.Field??int.MaxValue))-1);

    internal bool Valid(PhysicalResponse r,ResponseTiming t)
    {
        static bool Hex(string? value,int n)=>value?.Length==n*2 && value.All(char.IsAsciiHexDigit);
        long total=(long)Higher+Lower;
        return Through>=3 && Through<=Deadline(r,t) && Through>=Deadline(r,t)-1 &&
            Hex(FirstFrame,32) && Hex(HigherMotion,EncounterLandmarks.Size) && Hex(LowerMotion,EncounterLandmarks.Size) &&
            Retention is 0 or .75 or 1 && MotionWeight is 0 or .25 or .5 or .75 or 1 &&
            (MotionWeight==0 || HigherMotion!=LowerMotion) && Threshold is >0 and <1 &&
            Higher>=2 && Lower>=2 && total<=17 && Correct>=0 && Wrong>=0 && Abstained>=0 &&
            Repeated>=0 && Unknown>=0 && total+Repeated+Unknown<=17 &&
            (long)Correct+Wrong+Abstained==total && Aliases>=0 && Aliases<=total &&
            Recovered>=0 && Recovered<=Aliases && Recovered<=Correct;
    }

    // Integrate an input contrast once for immediate control and twice
    // for inertia. Normalize by the all-on trajectory at the same horizon.
    internal static ResponseEstimate Estimate(string inputs,double motion,double retention,double weight,double threshold)
    {
        double speed=0,maxSpeed=0,position=0,maxPosition=0;
        foreach(char c in inputs)
        {
            speed=retention*speed+(c=='1' ? 1 : 0);
            // A release adds no drive to either side. Existing momentum
            // still carries across those fields.
            maxSpeed=retention*maxSpeed+(c=='-' ? 0 : 1);
            position+=speed;
            maxPosition+=maxSpeed;
        }
        double travel=position/maxPosition;
        return new(maxSpeed==0 ? 0 : speed/maxSpeed,travel,motion,(1-weight)*travel+weight*motion,threshold);
    }
}

public sealed partial class PhysicalResponseProbe
{
    readonly List<byte[]> movement=[];

    // Integrate changes relative to the starting view. Earlier movement
    // contributes longer, including when display updates skip fields.
    byte[]? Drift(int end)
    {
        if(end<3 || movement.Count<end || movement.Take(end).Any(m=>m.Length!=EncounterLandmarks.Size))
            return null;
        byte[] result=new byte[EncounterLandmarks.Size];
        for(int j=0;j<result.Length;j++)
        {
            int sum=0;
            for(int i=1;i<end;i++) sum+=movement[i][j]-movement[0][j];
            result[j]=(byte)Math.Clamp(128+Math.Round((double)sum/(end-1)),0,255);
        }
        return result;
    }

    static double MotionScore(byte[] drift,byte[] high,byte[] low)
    {
        double h=0,l=0;
        for(int i=0;i<drift.Length;i++)
        {
            int a=drift[i]-high[i],b=drift[i]-low[i];
            h+=a*a;
            l+=b*b;
        }
        return h+l==0 ? .5 : Math.Sqrt(l)/(Math.Sqrt(l)+Math.Sqrt(h));
    }

    static string? Prefix(InputSegment[] plan,int end,InputSegment high,InputSegment low)
    {
        char[] result=new char[end];
        int i=0;
        foreach(var part in plan)
        {
            if(part is not {Fields:>0,Held:not null} || !DemonstrationPolicy.Movable(part)) return null;
            bool a=DemonstrationPolicy.Same(part,high),b=DemonstrationPolicy.Same(part,low);
            if(a==b) return null;
            int n=Math.Min(end-i,part.Fields);
            Array.Fill(result,a ? '1' : '0',i,n);
            i+=n;
            if(i==end) return new(result);
        }
        return null;
    }

    // Call on a fresh probe replaying the same fork. Neither future
    // controls nor sounds nor gauges enter this prediction.
    public bool? PredictLower(PlaceEffect place,InputSegment[] plan)=>EstimateState(place,plan)?.Lower;

    public ResponseEstimate? EstimateState(PlaceEffect place,InputSegment[] plan)
    {
        if(!EncounterMemory.Valid(place) || place.Timing is not {Response.State:{} model} timing ||
            Count<model.Through || Convert.ToHexString(fingerprints[0].Frame)!=model.FirstFrame ||
            Drift(model.Through) is not {} drift) return null;
        var (high,low)=timing.Observed.First>0 ? (place.First,place.Second) : (place.Second,place.First);
        if(Prefix(plan,model.Through,high,low) is not {} code) return null;
        var motion=MotionScore(drift,Convert.FromHexString(model.HigherMotion),Convert.FromHexString(model.LowerMotion));
        return ResponseState.Estimate(code,motion,model.Retention,model.MotionWeight,model.Threshold);
    }

    internal sealed partial class StateCheck
    {
        readonly StateModels models;
        readonly InputSegment high,low;
        readonly int end;
        readonly byte[] highMotion,lowMotion,first;
        readonly double[][] readings;
        readonly int screenWidth;
        readonly ResponseTiming timing;
        InteractionAudio? eventAudio;
        int eventGap;
        int correct,wrong,abstained,repeated,unknown,aliases,recovered;

        StateCheck(InputSegment high,InputSegment low,PhysicalResponseProbe[] arms,ResponseTiming timing,
            int end,byte[] highMotion,byte[] lowMotion)
        {
            models=new(!highMotion.AsSpan().SequenceEqual(lowMotion));
            this.high=high;
            this.low=low;
            readings=arms.Select(a=>a.pace.Take(timing.Confirmation).ToArray()).ToArray();
            screenWidth=arms[0].width;
            this.timing=timing;
            this.end=end;
            this.highMotion=highMotion;
            this.lowMotion=lowMotion;
            first=arms[0].fingerprints[0].Frame;
        }

        internal static StateCheck? Start(PhysicalResponse r,ResponseTiming t,PhysicalResponseProbe[] arms,
            InputSegment[] controls,InputSegment[][] plans)
        {
            int end=ResponseState.Deadline(r,t);
            if(r.Audio is {} audio)
            {
                int second=arms[audio.Lower ? 3 : 1].sound.FirstMatch(r.FirstGap-1,
                    Convert.FromHexString(audio.Signature),audio.Texture==null ? null : Convert.FromHexString(audio.Texture));
                end=Math.Min(end,second-2);
            }
            if(end<3 || arms.Any(a=>a.width!=arms[0].width ||
                !a.fingerprints[0].Frame.AsSpan().SequenceEqual(arms[0].fingerprints[0].Frame))) return null;
            var drift=arms.Select(a=>a.Drift(end)).ToArray();
            if(drift.Any(d=>d==null)) return null;
            byte[] Mean(int i)=>drift[i]!.Zip(drift[i+1]!, (a,b)=>(byte)((a+b)/2)).ToArray();
            int h=t.Observed.First>0 ? 0 : 1;
            var check=new StateCheck(controls[h],controls[1-h],arms,t,end,Mean(0),Mean(2))
                {eventAudio=r.Audio,eventGap=r.FirstGap};
            // Compare has put the higher paths first. Keep inputs in sync.
            for(int i=0;i<4;i++) check.Add(arms[i],plans[h==0 ? i : 3-i],i>=2);
            return check;
        }

        bool? Outcome(PhysicalResponseProbe p)
        {
            if(p.Count<timing.Confirmation || p.pace.Take(timing.Confirmation).Any(v=>v is not (>=0 and <=1))) return null;
            bool Fits(int side)
            {
                for(int i=0;i<timing.Confirmation;i++)
                    if(Math.Abs(p.pace[i]-readings[side][i])>=.025 ||
                        Math.Abs(p.pace[i]-readings[side+1][i])>=.025) return false;
                return true;
            }
            bool a=Fits(0),b=Fits(2);
            return a==b ? null : b;
        }

        (string Code,double Motion)? Read(PhysicalResponseProbe p,InputSegment[] plan)
        {
            if(p.Count<end || p.width!=screenWidth || !p.fingerprints[0].Frame.AsSpan().SequenceEqual(first) ||
                Prefix(plan,end,high,low) is not {} code || p.Drift(end) is not {} drift) return null;
            return (code,MotionScore(drift,highMotion,lowMotion));
        }

        internal StateTrial Add(PhysicalResponseProbe p,InputSegment[] plan,bool? reference=null,int recognized=0)
        {
            if(Read(p,plan) is not {} input) {unknown++;return new("unknown");}
            var (code,motion)=input;
            // Score before reading the outcome. Discovery arms establish
            // the motion axis, so they cannot count as forecast wins.
            var forecast=reference==null ? models.Decide(code,motion) : default;
            bool? predicted=forecast.LocalLower;
            if(recognized>0 && recognized-1<=end || (reference??Outcome(p)) is not bool lower)
            {unknown++;return new("unknown");}
            var frames=p.fingerprints.Take(end).Select(f=>f.Frame).ToArray();
            if(models.Duplicate(code,lower,frames) is {} status)
            {
                repeated++;
                return new(status);
            }
            if(predicted==null) abstained++;
            else if(predicted==lower) correct++;
            else wrong++;
            if(reference==null && models.Samples.Any(s=>s.Lower!=lower && StateModels.SameFrames(s,frames)))
            {
                aliases++;
                if(predicted==lower) recovered++;
            }
            models.Add(new(code,motion,lower,frames));
            return forecast with {Status="measured",ActualLower=lower};
        }

        internal ResponseState? Result()
        {
            int lower=models.Samples.Count(s=>s.Lower),higher=models.Samples.Count-lower;
            if(lower<2 || higher<2 || correct+wrong==0 || models.Fit().Best is not {} rule) return null;
            return new(end,Convert.ToHexString(first),Convert.ToHexString(highMotion),Convert.ToHexString(lowMotion),
                rule.Retention,rule.Weight,rule.Threshold,higher,lower,correct,wrong,abstained,repeated,unknown,aliases,recovered);
        }
    }
}

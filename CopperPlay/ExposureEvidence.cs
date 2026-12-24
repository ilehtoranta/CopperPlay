namespace CopperPlay;

// The two single holds and the two orders of the same inputs answer
// different questions. A reliable order effect can prioritize a new
// experiment even if no isolated object contact is visible.
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ExposureOutcome>))]
public enum ExposureOutcome
{
    Inconclusive, Weak, Faded, Reversed, Conflicting, ShortSupported, LongerSupported
}

public sealed record ExposureEvidence(ExposureOutcome Outcome,bool Extended,
    double HoldGain,double ShortGain,double OrderGain,double AfterSwitchGain,double FinalDifference,
    int SwitchField,int OnsetField)
{
    internal bool Valid(int duration)
    {
        if(!Enum.IsDefined(Outcome) || SwitchField!=(Extended ? duration : duration-duration/2) ||
           OnsetField<0 || OnsetField>=EncounterProbe.Deadlines(duration)[^1] ||
           new[]{HoldGain,ShortGain,OrderGain,AfterSwitchGain,FinalDifference}
                .Any(v=>v is not (>=-1 and <=1)) || !Extended && OrderGain!=ShortGain) return false;
        if(!Supported) return true;
        int direction=Math.Sign(HoldGain);
        return (Outcome==ExposureOutcome.LongerSupported)==Extended && OnsetField>SwitchField &&
            Math.Abs(HoldGain)>=.015 && direction*OrderGain>=.015 && direction*AfterSwitchGain>=.015 &&
            direction*FinalDifference>=.015;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Supported=>Outcome is ExposureOutcome.ShortSupported or ExposureOutcome.LongerSupported;
}

public static partial class ObjectAttribution
{
    static ExposureEvidence MeasureExposure(AttributionTrial trial,PlaceEffect effect)
    {
        var times=trial.Times;
        var paths=trial.Paths;
        var x=paths[2];var y=paths[3];
        double Gain(EncounterSample[] a,EncounterSample[] b)=>Mean(effect,times,a)-Mean(effect,times,b);
        double hold=Gain(paths[0],paths[1]),order=Gain(x,y);
        double pulse=trial.ShortComparison is {} shortPair ? Gain(shortPair[0],shortPair[1]) : order;
        int n=effect.First.Fields;
        // For odd durations the second sequence switches one field later.
        // Exclude the common prefix and any interval straddling a switch.
        bool extended=trial.ShortComparison!=null;
        int change=extended ? n : n-n/2;
        var delta=x.Zip(y,(a,b)=>a.Pace!.Value-b.Pace!.Value).ToArray();
        int anchor=Array.FindIndex(times,t=>t>=change);
        double area=0;
        for(int i=anchor+1;i<times.Length;i++)
            area+=(delta[i-1]+delta[i])*.5*(times[i]-times[i-1]);
        double after=anchor==times.Length-1 ? 0 : area/(times[^1]-times[anchor]);
        int first=Array.FindIndex(delta,d=>Math.Abs(d)>=.025);
        int onset=first>=0 && first+1<times.Length ? times[first] : 0;
        var baseline=paths[0].Zip(paths[1],(a,b)=>a.Pace!.Value-b.Pace!.Value).ToArray();
        int sign=Math.Sign(hold);
        int primary=Array.FindIndex(baseline,d=>Math.Abs(d)>=.025);
        ExposureOutcome Classify()
        {
            if(!(Journey.Error(x[^1].Scene,y[^1].Scene)<=.065) ||
               !(Journey.Error(paths[0][^1].Scene,paths[1][^1].Scene)<=.065) ||
               Math.Abs(hold)<.015 || sign!=Math.Sign(effect.MeanGain) || primary<0 ||
               primary+1>=times.Length || sign*baseline[primary]<.025 ||
               sign*baseline[primary+1]<.025 || sign*baseline[^1]<-.015) return ExposureOutcome.Inconclusive;
            if(Math.Abs(order)<.015) return ExposureOutcome.Weak;
            if(Math.Sign(order)*delta[^1]<-.015) return ExposureOutcome.Reversed;
            if(sign*order<0 || ShortConflicts(trial,order)) return ExposureOutcome.Conflicting;
            if(onset<=change || sign*delta[first]<.025 || sign*delta[first+1]<.025)
                return ExposureOutcome.Inconclusive;
            if(sign*after<.015 || sign*delta[^1]<.015) return ExposureOutcome.Faded;
            return extended ? ExposureOutcome.LongerSupported : ExposureOutcome.ShortSupported;
        }
        return new(Classify(),extended,hold,pulse,order,after,delta[^1],change,onset);
    }

    static bool ShortConflicts(AttributionTrial trial,double gain)=>trial.ShortComparison is {} paths &&
        paths[0].Zip(paths[1],(x,y)=>(x.Pace!.Value-y.Pace!.Value)*Math.Sign(gain)).Any(d=>d<=-.025);
}
namespace CopperPlay;

public sealed record PaceCorrection(string Section,string Source,double[] Context,Indicator Gauge,long Reading,
    InputSegment Proposed,InputSegment Pulse,double Gain);

public sealed class PaceMemory
{
    public const int Limit=64;
    public List<PaceCorrection> Corrections {get;init;}=[];

    public bool Learn(PaceCorrection correction)
    {
        if(!double.IsFinite(correction.Gain) || correction.Gain<=.025 ||
           correction.Pulse.Fields<1 || correction.Pulse.Fields>correction.Proposed.Fields ||
           !DemonstrationPolicy.Movable(correction.Pulse) || !DemonstrationPolicy.Movable(correction.Proposed) ||
           DemonstrationPolicy.Same(correction.Pulse,correction.Proposed) ||
           Corrections.Any(c=>c.Section==correction.Section && c.Source==correction.Source &&
               c.Proposed.Fields==correction.Proposed.Fields && DemonstrationPolicy.Same(c.Proposed,correction.Proposed)))
            return false;
        Corrections.Add(correction);
        if(Corrections.Count>Limit) Corrections.RemoveAt(0);
        return true;
    }

    // Context contains the current observation followed by two successive
    // motion vectors. Compare them separately so static scenery cannot hide
    // a change in dynamics. Scale the response, never the caller's deadline.
    private InputSegment? Transfer(string section,double[] context,PaceTrace trace,long reading,InputSegment proposed)
    {
        if(context.Length<3 || context.Length%3!=0 || proposed.Fields<2 ||
           trace.Extent<=0 || reading<0 || reading>trace.Extent) return null;
        int n=context.Length/3;
        double Distance(PaceCorrection c,bool close=false)
        {
            if(c.Context.Length!=context.Length || c.Proposed.Fields<1 ||
               c.Pulse.Fields<1 || c.Pulse.Fields>c.Proposed.Fields ||
               !DemonstrationPolicy.Movable(c.Pulse) || !DemonstrationPolicy.Movable(c.Proposed) ||
               !double.IsFinite(c.Gain) || c.Gain<=.025) return double.PositiveInfinity;
            double scene=0,motion=0;
            for(int i=0;i<context.Length;i++)
            {
                double d=context[i]-c.Context[i];
                if(i<n) scene+=d*d;
                else motion+=d*d;
            }
            double span=Math.Abs(Math.Log2((double)proposed.Fields/c.Proposed.Fields));
            double level=Math.Abs((double)reading-c.Reading)/trace.Extent;
            return Math.Max(Math.Max(Math.Sqrt(scene/n)/(close?.025:.05),Math.Sqrt(motion/(2*n))/(close?.03:.035)),
                Math.Max(level/(close?.08:.15),span));
        }

        var votes=Corrections.Where(c=>c.Section==section && DemonstrationPolicy.Same(c.Proposed,proposed) &&
                VisualMemory.SameField(c.Gauge,trace.Gauge))
            .Select(c=>(Lesson:c,Error:Distance(c))).Where(v=>v.Error<=1)
            .OrderBy(v=>v.Error).ToArray();
        if(votes.Length<2 || !votes.Any(v=>Distance(v.Lesson,true)<=1)) return null;
        var pulse=votes[0].Lesson.Pulse;
        if(votes.Any(v=>!DemonstrationPolicy.Same(v.Lesson.Pulse,pulse))) return null;
        var independent=votes.DistinctBy(v=>v.Lesson.Source).ToArray();
        if(independent.Length<2) return null;
        double sum=0,mass=0;
        foreach(var (lesson,error) in independent)
        {
            double weight=1/(.25+error*error);
            sum+=weight*lesson.Pulse.Fields/lesson.Proposed.Fields;
            mass+=weight;
        }
        int fields=(int)Math.Round(proposed.Fields*(sum/mass));
        return pulse with {Fields=Math.Clamp(fields,1,Math.Min(proposed.Fields,independent.Max(v=>v.Lesson.Pulse.Fields)))};
    }

    // One source suffices only at the identical observed state. For transfer
    // require agreement from distinct observations, including recent motion.
    public InputSegment? Recall(string section,string source,double[] context,PaceTrace trace,InputSegment proposed)
    {
        if(!DemonstrationPolicy.Movable(proposed) || trace.Values.LastOrDefault() is not long now) return null;
        var matches=Corrections.Where(c=>c.Section==section && c.Proposed.Fields==proposed.Fields &&
            DemonstrationPolicy.Same(c.Proposed,proposed) && VisualMemory.SameField(c.Gauge,trace.Gauge) &&
            Math.Abs((double)c.Reading-now)<=.05*trace.Extent && Journey.Error(context,c.Context)<.015)
            .OrderByDescending(c=>c.Gain).ToArray();
        if(matches.Length==0) return Transfer(section,context,trace,now,proposed);
        var pulse=matches[0].Pulse;
        if(matches.Any(c=>!DemonstrationPolicy.Same(c.Pulse,pulse) || c.Pulse.Fields!=pulse.Fields)) return null;
        return matches.Any(c=>c.Source==source && c.Reading==now && c.Context.SequenceEqual(context)) ||
            matches.Select(c=>c.Source).Distinct().Count()>=2 ? pulse : Transfer(section,context,trace,now,proposed);
    }
}

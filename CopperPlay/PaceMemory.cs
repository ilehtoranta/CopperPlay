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

    // One source suffices only at the identical observed state. For transfer
    // require agreement from distinct observations, including recent motion.
    public InputSegment? Recall(string section,string source,double[] context,PaceTrace trace,InputSegment proposed)
    {
        if(!DemonstrationPolicy.Movable(proposed) || trace.Values.LastOrDefault() is not long now) return null;
        var matches=Corrections.Where(c=>c.Section==section && c.Proposed.Fields==proposed.Fields &&
            DemonstrationPolicy.Same(c.Proposed,proposed) && VisualMemory.SameField(c.Gauge,trace.Gauge) &&
            Math.Abs((double)c.Reading-now)<=.05*trace.Extent && Journey.Error(context,c.Context)<.015)
            .OrderByDescending(c=>c.Gain).ToArray();
        if(matches.Length==0) return null;
        var pulse=matches[0].Pulse;
        if(matches.Any(c=>!DemonstrationPolicy.Same(c.Pulse,pulse) || c.Pulse.Fields!=pulse.Fields)) return null;
        return matches.Any(c=>c.Source==source && c.Reading==now && c.Context.SequenceEqual(context)) ||
            matches.Select(c=>c.Source).Distinct().Count()>=2 ? pulse : null;
    }
}

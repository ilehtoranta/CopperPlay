namespace CopperPlay;

// One monitor per forward section. Measure actual holds (including the
// unmodified remainder), never predicted or private practice observations.
public sealed class PaceFeedback
{
    private sealed record Trial(InputSegment Proposal,InputSegment Pulse,Indicator Gauge,
        long Start,int Extent,bool FollowUp);
    private Trial? trial;
    private int elapsed,flat;
    private long last,peak;
    private bool blocked;

    public void Observe(InputSegment executed,PaceTrace? trace)
    {
        if(trial is not {} t) return;
        int window=Math.Clamp(3*t.Proposal.Fields,30,2*InputMacro.MaxDuration);
        elapsed+=executed.Fields;
        if(elapsed>=window)
        {
            trial=null;
            return;
        }
        if(blocked) return;
        if(!DemonstrationPolicy.Movable(executed) ||
           !DemonstrationPolicy.Same(executed,t.Pulse) && !DemonstrationPolicy.Same(executed,t.Proposal) ||
           trace==null || !VisualMemory.SameField(t.Gauge,trace.Gauge) ||
           trace.Values.LastOrDefault() is not long value || value<0 || value>t.Extent)
        {
            blocked=true;
            return;
        }

        // A delayed loss vetoes further adjustments even if the first
        // observation was favourable. Ignore one unit of display jitter.
        if(peak-value>=Math.Max(2,Math.Ceiling(.04*t.Extent))) blocked=true;
        flat=value==last ? flat+executed.Fields : 0;
        last=value;
        peak=Math.Max(peak,value);
    }

    // The caller supplies a fresh memory match. Feedback can only reduce it
    // or leave the original plan intact. Never synthesize a control chord.
    public InputSegment? Select(InputSegment proposal,InputSegment? candidate,PaceTrace trace)
    {
        if(candidate==null || trace.Values.LastOrDefault() is not long now ||
           trace.Extent<=0 || now<0 || now>trace.Extent ||
           proposal.Fields is <1 or >InputMacro.MaxDuration ||
           candidate.Fields<1 || candidate.Fields>proposal.Fields ||
           !DemonstrationPolicy.Movable(proposal) || !DemonstrationPolicy.Movable(candidate) ||
           DemonstrationPolicy.Same(proposal,candidate)) return null;
        // Do not attribute an existing recovery to a new intervention.
        // Wait for a stable or falling reading before opening a new trial.
        if(trial==null && trace.Values.Length>=2 && trace.Values[^2] is long prior && now>prior)
            return null;
        bool follow=trial!=null;
        if(trial is {} t)
        {
            if(blocked || t.FollowUp || elapsed<t.Proposal.Fields || flat<t.Pulse.Fields ||
               now!=last || now<=t.Start || now!=peak || now==trace.Extent ||
               !VisualMemory.SameField(t.Gauge,trace.Gauge) ||
               !DemonstrationPolicy.Same(t.Proposal,proposal) ||
               !DemonstrationPolicy.Same(t.Pulse,candidate)) return null;
            int fields=Math.Min(candidate.Fields,t.Pulse.Fields)/2;
            if(fields==0) return null;
            candidate=candidate with {Fields=fields};
        }
        trial=new(proposal,candidate,trace.Gauge,now,trace.Extent,follow);
        elapsed=flat=0;
        last=peak=now;
        blocked=false;
        return candidate;
    }
}

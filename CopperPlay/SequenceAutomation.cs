using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CopperPlay;

// The same goal contract applies to every arm, every anchor and every review.
// A caller can use a high-level goal or a locally discovered milestone, but
// cannot silently reuse the learned skill with a different criterion.
public sealed record SequenceGoal(string Objective,string Safety)
{
    public bool Valid()=>ValidText(Objective,700)&&ValidText(Safety,300);
    internal static bool ValidText(string? value,int limit)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=limit&&!value.Any(char.IsControl);
    public string Metric()=>Valid()
        ? "visual-sequence-v1:"+Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this)))
        : throw new InvalidDataException("Invalid sequence goal.");
}

public sealed record SequenceFrame(int Fields,byte[] Png,double[] Features,string Digest)
{
    internal const int MaxImage=512*1024;
    internal bool Valid()=>Fields>=0&&Png is {Length:>=8 and <=MaxImage}&&
        Png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})&&
        SequenceEvidence.ContextValid(Features)&&GameMemoryScope.Valid(Digest);
    internal SequenceFrame Copy()=>this with{Png=Png.ToArray(),Features=Features.ToArray()};
}

// No arm names, controls, action timing, game identities, paths, or private
// emulator state enter the model-facing request. All pictures are observations
// of the exact common anchor or a disposable branch.
public sealed record SequenceReviewView(int Id,byte[] BeforeRelease,byte[] Settled);
public sealed record SequenceReviewRequest(SequenceGoal Goal,byte[] Opening,SequenceReviewView[] Views);
public enum SequenceSafety { Unknown, Safe, Unsafe }
public sealed record SequenceVisualGrade(int Id,int? Progress,SequenceSafety Safety,string Evidence);
public sealed record SequenceAutomationResult(SequenceEvidence? Evidence,SequenceAssessment? Assessment,string Reason)
{
    public bool Conclusive=>Evidence!=null;
}

public static class SequenceAutomation
{
    // Fixed signed ordinal, not pixels, scroll speed or a guessed score.
    // -2 major loss, -1 regress, 0 no demonstrated durable gain,
    // +1 supported gain, +2 explicit local milestone. Unknown is null.
    private static bool ValidGrade(SequenceVisualGrade g,int n)=>g!=null&&g.Id>=0&&g.Id<n&&
        (!g.Progress.HasValue||g.Progress.Value is >=-2 and <=2)&&Enum.IsDefined(g.Safety)&&
        SequenceGoal.ValidText(g.Evidence,240);
    private static bool Same(SequenceFrame a,SequenceFrame b)=>a.Fields==b.Fields&&a.Digest==b.Digest&&
        a.Png.AsSpan().SequenceEqual(b.Png)&&a.Features.SequenceEqual(b.Features);
    private static bool TraceValid(SequenceArm arm,SequenceFrame[] trace)
    {
        if(trace==null||trace.Length!=arm.Plan.Length)return false;
        int time=0;
        for(int i=0;i<trace.Length;i++)
            if(trace[i]==null||!trace[i].Valid()||trace[i].Fields!=(time+=arm.Plan[i].Fields))return false;
        return true;
    }

    // Explore the bounded recent trajectory, not a game-specific script.
    // Previously measured starts and globally disqualified specs are skipped.
    public static SequenceSpec? NextCandidate(SequenceMemory memory,SequenceGoal goal,string anchor,
        IEnumerable<InputSegment> recent,IReadOnlySet<string> controls,int settleFields=24)
    {
        if(!memory.Valid(controls)||!goal.Valid()||!GameMemoryScope.Valid(anchor))
            throw new InvalidDataException("Invalid candidate search.");
        string metric=goal.Metric();
        return SequenceExperiment.Candidates(recent,controls,settleFields,64)
            .FirstOrDefault(s=>!memory.Tied(metric,s)&&
                !memory.AlreadyReviewed(metric,s,anchor));
    }
    /// <summary>
    /// Execute two matched disposable replays of each arm and consult the
    /// visual observer twice with fresh anonymous IDs in reverse order.
    /// No evidence is learned when the judgments disagree, are incomplete or
    /// uncertain. Neither reviewer can authorize actual guest inputs.
    /// Host must implement capture on independent simulator copies, and anchor
    /// must identify the complete live state and its attempt.
    /// </summary>
    public static async Task<SequenceAutomationResult> LearnAsync(SequenceMemory memory,SequenceGoal goal,SequenceSpec spec,
        SequenceFrame opening,string anchor,IReadOnlySet<string> controls,
        Func<string> liveAnchor,Func<SequenceArm,SequenceFrame[]> capture,
        Func<SequenceReviewRequest,CancellationToken,Task<SequenceVisualGrade[]>> review,
        CancellationToken cancel=default)
    {
        if(!memory.Valid(controls)||!goal.Valid()||!spec.Valid(controls)||opening==null||
            !opening.Valid()||opening.Fields!=0||!GameMemoryScope.Valid(anchor)||liveAnchor()!=anchor)
            throw new InvalidDataException("Invalid sequence experiment origin.");
        // The caller can reuse buffers while an observer is awaiting a reply.
        cancel.ThrowIfCancellationRequested();
        spec=spec.Copy();
        opening=opening.Copy();
        var metric=goal.Metric();
        if(memory.Tied(metric,spec))return new(null,new(false,"Matched visual tie prevents promotion",0),"Previously vetoed sequence; no replay or model review needed.");
        // Rechecking the same anchor never accrues more evidence or consumes calls.
        if(memory.AlreadyReviewed(metric,spec,anchor))
            return new(null,null,"Anchor already evaluated.");
        var arms=spec.Arms(controls);
        var traces=new SequenceFrame[arms.Length][];
        for(int i=0;i<arms.Length;i++)
        {
            cancel.ThrowIfCancellationRequested();
            var first=capture(new(arms[i].Name,arms[i].Plan.Select(SequenceSpec.Copy).ToArray()));
            if(!TraceValid(arms[i],first)||liveAnchor()!=anchor)throw new InvalidDataException("Invalid disposable trace or changed live anchor.");
            traces[i]=first.Select(f=>f.Copy()).ToArray();
            var repeat=capture(new(arms[i].Name,arms[i].Plan.Select(SequenceSpec.Copy).ToArray()));
            if(!TraceValid(arms[i],repeat)||liveAnchor()!=anchor||!traces[i].Zip(repeat,Same).All(x=>x))
                throw new InvalidDataException("Disposable replay diverged.");
        }
        cancel.ThrowIfCancellationRequested();
        // A byte-identical before-release / settled pair cannot establish
        // a better visual outcome than a simpler equal-time alternative.
        // Never spend inference to distinguish identical observations.
        bool Identical(int i,int j)=>traces[i][^2].Png.AsSpan().SequenceEqual(traces[j][^2].Png)&&
            traces[i][^1].Png.AsSpan().SequenceEqual(traces[j][^1].Png);
        if(Enumerable.Range(1,arms.Length-1).Any(i=>Identical(0,i)))
            return new(null,memory.RecordVisualTie(metric,spec,anchor,controls),"Candidate tied a control visually; no model review needed.");
        // Model inputs are blind to which arm is under evaluation. Initial
        // shuffling is deterministic from the opaque anchor, never from grades.
        var order=Enumerable.Range(0,arms.Length).OrderBy(i=>Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(anchor+":"+i))),StringComparer.Ordinal).ToArray();
        async Task<SequenceVisualGrade[]?> Ask(int[] indices)
        {
            cancel.ThrowIfCancellationRequested();
            if(liveAnchor()!=anchor)throw new InvalidDataException("Live anchor changed before visual review.");
            var views=indices.Select((i,id)=>new SequenceReviewView(id,traces[i][^2].Png.ToArray(),traces[i][^1].Png.ToArray())).ToArray();
            var grades=await review(new(goal,opening.Png.ToArray(),views),cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            if(liveAnchor()!=anchor)throw new InvalidDataException("Late visual result belongs to a different anchor.");
            if(grades==null||grades.Length!=arms.Length||grades.Any(g=>!ValidGrade(g,arms.Length))||
                grades.Select(g=>g.Id).Distinct().Count()!=arms.Length)return null;
            var sorted=new SequenceVisualGrade[arms.Length];
            foreach(var grade in grades)sorted[indices[grade.Id]]=grade;
            return sorted;
        }
        SequenceAutomationResult Inconclusive(string reason)
        {
            if(liveAnchor()!=anchor)throw new InvalidDataException("Live anchor changed before recording uncertainty.");
            memory.RecordUncertain(metric,spec,anchor,controls);
            return new(null,null,reason);
        }
        var a=await Ask(order).ConfigureAwait(false);
        if(a==null)return Inconclusive("Malformed or incomplete visual review.");
        var b=await Ask(order.Reverse().ToArray()).ConfigureAwait(false);
        if(b==null)return Inconclusive("Malformed or incomplete independent review.");
        for(int i=0;i<a.Length;i++)
            if(a[i].Safety==SequenceSafety.Unknown||a[i].Progress==null||
                a[i].Safety!=b[i].Safety||a[i].Progress!=b[i].Progress)
                return Inconclusive("Visual reviews disagreed or were uncertain. No skill was learned.");
        // Identical model-visible pictures cannot justify different progress
        // or safety, even if hidden emulator state differs. Unknown was
        // handled above; a conflicting visual pair must not train a skill.
        for(int i=0;i<a.Length;i++)
            for(int j=0;j<i;j++)
                if(traces[i][^2].Png.AsSpan().SequenceEqual(traces[j][^2].Png)&&
                   traces[i][^1].Png.AsSpan().SequenceEqual(traces[j][^1].Png)&&
                   (a[i].Progress!=a[j].Progress||a[i].Safety!=a[j].Safety))
                    return Inconclusive("Identical visual pairs received contradictory judgments.");
        var outcomes=arms.Select((arm,i)=>new SequenceArmResult(arm.Name,new SequenceOutcome(
            traces[i][^1].Fields,a[i].Progress!.Value,a[i].Safety==SequenceSafety.Safe,
            traces[i].Select(f=>f.Features.ToArray()).ToArray(),traces[i][^1].Digest))).ToArray();
        var evidence=new SequenceEvidence(memory.Scope,metric,anchor,opening.Features.ToArray(),spec.Copy(),outcomes);
        if(!evidence.Valid(controls))return Inconclusive("Identical end states received contradictory judgments.");
        if(liveAnchor()!=anchor)throw new InvalidDataException("Live anchor changed before learning.");
        return new(evidence,memory.Learn(evidence,controls,1),"Matched visual reviews complete.");
    }
}

namespace CopperPlay;

public sealed record DemonstrationStep(InputSegment Input,string Outcome);

// Boundaries reference the shared action history. Legacy routes have only their final goal.
public sealed record VerifiedBoundary(string Objective,string Evidence,int End,string Outcome);

// A verified demonstration is valid only along its exact observed history.
// Repeated identical pictures need not represent the same hidden state.
public sealed record PerformanceMemory(string Origin,string Objective,string Evidence,DemonstrationStep[] Steps,VerifiedBoundary[]? Earlier=null)
{
    public int Duration()=>Steps.Sum(s=>s.Input.Fields);

    public bool FasterThan(PerformanceMemory other)=>Origin==other.Origin && Objective==other.Objective &&
        (Duration()<other.Duration() || Duration()==other.Duration() && Steps.Length<other.Steps.Length);

    public bool ValidChain()
    {
        if(Steps.Length==0 || string.IsNullOrWhiteSpace(Objective) || string.IsNullOrWhiteSpace(Evidence)) return false;
        int previous=0;
        var goals=new HashSet<string>(StringComparer.Ordinal){Objective};
        foreach(var b in Earlier??[])
        {
            if(b==null || b.End<=previous || b.End>=Steps.Length || string.IsNullOrWhiteSpace(b.Objective) ||
               !goals.Add(b.Objective) || string.IsNullOrWhiteSpace(b.Evidence) ||
               Steps[b.End-1].Outcome!=b.Outcome) return false;
            previous=b.End;
        }
        return true;
    }

    public VerifiedBoundary Final()=>new(Objective,Evidence,Steps.Length,Steps[^1].Outcome);

    public bool Matches(string origin,string objective,IEnumerable<DemonstrationStep> history)
    {
        if(origin!=Origin || objective!=Objective || string.IsNullOrWhiteSpace(objective)) return false;
        int i=0;
        foreach(var actual in history)
        {
            if(i>=Steps.Length) return false;
            var expected=Steps[i++];
            var a=actual.Input;
            var b=expected.Input;
            if(actual.Outcome!=expected.Outcome || a.Fields!=b.Fields || a.X!=b.X || a.Y!=b.Y ||
                !a.Held.SequenceEqual(b.Held)) return false;
        }
        return true;
    }
}
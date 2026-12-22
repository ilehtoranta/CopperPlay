namespace CopperPlay;

public sealed record DemonstrationStep(InputSegment Input,string Outcome);

// A verified demonstration is valid only along its exact observed history.
// Repeated identical pictures need not represent the same hidden state.
public sealed record PerformanceMemory(string Origin,string Objective,string Evidence,DemonstrationStep[] Steps)
{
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
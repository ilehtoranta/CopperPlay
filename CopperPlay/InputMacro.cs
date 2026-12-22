namespace CopperPlay;

// Each segment replaces the held set atomically. Relative motion occurs once.
public sealed record InputSegment(string[] Held,int Fields,int X,int Y);
public static class InputMacro
{
    public const int MaxSegments=8, MaxDuration=120, MaxHeld=8;

    public static bool Valid(InputSegment[]? plan,IReadOnlySet<string> controls,int slots,int fields)
    {
        if(plan is not {Length:>0 and <=MaxSegments} || plan.Length>slots) return false;
        foreach(var part in plan)
        {
            if(part?.Held is not {Length:<=MaxHeld} || part.Fields is <1 or >MaxDuration ||
                part.X is <-100 or >100 || part.Y is <-100 or >100 ||
                part.Held.Any(k=>k==null || !controls.Contains(k)) ||
                part.Held.Distinct().Count()!=part.Held.Length || part.Fields>fields) return false;
            fields-=part.Fields;
        }
        return true;
    }
}
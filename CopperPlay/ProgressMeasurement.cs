namespace CopperPlay;

// The observer supplies meaning and polarity. A series can discriminate
// between interventions without establishing which direction is desirable.
public sealed record ProgressMeasurement(string Metric,int Direction,double[] Values,bool Direct,bool Instrumented)
{
    // Reject shared trends at matched times, even when the range across
    // columns is very large. Never compare raw magnitudes across units.
    public static bool Separates(double[]? values)=>InteractionEvidence.ValidValues(values) &&
        Enumerable.Range(3,9).Any(i=>values![i]!=values[i%3]);

    private int Persistence()
    {
        int score=0;
        // A vs release, B vs release, A given B, B given A. Count each
        // contrast once per horizon, not twice for the duplicate prefixes.
        foreach(var (a,b) in new[]{(3,0),(6,0),(9,6),(9,3)})
        {
            int previous=0;
            for(int col=a==3 ? 0 : 1;col<3;col++)
            {
                int sign=Values[a+col].CompareTo(Values[b+col]);
                if(sign!=0)
                {
                    score+=col+1;
                    if(sign==previous) score+=2;
                }
                previous=sign;
            }
        }
        return score;
    }

    // A one-off objective event remains eligible even when proxies have
    // more observations. Opposite labels on the same measurement abstain.
    public static ProgressMeasurement? Select(InteractionTrial trial,IEnumerable<ProgressMeasurement> candidates)
    {
        var valid=candidates.Where(c=>c is {Direction:1 or -1,Metric.Length:>0 and <=100} &&
            !string.IsNullOrWhiteSpace(c.Metric) && Separates(c.Values) && trial.Consistent(c.Values)).ToArray();
        return valid.Where(c=>!valid.Any(other=>other.Direction!=c.Direction &&
                (other.Values.SequenceEqual(c.Values) || string.Equals(other.Metric.Trim(),c.Metric.Trim(),StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(c=>c.Direct).ThenByDescending(c=>c.Persistence())
            .ThenByDescending(c=>c.Instrumented).ThenBy(c=>c.Metric,StringComparer.Ordinal)
            .FirstOrDefault();
    }
}

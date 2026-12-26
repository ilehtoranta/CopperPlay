namespace CopperPlay;

public record PlaceEstimate(string Status, int? Candidate = null, double? Error = null, double? Gap = null);

// Visual retrieval only. No actions, emulator state or graph handles cross this boundary.
public sealed class PlaceIndex
{
    public const int Window = 6;
    private readonly string scope;
    private readonly int[] places;
    private readonly bool grouped;
    private readonly byte[][] reference;

    public PlaceIndex(string scope, IReadOnlyList<CourseFrame> frames,IReadOnlyList<int>? regionStarts=null)
    {
        if (!GameMemoryScope.Valid(scope) || frames.Count is < Window or > 4096)
            throw new ArgumentException("Expected a scope and 6 to 4096 observations.");
        this.scope = scope;
        reference = frames.Select(Describe).ToArray();
        // Dwell time varies. Nearby observations of one view must not
        // compete with one another or count as separate advances.
        places = new int[frames.Count];

        grouped=regionStarts!=null;
        if(regionStarts==null) places=Enumerable.Range(0,frames.Count).ToArray();
        else
        {
            if(regionStarts.Count<2 || regionStarts.Count>frames.Count || regionStarts[0]!=0)
                throw new ArgumentException("Expected sorted region starts including zero.");
            int end=frames.Count;
            for(int j=regionStarts.Count-1;j>=0;j--)
            {
                int start=regionStarts[j];
                if(start<0 || start>=end) throw new ArgumentException("Invalid region.");
                Array.Fill(places,start,start,end-start);
                end=start;
            }
        }
    }

    public PlaceEstimate Locate(string key, IReadOnlyList<CourseFrame> history)
    {
        if (key != scope) return new("scope");
        if (history.Count < Window) return new("short");
        var query = history.Skip(history.Count - Window).Select(Describe).ToArray();
        if (query[^1].Max() - query[^1].Min() < 12 ||
            query.All(row => Distance(row, query[^1]) < 2)) return new("weak");

        // Open start, causal subsequence alignment. A sample may dwell or skip ahead.
        var previous = new double[reference.Length];
        var current = new double[reference.Length];
        var last = new double[reference.Length];
        foreach (var sample in query)
        {
            for (int i = 0; i < reference.Length; i++)
            {
                double cost = previous[i];
                for (int step = 1; step <= Math.Min(5, i); step++)
                    cost = Math.Min(cost, previous[i - step]);
                last[i] = Distance(sample, reference[i]);
                current[i] = cost + last[i];
            }
            (previous, current) = (current, previous);
        }
        int best = Array.IndexOf(previous, previous.Min());
        double error = previous[best] / Window;
        double? gap = Enumerable.Range(0, previous.Length)
            .Where(i => grouped ? places[i]!=places[best] : Math.Abs(i-best)>=10)
            .Select(i => (double?)(previous[i] / Window - error)).Min();
        string status = error > 22 || last[best] > 28 ? "distant" :
            gap is null || gap < 3 ? "ambiguous" : "suggestion";
        return new(status, places[best], error, gap);
    }

    internal static byte[] Describe(CourseFrame frame)
    {
        if (frame.Pixels.Length != 96 * 64) throw new ArgumentException("Expected CourseFrame dimensions.");
        var tiles = new byte[12 * 6 * 3];
        int index = 0;
        for (int y = 8; y < 56; y += 8)
        for (int x = 0; x < 96; x += 8)
        for (int channel = 0; channel < 24; channel += 8)
        {
            int sum = 0;
            for (int dy = 0; dy < 8; dy++)
            for (int dx = 0; dx < 8; dx++)
                sum += (frame.Pixels[(y + dy) * 96 + x + dx] >> channel) & 255;
            tiles[index++] = (byte)(sum / 64);
        }
        return tiles;
    }

    internal static double Distance(byte[] a, byte[] b)
    {
        int total = 0;
        for (int i = 0; i < a.Length; i++)
            total += Math.Min(64, Math.Abs(a[i] - b[i]));
        return (double)total / a.Length;
    }
}

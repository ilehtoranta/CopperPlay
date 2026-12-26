namespace CopperPlay;

public sealed record MapInterval(int Start, int End, string Id, string Kind);
public sealed record LandmarkPrediction(MapInterval Current, MapInterval Next);

// Reference annotations only. This class never receives the query timeline or its labels.
public sealed class LandmarkForecast
{
    private readonly MapInterval[] map;
    private readonly HashSet<string> issued = new();
    private int previous = -1;
    private int streak;

    public LandmarkForecast(IEnumerable<MapInterval> annotations, int lastFrame)
    {
        map = annotations.Take(4097).ToArray();
        int end = -1;
        var ids = new HashSet<string>();
        foreach (var item in map)
        {
            if (item.Start <= end || item.End < item.Start || item.End > lastFrame ||
                !Valid(item.Id) || !Valid(item.Kind) || !ids.Add(item.Id))
                throw new ArgumentException("Expected ordered, distinct, non-overlapping reference intervals.");
            end = item.End;
        }
        if (map.Length is < 2 or > 4096) throw new ArgumentException("Expected 2 to 4096 landmarks.");
    }

    private static bool Valid(string s) => s.Length is > 0 and <= 48 &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    public LandmarkPrediction? Observe(PlaceEstimate e)
    {
        int position = e.Status == "suggestion" && e.Candidate is int i ? i : -1;
        int index = Array.FindIndex(map, x => x.Start <= position && position <= x.End);
        streak = index >= 0 && index == previous ? 2 : 1;
        previous = index;
        if (index < 0 || index + 1 >= map.Length || streak < 2 || !issued.Add(map[index].Id))
            return null;
        return new(map[index], map[index + 1]);
    }
}

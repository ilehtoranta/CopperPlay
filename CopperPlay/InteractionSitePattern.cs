namespace CopperPlay.Survey;

public sealed record SiteMatch(int X, int Y, int Agreement);

/// <summary>Locate repeated visual cues near an interaction point. The host chooses
/// a stable patch and a reference point, which may lie outside the patch.</summary>
public sealed class InteractionSitePattern
{
    readonly (int X, int Y, int Value)[] samples;
    readonly int left, top, right, bottom;

    public InteractionSitePattern(ReadOnlySpan<int> pixels, int width, int originX, int originY)
    {
        if (width <= 0 || pixels.Length == 0 || pixels.Length % width != 0 ||
            originX is < -65536 or > 65536 || originY is < -65536 or > 65536)
            throw new ArgumentException("Expected a rectangular reference patch and a local origin.");
        left = -originX;
        top = -originY;
        right = left + width - 1;
        bottom = top + pixels.Length / width - 1;
        var values = pixels.ToArray();
        var counts = values.GroupBy(v => v).ToDictionary(g => g.Key, g => g.Count());
        if (counts.Count < 2) throw new ArgumentException("Uniform patches lack a distinctive cue.");
        // Check rare pixels first so most locations fail before scanning the whole patch.
        samples = Enumerable.Range(0, values.Length).OrderBy(i => counts[values[i]])
            .Select(i => (left + i % width, top + i / width, values[i])).ToArray();
    }

    /// <summary>Search within inclusive bounds on the reference point. Agreement
    /// is an integer percentage. Hits are hypotheses, never proof of site identity.</summary>
    public SiteMatch[] Find(ReadOnlySpan<int> frame, int width, int minX, int minY,
        int maxX, int maxY, int minimumAgreement = 100, int limit = 8)
    {
        if (width <= 0 || frame.Length == 0 || frame.Length % width != 0 ||
            minX > maxX || minY > maxY || minimumAgreement is < 1 or > 100 || limit < 1)
            throw new ArgumentException("Invalid frame or search bounds.");
        int height = frame.Length / width;
        int allowed = (int)((long)samples.Length * (100 - minimumAgreement) / 100);
        var hits = new List<SiteMatch>();
        for (int y = Math.Max(minY, Math.Max(0, -top)); y <= Math.Min(maxY, height - 1 - Math.Max(0, bottom)); y++)
        for (int x = Math.Max(minX, Math.Max(0, -left)); x <= Math.Min(maxX, width - 1 - Math.Max(0, right)); x++)
        {
            int errors = 0;
            foreach (var p in samples)
                if (frame[(y + p.Y) * width + x + p.X] != p.Value && ++errors > allowed) break;
            if (errors > allowed) continue;
            var hit = new SiteMatch(x, y, (int)(100L * (samples.Length - errors) / samples.Length));
            int index = hits.FindIndex(h => h.Agreement < hit.Agreement);
            if (index >= 0) hits.Insert(index, hit);
            else if (hits.Count < limit) hits.Add(hit);
            if (hits.Count > limit) hits.RemoveAt(limit);
            if (hits.Count == limit && hits[^1].Agreement == 100) return hits.ToArray();
        }
        return hits.ToArray();
    }
}

namespace CopperPlay;

/// <summary>
/// Signed curvature by whole units of distance along one fixed course.
/// Build once from a run. Reuse the same immutable observations throughout
/// a retry, including when comparing controls on separate simulator copies.
/// </summary>
public sealed class BendProfile
{
    private readonly Dictionary<int, int> bends = new();

    /// <summary>
    /// Each sample is a reading for one field. At a transition the reported
    /// bend can lag the distance counter. Require a strict majority in a bin
    /// so ambiguous samples do not generate steering advice.
    /// </summary>
    public BendProfile(IEnumerable<(int Position, int Bend)> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        foreach (var bin in samples.GroupBy(sample => sample.Position))
        {
            if (bin.Key < 0) throw new ArgumentOutOfRangeException(nameof(samples));
            var mode = bin.GroupBy(sample => sample.Bend).MaxBy(group => group.Count())!;
            if (mode.Count() > bin.Count() / 2) bends.Add(bin.Key, mode.Key);
        }
    }

    /// <summary>
    /// Project forward at the current pace. The lower whole unit owns the
    /// fractional distance. Unknown bends return null, known straights zero.
    /// </summary>
    public int? Ahead(double distance, double distancePerField, int fields)
    {
        if (distance < 0 || !double.IsFinite(distance)) throw new ArgumentOutOfRangeException(nameof(distance));
        if (distancePerField < 0 || !double.IsFinite(distancePerField))
            throw new ArgumentOutOfRangeException(nameof(distancePerField));
        if (fields < 0) throw new ArgumentOutOfRangeException(nameof(fields));

        double position = Math.Floor(distance + distancePerField * fields);
        return position <= int.MaxValue && bends.TryGetValue((int)position, out int bend) ? bend : null;
    }
}

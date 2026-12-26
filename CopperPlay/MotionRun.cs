namespace CopperPlay;

// A signed displacement may come from any axis or a host-specific tracker.
// Integrate distance across samples to compare sequences at different speeds.
public sealed record MotionRun(int Start, int Direction, int Sweep);
public sealed class MotionRunDetector
{
    private readonly List<MotionRun> completed = new();
    public IReadOnlyList<MotionRun> Completed => completed.AsReadOnly();
    private int last = -1;
    private int start, direction, sweep, quiet, samples;

    public MotionRun? Observe(int frame, int? shift)
    {
        if (frame <= last || shift == int.MinValue) throw new ArgumentOutOfRangeException();
        last = frame;
        if (shift is null or 0)
        {
            if (++quiet >= 3) Finish();
            return null;
        }
        int sign = Math.Sign(shift.Value);
        if (sign != direction)
        {
            Finish();
            start = frame;
            direction = sign;
        }
        quiet = 0;
        sweep = (int)Math.Min(int.MaxValue,(long)sweep+Math.Abs(shift.Value));
        samples++;
        return samples == 4 ? new MotionRun(start, direction, sweep) : null;
    }

    private void Finish()
    {
        if (samples >= 4)
        {
            if (completed.Count == 4096) throw new InvalidOperationException("Start a new recording.");
            completed.Add(new(start, direction, sweep));
        }
        direction = sweep = samples = quiet = 0;
    }
}

public sealed record MotionRunMatch(int Index, int? NextDirection);
public static class MotionRunMap
{
    // Match up to four preceding runs by direction and integrated displacement.
    // Common start is an explicit experiment assumption, never a replay credential.
    public static MotionRunMatch? Locate(IReadOnlyList<MotionRun> map, IReadOnlyList<MotionRun> past,
        MotionRun current, bool commonStart)
    {
        if (map.Count > 4096 || past.Count > 4096) throw new ArgumentException();
        int count = Math.Min(4, past.Count);
        if (!commonStart && count == 0) return null;
        int? match = null;
        for (int i = count; i < map.Count; i++)
        {
            if (commonStart && i != past.Count || map[i].Direction != current.Direction) continue;
            bool fits = true;
            for (int n = 1; n <= count; n++)
            {
                var a = map[i - n];
                var b = past[^n];
                if (a.Direction != b.Direction || Math.Abs((long)a.Sweep - b.Sweep) > 0.30 * a.Sweep)
                    fits = false;
            }
            if (!fits) continue;
            if (match != null) return null;
            match = i;
        }
        return match is int j ? new(j, j + 1 < map.Count ? map[j + 1].Direction : null) : null;
    }
}

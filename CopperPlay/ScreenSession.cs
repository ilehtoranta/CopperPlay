namespace CopperPlay;

// One instance per uninterrupted episode. Host supplies allowed controls
// and confirms complete intervals between application and observation.
public sealed class ScreenSession
{
    readonly int FramesPerDecision;
    readonly int FramesPerGame;
    public ScreenSession(int interval,int deadline)
    {
        if(interval<=0 || deadline<=0) throw new ArgumentOutOfRangeException();
        FramesPerDecision=interval;
        FramesPerGame=deadline;
    }
    private readonly Navigation navigation = new();
    private readonly RepetitionGuard guard = new();
    public StrategySelector? Selector { get; set; }
    public int Interventions => guard.Interventions;
    public PixelPoint? Target { get; private set; }
    private double[]? before;
    private ForecastStep? pending;
    private int last = -1;
    public int Observations { get; private set; }

    // The host may show the application frame before its effect.
    public void Applied(int frame, int[] rgb, int width, int height)
    {
        if (pending == null || frame >= FramesPerGame || frame <= last || frame % FramesPerDecision != 0)
            throw new InvalidOperationException("Missing input or invalid application frame.");
        before = SensoryInput.Encode(rgb, width, height);
        navigation.Course.See(CourseFrame.Sample(rgb, width, height), null);
        last = frame;
    }

    // One instance per game. Confirm only a complete interval of the previous
    // requested input visible between these images, not merely receipt of a reply.
    public string? Step(int frame, int[] rgb, int width, int height,
        IReadOnlyList<string> allowed, bool confirmedInterval)
    {
        if (frame < 0 || frame <= last || frame % FramesPerDecision != 0)
            throw new ArgumentOutOfRangeException(nameof(frame));
        if (frame >= FramesPerGame)
        {
            last=frame;
            Target=null;
            pending=null;
            return null;
        }
        if (width <= 0 || height <= 0 || (long)width * height != rgb.Length)
            throw new ArgumentException("Invalid viewport.");
        var names = allowed.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        var targets = new Dictionary<string,PixelPoint>();
        Target = null;
        if (names.Remove("@click"))
        {
            foreach (var point in ScreenTargets.Find(rgb,width,height))
            {
                string id=$"ui-{point.X*12/width}-{point.Y*8/height}";
                if(!names.Contains(id)) targets.TryAdd(id,point);
            }
            names.InsertRange(0,targets.Keys);
        }
        var raster = width == 96 && height == 64 ? rgb : CourseFrame.Sample(rgb,width,height).Pixels;
        var now = SensoryInput.Encode(rgb, width, height);
        bool applied = confirmedInterval && frame - last == FramesPerDecision && pending != null;
        if (applied) guard.Observe(pending!.Input.Input,raster);
        var candidates = names.Count==0 ? Array.Empty<string>() : guard.Candidates(raster,names.ToArray());
        if (Selector != null && candidates.Length>0)
            candidates = Selector.Select(raster,candidates,targets,applied ? pending!.Input.Input : null);
        var menu = candidates
            .Select(s => new Motor(s, FramesPerDecision)).ToArray();
        if (applied)
        {
            navigation.Observe($"sample-{frame}", before!, pending!, now);
            Observations++;
        }
        navigation.Course.See(CourseFrame.Sample(rgb, width, height), applied ? pending!.Input : null);
        last = frame;
        before = now;
        if (Selector == null && Observations % 4 == 0 && menu.FirstOrDefault(m=>targets.ContainsKey(m.Input)) is {} probe)
            menu = [probe];
        pending = menu.Length == 0 ? null : navigation.Choose(now, menu);
        if (pending != null && targets.TryGetValue(pending.Input.Input,out var pointTarget)) Target = pointTarget;
        return pending?.Input.Input;
    }
}
